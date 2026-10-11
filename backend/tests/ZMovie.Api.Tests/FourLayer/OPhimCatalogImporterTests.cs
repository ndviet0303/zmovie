using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using ZMovie.Api.Tests.Infrastructure;
using ZMovie.Domain.Catalog;
using ZMovie.Infrastructure.Catalog;
using Xunit;

namespace ZMovie.Api.Tests.FourLayer;

public sealed class OPhimCatalogImporterTests
{
    [Fact]
    public async Task Imports_pages_deduplicates_slugs_and_reports_progress()
    {
        using var database = new TestDatabase();
        var handler = new FakeHttpMessageHandler()
            .Enqueue(HttpStatusCode.OK, ListJson(3, 2,
                Movie("dup", "Tên 1", "Origin 1"),
                Movie("DUP", "Tên trùng", "Origin trùng"),
                Movie("", "Bỏ qua", "Bỏ qua")))
            .Enqueue(HttpStatusCode.OK, ListJson(3, 2, Movie("second", "Tên 2", "Origin 2")));
        using var http = new HttpClient(handler);
        var reports = new List<string>();

        var result = await OPhimCatalogImporter.ImportAsync(
            database.Db,
            http,
            new OPhimCatalogImportOptions(null, 1, false, TimeSpan.Zero),
            reports.Add,
            CancellationToken.None);

        result.Should().Be(new OPhimCatalogImportResult(3, 2, 2, 0));
        database.Db.Titles.Should().HaveCount(2);
        reports.Should().ContainInOrder(
            "OPhim catalog: page 1/2 (1 titles, 0 episodes)",
            "OPhim catalog: page 2/2 (2 titles, 0 episodes)");
        handler.Requests.Should().HaveCount(2);
        handler.Requests[1].Query.Should().Contain("page=2");
    }

    [Fact]
    public async Task Upserts_metadata_and_episodes_with_fallbacks()
    {
        using var database = new TestDatabase();
        var existing = Title.Create(
            TitleId.New(),
            TitleSlug.Parse("existing"),
            new LocalizedText("old", "old"),
            new LocalizedText("old synopsis", "already translated"),
            "Old",
            ReleaseYear.FromInt(2000),
            TitleType.Movie,
            "old",
            Runtime.FromMinutes(1),
            false,
            DateTimeOffset.UtcNow);
        database.Db.Titles.Add(existing);
        await database.Db.SaveChangesAsync();

        var tooLong = new string('x', 2_001);
        var handler = new FakeHttpMessageHandler()
            .Enqueue(HttpStatusCode.OK, ListJson(1, 20, Movie("existing", "  Tên mới  ", "Origin mới", "single", 2026, "2 giờ 5 phút", tooLong, "fallback.jpg", ["Drama", " "])))
            .Enqueue(HttpStatusCode.OK, DetailJson("<p>Nội dung <b>mới</b></p>", [
                Server(("1", "https://video/one.m3u8"), ("2", null)),
                Server((null, "https://video/two.m3u8"))]));
        using var http = new HttpClient(handler);

        var result = await OPhimCatalogImporter.ImportAsync(
            database.Db,
            http,
            new OPhimCatalogImportOptions(1, 1, true, TimeSpan.Zero),
            null,
            CancellationToken.None);

        result.Should().Be(new OPhimCatalogImportResult(1, 1, 1, 2));
        var title = await database.Db.Titles.SingleAsync();
        title.Id.Should().Be(existing.Id);
        title.TitleName.English.Should().Be("Origin mới");
        title.TitleName.Vietnamese.Should().Be("Tên mới");
        title.Genre.Should().Be("Drama");
        title.Type.Value.Should().Be("movie");
        title.Runtime.Minutes.Should().Be(2);
        title.PosterUrl.Should().Be("https://cdn.test/uploads/movies/fallback.jpg");
        title.Synopsis.Vietnamese.Should().Be("Nội dung  mới");
        title.Synopsis.English.Should().Be("already translated");
        var episodes = await database.Db.Episodes.OrderBy(x => x.Number).ToListAsync();
        episodes.Select(x => (x.Number, x.Name, x.HlsUrl)).Should().Equal(
            (1, "1", "https://video/one.m3u8"),
            (2, "Tập 2", "https://video/two.m3u8"));

        handler.Enqueue(HttpStatusCode.OK, ListJson(1, 20, Movie("existing", "Tên mới", "Origin mới")))
            .Enqueue(HttpStatusCode.OK, DetailJson("updated", [Server(("1", "https://video/updated.m3u8"))]));
        var secondResult = await OPhimCatalogImporter.ImportAsync(
            database.Db, http, new OPhimCatalogImportOptions(1, 1, true, TimeSpan.FromMilliseconds(1)), null, CancellationToken.None);
        secondResult.EpisodesImported.Should().Be(1);
        (await database.Db.Episodes.SingleAsync(x => x.Number == 1)).HlsUrl.Should().Be("https://video/updated.m3u8");
    }

    [Fact]
    public async Task Retries_transient_responses_and_honors_retry_after()
    {
        using var database = new TestDatabase();
        var handler = new FakeHttpMessageHandler()
            .Enqueue(HttpStatusCode.TooManyRequests, configure: response => response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromMilliseconds(1)))
            .Enqueue(HttpStatusCode.OK, ListJson(0, 20));
        using var http = new HttpClient(handler);

        var result = await OPhimCatalogImporter.ImportAsync(
            database.Db, http, new OPhimCatalogImportOptions(1, 1, false, TimeSpan.Zero), null, CancellationToken.None);

        result.Should().Be(new OPhimCatalogImportResult(0, 0, 0, 0));
        handler.Requests.Should().HaveCount(2);
    }

    [Fact]
    public async Task Retries_request_exceptions_and_exposes_full_metadata_defaults()
    {
        OPhimCatalogImportOptions.FullMetadata.Should().Be(new OPhimCatalogImportOptions(null, 1, false, TimeSpan.FromMilliseconds(300)));
        using var database = new TestDatabase();
        var handler = new FakeHttpMessageHandler()
            .Enqueue(_ => throw new HttpRequestException("temporary"))
            .Enqueue(HttpStatusCode.OK, ListJson(0, 20));
        using var http = new HttpClient(handler);

        (await OPhimCatalogImporter.ImportAsync(database.Db, http, new OPhimCatalogImportOptions(1, 1, false, TimeSpan.Zero), null, CancellationToken.None))
            .TotalItems.Should().Be(0);
    }

    [Fact]
    public async Task Throws_after_all_request_retries_are_exhausted()
    {
        using var database = new TestDatabase();
        var handler = new FakeHttpMessageHandler()
            .Enqueue(_ => throw new HttpRequestException())
            .Enqueue(_ => throw new HttpRequestException())
            .Enqueue(_ => throw new HttpRequestException())
            .Enqueue(_ => throw new HttpRequestException());
        using var http = new HttpClient(handler);

        var action = () => OPhimCatalogImporter.ImportAsync(database.Db, http, new OPhimCatalogImportOptions(1, 1, false, TimeSpan.Zero), null, CancellationToken.None);
        await action.Should().ThrowAsync<HttpRequestException>();
    }

    [Fact]
    public async Task Throws_for_a_final_transient_http_response()
    {
        using var database = new TestDatabase();
        var handler = new FakeHttpMessageHandler()
            .Enqueue(HttpStatusCode.ServiceUnavailable, configure: response => response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromMilliseconds(1)))
            .Enqueue(HttpStatusCode.ServiceUnavailable, configure: response => response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromMilliseconds(1)))
            .Enqueue(HttpStatusCode.ServiceUnavailable, configure: response => response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromMilliseconds(1)))
            .Enqueue(HttpStatusCode.ServiceUnavailable, configure: response => response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromMilliseconds(1)));
        using var http = new HttpClient(handler);

        var action = () => OPhimCatalogImporter.ImportAsync(database.Db, http, new OPhimCatalogImportOptions(1, 1, false, TimeSpan.Zero), null, CancellationToken.None);
        await action.Should().ThrowAsync<HttpRequestException>();
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.NotFound)]
    public async Task Throws_without_retrying_non_transient_list_errors(HttpStatusCode statusCode)
    {
        using var database = new TestDatabase();
        var handler = new FakeHttpMessageHandler().Enqueue(statusCode);
        using var http = new HttpClient(handler);

        var action = () => OPhimCatalogImporter.ImportAsync(
            database.Db, http, new OPhimCatalogImportOptions(1, 1, false, TimeSpan.Zero), null, CancellationToken.None);

        await action.Should().ThrowAsync<HttpRequestException>();
        handler.Requests.Should().HaveCount(1);
    }

    [Fact]
    public async Task Throws_when_OPhim_returns_failure_status_or_empty_payload()
    {
        using var database = new TestDatabase();
        using var failedHttp = new HttpClient(new FakeHttpMessageHandler().Enqueue(HttpStatusCode.OK, ListJsonWithStatus("error", "bad")));
        var failed = () => OPhimCatalogImporter.ImportAsync(database.Db, failedHttp, new OPhimCatalogImportOptions(1, 1, false, TimeSpan.Zero), null, CancellationToken.None);
        await failed.Should().ThrowAsync<InvalidOperationException>().WithMessage("OPhim request failed: bad");

        using var emptyHttp = new HttpClient(new FakeHttpMessageHandler().Enqueue(HttpStatusCode.OK, "null"));
        var empty = () => OPhimCatalogImporter.ImportAsync(database.Db, emptyHttp, new OPhimCatalogImportOptions(1, 1, false, TimeSpan.Zero), null, CancellationToken.None);
        await empty.Should().ThrowAsync<InvalidOperationException>().WithMessage("OPhim returned no JSON payload.");
    }

    [Fact]
    public async Task Throws_when_a_detail_request_fails()
    {
        using var database = new TestDatabase();
        var handler = new FakeHttpMessageHandler()
            .Enqueue(HttpStatusCode.OK, ListJson(1, 20, Movie("one", "Một", "One")))
            .Enqueue(HttpStatusCode.OK, DetailJsonWithStatus("error", "detail failed"));
        using var http = new HttpClient(handler);

        var action = () => OPhimCatalogImporter.ImportAsync(
            database.Db, http, new OPhimCatalogImportOptions(1, 1, true, TimeSpan.Zero), null, CancellationToken.None);

        await action.Should().ThrowAsync<InvalidOperationException>().WithMessage("OPhim request failed: detail failed");
    }

    private static object Movie(string slug, string name, string originName, string type = "series", int year = 2026, string time = "24 phút", string? poster = "poster.jpg", string? thumb = "thumb.jpg", string[]? categories = null) => new
    {
        slug,
        name,
        origin_name = originName,
        type,
        year,
        time,
        poster_url = poster,
        thumb_url = thumb,
        category = (categories ?? ["Animation"]).Select(x => new { name = x }).ToArray()
    };


    [Fact]
    public async Task Import_missing_translations_leaves_fields_empty_and_repeated_runs_preserve_saved_translations()
    {
        using var database = new TestDatabase();

        // 1. Initial import with blank OriginName
        var handler = new FakeHttpMessageHandler()
            .Enqueue(HttpStatusCode.OK, ListJson(1, 20, Movie("movie-test", "Phim Test", "")))
            .Enqueue(HttpStatusCode.OK, DetailJson("Nội dung tiếng Việt", [Server(("1", "https://video/1.m3u8"))]));
        using var http = new HttpClient(handler);

        var firstResult = await OPhimCatalogImporter.ImportAsync(
            database.Db,
            http,
            new OPhimCatalogImportOptions(1, 1, true, TimeSpan.Zero),
            null,
            CancellationToken.None);

        firstResult.TitlesImported.Should().Be(1);
        var title = await database.Db.Titles.SingleAsync();
        title.TitleName.Vietnamese.Should().Be("Phim Test");
        // English title must be empty string, NOT copied from Vietnamese title
        title.TitleName.English.Should().BeEmpty();
        title.Synopsis.Vietnamese.Should().Be("Nội dung tiếng Việt");
        title.Synopsis.English.Should().BeEmpty();

        // 2. Admin curates English title and episode English name
        title.UpdateMetadata(
            new LocalizedText(title.TitleName.Vietnamese, "Test Movie English"),
            new LocalizedText(title.Synopsis.Vietnamese, "English synopsis"),
            title.Genre,
            title.Year,
            title.Type,
            title.PosterUrl,
            title.Runtime,
            title.Featured,
            DateTimeOffset.UtcNow);

        var episode = await database.Db.Episodes.SingleAsync();
        episode.SetEnglishName("Episode 1");
        await database.Db.SaveChangesAsync();

        // 3. Repeated import runs with no English metadata in source
        handler.Enqueue(HttpStatusCode.OK, ListJson(1, 20, Movie("movie-test", "Phim Test Cập Nhật", "")))
            .Enqueue(HttpStatusCode.OK, DetailJson("Nội dung tiếng Việt mới", [Server(("1", "https://video/1-new.m3u8"))]));

        var secondResult = await OPhimCatalogImporter.ImportAsync(
            database.Db,
            http,
            new OPhimCatalogImportOptions(1, 1, true, TimeSpan.Zero),
            null,
            CancellationToken.None);

        secondResult.TitlesImported.Should().Be(1);
        var reloadedTitle = await database.Db.Titles.SingleAsync();
        reloadedTitle.TitleName.Vietnamese.Should().Be("Phim Test Cập Nhật");
        // Curated English translation must be preserved, not erased or overwritten
        reloadedTitle.TitleName.English.Should().Be("Test Movie English");
        reloadedTitle.Synopsis.English.Should().Be("English synopsis");

        var reloadedEpisode = await database.Db.Episodes.SingleAsync();
        reloadedEpisode.EnglishName.Should().Be("Episode 1");
        reloadedEpisode.HlsUrl.Should().Be("https://video/1-new.m3u8");
    }
    private static object Server(params (string? Name, string? Link)[] episodes) => new
    {
        server_data = episodes.Select(x => new { name = x.Name, link_m3u8 = x.Link }).ToArray()
    };

    private static string ListJson(int totalItems, int perPage, params object[] movies) => JsonSerializer.Serialize(new
    {
        status = "success",
        message = (string?)null,
        data = new { @params = new { pagination = new { totalItems, totalItemsPerPage = perPage } }, items = movies, APP_DOMAIN_CDN_IMAGE = "https://cdn.test" }
    }).Replace("\"@params\"", "\"params\"", StringComparison.Ordinal);

    private static string ListJsonWithStatus(string status, string message) => JsonSerializer.Serialize(new
    {
        status,
        message,
        data = new { @params = new { pagination = new { totalItems = 0, totalItemsPerPage = 20 } }, items = Array.Empty<object>() }
    }).Replace("\"@params\"", "\"params\"", StringComparison.Ordinal);

    private static string DetailJson(string content, object[] servers) => JsonSerializer.Serialize(new
    {
        status = "success",
        message = (string?)null,
        data = new { item = new { content, episodes = servers } }
    });

    private static string DetailJsonWithStatus(string status, string message) => JsonSerializer.Serialize(new
    {
        status,
        message,
        data = new { item = new { content = (string?)null, episodes = Array.Empty<object>() } }
    });
}
