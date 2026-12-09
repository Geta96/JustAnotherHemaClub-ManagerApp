using JustAnotherHemaClub.Models;
using JustAnotherHemaClub.Services;

namespace JustAnotherHemaClub.Tests.Finance;

/// <summary>
/// Covers the per-month student-status resolution added to <see cref="FencerDuesLedger"/>:
///   • <see cref="FencerDuesLedger.IsStudentInMonth"/> picks the status in effect at
///     MONTH-END, not day-of-attendance — so mid-month churn (including multiple
///     changes in the same month) collapses to a single whole-month price.
///   • a custom-period pass is priced from the status of its FIRST attended month,
///     even if the fencer's status changes again later in the window — but the
///     "cheaper wins" fallback still re-resolves status per attended month.
///   • rows with no applicable (on/before month-end) history fall back to the
///     EARLIEST recorded status, never the fencer's current flag.
///   • the legacy bool-only overloads remain equivalent to passing empty history.
/// </summary>
public class FencerDuesLedgerStudentStatusTests
{
    private static List<PriceRule> Rules() => new()
    {
        new() { SessionCount = 1, FullPrice = 3500m,  StudentPrice = 2000m, StartDate = new DateTime(2024, 1, 1) },
        new() { SessionCount = 4, FullPrice = 9000m,  StudentPrice = 5500m, StartDate = new DateTime(2024, 1, 1) },
        new() { SessionCount = 0, MonthCount = 1, FullPrice = 12000m, StudentPrice = 7000m, StartDate = new DateTime(2024, 1, 1) },
    };

    private static FencerDuesLedger.MonthInput M(int y, int m, int sessions, decimal paid) => new(y, m, sessions, paid);

    private static StudentStatusChange Change(string fencerId, bool isStudent, DateTime effective) =>
        new() { Id = Guid.NewGuid().ToString("N"), FencerId = fencerId, IsStudent = isStudent, EffectiveDate = effective };

    // ---------------- IsStudentInMonth: core resolution rules ----------------

    [Fact]
    public void IsStudentInMonth_EmptyHistory_FallsBackToCurrentFlag()
    {
        FencerDuesLedger.IsStudentInMonth(Array.Empty<StudentStatusChange>(), currentFlag: true, 2026, 6)
            .Should().BeTrue();
        FencerDuesLedger.IsStudentInMonth(Array.Empty<StudentStatusChange>(), currentFlag: false, 2026, 6)
            .Should().BeFalse();
    }

    [Fact]
    public void IsStudentInMonth_UsesLatestChangeOnOrBeforeMonthEnd()
    {
        var history = new List<StudentStatusChange>
        {
            Change("f1", true,  new DateTime(2026, 1, 1)),
            Change("f1", false, new DateTime(2026, 6, 15)), // stops being a student mid-June
        };

        // May: only the Jan change applies ? student.
        FencerDuesLedger.IsStudentInMonth(history, currentFlag: false, 2026, 5).Should().BeTrue();
        // June: the June 15 change is on/before June 30 ? no longer a student,
        // for the WHOLE month (including sessions before the 15th).
        FencerDuesLedger.IsStudentInMonth(history, currentFlag: false, 2026, 6).Should().BeFalse();
        // July and beyond: still the latest (non-student) state.
        FencerDuesLedger.IsStudentInMonth(history, currentFlag: false, 2026, 7).Should().BeFalse();
    }

    [Fact]
    public void IsStudentInMonth_MultipleChangesInSameMonth_OnlyTheLastOneWins()
    {
        // Three flips inside June: student ? full ? student again. Only the
        // final (June 20) entry should determine June's billing.
        var history = new List<StudentStatusChange>
        {
            Change("f1", true,  new DateTime(2026, 6, 1)),
            Change("f1", false, new DateTime(2026, 6, 10)),
            Change("f1", true,  new DateTime(2026, 6, 20)),
        };

        FencerDuesLedger.IsStudentInMonth(history, currentFlag: false, 2026, 6).Should().BeTrue();
    }

    [Fact]
    public void IsStudentInMonth_NoApplicableChange_FallsBackToEarliestRecordedStatus_NotCurrentFlag()
    {
        // Every recorded change is in the FUTURE relative to the month being
        // billed. The resolver must fall back to the earliest recorded entry,
        // never the fencer's current flag (which may disagree).
        var history = new List<StudentStatusChange>
        {
            Change("f1", true, new DateTime(2027, 1, 1)),
        };

        // currentFlag is false here on purpose — the fallback must ignore it.
        FencerDuesLedger.IsStudentInMonth(history, currentFlag: false, 2026, 6).Should().BeTrue();
    }

    // ---------------- Compute(history, ...): whole-month billing from mid-month churn ----------------

    [Fact]
    public void Compute_StatusChangesMidMonth_WholeMonthBilledAtMonthEndStatus()
    {
        // Fencer stops being a student on the 15th. All 4 sessions that month
        // (2 before the change, 2 after) are billed at the FULL price, because
        // the status at month-end (non-student) applies to the whole month.
        var history = new List<StudentStatusChange>
        {
            Change("f1", true,  new DateTime(2026, 1, 1)),
            Change("f1", false, new DateTime(2026, 6, 15)),
        };

        var res = FencerDuesLedger.Compute(history, currentIsStudent: false, new[]
        {
            M(2026, 6, 4, 0m), // 4 sessions ? cheapest tier is the 4-pack
        }, Rules());

        res[0].Contribution.Quote.TotalDue.Should().Be(9000m); // full 4-pack price, not the 5,500 student rate
    }

    [Fact]
    public void Compute_StatusChangesMultipleTimesInSameMonth_OnlyFinalStateBills()
    {
        var history = new List<StudentStatusChange>
        {
            Change("f1", true,  new DateTime(2026, 6, 1)),
            Change("f1", false, new DateTime(2026, 6, 10)),
            Change("f1", true,  new DateTime(2026, 6, 20)), // ends the month as a student again
        };

        var res = FencerDuesLedger.Compute(history, currentIsStudent: false, new[]
        {
            M(2026, 6, 4, 0m),
        }, Rules());

        res[0].Contribution.Quote.TotalDue.Should().Be(5500m); // student 4-pack price wins
    }

    [Fact]
    public void Compute_HistorySpansMultipleMonths_EachMonthUsesItsOwnMonthEndStatus()
    {
        var history = new List<StudentStatusChange>
        {
            Change("f1", true,  new DateTime(2026, 1, 1)),
            Change("f1", false, new DateTime(2026, 7, 1)), // becomes full-price starting July
        };

        var res = FencerDuesLedger.Compute(history, currentIsStudent: false, new[]
        {
            M(2026, 6, 1, 0m), // still a student in June
            M(2026, 7, 1, 0m), // full price from July
        }, Rules());

        res[0].Contribution.Quote.TotalDue.Should().Be(2000m); // student single-ticket price
        res[1].Contribution.Quote.TotalDue.Should().Be(3500m); // full single-ticket price
    }

    // ---------------- Custom period pass + status churn ----------------

    [Fact]
    public void CustomPeriod_PricedFromFirstAttendedMonthStatus_EvenIfStatusChangesLaterInWindow()
    {
        var rules = new List<PriceRule>
        {
            new() { SessionCount = 0, IsCustomPeriod = true, FullPrice = 10000m, StudentPrice = 6000m,
                    StartDate = new DateTime(2026, 7, 1), EndDate = new DateTime(2026, 8, 31) },
        };

        // Student in July (first attended month of the window), stops being a
        // student in August. The period's one-time charge must still use the
        // STUDENT price, because it's locked in from the first attended month.
        var history = new List<StudentStatusChange>
        {
            Change("f1", true,  new DateTime(2026, 1, 1)),
            Change("f1", false, new DateTime(2026, 8, 1)),
        };

        var res = FencerDuesLedger.Compute(history, currentIsStudent: false, new[]
        {
            M(2026, 7, 2, 0m),
            M(2026, 8, 3, 0m),
        }, rules);

        res[0].Contribution.Quote.TotalDue.Should().Be(6000m); // student period price, charged in July
        res[1].Contribution.Quote.TotalDue.Should().Be(0m);    // August covered by the same pass
    }

    [Fact]
    public void CustomPeriod_CheaperWinsFallback_StillResolvesStatusPerAttendedMonth()
    {
        // Single-ticket tier only; period is deliberately expensive relative to
        // one cheap (student) session so cheaper-wins should skip the period.
        var rules = new List<PriceRule>
        {
            new() { SessionCount = 0, IsCustomPeriod = true, FullPrice = 10000m, StudentPrice = 9000m,
                    StartDate = new DateTime(2026, 7, 1), EndDate = new DateTime(2026, 8, 31) },
            new() { SessionCount = 1, FullPrice = 3500m, StudentPrice = 2000m,
                    StartDate = new DateTime(2024, 1, 1) },
        };

        // Fencer is a student for the single attended month in the window, so
        // normal billing (2,000) is far cheaper than even the student period
        // price (9,000) ? the period pass must be skipped entirely.
        var history = new List<StudentStatusChange>
        {
            Change("f1", true, new DateTime(2024, 1, 1)),
        };

        var res = FencerDuesLedger.Compute(history, currentIsStudent: true, new[]
        {
            M(2026, 7, 1, 0m),
        }, rules);

        res[0].Contribution.Quote.TotalDue.Should().Be(2000m);
    }

    // ---------------- Legacy bool-only overloads stay equivalent to empty history ----------------

    [Fact]
    public void Compute_BoolOverload_MatchesHistoryOverloadWithEmptyHistory()
    {
        var withBool = FencerDuesLedger.Compute(isStudent: true, new[] { M(2026, 6, 4, 0m) }, Rules());
        var withEmptyHistory = FencerDuesLedger.Compute(
            Array.Empty<StudentStatusChange>(), currentIsStudent: true, new[] { M(2026, 6, 4, 0m) }, Rules());

        withBool[0].Contribution.Quote.TotalDue.Should().Be(withEmptyHistory[0].Contribution.Quote.TotalDue);
    }

    [Fact]
    public void ComputeForFencer_BoolOverload_MatchesHistoryOverloadWithEmptyHistory()
    {
        var rules = Rules();
        var trainings = new List<TrainingSession>
        {
            new() { Id = "t1", Date = new DateTime(2026, 6, 10), AttendeeFencerIds = new() { "f1" } },
        };
        var payments = new List<Payment>();
        var today = new DateTime(2026, 6, 15);

        var (withBoolResults, withBoolSummary) = FencerDuesLedger.ComputeForFencer(
            "f1", isStudent: true, trainings, payments, rules, today);

        var (withHistoryResults, withHistorySummary) = FencerDuesLedger.ComputeForFencer(
            "f1", Array.Empty<StudentStatusChange>(), currentIsStudent: true, trainings, payments, rules, today);

        withBoolResults.Should().HaveSameCount(withHistoryResults);
        withBoolSummary.Status.Should().Be(withHistorySummary.Status);
        withBoolSummary.TotalOutstanding.Should().Be(withHistorySummary.TotalOutstanding);
    }

    // ---------------- ComputeAll / ComputeAllForFencers honour per-fencer history maps ----------------

    [Fact]
    public void ComputeAll_PerFencerStatusHistoryMap_IsolatesFencersFromEachOther()
    {
        var rules = Rules();
        var months = new (int Y, int M)[] { (2026, 6) };

        var f1 = new Fencer { Id = "f1", Name = "Student", IsStudent = false }; // current flag deliberately wrong
        var f2 = new Fencer { Id = "f2", Name = "FullPrice", IsStudent = true }; // current flag deliberately wrong

        var attendanceByMonth = new Dictionary<(int, int), Dictionary<string, int>>
        {
            [(2026, 6)] = new() { ["f1"] = 1, ["f2"] = 1 },
        };
        var paidByMonth = new Dictionary<(int, int), Dictionary<string, decimal>>
        {
            [(2026, 6)] = new(),
        };

        var statusHistoryByFencer = new Dictionary<string, IReadOnlyList<StudentStatusChange>>
        {
            ["f1"] = new List<StudentStatusChange> { Change("f1", true, new DateTime(2024, 1, 1)) },
            ["f2"] = new List<StudentStatusChange> { Change("f2", false, new DateTime(2024, 1, 1)) },
        };

        var bulk = FencerDuesLedger.ComputeAll(
            new[] { f1, f2 }, months, attendanceByMonth, paidByMonth, rules, statusHistoryByFencer);

        bulk[("f1", 2026, 6)].Quote.TotalDue.Should().Be(2000m); // student rate, from history (not the flag)
        bulk[("f2", 2026, 6)].Quote.TotalDue.Should().Be(3500m); // full rate, from history (not the flag)
    }

    [Fact]
    public void ComputeAllForFencers_MissingHistoryEntry_FallsBackToCurrentFlag()
    {
        var rules = Rules();
        var trainings = new List<TrainingSession>
        {
            new() { Id = "t1", Date = new DateTime(2026, 6, 10), AttendeeFencerIds = new() { "f1" } },
        };
        var payments = new List<Payment>();
        var today = new DateTime(2026, 6, 15);

        var f1 = new Fencer { Id = "f1", Name = "NoHistoryFencer", IsStudent = true };

        // statusHistoryByFencer provided but has NO entry for f1 ? must fall back
        // to f1.IsStudent (true), not silently treat them as full-price.
        var statusHistoryByFencer = new Dictionary<string, IReadOnlyList<StudentStatusChange>>();

        var bulk = FencerDuesLedger.ComputeAllForFencers(
            new[] { f1 }, trainings, payments, rules, today,
            throughMonth: null, statusHistoryByFencer: statusHistoryByFencer);

        bulk[("f1", 2026, 6)].Quote.TotalDue.Should().Be(2000m); // student single-ticket price
    }
}
