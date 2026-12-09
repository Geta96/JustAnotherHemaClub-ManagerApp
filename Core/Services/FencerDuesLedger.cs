using JustAnotherHemaClub.Models;

namespace JustAnotherHemaClub.Services;

/// <summary>
/// THE single source of truth for a fencer's dues across time.
///
/// Every page that needs to know what a fencer owes (Finance, Home payment
/// status, profile "owes X") funnels through here so the number can never
/// disagree between screens. The ledger walks a fencer's months in
/// chronological order and, for each month, produces a <see cref="DuesQuote"/>
/// that already accounts for:
///
///   • the cheapest applicable per-month tier (via <see cref="DuesCalculator"/>),
///   • custom-period passes — a period is billed exactly like any other month:
///     the full period price lands on the first attended month in the window,
///     later attended months in the same window are covered (0 due), and the
///     cheaper-wins rule falls back to normal billing when that is cheaper,
///   • overpayment credit carried forward from earlier months,
///   • per-month student status — a fencer's dues for a given month use
///     whatever student status was ACTUALLY true that month (via
///     <see cref="StudentStatusChange"/> history), never their current flag.
///
/// Callers only supply raw facts per month (sessions attended + cash paid);
/// they never re-implement any of the billing or credit-carry logic.
/// </summary>
public static class FencerDuesLedger
{
    /// <summary>Raw per-month facts for one fencer (chronological order).</summary>
    public readonly record struct MonthInput(int Year, int Month, int Sessions, decimal CashPaid);

    /// <summary>
    /// The computed contribution of a single month: the finished quote plus the
    /// cash paid that month and the credit carried into it (both needed to build
    /// a <see cref="ViewModels.FencerDueRow"/> without recomputation).
    /// </summary>
    public readonly record struct MonthContribution(DuesQuote Quote, decimal CashPaid, decimal CreditIn);

    /// <summary>A month's computed contribution, tagged with its year/month.</summary>
    public readonly record struct MonthResult(int Year, int Month, MonthContribution Contribution);

    /// <summary>Classification of a fencer's cumulative dues, matching the Home card.</summary>
    public enum DuesStatus
    {
        /// <summary>Everything up to and including this month is settled.</summary>
        AllPaid,
        /// <summary>Credit remains after this month.</summary>
        Overpaid,
        /// <summary>Only the current month is outstanding; every prior month is settled.</summary>
        DueThisMonth,
        /// <summary>At least one PRIOR month is still outstanding (arrears).</summary>
        DueWithArrears
    }

    /// <summary>A single month that still has an outstanding balance.</summary>
    public readonly record struct UnpaidMonth(int Year, int Month, decimal Amount);

    /// <summary>
    /// Cumulative dues picture for one fencer: the overall status, the outstanding
    /// split into current-month vs prior-month buckets, any forward credit, and the
    /// full list of months that still owe.
    /// </summary>
    public readonly record struct DuesSummary(
        DuesStatus Status,
        decimal TotalOutstanding,
        decimal ThisMonthOutstanding,
        decimal PriorOutstanding,
        decimal FinalCredit,
        decimal ThisMonthEffectivePaid,
        IReadOnlyList<UnpaidMonth> UnpaidMonths);

    /// <summary>A fully-settled summary — used as the fallback when no data exists.</summary>
    public static DuesSummary AllPaidSummary { get; } =
        new(DuesStatus.AllPaid, 0m, 0m, 0m, 0m, 0m, Array.Empty<UnpaidMonth>());

    /// <summary>Empty status history — shorthand for callers that don't have any yet.</summary>
    private static readonly IReadOnlyList<StudentStatusChange> NoHistory = Array.Empty<StudentStatusChange>();

    /// <summary>
    /// Reduces a computed ledger into the cumulative summary shown on the Home
    /// payment-status card and the Fencers page. The residual is split into the
    /// current month vs prior months so the caller can colour it grey (only this
    /// month due) vs red (arrears), exactly as the Home card does.
    /// </summary>
    public static DuesSummary Summarize(
        IReadOnlyList<MonthResult> results, int currentYear, int currentMonth)
    {
        decimal prior = 0m, thisMonth = 0m, finalCredit = 0m, thisMonthEffectivePaid = 0m;
        var unpaid = new List<UnpaidMonth>();

        foreach (var r in results)
        {
            var outstanding = r.Contribution.Quote.Outstanding;
            finalCredit = r.Contribution.Quote.Overpayment;

            if (r.Year == currentYear && r.Month == currentMonth)
                thisMonthEffectivePaid = r.Contribution.Quote.EffectivePaid;

            if (outstanding <= 0m) continue;

            unpaid.Add(new UnpaidMonth(r.Year, r.Month, outstanding));
            if (r.Year == currentYear && r.Month == currentMonth) thisMonth += outstanding;
            else prior += outstanding;
        }

        DuesStatus status =
            prior > 0m       ? DuesStatus.DueWithArrears :
            thisMonth > 0m   ? DuesStatus.DueThisMonth   :
            finalCredit > 0m ? DuesStatus.Overpaid       :
                               DuesStatus.AllPaid;

        return new DuesSummary(status, prior + thisMonth, thisMonth, prior, finalCredit, thisMonthEffectivePaid, unpaid);
    }

    /// <summary>
    /// Rules whose active window overlaps the given calendar month.
    /// </summary>
    public static List<PriceRule> RulesForMonth(IReadOnlyList<PriceRule> allRules, int year, int month)
    {
        var from = new DateTime(year, month, 1);
        var to = from.AddMonths(1).AddDays(-1);
        return allRules
            .Where(r => r.StartDate.Date <= to &&
                        (r.EndDate is null || r.EndDate.Value.Date >= from))
            .ToList();
    }

    /// <summary>
    /// Expands a (possibly sparse) set of "months with activity" into a
    /// CONTIGUOUS ascending sequence covering every calendar month between the
    /// earliest and latest entry (inclusive). A quiet calendar month — no
    /// training, no expense/income, no payment anywhere in the club — would
    /// otherwise be silently skipped by callers that only seed the month set
    /// from activity. That gap desyncs the credit-carry chain from
    /// <see cref="ComputeForFencer"/> (used by Home), which always walks every
    /// month with no gaps, and is exactly what causes Finance and Home to
    /// disagree on a fencer's overpay/owed figure from that point forward. Any
    /// caller that seeds <see cref="Compute"/> or <see cref="ComputeAll"/> from
    /// a set of "active" months MUST run it through here first.
    /// </summary>
    public static List<(int Y, int M)> FillMonthGaps(IEnumerable<(int Y, int M)> months)
    {
        var list = months as IList<(int Y, int M)> ?? months.ToList();
        if (list.Count == 0) return new List<(int Y, int M)>();

        var ordered = list.OrderBy(ym => ym.Y).ThenBy(ym => ym.M).ToList();
        var first = new DateTime(ordered[0].Y, ordered[0].M, 1);
        var last = new DateTime(ordered[^1].Y, ordered[^1].M, 1);

        var result = new List<(int Y, int M)>();
        for (var d = first; d <= last; d = d.AddMonths(1))
            result.Add((d.Year, d.Month));

        return result;
    }

    /// <summary>
    /// Computes the full dues ledger for ONE fencer over the supplied months
    /// (which MUST be in ascending chronological order), using the fencer's
    /// CURRENT student flag for every month. Kept for callers that don't yet
    /// have per-month status history; prefer the overload below when you do.
    /// </summary>
    public static IReadOnlyList<MonthResult> Compute(
        bool isStudent,
        IReadOnlyList<MonthInput> monthsAscending,
        IReadOnlyList<PriceRule> allRules) =>
        Compute(NoHistory, isStudent, monthsAscending, allRules);

    /// <summary>
    /// Computes the full dues ledger for ONE fencer over the supplied months
    /// (which MUST be in ascending chronological order). Custom-period passes and
    /// credit carry are applied inline, so every returned quote is final. Each
    /// month's billing uses the student status that was actually true THAT month
    /// (resolved via <paramref name="statusHistory"/>, falling back to
    /// <paramref name="currentIsStudent"/> when no history is recorded).
    /// </summary>
    public static IReadOnlyList<MonthResult> Compute(
        IReadOnlyList<StudentStatusChange> statusHistory,
        bool currentIsStudent,
        IReadOnlyList<MonthInput> monthsAscending,
        IReadOnlyList<PriceRule> allRules)
    {
        var periodOverride = BuildPeriodOverride(statusHistory, currentIsStudent, monthsAscending, allRules);
        var results = new List<MonthResult>(monthsAscending.Count);
        decimal credit = 0m;

        foreach (var m in monthsAscending)
        {
            var isStudentThisMonth = IsStudentInMonth(statusHistory, currentIsStudent, m.Year, m.Month);
            var applied = m.CashPaid + credit;

            var quote = periodOverride.TryGetValue((m.Year, m.Month), out var ov)
                ? DuesCalculator.FixedQuote(m.Sessions, ov.TotalDue, applied, ov.Label)
                : DuesCalculator.Calculate(m.Sessions, isStudentThisMonth, RulesForMonth(allRules, m.Year, m.Month), applied);

            results.Add(new MonthResult(m.Year, m.Month, new MonthContribution(quote, m.CashPaid, credit)));
            credit = quote.Overpayment;
        }

        return results;
    }

    /// <summary>
    /// Bulk variant: computes the ledger for every active fencer across a shared
    /// month set, returning a map keyed by <c>(fencerId, year, month)</c>. Used by
    /// the Finance page, which needs every fencer's numbers at once. Fencer chains
    /// are independent, so the work fans out across cores (leaving one free for the
    /// UI thread, as elsewhere in the finance pipeline).
    /// </summary>
    public static Dictionary<(string Fid, int Y, int M), MonthContribution> ComputeAll(
        IEnumerable<Fencer> activeFencers,
        IReadOnlyList<(int Y, int M)> monthsAscending,
        Dictionary<(int Y, int M), Dictionary<string, int>> attendanceByMonth,
        Dictionary<(int Y, int M), Dictionary<string, decimal>> paidByMonth,
        IReadOnlyList<PriceRule> allRules,
        IReadOnlyDictionary<string, IReadOnlyList<StudentStatusChange>>? statusHistoryByFencer = null)
    {
        var fencerList = activeFencers as IList<Fencer> ?? activeFencers.ToList();
        var partials = new Dictionary<(string, int, int), MonthContribution>[fencerList.Count];

        var parallelOptions = new ParallelOptions
        {
            MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 1)
        };

        Parallel.For(0, fencerList.Count, parallelOptions, idx =>
        {
            var f = fencerList[idx];

            var inputs = new List<MonthInput>(monthsAscending.Count);
            foreach (var ym in monthsAscending)
            {
                attendanceByMonth[ym].TryGetValue(f.Id, out var att);
                paidByMonth[ym].TryGetValue(f.Id, out var paid);
                inputs.Add(new MonthInput(ym.Y, ym.M, att, paid));
            }

            var history = (statusHistoryByFencer is not null &&
                           statusHistoryByFencer.TryGetValue(f.Id, out var h))
                ? h
                : NoHistory;

            var res = Compute(history, f.IsStudent, inputs, allRules);

            var local = new Dictionary<(string, int, int), MonthContribution>(res.Count);
            foreach (var r in res)
                local[(f.Id, r.Year, r.Month)] = r.Contribution;

            partials[idx] = local;
        });

        var result = new Dictionary<(string Fid, int Y, int M), MonthContribution>(
            fencerList.Count * Math.Max(1, monthsAscending.Count));
        foreach (var local in partials)
            foreach (var kv in local)
                result[kv.Key] = kv.Value;

        return result;
    }

    /// <summary>
    /// Decides, for one fencer, which months are billed by a custom-period pass.
    /// A fencer who attends at least once inside a rule's [StartDate, EndDate]
    /// window owes the full period price a single time (charged on their first
    /// attended month; later attended months in the window are covered at 0).
    /// Cheaper-wins: if summing normal per-month dues across the attended months
    /// would cost less, the period pass is skipped and normal billing applies.
    /// The period's own price is resolved from the status of the FIRST attended
    /// month in the window (the month it's actually charged on); the cheaper-wins
    /// comparison resolves each month's normal billing from its own status.
    /// </summary>
    private static Dictionary<(int Y, int M), (decimal TotalDue, string Label)> BuildPeriodOverride(
        IReadOnlyList<StudentStatusChange> statusHistory,
        bool currentIsStudent,
        IReadOnlyList<MonthInput> monthsAscending,
        IReadOnlyList<PriceRule> allRules)
    {
        var result = new Dictionary<(int Y, int M), (decimal, string)>();

        var periodRules = allRules
            .Where(r => r.IsCustomPeriod && r.SessionCount == 0 && r.EndDate is not null)
            .ToList();
        if (periodRules.Count == 0) return result;

        foreach (var rule in periodRules)
        {
            var from = rule.StartDate.Date;
            var to = rule.EndDate!.Value.Date;

            var attendedMonths = monthsAscending
                .Where(m =>
                {
                    var monthStart = new DateTime(m.Year, m.Month, 1);
                    var monthEnd = monthStart.AddMonths(1).AddDays(-1);
                    if (monthEnd < from || monthStart > to) return false;
                    return m.Sessions > 0;
                })
                .ToList();

            if (attendedMonths.Count == 0) continue;

            // The period is charged once, on the first attended month — price it
            // using that month's actual student status.
            var firstMonth = attendedMonths[0];
            var isStudentForPeriod = IsStudentInMonth(statusHistory, currentIsStudent, firstMonth.Year, firstMonth.Month);
            var periodPrice = DuesCalculator.PriceFor(rule, isStudentForPeriod);

            decimal normalSum = 0m;
            foreach (var m in attendedMonths)
            {
                var isStudentThisMonth = IsStudentInMonth(statusHistory, currentIsStudent, m.Year, m.Month);
                normalSum += DuesCalculator
                    .Calculate(m.Sessions, isStudentThisMonth, RulesForMonth(allRules, m.Year, m.Month))
                    .TotalDue;
            }

            // normalSum == 0 means there is no applicable per-month tier at all
            // (the period pass is the only rule), so it must NOT count as cheaper.
            if (normalSum > 0m && normalSum <= periodPrice) continue;

            for (int i = 0; i < attendedMonths.Count; i++)
            {
                var m = attendedMonths[i];
                result[(m.Year, m.Month)] = i == 0
                    ? (periodPrice, "period pass")
                    : (0m, "covered by period pass");
            }
        }

        return result;
    }

    /// <summary>
    /// Builds the full chronological month span for a single fencer from both
    /// their attended trainings and their recorded payments (up to
    /// <paramref name="today"/>, or <paramref name="throughMonth"/> when given —
    /// e.g. Finance needs to show a future month that already has a
    /// pre-materialized training), then runs <see cref="Compute"/> and
    /// <see cref="Summarize"/>. Shared by Home (MAUI &amp; Web), Finance, Fencers
    /// and NotificationSyncService so NONE of them can ever diverge: every
    /// screen that shows a fencer's dues MUST funnel through this exact method
    /// per fencer, never re-derive its own month axis.
    ///
    /// Uses the fencer's CURRENT student flag for every month. Prefer the
    /// overload below (with <paramref name="statusHistory"/>) once a caller has
    /// fetched the fencer's <see cref="StudentStatusChange"/> history, so a
    /// fencer who lost/gained student status mid-year isn't rebilled
    /// retroactively for months before the change.
    /// </summary>
    public static (IReadOnlyList<MonthResult> Results, DuesSummary Summary) ComputeForFencer(
        string fencerId,
        bool isStudent,
        IReadOnlyList<TrainingSession> trainings,
        IReadOnlyList<Payment> allPayments,
        IReadOnlyList<PriceRule> allRules,
        DateTime today,
        DateTime? throughMonth = null) =>
        ComputeForFencer(fencerId, NoHistory, isStudent, trainings, allPayments, allRules, today, throughMonth);

    /// <summary>
    /// Same as the overload above, but resolves each month's student status from
    /// <paramref name="statusHistory"/> (falling back to <paramref name="currentIsStudent"/>
    /// when the fencer has no recorded status changes).
    /// </summary>
    public static (IReadOnlyList<MonthResult> Results, DuesSummary Summary) ComputeForFencer(
        string fencerId,
        IReadOnlyList<StudentStatusChange> statusHistory,
        bool currentIsStudent,
        IReadOnlyList<TrainingSession> trainings,
        IReadOnlyList<Payment> allPayments,
        IReadOnlyList<PriceRule> allRules,
        DateTime today,
        DateTime? throughMonth = null)
    {
        var currentMonthStart = new DateTime(today.Year, today.Month, 1);

        // The walk never ends before the current month, but callers that also
        // display future pre-materialized months (Finance) can push it later.
        var endMonthStart = currentMonthStart;
        if (throughMonth is { } through)
        {
            var requested = new DateTime(through.Year, through.Month, 1);
            if (requested > endMonthStart) endMonthStart = requested;
        }

        var candidateMonths = new List<(int Year, int Month)> { (today.Year, today.Month) };

        foreach (var t in trainings)
        {
            var monthStart = new DateTime(t.Date.Year, t.Date.Month, 1);
            if (monthStart <= endMonthStart && t.AttendeeFencerIds.Contains(fencerId))
                candidateMonths.Add((t.Date.Year, t.Date.Month));
        }

        foreach (var p in allPayments)
        {
            if (p.FencerId == fencerId &&
                p.Year > 0 && p.Month is >= 1 and <= 12 &&
                new DateTime(p.Year, p.Month, 1) <= endMonthStart)
            {
                candidateMonths.Add((p.Year, p.Month));
            }
        }

        var firstYm = candidateMonths
            .OrderBy(ym => ym.Year)
            .ThenBy(ym => ym.Month)
            .First();

        var monthInputs = new List<MonthInput>();
        for (var d = new DateTime(firstYm.Year, firstYm.Month, 1);
             d <= endMonthStart;
             d = d.AddMonths(1))
        {
            var y = d.Year;
            var m = d.Month;

            var attendedCount = trainings.Count(t =>
                t.Date.Year == y && t.Date.Month == m &&
                t.AttendeeFencerIds.Contains(fencerId));

            var cashPaid = allPayments
                .Where(p => p.FencerId == fencerId && p.Year == y && p.Month == m)
                .Sum(p => p.Amount);

            monthInputs.Add(new MonthInput(y, m, attendedCount, cashPaid));
        }

        var results = Compute(statusHistory, currentIsStudent, monthInputs, allRules);
        var summary = Summarize(results, today.Year, today.Month);
        return (results, summary);
    }

    /// <summary>
    /// Bulk variant of <see cref="ComputeForFencer"/>: runs it for every active
    /// fencer, fanned out across cores. Used by Finance/Fencers so EVERY fencer's
    /// numbers come from the exact same per-fencer month axis Home uses — a
    /// shared club-wide month set (as Finance/Fencers used to build) can pull in
    /// other fencers' activity/future-materialized months that shift a given
    /// fencer's custom-period "cheaper wins" decision, silently diverging from
    /// Home. This guarantees that can never happen again.
    ///
    /// <paramref name="statusHistoryByFencer"/> is optional: when omitted (or a
    /// fencer has no entry), every month for that fencer falls back to their
    /// current <see cref="Fencer.IsStudent"/> flag — the pre-history behaviour.
    /// </summary>
    public static Dictionary<(string Fid, int Y, int M), MonthContribution> ComputeAllForFencers(
        IEnumerable<Fencer> activeFencers,
        IReadOnlyList<TrainingSession> trainings,
        IReadOnlyList<Payment> allPayments,
        IReadOnlyList<PriceRule> allRules,
        DateTime today,
        DateTime? throughMonth = null,
        IReadOnlyDictionary<string, IReadOnlyList<StudentStatusChange>>? statusHistoryByFencer = null)
    {
        var fencerList = activeFencers as IList<Fencer> ?? activeFencers.ToList();
        var partials = new Dictionary<(string, int, int), MonthContribution>[fencerList.Count];

        var parallelOptions = new ParallelOptions
        {
            MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 1)
        };

        Parallel.For(0, fencerList.Count, parallelOptions, idx =>
        {
            var f = fencerList[idx];

            var history = (statusHistoryByFencer is not null &&
                           statusHistoryByFencer.TryGetValue(f.Id, out var h))
                ? h
                : NoHistory;

            var (results, _) = ComputeForFencer(f.Id, history, f.IsStudent, trainings, allPayments, allRules, today, throughMonth);

            var local = new Dictionary<(string, int, int), MonthContribution>(results.Count);
            foreach (var r in results)
                local[(f.Id, r.Year, r.Month)] = r.Contribution;

            partials[idx] = local;
        });

        var result = new Dictionary<(string Fid, int Y, int M), MonthContribution>(
            fencerList.Count * 4);
        foreach (var local in partials)
            foreach (var kv in local)
                result[kv.Key] = kv.Value;

        return result;
    }

    /// <summary>
    /// Resolves whether a fencer was a student during a given calendar month, based
    /// on their status-change history. Falls back to <paramref name="currentFlag"/>
    /// when no history exists (new fencers / pre-migration data), so nothing breaks
    /// for fencers who've never changed status.
    /// </summary>
    public static bool IsStudentInMonth(
        IReadOnlyList<StudentStatusChange> history, bool currentFlag, int year, int month)
    {
        if (history.Count == 0) return currentFlag;

        var monthEnd = new DateTime(year, month, 1).AddMonths(1).AddDays(-1);

        var applicable = history
            .Where(h => h.EffectiveDate.Date <= monthEnd)
            .OrderByDescending(h => h.EffectiveDate.Date)
            .FirstOrDefault();

        // No change had taken effect yet by this month — nothing is known, so
        // assume whatever the earliest recorded status was (safer than "not student").
        return applicable is not null
            ? applicable.IsStudent
            : history.OrderBy(h => h.EffectiveDate.Date).First().IsStudent;
    }
}
