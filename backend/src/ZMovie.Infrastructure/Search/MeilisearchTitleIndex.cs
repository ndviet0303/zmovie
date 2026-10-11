using Meilisearch;
using Meilisearch.QueryParameters;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using ZMovie.Domain.Catalog;
using ZMovie.Infrastructure.Catalog.Persistence;

namespace ZMovie.Infrastructure.Search;

public sealed record TitleSearchDocument(string Slug, string EnglishTitle, string VietnameseTitle, string Genre, string[] Genres, int Year, string Type, string PosterUrl)
{
    public static TitleSearchDocument From(Title title) =>
        Create(title.Slug, title.EnglishTitle, title.VietnameseTitle, title.Genre, title.Year, title.Type, title.PosterUrl);

    // Genre is stored comma-joined ("Hành Động, Kịch Tính"); `genres` lets the filter match any one of them.
    public static TitleSearchDocument Create(TitleSlug slug, string englishTitle, string vietnameseTitle, string genre, ReleaseYear year, TitleType type, string posterUrl) =>
        new(slug.Value, englishTitle, vietnameseTitle, genre, genre.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries), year.Value, type.Value, posterUrl);
}

public sealed class MeilisearchTitleIndex(HttpClient http, IConfiguration config)
{
    internal const string IndexName = "zmovie_titles";
    private const int BatchSize = 1000;
    private static readonly double TaskTimeoutMs = TimeSpan.FromMinutes(10).TotalMilliseconds;
    private Meilisearch.Index? _index;

    // Unset means search is optional here, so write-time sync stays off instead of retrying localhost on every save.
    public bool IsConfigured { get; } = !string.IsNullOrWhiteSpace(config["Meilisearch:Url"]);

    private Meilisearch.Index Index => _index ??= new MeilisearchClient(SearchCatalogStore.Configure(http, config)).Index(IndexName);

    public Task UpsertAsync(IEnumerable<TitleSearchDocument> documents, CancellationToken ct) =>
        Index.AddDocumentsAsync(documents, "slug", ct);

    public Task DeleteAsync(IEnumerable<string> slugs, CancellationToken ct) =>
        Index.DeleteDocumentsAsync(slugs, ct);

    public async Task<(int Indexed, int Removed)> ReindexAsync(CatalogDbContext db, CancellationToken ct)
    {
        await WaitAsync(await Index.UpdateSettingsAsync(new Settings
        {
            SearchableAttributes = ["englishTitle", "vietnameseTitle", "genre"],
            FilterableAttributes = ["type", "genres", "year"],
        }, ct), ct);

        var documents = await db.Titles.AsNoTracking()
            .Select(x => TitleSearchDocument.Create(x.Slug, x.EnglishTitle, x.VietnameseTitle, x.Genre, x.Year, x.Type, x.PosterUrl))
            .ToListAsync(ct);
        foreach (var task in await Index.AddDocumentsInBatchesAsync(documents, BatchSize, "slug", ct)) await WaitAsync(task, ct);

        // Re-read after the batches so titles created or deleted during the reindex are judged against the DB now.
        var live = (await db.Titles.AsNoTracking().Select(x => x.Slug).ToListAsync(ct)).Select(x => x.Value).ToHashSet(StringComparer.Ordinal);
        var stale = new List<string>();
        for (var offset = 0; ; offset += BatchSize)
        {
            var page = await Index.GetDocumentsAsync<SlugOnly>(new DocumentsQuery { Offset = offset, Limit = BatchSize, Fields = ["slug"] }, ct);
            stale.AddRange(page.Results.Select(x => x.Slug).Where(slug => !live.Contains(slug)));
            if (offset + BatchSize >= page.Total) break;
        }
        if (stale.Count > 0) await WaitAsync(await Index.DeleteDocumentsAsync(stale, ct), ct);

        return (documents.Count, stale.Count);
    }

    private async Task WaitAsync(TaskInfo task, CancellationToken ct)
    {
        var result = await Index.WaitForTaskAsync(task.TaskUid, TaskTimeoutMs, 200, ct);
        if (result.Status != TaskInfoStatus.Succeeded)
            throw new InvalidOperationException($"Meilisearch task {task.TaskUid} ended {result.Status}: {result.Error?.GetValueOrDefault("message")}");
    }

    private sealed record SlugOnly(string Slug);
}
