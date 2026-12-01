namespace JustAnotherHemaClub.Models;

/// <summary>
/// A tombstone marking a recurring-training occurrence that an instructor
/// explicitly deleted. Keyed by the same deterministic occurrence id the
/// materializer uses (<c>rec_{ruleId}_{yyyyMMdd}</c>), so re-running the
/// materializer (e.g. on the next app launch, or the Home "Next lesson" card)
/// knows never to recreate it. Without this, deleting a materialized
/// TrainingSession row only removes that row — the recurring rule itself is
/// still active and happily regenerates the exact same occurrence on the next
/// materialization pass.
/// </summary>
public class DeletedOccurrence
{
    /// <summary>The occurrence id that must never be re-materialized (e.g. "rec_abc123_20261205").</summary>
    public string OccurrenceId { get; set; } = string.Empty;
    public DateTime DeletedAtUtc { get; set; } = DateTime.UtcNow;
}
