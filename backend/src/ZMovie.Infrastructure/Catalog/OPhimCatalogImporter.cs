using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using ZMovie.Domain.Catalog;
using ZMovie.Infrastructure.Catalog.Persistence;

namespace ZMovie.Infrastructure.Catalog;

public sealed record OPhimCatalogImportOptions(int? MaxPages, int StartPage, bool IncludeEpisodes, TimeSpan RequestDelay)
{
    public int DetailConcurrency { get; init; } = 3;
    public static readonly OPhimCatalogImportOptions FullMetadata = new(null, 1, false, TimeSpan.FromMilliseconds(300));
}

public sealed record OPhimCatalogImportResult(int TotalItems, int PagesImported, int TitlesImported, int EpisodesImported);

/// <summary>Imports OPhim's public catalog into the fields that ZMovie currently uses.</summary>
public static partial class OPhimCatalogImporter
{
    private const string BaseUrl = "https://ophim1.com/v1/api";
    private static readonly Regex Html = HtmlRegex();
    private static readonly Regex Minutes = MinutesRegex();

    public static async Task<OPhimCatalogImportResult> ImportAsync(
        CatalogDbContext db,
        HttpClient http,
        OPhimCatalogImportOptions options,
        Action<string>? report,
        CancellationToken ct) =>
        await ImportAsync(db, http, options, TimeProvider.System, report, ct);

    public static async Task<OPhimCatalogImportResult> ImportAsync(
        CatalogDbContext db,
        HttpClient http,
        OPhimCatalogImportOptions options,
        TimeProvider timeProvider,
        Action<string>? report,
        CancellationToken ct)
    {
        http.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        var first = await GetListPageAsync(http, 1, ct);
        EnsureSuccess(first.Status, first.Message);
        var totalItems = first.Data.Params.Pagination.TotalItems;
        var totalPages = totalItems == 0
            ? 0
            : (int)Math.Ceiling(totalItems / (double)Math.Max(1, first.Data.Params.Pagination.TotalItemsPerPage));
        var startPage = totalPages == 0 ? 1 : Math.Clamp(options.StartPage, 1, totalPages);
        var pagesAvailable = Math.Max(0, totalPages - startPage + 1);
        var pagesToImport = Math.Min(options.MaxPages ?? pagesAvailable, pagesAvailable);
        var endPage = startPage + pagesToImport - 1;
        var titlesImported = 0;
        var episodesImported = 0;

        for (var page = startPage; page <= endPage; page++)
        {
            var source = page == 1 ? first : await GetListPageAsync(http, page, ct);
            EnsureSuccess(source.Status, source.Message);
            // OPhim occasionally repeats an item on a page. Keep one detail task per slug;
            // otherwise two tasks can add the same (title_id, episode number) in one batch.
            var movies = source.Data.Items
                .Where(x => !string.IsNullOrWhiteSpace(x.Slug) && TitleSlug.TryCreate(x.Slug, out _))
                .GroupBy(x => x.Slug, StringComparer.OrdinalIgnoreCase)
                .Select(x => x.First())
                .ToList();
            var parsedSlugs = movies.Select(x => TitleSlug.Parse(x.Slug)).ToList();
            var existingTitles = await db.Titles.Where(x => parsedSlugs.Contains(x.Slug)).ToDictionaryAsync(x => x.Slug.Value, StringComparer.OrdinalIgnoreCase, ct);
            var titlesBySlug = new Dictionary<string, Title>(StringComparer.OrdinalIgnoreCase);
            var now = timeProvider.GetUtcNow();
            foreach (var movie in movies)
            {
                var title = UpsertTitle(db, existingTitles, movie, source.Data.ImageCdn, now);
                titlesBySlug[movie.Slug] = title;
                titlesImported++;
            }

            if (options.IncludeEpisodes)
            {
                episodesImported += await ImportDetailsAsync(db, http, movies, titlesBySlug, options, timeProvider, ct);
            }

            await db.SaveChangesAsync(ct);
            db.ChangeTracker.Clear();
            report?.Invoke($"OPhim catalog: page {page}/{totalPages} ({titlesImported} titles, {episodesImported} episodes)");
            if (page < endPage) await DelayAsync(options.RequestDelay, ct);
        }

        return new(totalItems, pagesToImport, titlesImported, episodesImported);
    }

    private static async Task<int> ImportDetailsAsync(
        CatalogDbContext db,
        HttpClient http,
        IReadOnlyList<OPhimMovie> movies,
        IReadOnlyDictionary<string, Title> titlesBySlug,
        OPhimCatalogImportOptions options,
        TimeProvider timeProvider,
        CancellationToken ct)
    {
        using var concurrencyGate = new SemaphoreSlim(Math.Clamp(options.DetailConcurrency, 1, 8));
        var detailTasks = movies.Select(async movie =>
        {
            await concurrencyGate.WaitAsync(ct);
            try
            {
                await DelayAsync(options.RequestDelay, ct);
                var detail = await GetDetailAsync(http, movie.Slug, ct);
                EnsureSuccess(detail.Status, detail.Message);
                return new FetchedDetail(movie.Slug, detail.Data.Item.Content, detail.Data.Item.Episodes);
            }
            finally
            {
                concurrencyGate.Release();
            }
        }).ToArray();

        var details = await Task.WhenAll(detailTasks);
        var episodesImported = 0;
        var now = timeProvider.GetUtcNow();
        foreach (var detail in details)
        {
            if (!titlesBySlug.TryGetValue(detail.Slug, out var title)) continue;
            ApplySynopsis(title, detail.Content, now);
            episodesImported += await UpsertEpisodesAsync(db, title, detail.Episodes, ct);
        }

        return episodesImported;
    }

    private static Title UpsertTitle(CatalogDbContext db, IReadOnlyDictionary<string, Title> existingTitles, OPhimMovie source, string? imageCdn, DateTimeOffset now)
    {
        existingTitles.TryGetValue(source.Slug, out var title);
        var vietnameseTitle = Limit(source.Name, 300, source.Slug);
        var englishTitle = !string.IsNullOrWhiteSpace(source.OriginName)
            ? Limit(source.OriginName, 300, string.Empty)
            : (title?.TitleName.English ?? string.Empty);
        var genre = Limit(string.Join(", ", (source.Category ?? []).Select(x => x.Name).Where(x => !string.IsNullOrWhiteSpace(x))), 100, "Khác");
        var poster = BuildImageUrl(imageCdn, source.PosterUrl, source.ThumbUrl);
        var slug = TitleSlug.Parse(source.Slug);
        var year = ReleaseYear.FromInt(source.Year ?? 0);
        var type = TitleType.Normalize(source.Type);
        var runtime = Runtime.FromMinutes(ParseMinutes(source.Time));

        if (title is null)
        {
            title = Title.Create(
                TitleId.New(),
                slug,
                new LocalizedText(vietnameseTitle, englishTitle),
                new LocalizedText(string.Empty, string.Empty),
                genre,
                year,
                type,
                poster,
                runtime,
                false,
                now);
            db.Titles.Add(title);
            return title;
        }

        var existingEnglishTitle = !string.IsNullOrWhiteSpace(source.OriginName)
            ? Limit(source.OriginName, 300, string.Empty)
            : title.TitleName.English;

        title.UpdateMetadata(
            new LocalizedText(vietnameseTitle, existingEnglishTitle),
            title.Synopsis,
            genre,
            year,
            type,
            poster,
            runtime,
            title.Featured,
            now);
        return title;
    }

    private static async Task<int> UpsertEpisodesAsync(CatalogDbContext db, Title title, IReadOnlyList<OPhimServer> servers, CancellationToken ct)
    {
        var existing = await db.Episodes.Where(x => x.TitleId == title.Id).ToDictionaryAsync(x => x.Number, ct);
        var addedOrUpdated = 0;
        var ordinal = 0;
        foreach (var source in servers.SelectMany(x => x.ServerData))
        {
            if (string.IsNullOrWhiteSpace(source.LinkM3u8)) continue;
            ordinal++;
            var number = int.TryParse(source.Name, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) ? parsed : ordinal;
            var name = Limit(source.Name, 200, $"Tập {number}");
            var hlsUrl = Limit(source.LinkM3u8, 2000, string.Empty);

            if (!existing.TryGetValue(number, out var episode))
            {
                episode = Episode.Create(EpisodeId.New(), title.Id, number, name, hlsUrl);
                db.Episodes.Add(episode);
                existing[number] = episode;
            }
            else
            {
                episode.Update(name, hlsUrl);
            }
            addedOrUpdated++;
        }
        return addedOrUpdated;
    }

    private static void ApplySynopsis(Title title, string? content, DateTimeOffset now)
    {
        var synopsis = Limit(Html.Replace(content ?? string.Empty, " "), 4000, string.Empty);
        var vietnameseSynopsis = !string.IsNullOrWhiteSpace(synopsis) ? synopsis : title.Synopsis.Vietnamese;
        var englishSynopsis = title.Synopsis.English;
        title.UpdateMetadata(
            title.TitleName,
            new LocalizedText(vietnameseSynopsis, englishSynopsis),
            title.Genre,
            title.Year,
            title.Type,
            title.PosterUrl,
            title.Runtime,
            title.Featured,
            now);
    }

    private static Task<OPhimListResponse> GetListPageAsync(HttpClient http, int page, CancellationToken ct) =>
        GetJsonWithRetryAsync<OPhimListResponse>(http, $"{BaseUrl}/danh-sach/phim-moi-cap-nhat?page={page}", ct);

    private static Task<OPhimDetailResponse> GetDetailAsync(HttpClient http, string slug, CancellationToken ct) =>
        GetJsonWithRetryAsync<OPhimDetailResponse>(http, $"{BaseUrl}/phim/{Uri.EscapeDataString(slug)}", ct);

    private static async Task<T> GetJsonWithRetryAsync<T>(HttpClient http, string url, CancellationToken ct)
    {
        const int maxAttempts = 4;
        for (var attempt = 0; attempt < maxAttempts; attempt++)
        {
            HttpResponseMessage response;
            try
            {
                response = await http.GetAsync(url, ct);
            }
            catch (HttpRequestException)
            {
                if (attempt == maxAttempts - 1) break;
                await DelayAsync(TimeSpan.FromSeconds(Math.Min(30, Math.Pow(2, attempt))), ct);
                continue;
            }

            using (response)
            {
                if (response.IsSuccessStatusCode)
                {
                    return await response.Content.ReadFromJsonAsync<T>(ct)
                        ?? throw new InvalidOperationException("OPhim returned no JSON payload.");
                }

                if (!IsTransient(response.StatusCode) || attempt == maxAttempts - 1) ThrowForStatus(response);

                var serverDelay = response.Headers.RetryAfter?.Delta;
                await DelayAsync(serverDelay is { } retryAfter && retryAfter > TimeSpan.Zero
                    ? retryAfter
                    : TimeSpan.FromSeconds(Math.Min(30, Math.Pow(2, attempt))), ct);
            }
        }

        throw new HttpRequestException($"Failed to fetch {url} after {maxAttempts} attempts.");
    }

    private static void EnsureSuccess(string status, string? message)
    {
        if (!string.Equals(status, "success", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"OPhim request failed: {message}");
    }

    private static bool IsTransient(System.Net.HttpStatusCode status) =>
        status is System.Net.HttpStatusCode.RequestTimeout
            or System.Net.HttpStatusCode.TooManyRequests
            or System.Net.HttpStatusCode.InternalServerError
            or System.Net.HttpStatusCode.BadGateway
            or System.Net.HttpStatusCode.ServiceUnavailable
            or System.Net.HttpStatusCode.GatewayTimeout;

    private static void ThrowForStatus(HttpResponseMessage response) =>
        throw new HttpRequestException($"OPhim request failed with status {(int)response.StatusCode} ({response.ReasonPhrase})");

    private static string Limit(string? value, int max, string fallback)
    {
        if (string.IsNullOrWhiteSpace(value)) return fallback;
        var trimmed = value.Trim();
        return trimmed.Length <= max ? trimmed : trimmed[..max];
    }

    private static string BuildImageUrl(string? cdn, string? primaryPath, string? fallbackPath)
    {
        var primary = BuildCandidateImageUrl(cdn, primaryPath);
        if (primary.Length > 0 && primary.Length <= 2000) return primary;

        var fallback = BuildCandidateImageUrl(cdn, fallbackPath);
        return fallback.Length <= 2000 ? fallback : string.Empty;
    }

    private static string BuildCandidateImageUrl(string? cdn, string? path) =>
        string.IsNullOrWhiteSpace(path)
            ? string.Empty
            : path.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                ? path
                : $"{cdn?.TrimEnd('/') ?? "https://img.ophim.live"}/uploads/movies/{path.TrimStart('/')}";

    private static int ParseMinutes(string? value) => int.TryParse(Minutes.Match(value ?? string.Empty).Value, out var minutes) ? minutes : 0;

    private static Task DelayAsync(TimeSpan delay, CancellationToken ct) =>
        delay <= TimeSpan.Zero ? Task.CompletedTask : Task.Delay(delay, ct);

    private sealed record OPhimListResponse(string Status, string? Message, OPhimListData Data);
    private sealed record OPhimListData(IReadOnlyList<OPhimMovie> Items, OPhimParams Params, [property: JsonPropertyName("APP_DOMAIN_CDN_IMAGE")] string? ImageCdn);
    private sealed record OPhimParams(OPhimPagination Pagination);
    private sealed record OPhimPagination(
        [property: JsonPropertyName("totalItems")] int TotalItems,
        [property: JsonPropertyName("totalItemsPerPage")] int TotalItemsPerPage);

    private sealed record OPhimMovie(
        string Name,
        [property: JsonPropertyName("origin_name")] string? OriginName,
        string Slug,
        string? Type,
        [property: JsonPropertyName("thumb_url")] string? ThumbUrl,
        [property: JsonPropertyName("poster_url")] string? PosterUrl,
        string? Time,
        int? Year,
        IReadOnlyList<OPhimCategory>? Category);

    private sealed record OPhimCategory(string Name, string Slug);

    private sealed record OPhimDetailResponse(string Status, string? Message, OPhimDetailData Data);
    private sealed record OPhimDetailData(OPhimDetailItem Item);
    private sealed record OPhimDetailItem(string Content, IReadOnlyList<OPhimServer> Episodes);
    private sealed record OPhimServer([property: JsonPropertyName("server_data")] IReadOnlyList<OPhimServerData> ServerData);
    private sealed record OPhimServerData(string Name, [property: JsonPropertyName("link_m3u8")] string LinkM3u8);

    private sealed record FetchedDetail(string Slug, string? Content, IReadOnlyList<OPhimServer> Episodes);

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex HtmlRegex();

    [GeneratedRegex("\\d+")]
    private static partial Regex MinutesRegex();
}
