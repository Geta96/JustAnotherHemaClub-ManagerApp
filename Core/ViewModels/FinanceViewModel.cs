using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JustAnotherHemaClub.Models;
using JustAnotherHemaClub.Services;

namespace JustAnotherHemaClub.ViewModels;

public partial class FinanceViewModel : ObservableObject
{
    public const string TabMonthly = "Monthly";
    public const string TabYearly = "Yearly";
    public const string TabAllTime = "All Time";
    public const string TabPrices = "Prices";

    private readonly IGoogleSheetsService _sheets;
    private readonly AuthService _auth;
    private readonly IDialogService _dialogs;
    private readonly ICacheControl? _cache;

    // Cancels any in-flight LoadAsync when the user navigates away mid-refresh.
    private CancellationTokenSource? _loadCts;

    // Suppress silent re-loads for 30 seconds after the last successful fetch.
    private static readonly TimeSpan SilentReloadThrottle = TimeSpan.FromSeconds(30);
    private DateTime _lastLoadedUtc = DateTime.MinValue;

    public ObservableCollection<MonthFinanceVm> Months { get; } = new();

    public PricesViewModel PricesVm { get; }

    public bool IsLoggedInInstructor => _auth.IsLoggedInInstructor;
    public bool ShowPersonalSummary => !_auth.IsLoggedInInstructor && _auth.CurrentFencer is not null;

    public IReadOnlyList<FinanceTab> Tabs { get; }

    /// <summary>
    /// Fencers an instructor can filter the Monthly tab by. The first entry is a
    /// null-id "All fencers" sentinel. Members never see the picker.
    /// </summary>
    public ObservableCollection<FencerFilterOption> FencerFilterOptions { get; } = new();

    public bool ShowFencerFilter => _auth.IsLoggedInInstructor && FencerFilterOptions.Count > 1;

    /// <summary>
    /// True when the instructor has filtered the Monthly tab down to a single
    /// fencer (i.e. not the null-id "All fencers" sentinel). Drives the
    /// decluttered single-fencer view: Expenses/Income cards are hidden and the
    /// month cards are force-expanded for readability.
    /// </summary>
    public bool IsFencerSelected =>
        SelectedFencerFilter is not null && !string.IsNullOrWhiteSpace(SelectedFencerFilter.Id);

    /// <summary>
    /// Whether the per-month Expenses and Income cards should be shown. They are
    /// club-wide (not per-fencer), so they're hidden while a single fencer is
    /// selected to keep that view focused on just their dues.
    /// </summary>
    public bool ShowExpensesAndIncomes => _auth.IsLoggedInInstructor && !IsFencerSelected;

    [ObservableProperty] private FencerFilterOption? selectedFencerFilter;

    partial void OnSelectedFencerFilterChanged(FencerFilterOption? value)
    {
        ApplyFencerFilter(value?.Id);

        OnPropertyChanged(nameof(IsFencerSelected));
        OnPropertyChanged(nameof(ShowExpensesAndIncomes));

        // When drilling into a single fencer, expand every month so their dues
        // are all visible at a glance. Returning to "All" restores the default
        // (only the newest month expanded).
        if (IsFencerSelected)
        {
            foreach (var month in Months)
                month.IsExpanded = true;
        }
        else
        {
            for (int i = 0; i < Months.Count; i++)
                Months[i].IsExpanded = i == 0;
        }
    }

    /// <summary>Applies the current fencer filter to every month's dues list.</summary>
    private void ApplyFencerFilter(string? fencerId)
    {
        foreach (var month in Months)
            month.ApplyFencerFilter(fencerId);
    }

    [ObservableProperty] private decimal personalTotalDue;
    [ObservableProperty] private bool personalAllPaid;
    [ObservableProperty] private string personalSummary = "";
    [ObservableProperty] private bool isLoading;

    [ObservableProperty] private string pricingSummary = "";

    [ObservableProperty] private string pricingWarning = "";

    public bool HasPricingWarning => !string.IsNullOrWhiteSpace(PricingWarning);

    partial void OnPricingWarningChanged(string value)
        => OnPropertyChanged(nameof(HasPricingWarning));

    [ObservableProperty] private int selectedTabIndex;
    public bool IsMonthlyTab => SelectedTabIndex == 0;
    public bool IsYearlyTab => SelectedTabIndex == 1;
    public bool IsAllTimeTab => SelectedTabIndex == 2;
    public bool IsPricesTab => SelectedTabIndex == 3;

    partial void OnSelectedTabIndexChanged(int value)
    {
        OnPropertyChanged(nameof(IsMonthlyTab));
        OnPropertyChanged(nameof(IsYearlyTab));
        OnPropertyChanged(nameof(IsAllTimeTab));
        OnPropertyChanged(nameof(IsPricesTab));
    }

    [RelayCommand] private void ShowMonthlyTab() => SelectedTabIndex = 0;
    [RelayCommand] private void ShowYearlyTab() => SelectedTabIndex = 1;
    [RelayCommand] private void ShowAllTimeTab() => SelectedTabIndex = 2;
    [RelayCommand] private void ShowPricesTab() => SelectedTabIndex = 3;

    // All-time aggregates
    [ObservableProperty] private decimal allTimeIncome;
    [ObservableProperty] private decimal allTimeExpenses;
    [ObservableProperty] private decimal allTimeBalance;
    [ObservableProperty] private int allTimeSessions;
    [ObservableProperty] private int activeFencers;
    [ObservableProperty] private double allTimeAvgAttendance;
    [ObservableProperty] private decimal allTimeUnpaid;

    // Year aggregates
    [ObservableProperty] private int year = DateTime.Today.Year;
    [ObservableProperty] private decimal yearIncome;
    [ObservableProperty] private decimal yearExpenses;
    [ObservableProperty] private decimal yearBalance;
    [ObservableProperty] private int yearSessions;
    [ObservableProperty] private double yearAvgAttendance;
    [ObservableProperty] private decimal yearUnpaid;

    // --- Payment requests ---
    public ObservableCollection<PaymentRequestRow> PendingPaymentRequests { get; } = new();
    public ObservableCollection<PaymentRequestRow> MyPaymentRequests { get; } = new();
    public ObservableCollection<FencerFilterOption> RequestFencerOptions { get; } = new();

    public bool HasPendingPaymentRequests => IsLoggedInInstructor && PendingPaymentRequests.Count > 0;
    public bool HasMyPaymentRequests => MyPaymentRequests.Count > 0;
    public bool CanSendPaymentRequest => _auth.CurrentFencer is not null && !_auth.IsGuest;

    [ObservableProperty] private bool isSendingPaymentRequest;
    [ObservableProperty] private FencerFilterOption? selectedRequestFencer;
    [ObservableProperty] private string requestAmountText = "";
    [ObservableProperty] private string requestNote = "";
    [ObservableProperty] private int requestYear = DateTime.Today.Year;
    [ObservableProperty] private int requestMonth = DateTime.Today.Month;

    public FinanceViewModel(IGoogleSheetsService sheets, AuthService auth, PricesViewModel pricesVm, IDialogService dialogs, ICacheControl? cache = null)
    {
        _sheets = sheets;
        _auth = auth;
        PricesVm = pricesVm;
        _dialogs = dialogs;
        _cache = cache;

        Tabs = _auth.IsLoggedInInstructor
            ? new[]
              {
                  new FinanceTab(TabMonthly, this),
                  new FinanceTab(TabYearly,  this),
                  new FinanceTab(TabAllTime, this),
                  new FinanceTab(TabPrices,  this),
              }
            : new[] { new FinanceTab(TabMonthly, this) };
    }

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
        try
        {
            var rangeFrom = new DateTime(2000, 1, 1);
            var rangeTo = new DateTime(DateTime.Today.Year + 5, 12, 31);

            var isInstructorEarly = _auth.IsLoggedInInstructor;

            // Kick off the Prices load concurrently with the finance aggregation —
            // it hits a different sheet range and doesn't depend on any of the
            // finance math, so there's no reason to await it serially at the end.
            var pricesLoadTask = isInstructorEarly
                ? PricesVm.LoadAsync(showSpinner: false)
                : Task.CompletedTask;

            var fencersTask = _sheets.GetFencersAsync();
            var trainingsTask = _sheets.GetTrainingsAsync();
            var expensesTask = _sheets.GetExpensesAsync(rangeFrom, rangeTo);
            var incomesTask = _sheets.GetIncomesAsync(rangeFrom, rangeTo);
            var rulesTask = _sheets.GetPriceRulesAsync();
            var requestsTask = _sheets.GetPaymentRequestsAsync();
            var allPaymentsTask = _sheets.GetAllPaymentsAsync();
            await Task.WhenAll(fencersTask, trainingsTask, expensesTask, incomesTask, rulesTask, requestsTask, allPaymentsTask);

            ct.ThrowIfCancellationRequested();

            var fencers = fencersTask.Result;
            var trainings = trainingsTask.Result;
            var expensesAll = expensesTask.Result;
            var incomesAll = incomesTask.Result;
            var allRules = rulesTask.Result;
            var requests = requestsTask.Result;
            var allPayments = allPaymentsTask.Result;
            var nameMap = fencers.ToDictionary(f => f.Id, f => f.DisplayName);

            var today = DateTime.Today;
            var isInstructor = _auth.IsLoggedInInstructor;
            var currentFencerId = _auth.CurrentFencer?.Id;

            PendingPaymentRequests.Clear();
            if (isInstructor)
            {
                foreach (var r in requests
                    .Where(r => r.Status == PaymentRequestStatus.Pending)
                    .OrderByDescending(r => r.RequestedAtUtc))
                {
                    PendingPaymentRequests.Add(new PaymentRequestRow(
                        r, nameMap.GetValueOrDefault(r.FencerId, Translations.T("Home_Unknown"))));
                }

                RequestFencerOptions.Clear();
                foreach (var f in fencers.Where(f => f.Active).OrderBy(f => f.DisplayName))
                    RequestFencerOptions.Add(new FencerFilterOption(f.Id, f.DisplayName));
                SelectedRequestFencer ??= RequestFencerOptions.FirstOrDefault(o => o.Id == currentFencerId)
                                         ?? RequestFencerOptions.FirstOrDefault();
            }

            MyPaymentRequests.Clear();
            if (currentFencerId is not null)
            {
                foreach (var r in requests
                    .Where(r => r.FencerId == currentFencerId || r.RequestedByFencerId == currentFencerId)
                    .OrderByDescending(r => r.RequestedAtUtc)
                    .Take(10))
                {
                    MyPaymentRequests.Add(new PaymentRequestRow(
                        r, nameMap.GetValueOrDefault(r.FencerId, Translations.T("Finance_Me"))));
                }
            }

            OnPropertyChanged(nameof(HasPendingPaymentRequests));
            OnPropertyChanged(nameof(HasMyPaymentRequests));
            OnPropertyChanged(nameof(CanSendPaymentRequest));

            // Months list only decides which month CARDS appear — the dues
            // numbers themselves are computed per-fencer below via
            // FencerDuesLedger.ComputeAllForFencers, which is the exact same
            // per-fencer algorithm Home uses. This is what keeps Finance, Fencers
            // and Home from EVER disagreeing: a shared club-wide month set (the
            // old approach) can pull in other fencers' activity/future months
            // that shift a given fencer's custom-period "cheaper wins" decision.
            var monthsSet = new HashSet<(int Y, int M)> { (today.Year, today.Month) };
            foreach (var s in trainings) monthsSet.Add((s.Date.Year, s.Date.Month));
            foreach (var e in expensesAll) monthsSet.Add((e.Date.Year, e.Date.Month));
            foreach (var i in incomesAll) monthsSet.Add((i.Date.Year, i.Date.Month));
            foreach (var p in allPayments) monthsSet.Add((p.Year, p.Month));
            foreach (var ym in FencerDuesLedger.FillMonthGaps(monthsSet)) monthsSet.Add(ym);

            var ordered = monthsSet
                .OrderByDescending(t => t.Y).ThenByDescending(t => t.M)
                .ToList();

            var latestMonth = ordered.Count > 0 ? new DateTime(ordered[0].Y, ordered[0].M, 1) : today;

            ct.ThrowIfCancellationRequested();

            // Everything from here to the UI assignment is pure CPU work
            // (grouping, the credit-carry pre-pass, per-month VM building and the
            // reduction). Run it OFF the UI thread so the parallel loops don't
            // block the dispatcher — otherwise the UI freezes even though the
            // work itself is parallelised. Only the final collection mutation is
            // marshalled back onto the UI thread.
            var computed = await Task.Run(() => ComputeFinance(
                fencers, trainings, expensesAll, incomesAll, allPayments, allRules,
                ordered, today, latestMonth, isInstructor, currentFencerId, Year), ct);

            // The page may have been navigated away from while we computed.
            // Publishing now would mutate a detached CollectionView, which
            // crashes on Android when the RecyclerView has already been torn down.
            ct.ThrowIfCancellationRequested();

            // ----- UI-thread section: publish the results -----
            var built = computed.Months;
            if (built.Count > 0) built[0].IsExpanded = true;

            Months.Clear();
            foreach (var mv in built) Months.Add(mv);

            // Build the instructor's fencer-filter list from the fencers that
            // actually appear in any month's dues (so empty names/ghosts don't
            // clutter it), keeping the current selection if still valid.
            if (isInstructor)
            {
                var previousId = SelectedFencerFilter?.Id;

                var seen = new HashSet<string>(StringComparer.Ordinal);
                var options = new List<FencerFilterOption> { FencerFilterOption.All };
                foreach (var mv in built)
                    foreach (var row in mv.AllDues)
                        if (!string.IsNullOrWhiteSpace(row.Fencer.Id) && seen.Add(row.Fencer.Id))
                            options.Add(new FencerFilterOption(row.Fencer.Id, row.Fencer.DisplayName));

                var orderedOptions = options
                    .Skip(1)
                    .OrderBy(o => o.Name, StringComparer.CurrentCultureIgnoreCase)
                    .Prepend(FencerFilterOption.All)
                    .ToList();

                FencerFilterOptions.Clear();
                foreach (var o in orderedOptions) FencerFilterOptions.Add(o);

                SelectedFencerFilter = FencerFilterOptions
                    .FirstOrDefault(o => o.Id == previousId) ?? FencerFilterOption.All;

                ApplyFencerFilter(SelectedFencerFilter.Id);
                OnPropertyChanged(nameof(ShowFencerFilter));
            }
            else
            {
                FencerFilterOptions.Clear();
                SelectedFencerFilter = null;
                OnPropertyChanged(nameof(ShowFencerFilter));
            }

            AllTimeIncome = computed.TotalIncome;
            AllTimeExpenses = computed.TotalExpenses;
            AllTimeBalance = computed.TotalIncome - computed.TotalExpenses;
            AllTimeSessions = computed.TotalSessions;
            ActiveFencers = fencers.Count(f => f.Active);
            AllTimeAvgAttendance = computed.WeightedAttCount == 0 ? 0 : computed.WeightedAttSum / computed.WeightedAttCount;
            AllTimeUnpaid = computed.TotalUnpaid;

            YearIncome = computed.YIncome;
            YearExpenses = computed.YExpenses;
            YearBalance = computed.YIncome - computed.YExpenses;
            YearSessions = computed.YSessions;
            YearAvgAttendance = computed.YWeightedAttCount == 0 ? 0 : computed.YWeightedAttSum / computed.YWeightedAttCount;
            YearUnpaid = computed.YUnpaid;

            RecomputePersonalSummary();
            OnPropertyChanged(nameof(ShowPersonalSummary));
            OnPropertyChanged(nameof(IsLoggedInInstructor));

            _lastLoadedUtc = DateTime.UtcNow;
        }
        catch (OperationCanceledException)
        {
            // Expected when the user navigates away mid-refresh — abandon quietly.
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[FinanceViewModel.LoadAsync] {ex}");

            await _dialogs.ShowAsync(Translations.T("Finance_LoadFailedTitle"), ex.Message);
        }
        finally { if (showSpinner) IsLoading = false; }
    }

    /// <summary>Aggregated result of the off-UI-thread finance computation.</summary>
    private sealed class FinanceComputation
    {
        public List<MonthFinanceVm> Months = new();
        public decimal TotalIncome, TotalExpenses;
        public int TotalSessions;
        public double WeightedAttSum;
        public int WeightedAttCount;
        public decimal YIncome, YExpenses;
        public int YSessions;
        public double YWeightedAttSum;
        public int YWeightedAttCount;
        public decimal TotalUnpaid, YUnpaid;
    }

    /// <summary>
    /// Pure CPU aggregation — safe to run on a background thread. Builds the
    /// per-month view models (in parallel) and reduces the running totals. No
    /// UI-bound state is touched here; the caller publishes the result on the UI
    /// thread.
    /// </summary>
    private FinanceComputation ComputeFinance(
        List<Fencer> fencers,
        List<TrainingSession> trainings,
        List<Expense> expensesAll,
        List<Income> incomesAll,
        List<Payment> allPayments,
        List<PriceRule> allRules,
        List<(int Y, int M)> ordered,
        DateTime today,
        DateTime latestMonth,
        bool isInstructor,
        string? currentFencerId,
        int yearSnapshot)
    {
        // ===== Per-month inputs (computed once, reused by the row-building loop). =====
        var rulesByMonth = new Dictionary<(int Y, int M), List<PriceRule>>(ordered.Count);
        var paymentsByMonth = new Dictionary<(int Y, int M), List<Payment>>(ordered.Count);

        for (int i = 0; i < ordered.Count; i++)
        {
            var ym = ordered[i];
            var from = new DateTime(ym.Y, ym.M, 1);
            var to = from.AddMonths(1).AddDays(-1);

            rulesByMonth[ym] = allRules
                .Where(r => r.StartDate.Date <= to &&
                            (r.EndDate is null || r.EndDate.Value.Date >= from))
                .ToList();

            paymentsByMonth[ym] = allPayments.Where(p => p.Year == ym.Y && p.Month == ym.M).ToList();
        }

        // ===== Single shared dues ledger — per fencer, exactly like Home =====
        // Both the Finance page and the Home payment-status card compute dues
        // through FencerDuesLedger.ComputeForFencer (per fencer), so the "owes X"
        // figure can never disagree between screens. Custom-period passes and
        // overpayment credit-carry are resolved inside it — a custom period is
        // billed exactly like any other month (full price on the first attended
        // month, covered thereafter).
        var ledger = FencerDuesLedger.ComputeAllForFencers(
            fencers.Where(f => f.Active),
            trainings,
            allPayments,
            allRules,
            today: today,
            throughMonth: latestMonth);

        var perMonth = new (MonthFinanceVm Vm,
                            decimal Income, decimal Expenses, int Sessions,
                            double Avg, decimal Unpaid)[ordered.Count];

        var knownFencerIds = fencers.Select(f => f.Id).ToHashSet(StringComparer.Ordinal);

        // Leave a core free for the UI thread + renderer. On the Android emulator
        // (few shared vCPUs) an unbounded Parallel.For grabs every core and starves
        // the dispatcher, so the hamburger menu / tabs stop responding while a
        // refresh is running. Capping this keeps the emulator interactive and is
        // harmless on a real device where there are more cores.
        var parallelOptions = new ParallelOptions
        {
            MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 1)
        };

        Parallel.For(0, ordered.Count, parallelOptions, i =>
        {
            var ym = ordered[i];
            var (y, m) = ym;
            var monthVm = new MonthFinanceVm(y, m);

            var monthSessionsList = trainings
                .Where(s => s.Date.Year == y && s.Date.Month == m)
                .ToList();
            var monthPayments = paymentsByMonth[ym];
            var monthRules = rulesByMonth[ym];

            var from = new DateTime(y, m, 1);
            var to = from.AddMonths(1).AddDays(-1);
            var monthOneOffIncomes = incomesAll
                .Where(x => x.Date >= from && x.Date <= to)
                .Sum(x => x.Amount);

            var monthIncome = monthPayments.Sum(p => p.Amount) + monthOneOffIncomes;
            var monthExpenses = expensesAll
                .Where(e => e.Date >= from && e.Date <= to)
                .Sum(e => e.Amount);

            var avg = monthSessionsList.Count == 0
                ? 0
                : monthSessionsList.Average(s => s.AttendeeFencerIds.Count);

            var fencersForMonth = isInstructor
                ? fencers.Where(f => f.Active)
                : fencers.Where(f => f.Active && f.Id == currentFencerId);

            foreach (var f in fencersForMonth)
            {
                var cashPaid = monthPayments.Where(p => p.FencerId == f.Id).Sum(p => p.Amount);

                // Final, credit-aware quote for this fencer/month straight from
                // the shared ledger (period passes + carry already applied).
                if (!ledger.TryGetValue((f.Id, y, m), out var contribution))
                    continue;

                var quote = contribution.Quote;
                var creditIn = contribution.CreditIn;

                var isMine = f.Id == currentFencerId;

                if (quote.SessionsAttended == 0 && cashPaid == 0m && creditIn == 0m && !isMine)
                    continue;

                monthVm.AddDue(new FencerDueRow(f, quote, cashPaid, creditIn)
                {
                    MarkPaidAction = MarkPaidAsync,
                    BuildOptionsAction = BuildOptionsForRowAsync,
                    CanMarkPaid = isInstructor || (f.Id == currentFencerId && !_auth.IsGuest),
                    ActiveRules = monthRules
                });
            }

            if (isInstructor)
            {
                var orphanedPaid = monthPayments
                    .Where(p => !string.IsNullOrWhiteSpace(p.FencerId) &&
                                !knownFencerIds.Contains(p.FencerId))
                    .GroupBy(p => p.FencerId, StringComparer.Ordinal);

                foreach (var g in orphanedPaid)
                {
                    var paid = g.Sum(p => p.Amount);
                    if (paid == 0m) continue;

                    var ghost = new Fencer { Id = g.Key, Name = "" }; // DisplayName → "[Deleted User]"
                    var quote = DuesCalculator.Calculate(0, ghost.IsStudent, monthRules, paid);
                    monthVm.AddDue(new FencerDueRow(ghost, quote, paid) { MarkPaidAction = MarkPaidAsync, CanMarkPaid = isInstructor, ActiveRules = monthRules });
                }
            }

            if (isInstructor)
            {
                foreach (var e in expensesAll.Where(e => e.Date >= from && e.Date <= to))
                    monthVm.Expenses.Add(e);
                foreach (var inc in incomesAll.Where(x => x.Date >= from && x.Date <= to))
                    monthVm.Incomes.Add(inc);
            }

            monthVm.ActiveRules = monthRules;
            monthVm.RaiseTotals();
            var monthUnpaid = monthVm.Dues
                .Where(d => !d.IsPaid)
                .Sum(d => d.AmountDue);
            perMonth[i] = (monthVm, monthIncome, monthExpenses, monthSessionsList.Count, avg, monthUnpaid);
        });

        var result = new FinanceComputation
        {
            Months = new List<MonthFinanceVm>(ordered.Count)
        };

        for (int i = 0; i < perMonth.Length; i++)
        {
            var (vm, monthIncome, monthExpenses, sessions, avg, unpaid) = perMonth[i];
            var y = vm.Year;

            result.TotalIncome += monthIncome;
            result.TotalExpenses += monthExpenses;
            result.TotalSessions += sessions;
            result.TotalUnpaid += unpaid;
            if (sessions > 0)
            {
                result.WeightedAttSum += avg * sessions;
                result.WeightedAttCount += sessions;
            }
            if (y == yearSnapshot)
            {
                result.YIncome += monthIncome;
                result.YExpenses += monthExpenses;
                result.YSessions += sessions;
                result.YUnpaid += unpaid;

                if (sessions > 0)
                {
                    result.YWeightedAttSum += avg * sessions;
                    result.YWeightedAttCount += sessions;
                }
            }

            result.Months.Add(vm);
        }

        return result;
    }

    private static string BuildPricingSummary(IReadOnlyList<PriceRule> all)
    {
        if (all.Count == 0)
            return Translations.T("Finance_PricingDefaults2");

        var activeToday = all
            .Where(r => r.IsActiveOn(DateTime.Today))
            .OrderBy(r => r.SessionCount == 0 ? int.MaxValue : r.SessionCount)
            .ToList();

        if (activeToday.Count == 0)
            return Translations.T("Finance_NoActivePriceRules");

        return Translations.T("Finance_PricingPrefix") + string.Join(" · ", activeToday.Select(r => r.SessionCount switch
        {
            0 when r.IsCustomPeriod =>
                r.EndDate is { } e
                    ? string.Format(Translations.T("Finance_PeriodPassUntil"), r.FullPrice.ToString("N0"), e.ToString("yyyy-MM-dd"))
                    : string.Format(Translations.T("Finance_PeriodPass"), r.FullPrice.ToString("N0")),
            0 => Math.Max(1, r.MonthCount) == 1
                    ? string.Format(Translations.T("Finance_MonthlyPass"), r.FullPrice.ToString("N0"))
                    : string.Format(Translations.T("Finance_MonthsPass"), Math.Max(1, r.MonthCount), r.FullPrice.ToString("N0")),
            1 => string.Format(Translations.T("Finance_OneSession"), r.FullPrice.ToString("N0")),
            _ => string.Format(Translations.T("Finance_NSessions"), r.SessionCount, r.FullPrice.ToString("N0"))
        }));
    }

    private static string BuildPricingWarning(IReadOnlyList<PriceRule> all, DateTime today)
    {
        if (all.Count == 0) return "";

        static bool CoversMonth(IReadOnlyList<PriceRule> rules, int year, int month)
        {
            var from = new DateTime(year, month, 1);
            var to = from.AddMonths(1).AddDays(-1);
            return rules.Any(r =>
                r.StartDate.Date <= to &&
                (r.EndDate is null || r.EndDate.Value.Date >= from));
        }

        var thisMonth = new DateTime(today.Year, today.Month, 1);
        var nextMonth = thisMonth.AddMonths(1);

        var thisCovered = CoversMonth(all, thisMonth.Year, thisMonth.Month);
        var nextCovered = CoversMonth(all, nextMonth.Year, nextMonth.Month);

        if (thisCovered && nextCovered) return "";

        static string Label(DateTime d) =>
            d.ToString("MMM yyyy",
                Translations.CurrentLanguage == AppLanguage.Hungarian ? new CultureInfo("hu-HU") : CultureInfo.InvariantCulture);

        if (!thisCovered && !nextCovered)
            return "⚠ " + string.Format(Translations.T("Finance_NoRuleBothMonths"), Label(thisMonth), Label(nextMonth));

        if (!thisCovered)
            return "⚠ " + string.Format(Translations.T("Finance_NoRuleThisMonth"), Label(thisMonth));

        return "⚠ " + string.Format(Translations.T("Finance_NoRuleNextMonth"), Label(nextMonth));
    }

    private void RecomputePersonalSummary()
    {
        if (_auth.IsLoggedInInstructor || _auth.CurrentFencer is null)
        {
            PersonalTotalDue = 0;
            PersonalAllPaid = true;
            PersonalSummary = "";
            return;
        }

        var myId = _auth.CurrentFencer.Id;
        // AmountDue is post-credit, so summing it gives the right total even
        // when prior overpayments are still being drawn down.
        var total = Months
            .SelectMany(mv => mv.Dues)
            .Where(d => d.Fencer.Id == myId && !d.IsPaid)
            .Sum(d => d.AmountDue);

        PersonalTotalDue = total;
        PersonalAllPaid = total <= 0;
        PersonalSummary = PersonalAllPaid
            ? Translations.T("Finance_AllPaidUp")
            : string.Format(Translations.T("Finance_AmountDue"), total.ToString("N0"));
    }

    [RelayCommand]
    public async Task MarkPaidAsync(FencerDueRow row)
    {
        if (row is null || row.IsPaid || row.AmountDue <= 0) return;

        try
        {
            var month = Months.FirstOrDefault(mvm => mvm.Dues.Contains(row));
            if (month is null)
            {
                await _dialogs.ShowAsync(Translations.T("Finance_MarkPaidFailedTitle"),
                    Translations.T("Finance_MarkPaidFailedBody"));
                return;
            }

            var topUp = row.AmountDue;

            var p = new Payment
            {
                FencerId = row.Fencer.Id,
                Year = month.Year,
                Month = month.Month,
                Amount = topUp,
                PaidOn = DateTime.Now
            };
            await _sheets.MarkPaidAsync(p);

            row.ApplyTopUp(topUp);
            month.RaiseTotals();
            RecomputePersonalSummary();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[FinanceViewModel.MarkPaidAsync] {ex}");
            await _dialogs.ShowAsync(Translations.T("Finance_MarkPaidFailedTitle"), ex.Message);
        }
    }

    [RelayCommand]
    public async Task AddExpenseAsync(MonthFinanceVm month)
    {
        if (month is null) return;
        if (string.IsNullOrWhiteSpace(month.NewExpenseDescription) && month.NewExpenseAmount <= 0)
            return;

        var date = new DateTime(month.Year, month.Month,
            Math.Min(DateTime.Today.Day, DateTime.DaysInMonth(month.Year, month.Month)));

        var e = new Expense
        {
            Date = date,
            Category = month.NewExpenseCategory,
            Description = month.NewExpenseDescription,
            Amount = month.NewExpenseAmount
        };
        await _sheets.AddExpenseAsync(e);
        month.Expenses.Add(e);

        month.NewExpenseCategory = "";
        month.NewExpenseDescription = "";
        month.NewExpenseAmount = 0;
        month.IsAddingExpense = false;
        month.RaiseTotals();
    }

    [RelayCommand]
    public async Task AddIncomeAsync(MonthFinanceVm month)
    {
        if (month is null) return;
        if (string.IsNullOrWhiteSpace(month.NewIncomeDescription) && month.NewIncomeAmount <= 0)
            return;

        var date = new DateTime(month.Year, month.Month,
            Math.Min(DateTime.Today.Day, DateTime.DaysInMonth(month.Year, month.Month)));

        var i = new Income
        {
            Date = date,
            Category = month.NewIncomeCategory,
            Description = month.NewIncomeDescription,
            Amount = month.NewIncomeAmount
        };
        await _sheets.AddIncomeAsync(i);
        month.Incomes.Add(i);

        month.NewIncomeCategory = "";
        month.NewIncomeDescription = "";
        month.NewIncomeAmount = 0;
        month.IsAddingIncome = false;
        month.RaiseTotals();
    }

    /// <summary>
    /// Abandons any in-flight <see cref="LoadAsync"/>. Called when the page is
    /// disappearing so a manual refresh doesn't mutate the UI-bound collections
    /// after the CollectionView has been detached (crashes on Android when the
    /// RecyclerView has already been torn down).
    /// </summary>
    public void CancelLoad() => _loadCts?.Cancel();

    private readonly record struct PaymentOption(string Key, decimal Amount, string MenuText, string Kind);

    /// <summary>
    /// Populates <paramref name="row"/>.PaymentOptions with the tappable inline
    /// buttons shown when its card is expanded. Called by the row's expand
    /// toggle. Always appends a "Pay Custom Amount…" option that prompts for a
    /// free-form value.
    /// </summary>
    public Task BuildOptionsForRowAsync(FencerDueRow row)
    {
        row.PaymentOptions.Clear();

        var month = Months.FirstOrDefault(m => m.Dues.Contains(row));
        if (month is null) return Task.CompletedTask;

        if (IsLoggedInInstructor)
        {
            foreach (var opt in BuildPaymentOptions(row, month))
            {
                var amount = opt.Amount;
                row.PaymentOptions.Add(new PaymentOptionVm(
                    opt.MenuText,
                    () => RecordPaymentAsync(row, month, amount),
                    opt.Kind));
            }

            // "Pay Custom Amount" is always available for safety.
            row.PaymentOptions.Add(new PaymentOptionVm(
                Translations.T("Finance_PayCustomAmountEllipsis"),
                () => PromptCustomAmountAsync(row, month),
                "primary"));
        }

        if (CanSendPaymentRequest && row.Fencer.Id == _auth.CurrentFencer?.Id)
        {
            foreach (var opt in BuildPaymentOptions(row, month))
            {
                var amount = opt.Amount;
                var note = opt.MenuText;
                var label = IsLoggedInInstructor
                    ? string.Format(Translations.T("Finance_AskToAcceptColon"), opt.MenuText)
                    : opt.MenuText;
                row.PaymentOptions.Add(new PaymentOptionVm(
                    label,
                    () => SubmitPresetPaymentRequestAsync(row, month, amount, note),
                    opt.Kind));
            }

            row.PaymentOptions.Add(new PaymentOptionVm(
                Translations.T("Finance_AskCustomAmountEllipsis"),
                () => PromptCustomPaymentRequestAsync(row, month),
                "primary"));
        }

        return Task.CompletedTask;
    }

    private async Task PromptCustomAmountAsync(FencerDueRow row, MonthFinanceVm month)
    {
        var text = await _dialogs.PromptAsync(Translations.T("Finance_CustomAmountTitle"),
            string.Format(Translations.T("Finance_CustomAmountPrompt"), row.Fencer.DisplayName),
            Translations.T("Finance_Record"), Translations.T("Common_Cancel"));

        if (!decimal.TryParse(text, NumberStyles.Number, CultureInfo.CurrentCulture, out var amount) &&
            !decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out amount))
            return;
        // Zero is a no-op; negatives are allowed so an instructor can refund an
        // overpayment or correct a mistaken entry.
        if (amount == 0m) return;

        await RecordPaymentAsync(row, month, amount);
    }

    private List<PaymentOption> BuildPaymentOptions(FencerDueRow row, MonthFinanceVm month)
    {
        return PaymentOptionBuilder.Build(
                row.Fencer.IsStudent,
                row.AlreadyPaid,
                row.CreditIn,
                row.SessionsAttended,
                row.TotalCost,
                row.AmountDue,
                month.ActiveRules)
            .Select(o => new PaymentOption(o.Key, o.Amount, o.MenuText, o.Kind))
            .ToList();
    }

    private async Task RecordPaymentAsync(FencerDueRow row, MonthFinanceVm month, decimal amount)
    {
        if (amount == 0m) return;
        try
        {
            await _sheets.MarkPaidAsync(new Payment
            {
                FencerId = row.Fencer.Id,
                Year = month.Year,
                Month = month.Month,
                Amount = amount,
                PaidOn = DateTime.Now
            });

            await LoadAsync(showSpinner: true);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[FinanceViewModel.RecordPaymentAsync] {ex}");
            await _dialogs.ShowAsync(Translations.T("Finance_PaymentFailedTitle"), ex.Message);
        }
    }

    private async Task PromptCustomPaymentRequestAsync(FencerDueRow row, MonthFinanceVm month)
    {
        var text = await _dialogs.PromptAsync(Translations.T("Home_AskToAcceptPayment"),
            string.Format(Translations.T("Home_RequestAmountPrompt"), month.Title),
            Translations.T("Home_Send"), Translations.T("Common_Cancel"));

        if ((!decimal.TryParse(text, NumberStyles.Number, CultureInfo.CurrentCulture, out var amount) &&
             !decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out amount)) ||
            amount <= 0m)
            return;

        await SubmitPresetPaymentRequestAsync(row, month, amount, Translations.T("Finance_CustomAmountNote"));
    }

    public async Task SubmitPresetPaymentRequestAsync(FencerDueRow row, MonthFinanceVm month, decimal amount, string note)
    {
        if (row is null || amount <= 0) return;

        try
        {
            await _sheets.UpsertPaymentRequestAsync(new PaymentRequest
            {
                FencerId = row.Fencer.Id,
                Year = month.Year,
                Month = month.Month,
                Amount = amount,
                Note = note.Trim(),
                Status = PaymentRequestStatus.Pending,
                RequestedByFencerId = _auth.CurrentFencer!.Id,
                RequestedAtUtc = DateTime.UtcNow
            });
            _cache?.InvalidatePaymentRequests();
            await LoadAsync(showSpinner: true);
            await _dialogs.ShowAsync(Translations.T("Home_RequestSentTitle"),
                string.Format(Translations.T("Home_RequestSentBody"), amount.ToString("N0")));
        }
        catch (Exception ex)
        {
            await _dialogs.ShowAsync(Translations.T("Home_RequestFailedTitle"), ex.Message);
        }
    }

    [RelayCommand] private void BeginSendPaymentRequest() => IsSendingPaymentRequest = true;

    [RelayCommand]
    private void CancelSendPaymentRequest()
    {
        RequestAmountText = "";
        RequestNote = "";
        IsSendingPaymentRequest = false;
    }

    [RelayCommand]
    private async Task SubmitPaymentRequestAsync()
    {
        var me = _auth.CurrentFencer;
        if (me is null || _auth.IsGuest) return;

        if ((!decimal.TryParse(RequestAmountText, NumberStyles.Number, CultureInfo.CurrentCulture, out var amount) &&
             !decimal.TryParse(RequestAmountText, NumberStyles.Number, CultureInfo.InvariantCulture, out amount)) ||
            amount <= 0m)
        {
            await _dialogs.ShowAsync(Translations.T("Finance_InvalidAmountTitle"), Translations.T("Finance_InvalidAmountBody"));
            return;
        }

        var targetFencerId = IsLoggedInInstructor && SelectedRequestFencer is not null && !string.IsNullOrWhiteSpace(SelectedRequestFencer.Id)
            ? SelectedRequestFencer.Id
            : me.Id;

        try
        {
            await _sheets.UpsertPaymentRequestAsync(new PaymentRequest
            {
                FencerId = targetFencerId,
                Year = RequestYear,
                Month = RequestMonth,
                Amount = amount,
                Note = (RequestNote ?? "").Trim(),
                Status = PaymentRequestStatus.Pending,
                RequestedByFencerId = me.Id,
                RequestedAtUtc = DateTime.UtcNow
            });
            _cache?.InvalidatePaymentRequests();

            RequestAmountText = "";
            RequestNote = "";
            IsSendingPaymentRequest = false;
            await LoadAsync(showSpinner: true);
            await _dialogs.ShowAsync(Translations.T("Home_RequestSentTitle"),
                string.Format(Translations.T("Home_RequestSentBody"), amount.ToString("N0")));
        }
        catch (Exception ex)
        {
            await _dialogs.ShowAsync(Translations.T("Home_RequestFailedTitle"), ex.Message);
        }
    }

    [RelayCommand]
    private Task AcceptPaymentRequestAsync(PaymentRequestRow row) => ReviewPaymentRequestAsync(row, accept: true);

    [RelayCommand]
    private Task RejectPaymentRequestAsync(PaymentRequestRow row) => ReviewPaymentRequestAsync(row, accept: false);

    private async Task ReviewPaymentRequestAsync(PaymentRequestRow row, bool accept)
    {
        if (row is null || !IsLoggedInInstructor) return;
        var meId = _auth.CurrentFencer?.Id ?? "";

        try
        {
            _cache?.InvalidatePaymentRequests();
            var fresh = (await _sheets.GetPaymentRequestsAsync())
                .FirstOrDefault(r => r.Id == row.Request.Id);

            if (fresh is null || fresh.Status != PaymentRequestStatus.Pending)
            {
                await _dialogs.ShowAsync(Translations.T("Home_AlreadyHandledTitle"), Translations.T("Home_AlreadyHandledBody"));
                await LoadAsync(showSpinner: true);
                return;
            }

            if (accept)
            {
                await _sheets.MarkPaidAsync(new Payment
                {
                    FencerId = fresh.FencerId,
                    Year = fresh.Year,
                    Month = fresh.Month,
                    Amount = fresh.Amount,
                    PaidOn = DateTime.Now
                });
                fresh.Status = PaymentRequestStatus.Accepted;
            }
            else
            {
                fresh.Status = PaymentRequestStatus.Rejected;
            }

            fresh.ReviewedByInstructorId = meId;
            fresh.ReviewedAtUtc = DateTime.UtcNow;
            await _sheets.UpsertPaymentRequestAsync(fresh);
            _cache?.InvalidatePaymentRequests();

            await LoadAsync(showSpinner: true);
        }
        catch (Exception ex)
        {
            await _dialogs.ShowAsync(Translations.T("Home_ReviewFailedTitle"), ex.Message);
        }
    }
}