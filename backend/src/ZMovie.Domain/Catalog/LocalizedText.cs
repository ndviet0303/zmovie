namespace ZMovie.Domain.Catalog;

public readonly record struct LocalizedText
{
    public LocalizedText(string? vietnamese, string? english)
    {
        Vietnamese = vietnamese?.Trim() ?? string.Empty;
        English = english?.Trim() ?? string.Empty;
    }

    public string Vietnamese { get; } = string.Empty;
    public string English { get; } = string.Empty;

    public string Localize(string? locale)
    {
        var vi = string.IsNullOrWhiteSpace(Vietnamese) ? string.Empty : Vietnamese.Trim();
        var en = string.IsNullOrWhiteSpace(English) ? string.Empty : English.Trim();

        if (IsEnglishLocale(locale))
        {
            if (en.Length > 0) return en;
            if (vi.Length > 0) return vi;
            return string.Empty;
        }

        if (vi.Length > 0) return vi;
        if (en.Length > 0) return en;
        return string.Empty;
    }

    public static bool IsEnglishLocale(string? locale)
    {
        if (string.IsNullOrWhiteSpace(locale)) return false;
        var trimmed = locale.Trim();
        return string.Equals(trimmed, "en", StringComparison.OrdinalIgnoreCase)
            || trimmed.StartsWith("en-", StringComparison.OrdinalIgnoreCase)
            || trimmed.StartsWith("en_", StringComparison.OrdinalIgnoreCase);
    }

    public override string ToString() => $"[vi: {Vietnamese}, en: {English}]";
}
