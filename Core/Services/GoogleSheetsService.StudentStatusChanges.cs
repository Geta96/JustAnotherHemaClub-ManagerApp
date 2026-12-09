using System.Globalization;
using Google;
using JustAnotherHemaClub.Models;

namespace JustAnotherHemaClub.Services;

// Split into its own partial so the main file stays focused.
public partial class GoogleSheetsService
{
    // --- Student status changes ---
    // Columns: A=Id, B=FencerId, C=IsStudent, D=EffectiveDate
    // Append-only, mirrors how PriceRule windows prices over time: a fencer's
    // dues for a given month use whatever status was true that month, resolved
    // by FencerDuesLedger.IsStudentInMonth by picking the latest change whose
    // EffectiveDate is on/before that month's end.
    public async Task<List<StudentStatusChange>> GetStudentStatusChangesAsync()
    {
        IList<IList<object>> rows;
        try
        {
            // UNFORMATTED + SheetRowMapper.TryParseDate so serial-stored dates can't be
            // re-read as locale-formatted text and flipped (see GetTrainingsAsync).
            rows = await ReadUnformattedAsync("StudentStatusChanges!A2:D");
        }
        catch (GoogleApiException)
        {
            // Missing tab (not yet added to an older spreadsheet) — treat as "no
            // history", so every fencer falls back to their current IsStudent flag.
            return new List<StudentStatusChange>();
        }

        var list = new List<StudentStatusChange>();
        foreach (var r in rows)
        {
            var id = S(r, 0);
            if (string.IsNullOrWhiteSpace(id)) continue;

            var fencerId = S(r, 1);
            if (string.IsNullOrWhiteSpace(fencerId)) continue;

            if (!SheetRowMapper.TryParseDate(S(r, 3), out var effective))
                continue; // skip rows with an unparseable date instead of throwing

            list.Add(new StudentStatusChange
            {
                Id = id,
                FencerId = fencerId,
                IsStudent = ParseBool(S(r, 2)),
                EffectiveDate = effective.Date
            });
        }
        return list;
    }

    public async Task UpsertStudentStatusChangeAsync(StudentStatusChange change)
    {
        var rows = await ReadAsync("StudentStatusChanges!A2:D");
        int rowIndex = -1;
        for (int i = 0; i < rows.Count; i++)
            if (S(rows[i], 0) == change.Id) { rowIndex = i; break; }

        var values = new List<object>
        {
            change.Id,
            change.FencerId,
            B(change.IsStudent),
            change.EffectiveDate.ToString("o", CultureInfo.InvariantCulture)
        };

        if (rowIndex >= 0)
            await UpdateAsync($"StudentStatusChanges!A{rowIndex + 2}:D{rowIndex + 2}", values);
        else
            await AppendAsync("StudentStatusChanges!A:D", values);
    }
}
