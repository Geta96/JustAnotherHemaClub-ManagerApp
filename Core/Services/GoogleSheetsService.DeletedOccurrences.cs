using System.Globalization;
using Google;

namespace JustAnotherHemaClub.Services;

// Split into its own partial so the main file stays focused.
// Mirrors the News/PaymentRequests pattern — tolerates a missing
// "DeletedOccurrences" sheet so existing spreadsheets keep working until the
// first tombstone is written.
public partial class GoogleSheetsService
{
    // --- Deleted recurring-training occurrences (tombstones) ---
    // Columns: A=OccurrenceId, B=DeletedAtUtc
    private const string DeletedOccurrencesRange = "DeletedOccurrences!A2:B";

    public async Task<List<string>> GetDeletedOccurrenceIdsAsync()
    {
        IList<IList<object>> rows;
        try
        {
            rows = await ReadAsync(DeletedOccurrencesRange);
        }
        catch (GoogleApiException)
        {
            // Sheet hasn't been created yet; treat as "nothing deleted" instead of
            // erroring out of the materializer run.
            return new List<string>();
        }

        return rows
            .Select(r => SheetRowMapper.S(r, 0))
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    public Task AddDeletedOccurrenceAsync(string occurrenceId)
    {
        if (string.IsNullOrWhiteSpace(occurrenceId)) return Task.CompletedTask;

        return AppendAsync("DeletedOccurrences!A1", new List<object>
        {
            occurrenceId,
            DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture)
        });
    }
}
