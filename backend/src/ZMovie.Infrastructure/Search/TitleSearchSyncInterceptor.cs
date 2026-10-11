using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;
using ZMovie.Domain.Catalog;

namespace ZMovie.Infrastructure.Search;

// Pushes saved Title changes to Meilisearch after SQL runs. Index failures are logged and never fail the DB write.
// ponytail: inside an outer transaction this runs before commit, so a rollback leaves the index ahead; --reindex-search repairs it.
public sealed class TitleSearchSyncInterceptor(MeilisearchTitleIndex index, ILogger<TitleSearchSyncInterceptor> logger) : SaveChangesInterceptor
{
    private static readonly string[] IndexedProperties =
        [nameof(Title.Slug), nameof(Title.EnglishTitle), nameof(Title.VietnameseTitle), nameof(Title.Genre), nameof(Title.Year), nameof(Title.Type), nameof(Title.PosterUrl)];

    private readonly List<TitleSearchDocument> _upserts = [];
    private readonly List<string> _deletes = [];
    private bool _unavailable;

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Capture(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        Capture(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        PushAsync().GetAwaiter().GetResult();
        return base.SavedChanges(eventData, result);
    }

    public override async ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData,
        int result,
        CancellationToken cancellationToken = default)
    {
        await PushAsync();
        return await base.SavedChangesAsync(eventData, result, cancellationToken);
    }

    // Recaptured on every save, so changes from a failed save are picked up again by the retry.
    private void Capture(DbContext? context)
    {
        _upserts.Clear();
        _deletes.Clear();
        if (context is null || _unavailable || !index.IsConfigured) return;

        foreach (var entry in context.ChangeTracker.Entries<Title>())
        {
            if (entry.State == EntityState.Deleted)
                _deletes.Add(entry.Entity.Slug.Value);
            else if (entry.State == EntityState.Added
                || (entry.State == EntityState.Modified && IndexedProperties.Any(name => entry.Property(name).IsModified)))
                _upserts.Add(TitleSearchDocument.From(entry.Entity));
        }
    }

    // Ignores the caller's token: the DB write is already done, and a client abort should not drop the index update.
    private async Task PushAsync()
    {
        try
        {
            if (_upserts.Count > 0) await index.UpsertAsync(_upserts, CancellationToken.None);
            if (_deletes.Count > 0) await index.DeleteAsync(_deletes, CancellationToken.None);
        }
        catch (Exception ex)
        {
            // Skip the rest of this scope so a long import does not wait on a dead index for every page.
            _unavailable = true;
            logger.LogWarning(ex, "Meilisearch title sync failed; skipping it for this scope. Run --reindex-search to repair the index.");
        }
        finally
        {
            _upserts.Clear();
            _deletes.Clear();
        }
    }
}
