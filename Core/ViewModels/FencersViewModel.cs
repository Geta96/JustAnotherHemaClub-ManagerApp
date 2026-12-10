using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JustAnotherHemaClub.Models;
using JustAnotherHemaClub.Services;

namespace JustAnotherHemaClub.ViewModels;

public partial class FencersViewModel : ObservableObject
{
    private readonly IGoogleSheetsService _sheets;
    private readonly AuthService _auth;
    private readonly ICacheControl? _cache;

    // Cancels any in-flight LoadAsync when the user navigates away mid-refresh.
    private CancellationTokenSource? _loadCts;

    // Suppress silent re-loads for 30 seconds after the last successful fetch.
    private static readonly TimeSpan SilentReloadThrottle = TimeSpan.FromSeconds(30);
    private DateTime _lastLoadedUtc = DateTime.MinValue;

    public ObservableCollection<Fencer> Fencers { get; } = new();

    // Instructor-only: fencers whose password reset awaits approval.
    public ObservableCollection<PendingResetRow> PendingResets { get; } = new();
    public bool HasPendingResets => _auth.IsLoggedInInstructor && PendingResets.Count > 0;
    [ObservableProperty] private string? resetMessage;

    private Dictionary<string, (int Sessions, FencerDuesLedger.DuesSummary Summary)> _statusByFencer = new();

    // Inputs cached for the details view's stat calculations.
    private List<TrainingSession> _allTrainings = new();
    private List<IndividualLesson> _allLessons = new();
    private List<Payment> _allPayments = new();

    // Price rules active for the current month, used to phrase a fencer's
    // forward credit as "Payed for the month" / "Payed for X more sessions".
    private List<PriceRule> _currentMonthRules = new();

    [ObservableProperty] private Fencer? selectedFencer;
    [ObservableProperty] private FencerDetailsVm? selectedDetails;

    // Visible diagnostics on the page
    [ObservableProperty] private bool backendRequestSucceeded;
    [ObservableProperty] private string backendStatus = "Not loaded yet.";
    [ObservableProperty] private string? backendError;
    [ObservableProperty] private bool isLoading;

    public bool HasSelection => SelectedDetails is not null;
    public bool CanPromoteSelected =>
        _auth.IsLoggedInInstructor &&
        SelectedFencer is not null &&
        !SelectedFencer.IsInstructor;

    public bool IsLoggedInInstructor => _auth.IsLoggedInInstructor;

    public FencersViewModel(IGoogleSheetsService sheets, AuthService auth, ICacheControl? cache = null)
    {
        _sheets = sheets;
        _auth = auth;
        _cache = cache;
    }

    /// <summary>
    /// Abandons any in-flight <see cref="LoadAsync"/>. Called when the page is
    /// disappearing so a manual refresh doesn't mutate the UI-bound collections
    /// after the CollectionView has been detached (crashes on Android when the
    /// RecyclerView has already been torn down).
    /// </summary>
    public void CancelLoad() => _loadCts?.Cancel();

    [RelayCommand]
    public async Task LoadAsync(bool showSpinner = false)
    {
        // Skip silent refreshes within the throttle window (rapid back-navigation).
        if (!showSpinner && DateTime.UtcNow - _lastLoadedUtc < SilentReloadThrottle)
            return;

        // Cancel a previous in-flight load and start a fresh token for this one.
        _loadCts?.Cancel();
        _loadCts = new CancellationTokenSource();
        var ct = _loadCts.Token;

        if (showSpinner) IsLoading = true;
        BackendRequestSucceeded = false;
        BackendError = null;
        BackendStatus = "Loading fencers from Google Sheets...";

        // Reset requests can be filed (from either app) after the cache was warmed
        // at login, so instructors always re-read the Fencers tab.
        if (_auth.IsLoggedInInstructor)
            _cache?.InvalidateFencers();

        try
        {
            var today = DateTime.Today;

            var fencersTask    = _sheets.GetFencersAsync();
            var trainingsTask  = _sheets.GetTrainingsAsync();
            var lessonsTask    = _sheets.GetIndividualLessonsAsync();
            var priceRulesTask = _sheets.GetPriceRulesAsync();
            var allPaymentsTask = _sheets.GetAllPaymentsAsync();
            await Task.WhenAll(fencersTask, trainingsTask, lessonsTask, priceRulesTask, allPaymentsTask);

            ct.ThrowIfCancellationRequested();

            var all = fencersTask.Result.OrderBy(f => f.Name).ToList();
            var allTrainings = trainingsTask.Result;
            var allRules = priceRulesTask.Result;
            var allLessons = lessonsTask.Result;
            var allPayments = allPaymentsTask.Result;

            var currentMonthRules = FencerDuesLedger.RulesForMonth(allRules, today.Year, today.Month);

            // ===== Heavy CPU aggregation OFF the UI thread =====
            // Each fencer's status is computed via FencerDuesLedger.ComputeForFencer
            // — the EXACT same per-fencer algorithm Home uses — so this page can
            // never diverge from Home/Finance again. (A shared club-wide month set,
            // as this page used to build, can pull in other fencers' activity/future
            // months that shift a given fencer's custom-period "cheaper wins"
            // decision, silently desyncing the numbers between screens.)
            var statusByFencer = await Task.Run(() => ComputeStatuses(
                all, allTrainings, allPayments, allRules, today), ct);

            // The page may have been navigated away from while we computed.
            ct.ThrowIfCancellationRequested();

            // ----- UI-thread publish -----
            Fencers.Clear();
            foreach (var f in all) Fencers.Add(f);

            RebuildPendingResets(all);

            _statusByFencer = statusByFencer;
            _allTrainings = allTrainings;
            _allLessons = allLessons;
            _allPayments = allPayments;
            _currentMonthRules = currentMonthRules;

            if (SelectedFencer is null)
            {
                var currentId = _auth.CurrentFencer?.Id;
                SelectedFencer = (!string.IsNullOrWhiteSpace(currentId)
                        ? Fencers.FirstOrDefault(f => f.Id == currentId)
                        : null)
                    ?? Fencers.FirstOrDefault();
            }
            RecomputeSelectedDetails();

            BackendRequestSucceeded = true;
            BackendStatus = $"Backend request successful. Loaded {Fencers.Count} fencer(s).";
            _lastLoadedUtc = DateTime.UtcNow;
        }
        catch (OperationCanceledException)
        {
            // Expected when the user navigates away mid-refresh — abandon quietly.
        }
        catch (Exception ex)
        {
            BackendRequestSucceeded = false;
            BackendError = ex.ToString();
            BackendStatus = "Backend request failed.";
            SelectedDetails = null;
            OnPropertyChanged(nameof(HasSelection));
        }
        finally { if (showSpinner) IsLoading = false; }
    }

    private void RebuildPendingResets(IEnumerable<Fencer> all)
    {
        PendingResets.Clear();
        if (_auth.IsLoggedInInstructor)
        {
            foreach (var f in all.Where(f => f.HasPendingPasswordReset)
                                 .OrderBy(f => f.PasswordResetRequestedAtUtc ?? DateTime.MaxValue))
            {
                PendingResets.Add(new PendingResetRow(f)
                {
                    ApproveAction = r => ReviewResetAsync(r, approve: true),
                    RejectAction  = r => ReviewResetAsync(r, approve: false)
                });
            }
        }
        OnPropertyChanged(nameof(HasPendingResets));
    }

    /// <summary>
    /// Approve promotes the parked hash to the live password; reject just clears
    /// the pending fields. Re-reads the row first so a stale cache can't
    /// overwrite a newer request or another instructor's decision.
    /// </summary>
    private async Task ReviewResetAsync(PendingResetRow row, bool approve)
    {
        if (row is null || !_auth.IsLoggedInInstructor) return;
        ResetMessage = null;

        try
        {
            _cache?.InvalidateFencers();
            var fresh = (await _sheets.GetFencersAsync()).FirstOrDefault(f => f.Id == row.Fencer.Id);

            if (fresh is not null && fresh.HasPendingPasswordReset)
            {
                if (approve)
                    fresh.PasswordHash = fresh.PendingPasswordHash;

                fresh.PendingPasswordHash = null;
                fresh.PasswordResetRequestedAtUtc = null;
                fresh.LastPasswordResetStatus = approve ? "Approved" : "Rejected";
                fresh.LastPasswordResetReviewedAtUtc = DateTime.UtcNow;
                await _sheets.UpsertFencerAsync(fresh);

                var idx = Fencers.IndexOf(Fencers.FirstOrDefault(f => f.Id == fresh.Id)!);
                if (idx >= 0) Fencers[idx] = fresh;

                ResetMessage = approve
                    ? string.Format(Translations.T("Fencers_PasswordResetApprovedFor"), fresh.DisplayName)
                    : string.Format(Translations.T("Fencers_PasswordResetRejectedFor"), fresh.DisplayName);
            }
            else
            {
                ResetMessage = Translations.T("Fencers_RequestAlreadyHandled");
            }

            PendingResets.Remove(row);
            OnPropertyChanged(nameof(HasPendingResets));
        }
        catch (Exception ex)
        {
            ResetMessage = string.Format(Translations.T("Fencers_CouldntUpdateRequest"), ex.Message);
        }
    }

    /// <summary>
    /// Pure CPU computation of each fencer's CUMULATIVE dues summary (status,
    /// outstanding split, and the months that still owe) via the shared
    /// per-fencer ledger algorithm (the exact same one Home uses), plus their
    /// current-month session count. Safe to run on a background thread.
    /// </summary>
    private static Dictionary<string, (int Sessions, FencerDuesLedger.DuesSummary Summary)> ComputeStatuses(
        List<Fencer> all,
        List<TrainingSession> allTrainings,
        List<Payment> allPayments,
        List<PriceRule> allRules,
        DateTime today)
    {
        var result = new Dictionary<string, (int, FencerDuesLedger.DuesSummary)>(all.Count);
        foreach (var f in all)
        {
            var (results, summary) = FencerDuesLedger.ComputeForFencer(
                f.Id, f.IsStudent, allTrainings, allPayments, allRules, today);

            var sessionsThisMonth = results
                .Where(r => r.Year == today.Year && r.Month == today.Month)
                .Select(r => r.Contribution.Quote.SessionsAttended)
                .FirstOrDefault();

            result[f.Id] = (sessionsThisMonth, summary);
        }

        return result;
    }

    partial void OnSelectedFencerChanged(Fencer? value)
    {
        RecomputeSelectedDetails();
        OnPropertyChanged(nameof(CanPromoteSelected));
    }

    private void RecomputeSelectedDetails()
    {
        if (SelectedFencer is null)
        {
            SelectedDetails = null;
            OnPropertyChanged(nameof(HasSelection));
            return;
        }

        var monthStatus = _statusByFencer.TryGetValue(SelectedFencer.Id, out var s)
            ? s
            : (Sessions: 0, Summary: FencerDuesLedger.AllPaidSummary);

        SelectedDetails = BuildDetails(SelectedFencer, monthStatus.Sessions, monthStatus.Summary);

        OnPropertyChanged(nameof(HasSelection));
    }

    /// <summary>Maps the cumulative summary to display text + colour flags (green/grey/red).</summary>
    private static (string Text, bool Green, bool Grey, bool Red) DescribePayment(
        FencerDuesLedger.DuesSummary s, bool isStudent, IReadOnlyList<PriceRule> currentRules)
        => s.Status switch
        {
            FencerDuesLedger.DuesStatus.Overpaid =>
                (DuesCalculator.DescribeOverpayment(s.ThisMonthEffectivePaid, s.FinalCredit, isStudent, currentRules), true, false, false),
            FencerDuesLedger.DuesStatus.DueThisMonth =>
                (string.Format(Translations.T("Fencers_DueThisMonthByEnd"), s.ThisMonthOutstanding.ToString("N0")), false, true, false),
            FencerDuesLedger.DuesStatus.DueWithArrears =>
                (string.Format(Translations.T("Fencers_Due"), s.TotalOutstanding.ToString("N0")), false, false, true),
            _ => (Translations.T("Fencers_AllPaidUp"), true, false, false),
        };

    private FencerDetailsVm BuildDetails(Fencer fencer, int sessionsThisMonth, FencerDuesLedger.DuesSummary summary)
    {
        // Trainings the selected fencer attended, newest first.
        var attended = _allTrainings
            .Where(t => t.AttendeeFencerIds.Contains(fencer.Id))
            .OrderByDescending(t => t.Date)
            .ToList();

        var recent = attended
            .Take(4)
            .Select(t => new FencerSessionRow(t.Topic, t.Date))
            .ToList();

        // Per-month grouping for averages / most attended / active months.
        var perMonth = attended
            .GroupBy(t => (t.Date.Year, t.Date.Month))
            .Select(g => new
            {
                Year = g.Key.Year,
                Month = g.Key.Month,
                Count = g.Count()
            })
            .OrderByDescending(x => x.Year).ThenByDescending(x => x.Month)
            .ToList();

        string activeMonthsText = perMonth.Count == 0
            ? Translations.T("Dues_NoTier")
            : string.Join("; ",
                perMonth
                    .OrderByDescending(x => x.Year).ThenByDescending(x => x.Month)
                    .GroupBy(x => x.Year)
                    .OrderByDescending(g => g.Key)
                    .Select(g => $"{g.Key} " + string.Join(", ",
                        g.Select(x => new DateTime(x.Year, x.Month, 1)
                            .ToString("MMM", CultureInfo.InvariantCulture)))));

        string averageAttendanceText;
        string mostAttendanceText;
        if (perMonth.Count == 0)
        {
            averageAttendanceText = Translations.T("Dues_NoTier");
            mostAttendanceText = Translations.T("Dues_NoTier");
        }
        else
        {
            // Compact stat-sheet format: "1.5 avg · 2 mo"
            var avg = perMonth.Average(x => x.Count);
            averageAttendanceText = string.Format(Translations.T("Fencers_AvgMo"), avg, perMonth.Count);

            // Compact "most" format: "2 in Jun 2026"
            var top = perMonth.OrderByDescending(x => x.Count).First();
            var topLabel = new DateTime(top.Year, top.Month, 1)
                .ToString("MMM yyyy", CultureInfo.InvariantCulture);
            mostAttendanceText = string.Format(Translations.T("Fencers_InMonth"), top.Count, topLabel);
        }

        // 1 on 1 lessons (only counts accepted lessons; pending/rejected don't count).
        int received = _allLessons.Count(l =>
            l.StudentId == fencer.Id &&
            l.Status == IndividualLessonStatus.Accepted);

        int given = _allLessons.Count(l =>
            l.InstructorId == fencer.Id &&
            l.Status == IndividualLessonStatus.Accepted);

        var (statusText, green, grey, red) = DescribePayment(summary, fencer.IsStudent, _currentMonthRules);

        var unpaidRows = (summary.UnpaidMonths ?? Array.Empty<FencerDuesLedger.UnpaidMonth>())
            .OrderBy(u => u.Year).ThenBy(u => u.Month)
            .Select(u => new FencerUnpaidMonthRow(u.Year, u.Month, u.Amount))
            .ToList();

        // Payment History: regular fencers only see their own; instructors see all.
        bool showPaymentHistory =
            _auth.IsLoggedInInstructor || fencer.Id == _auth.CurrentFencer?.Id;

        // Months that still owe something (after cash + carried credit). A month
        // group gets the green "paid up" tick when it is NOT in this set.
        var unpaidMonthSet = (summary.UnpaidMonths ?? Array.Empty<FencerDuesLedger.UnpaidMonth>())
            .Select(u => (u.Year, u.Month))
            .ToHashSet();

        var paymentHistory = showPaymentHistory
            ? _allPayments
                .Where(p => p.FencerId == fencer.Id)
                .GroupBy(p => (p.Year, p.Month))
                .OrderByDescending(g => g.Key.Year).ThenByDescending(g => g.Key.Month)
                .Select(g => new FencerPaymentMonthGroup(
                    g.Key.Year,
                    g.Key.Month,
                    _allTrainings.Count(t => t.Date.Year == g.Key.Year &&
                                             t.Date.Month == g.Key.Month &&
                                             t.AttendeeFencerIds.Contains(fencer.Id)),
                    g.OrderBy(p => p.PaidOn)
                     .Select(p => new FencerPaymentRow(p.PaidOn, p.Amount)),
                    isPaidUp: !unpaidMonthSet.Contains((g.Key.Year, g.Key.Month))))
                .ToList()
            : new List<FencerPaymentMonthGroup>();

        return new FencerDetailsVm(
            fencer,
            sessionsThisMonth,
            amountDue: summary.TotalOutstanding,
            isPaid: green,
            recentSessions: recent,
            activeMonthsText: activeMonthsText,
            averageAttendanceText: averageAttendanceText,
            mostAttendanceText: mostAttendanceText,
            oneOnOneReceived: received,
            oneOnOneGiven: given,
            paymentStatusText: statusText,
            paymentAllPaid: green,
            paymentDueThisMonth: grey,
            paymentArrears: red,
            unpaidMonths: unpaidRows,
            showPaymentHistory: showPaymentHistory,
            paymentHistory: paymentHistory);
    }

    public async Task<string?> PromoteSelectedAsync(string username, string password)
    {
        if (!_auth.IsLoggedInInstructor) return "Only logged-in instructors can promote.";
        if (SelectedFencer is null) return "Pick a fencer first.";
        if (SelectedFencer.IsInstructor) return "This fencer is already an instructor.";

        try
        {
            SelectedFencer.IsInstructor = true;
            await _sheets.UpsertFencerAsync(SelectedFencer);

            OnPropertyChanged(nameof(CanPromoteSelected));
            return null;
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }
}