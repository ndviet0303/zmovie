namespace ZMovie.Application.Administration;

public interface ICatalogAdministrationService
{
    Task<AdminTitleDetail?> UpdateTitleAsync(string slug, AdminTitleEdit edit, CancellationToken ct);
    Task<AdminTitleDetail?> SetTitleFeaturedAsync(string slug, bool featured, CancellationToken ct);
    Task<AdminGenreSummary?> CreateGenreAsync(string slug, string name, CancellationToken ct, string? englishName = null);
    Task<AdminGenreSummary?> UpdateGenreAsync(Guid id, string name, CancellationToken ct, string? englishName = null);
    Task<bool> DeleteGenreAsync(Guid id, CancellationToken ct);
}
