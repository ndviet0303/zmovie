using ZMovie.Domain.Common;

namespace ZMovie.Domain.Catalog;

public sealed class Genre : AggregateRoot, IEntity<GenreId>
{
    private Genre() { }

    public GenreId Id { get; private set; }
    public string Slug { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public string? EnglishName { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public LocalizedText DisplayName
    {
        get => new(Name, EnglishName ?? string.Empty);
        private set
        {
            Name = value.Vietnamese;
            EnglishName = string.IsNullOrWhiteSpace(value.English) ? null : value.English.Trim();
        }
    }
    public string LocalizedName(string? locale) => DisplayName.Localize(locale);

    public static Genre Create(
        GenreId id,
        string slug,
        string name,
        DateTimeOffset occurredAt,
        string? englishName = null)
    {
        var normalizedSlug = slug?.Trim().ToLowerInvariant() ?? string.Empty;
        var normalizedName = name?.Trim() ?? string.Empty;
        var normalizedEnglish = string.IsNullOrWhiteSpace(englishName) ? null : englishName.Trim();

        var genre = new Genre
        {
            Id = id,
            Slug = normalizedSlug,
            Name = normalizedName,
            EnglishName = normalizedEnglish,
            UpdatedAt = occurredAt,
        };

        genre.RaiseDomainEvent(new GenreCreatedDomainEvent(id, normalizedSlug, normalizedName, occurredAt));
        return genre;
    }

    public void Rename(string name, DateTimeOffset occurredAt)
    {
        var normalizedName = name?.Trim() ?? string.Empty;
        Name = normalizedName;
        UpdatedAt = occurredAt;

        RaiseDomainEvent(new GenreRenamedDomainEvent(Id, normalizedName, occurredAt));
    }

    public void UpdateTranslations(string name, string? englishName, DateTimeOffset occurredAt)
    {
        var normalizedName = name?.Trim() ?? string.Empty;
        var normalizedEnglish = string.IsNullOrWhiteSpace(englishName) ? null : englishName.Trim();
        Name = normalizedName;
        EnglishName = normalizedEnglish;
        UpdatedAt = occurredAt;

        RaiseDomainEvent(new GenreRenamedDomainEvent(Id, normalizedName, occurredAt));
    }

    public void SetEnglishName(string? englishName, DateTimeOffset occurredAt)
    {
        EnglishName = string.IsNullOrWhiteSpace(englishName) ? null : englishName.Trim();
        UpdatedAt = occurredAt;
    }
}
