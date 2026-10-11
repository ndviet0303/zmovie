using FluentAssertions;
using ZMovie.Api.Tests.Infrastructure;
using ZMovie.Application.Administration;
using ZMovie.Application.Catalog;
using ZMovie.Domain.Catalog;
using ZMovie.Infrastructure.Administration;
using ZMovie.Infrastructure.Catalog;
using Xunit;

namespace ZMovie.Api.Tests.FourLayer;

public sealed class CatalogBilingualCharacterizationTests
{
    private static readonly DateTimeOffset TestTime = new(2026, 9, 11, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Legacy_genre_create_and_rename_preserves_expected_contract()
    {
        var id = GenreId.New();
        var genre = Genre.Create(id, "Hanh-Dong", "Hành Động", TestTime);

        genre.Id.Should().Be(id);
        genre.Slug.Should().Be("hanh-dong");
        genre.Name.Should().Be("Hành Động");
        genre.UpdatedAt.Should().Be(TestTime);

        ((ZMovie.Domain.Common.IAggregateRoot)genre).DomainEvents.Should().ContainSingle()
            .Which.Should().BeOfType<GenreCreatedDomainEvent>()
            .Which.Should().Match<GenreCreatedDomainEvent>(e =>
                e.GenreId == id && e.Slug == "hanh-dong" && e.Name == "Hành Động" && e.OccurredAt == TestTime);

        ((ZMovie.Domain.Common.IAggregateRoot)genre).ClearDomainEvents();
        var updateTime = TestTime.AddHours(1);
        genre.Rename("Hành Động Kịch Tính", updateTime);

        genre.Name.Should().Be("Hành Động Kịch Tính");
        genre.UpdatedAt.Should().Be(updateTime);
        ((ZMovie.Domain.Common.IAggregateRoot)genre).DomainEvents.Should().ContainSingle()
            .Which.Should().BeOfType<GenreRenamedDomainEvent>()
            .Which.Should().Match<GenreRenamedDomainEvent>(e =>
                e.GenreId == id && e.NewName == "Hành Động Kịch Tính" && e.OccurredAt == updateTime);
    }

    [Fact]
    public void Legacy_episode_create_and_update_preserves_expected_contract()
    {
        var episodeId = EpisodeId.New();
        var titleId = TitleId.New();
        var milestones = new PlaybackMilestones(60, 120, 1800, 1900);

        var episode = Episode.Create(
            episodeId,
            titleId,
            1,
            "Tập 1",
            "https://stream.example/1.m3u8",
            "https://sub.example/1.vtt",
            milestones);

        episode.Id.Should().Be(episodeId);
        episode.TitleId.Should().Be(titleId);
        episode.Number.Should().Be(1);
        episode.Name.Should().Be("Tập 1");
        episode.HlsUrl.Should().Be("https://stream.example/1.m3u8");
        episode.SubtitleUrl.Should().Be("https://sub.example/1.vtt");
        episode.Milestones.Should().Be(milestones);
        episode.Sources.Should().HaveCount(1);
        episode.Sources.First().Url.Should().Be("https://stream.example/1.m3u8");

        episode.Update("Tập 1 - Bản Đầy Đủ", "https://stream.example/1-full.m3u8", "https://sub.example/1-full.vtt");
        episode.Name.Should().Be("Tập 1 - Bản Đầy Đủ");
        episode.HlsUrl.Should().Be("https://stream.example/1-full.m3u8");
        episode.SubtitleUrl.Should().Be("https://sub.example/1-full.vtt");
    }

    [Fact]
    public async Task Filter_identity_is_preserved_regardless_of_read_locale()
    {
        using var database = new TestDatabase();
        var actionMovie = Title.Create(
            TitleId.New(),
            TitleSlug.Parse("die-hard"),
            new LocalizedText("Bẫy Rồng", "Die Hard"),
            new LocalizedText("Tóm tắt phim", "Movie synopsis"),
            "Hành Động",
            ReleaseYear.FromInt(2020),
            TitleType.Movie,
            "https://cdn/poster1.jpg",
            Runtime.FromMinutes(120),
            true,
            TestTime);

        var dramaMovie = Title.Create(
            TitleId.New(),
            TitleSlug.Parse("the-father"),
            new LocalizedText("Người Cha", "The Father"),
            new LocalizedText("Tóm tắt tâm lý", "Drama synopsis"),
            "Tâm Lý",
            ReleaseYear.FromInt(2021),
            TitleType.Movie,
            "https://cdn/poster2.jpg",
            Runtime.FromMinutes(97),
            false,
            TestTime);

        database.Catalog.Titles.AddRange(actionMovie, dramaMovie);
        await database.Catalog.SaveChangesAsync();
        var queries = new EfAdminDashboardQueries(database.Catalog, database.Identity, database.Engagement, database.Analytics);

        // When querying with genre filter "Hành Động"
        var filter = new AdminTitleFilter(null, "Hành Động", null, null, 1, 10);
        var result = await queries.ListTitlesAsync(filter, default);

        result.Total.Should().Be(1);
        result.Items[0].Slug.Should().Be("die-hard");
        result.Items[0].VietnameseTitle.Should().Be("Bẫy Rồng");
        result.Items[0].EnglishTitle.Should().Be("Die Hard");

        // Filter identity is independent of display: title names in vi and en resolve respectively
        actionMovie.LocalizedTitle("vi").Should().Be("Bẫy Rồng");
        actionMovie.LocalizedTitle("en").Should().Be("Die Hard");
    }

    [Fact]
    public async Task Admin_title_update_modifies_bilingual_fields_and_preserves_slug()
    {
        using var database = new TestDatabase();
        var title = Title.Create(
            TitleId.New(),
            TitleSlug.Parse("avatar-2"),
            new LocalizedText("Avatar 2 Gốc", "Avatar 2 Original"),
            new LocalizedText("Tóm tắt gốc", "Original synopsis"),
            "Sci-Fi",
            ReleaseYear.FromInt(2022),
            TitleType.Movie,
            "https://cdn/avatar.jpg",
            Runtime.FromMinutes(192),
            true,
            TestTime);

        database.Catalog.Titles.Add(title);
        await database.Catalog.SaveChangesAsync();

        var queries = new EfAdminDashboardQueries(database.Catalog, database.Identity, database.Engagement, database.Analytics);
        var adminService = new EfCatalogAdministrationService(database.Catalog, queries);

        var edit = new AdminTitleEdit(
            "Avatar: Dòng Chảy Của Nước",
            "Avatar: The Way of Water",
            "Tóm tắt cập nhật",
            "Updated synopsis",
            "Sci-Fi, Adventure",
            2022,
            "movie",
            "https://cdn/avatar2-new.jpg",
            192,
            true);

        var updated = await adminService.UpdateTitleAsync("avatar-2", edit, default);

        updated.Should().NotBeNull();
        updated!.Slug.Should().Be("avatar-2");
        updated.VietnameseTitle.Should().Be("Avatar: Dòng Chảy Của Nước");
        updated.EnglishTitle.Should().Be("Avatar: The Way of Water");
        updated.VietnameseSynopsis.Should().Be("Tóm tắt cập nhật");
        updated.EnglishSynopsis.Should().Be("Updated synopsis");
    }
}
