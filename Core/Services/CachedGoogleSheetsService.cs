using JustAnotherHemaClub.Models;

namespace JustAnotherHemaClub.Services;

/// <summary>
/// In-memory caching decorator over <see cref="IGoogleSheetsService"/>.
/// Reads return cached lists; writes hit the backend and patch the cache.
/// When <see cref="ServiceSwap"/> is active (test user mode), all calls
/// are delegated to the in-memory test data service instead.
/// </summary>
public sealed partial class CachedGoogleSheetsService : IGoogleSheetsService, ICacheControl
{
    private readonly GoogleSheetsService _inner;
    private readonly SemaphoreSlim _gate = new(1, 1);

    private List<Fencer>? _fencers;
    private List<TrainingSession>? _trainings;
    private List<Expense>? _expenses;
    private List<Income>? _incomes;
    private List<MonthNote>? _monthNotes;
    private List<Payment>? _payments;
    private List<IndividualLesson>? _individualLessons;
    private List<RecurringTrainingRule>? _recurringTrainings;
    private List<PriceRule>? _prices;
    private List<PaymentRequest>? _paymentRequests;
    private List<NewsItem>? _news;
    private List<string>? _deletedOccurrenceIds;
    private List<StudentStatusChange>? _studentStatusChanges;

    public CachedGoogleSheetsService(GoogleSheetsService inner) => _inner = inner;

    // ---------- Config ----------
    private int? _minSupportedAppVersion;
    private bool _minSupportedAppVersionLoaded;

    public async Task<int?> GetMinSupportedAppVersionAsync()
    {
        if (ServiceSwap.IsActive) return await ServiceSwap.CurrentSheets!.GetMinSupportedAppVersionAsync();
        if (_minSupportedAppVersionLoaded) return _minSupportedAppVersion;
        await _gate.WaitAsync();
        try
        {
            if (!_minSupportedAppVersionLoaded)
            {
                _minSupportedAppVersion = await _inner.GetMinSupportedAppVersionAsync();
                _minSupportedAppVersionLoaded = true;
            }
            return _minSupportedAppVersion;
        }
        finally { _gate.Release(); }
    }

    // ---------- Fencers ----------
    public async Task<List<Fencer>> GetFencersAsync()
    {
        if (ServiceSwap.IsActive) return await ServiceSwap.CurrentSheets!.GetFencersAsync();
        if (_fencers is not null) return Clone(_fencers);
        await _gate.WaitAsync();
        try
        {
            _fencers ??= await _inner.GetFencersAsync();
            return Clone(_fencers);
        }
        finally { _gate.Release(); }
    }

    public async Task AddFencerAsync(Fencer fencer)
    {
        if (ServiceSwap.IsActive) { await ServiceSwap.CurrentSheets!.AddFencerAsync(fencer); return; }
        await _inner.AddFencerAsync(fencer);
        _fencers?.Add(fencer);
    }

    public async Task UpsertFencerAsync(Fencer fencer)
    {
        if (ServiceSwap.IsActive) { await ServiceSwap.CurrentSheets!.UpsertFencerAsync(fencer); return; }
        await _inner.UpsertFencerAsync(fencer);
        if (_fencers is not null)
        {
            var idx = _fencers.FindIndex(f => f.Id == fencer.Id);
            if (idx >= 0) _fencers[idx] = fencer;
            else _fencers.Add(fencer);
        }
    }

    // ---------- Trainings ----------
    public async Task<List<TrainingSession>> GetTrainingsAsync()
    {
        if (ServiceSwap.IsActive) return await ServiceSwap.CurrentSheets!.GetTrainingsAsync();
        if (_trainings is not null) return Clone(_trainings);
        await _gate.WaitAsync();
        try
        {
            _trainings ??= await _inner.GetTrainingsAsync();
            return Clone(_trainings);
        }
        finally { _gate.Release(); }
    }

    public async Task UpsertTrainingAsync(TrainingSession training)
    {
        if (ServiceSwap.IsActive) { await ServiceSwap.CurrentSheets!.UpsertTrainingAsync(training); return; }
        await _inner.UpsertTrainingAsync(training);
        if (_trainings is not null)
        {
            var idx = _trainings.FindIndex(t => t.Id == training.Id);
            if (idx >= 0) _trainings[idx] = training;
            else _trainings.Add(training);
        }
    }

    public async Task DeleteTrainingAsync(string trainingId)
    {
        if (ServiceSwap.IsActive) { await ServiceSwap.CurrentSheets!.DeleteTrainingAsync(trainingId); return; }
        await _inner.DeleteTrainingAsync(trainingId);
        _trainings?.RemoveAll(t => t.Id == trainingId);
        // The inner service may have just recorded a tombstone for this id
        // (see GoogleSheetsService.DeleteTrainingAsync) — drop the cached
        // tombstone list so the next materialization pass re-reads it.
        _deletedOccurrenceIds = null;
    }

    // ---------- Payments ----------
    public async Task<List<Payment>> GetAllPaymentsAsync()
    {
        if (ServiceSwap.IsActive) return await ServiceSwap.CurrentSheets!.GetAllPaymentsAsync();
        if (_payments is not null) return Clone(_payments);

        await _gate.WaitAsync();
        try
        {
            _payments ??= await _inner.GetAllPaymentsAsync();
            return Clone(_payments);
        }
        finally { _gate.Release(); }
    }

    public async Task<List<Payment>> GetPaymentsAsync(int year, int month)
    {
        if (ServiceSwap.IsActive) return await ServiceSwap.CurrentSheets!.GetPaymentsAsync(year, month);
        var all = await GetAllPaymentsAsync();
        return all.Where(p => p.Year == year && p.Month == month).ToList();
    }

    public async Task MarkPaidAsync(Payment payment)
    {
        if (ServiceSwap.IsActive) { await ServiceSwap.CurrentSheets!.MarkPaidAsync(payment); return; }
        await _inner.MarkPaidAsync(payment);
        _payments?.Add(payment);
    }

    // ---------- Expenses ----------
    public async Task<List<Expense>> GetExpensesAsync(DateTime from, DateTime to)
    {
        if (ServiceSwap.IsActive) return await ServiceSwap.CurrentSheets!.GetExpensesAsync(from, to);
        if (_expenses is null)
        {
            await _gate.WaitAsync();
            try
            {
                _expenses ??= await _inner.GetExpensesAsync(DateTime.MinValue.AddYears(1),
                                                            DateTime.MaxValue.AddYears(-1));
            }
            finally { _gate.Release(); }
        }
        return _expenses.Where(e => e.Date >= from && e.Date <= to).ToList();
    }

    public async Task AddExpenseAsync(Expense expense)
    {
        if (ServiceSwap.IsActive) { await ServiceSwap.CurrentSheets!.AddExpenseAsync(expense); return; }
        await _inner.AddExpenseAsync(expense);
        _expenses?.Add(expense);
    }

    // ---------- Incomes (one-off, non-dues income) ----------
    public async Task<List<Income>> GetIncomesAsync(DateTime from, DateTime to)
    {
        if (ServiceSwap.IsActive) return await ServiceSwap.CurrentSheets!.GetIncomesAsync(from, to);
        if (_incomes is null)
        {
            await _gate.WaitAsync();
            try
            {
                _incomes ??= await _inner.GetIncomesAsync(DateTime.MinValue.AddYears(1),
                                                          DateTime.MaxValue.AddYears(-1));
            }
            finally { _gate.Release(); }
        }
        return _incomes.Where(i => i.Date >= from && i.Date <= to).ToList();
    }

    public async Task AddIncomeAsync(Income income)
    {
        if (ServiceSwap.IsActive) { await ServiceSwap.CurrentSheets!.AddIncomeAsync(income); return; }
        await _inner.AddIncomeAsync(income);
        _incomes?.Add(income);
    }

    // ---------- Month notes ----------
    public async Task<List<MonthNote>> GetMonthNotesAsync()
    {
        if (ServiceSwap.IsActive) return await ServiceSwap.CurrentSheets!.GetMonthNotesAsync();
        if (_monthNotes is not null) return Clone(_monthNotes);
        await _gate.WaitAsync();
        try
        {
            _monthNotes ??= await _inner.GetMonthNotesAsync();
            return Clone(_monthNotes);
        }
        finally { _gate.Release(); }
    }

    public async Task UpsertMonthNoteAsync(MonthNote note)
    {
        if (ServiceSwap.IsActive) { await ServiceSwap.CurrentSheets!.UpsertMonthNoteAsync(note); return; }
        await _inner.UpsertMonthNoteAsync(note);
        _monthNotes?.Add(note);
    }

    // ---------- Individual lessons ----------
    public async Task<List<IndividualLesson>> GetIndividualLessonsAsync()
    {
        if (ServiceSwap.IsActive) return await ServiceSwap.CurrentSheets!.GetIndividualLessonsAsync();
        if (_individualLessons is not null) return Clone(_individualLessons);
        await _gate.WaitAsync();
        try
        {
            _individualLessons ??= await _inner.GetIndividualLessonsAsync();
            return Clone(_individualLessons);
        }
        finally { _gate.Release(); }
    }

    public async Task UpsertIndividualLessonAsync(IndividualLesson lesson)
    {
        if (ServiceSwap.IsActive) { await ServiceSwap.CurrentSheets!.UpsertIndividualLessonAsync(lesson); return; }
        await _inner.UpsertIndividualLessonAsync(lesson);
        if (_individualLessons is not null)
        {
            var idx = _individualLessons.FindIndex(l => l.Id == lesson.Id);
            if (idx >= 0) _individualLessons[idx] = lesson;
            else _individualLessons.Add(lesson);
        }
    }

    // ---------- Recurring trainings ----------
    public async Task<List<RecurringTrainingRule>> GetRecurringTrainingsAsync()
    {
        if (ServiceSwap.IsActive) return await ServiceSwap.CurrentSheets!.GetRecurringTrainingsAsync();
        if (_recurringTrainings is not null) return Clone(_recurringTrainings);
        await _gate.WaitAsync();
        try
        {
            _recurringTrainings ??= await _inner.GetRecurringTrainingsAsync();
            return Clone(_recurringTrainings);
        }
        finally { _gate.Release(); }
    }

    public async Task UpsertRecurringTrainingAsync(RecurringTrainingRule rule)
    {
        if (ServiceSwap.IsActive) { await ServiceSwap.CurrentSheets!.UpsertRecurringTrainingAsync(rule); return; }
        await _inner.UpsertRecurringTrainingAsync(rule);
        if (_recurringTrainings is not null)
        {
            var idx = _recurringTrainings.FindIndex(r => r.Id == rule.Id);
            if (idx >= 0) _recurringTrainings[idx] = rule;
            else _recurringTrainings.Add(rule);
        }
    }

    public async Task DeleteRecurringTrainingAsync(String ruleId)
    {
        if (ServiceSwap.IsActive) { await ServiceSwap.CurrentSheets!.DeleteRecurringTrainingAsync(ruleId); return; }
        await _inner.DeleteRecurringTrainingAsync(ruleId);
        _recurringTrainings?.RemoveAll(r => r.Id == ruleId);
    }

    // ---------- Price rules ----------
    public async Task<List<PriceRule>> GetPriceRulesAsync()
    {
        if (ServiceSwap.IsActive) return await ServiceSwap.CurrentSheets!.GetPriceRulesAsync();
        if (_prices is not null) return Clone(_prices);
        await _gate.WaitAsync();
        try
        {
            _prices ??= await _inner.GetPriceRulesAsync();
            return Clone(_prices);
        }
        finally { _gate.Release(); }
    }

    public async Task UpsertPriceRuleAsync(PriceRule rule)
    {
        if (ServiceSwap.IsActive) { await ServiceSwap.CurrentSheets!.UpsertPriceRuleAsync(rule); return; }
        await _inner.UpsertPriceRuleAsync(rule);
        if (_prices is not null)
        {
            var idx = _prices.FindIndex(r => r.Id == rule.Id);
            if (idx >= 0) _prices[idx] = rule;
            else _prices.Add(rule);
        }
    }

    public async Task DeletePriceRuleAsync(String ruleId)
    {
        if (ServiceSwap.IsActive) { await ServiceSwap.CurrentSheets!.DeletePriceRuleAsync(ruleId); return; }
        await _inner.DeletePriceRuleAsync(ruleId);
        _prices?.RemoveAll(r => r.Id == ruleId);
    }

    // ---------- Student status changes ----------
    public async Task<List<StudentStatusChange>> GetStudentStatusChangesAsync()
    {
        if (ServiceSwap.IsActive) return await ServiceSwap.CurrentSheets!.GetStudentStatusChangesAsync();
        if (_studentStatusChanges is not null) return Clone(_studentStatusChanges);
        await _gate.WaitAsync();
        try
        {
            _studentStatusChanges ??= await _inner.GetStudentStatusChangesAsync();
            return Clone(_studentStatusChanges);
        }
        finally { _gate.Release(); }
    }

    public async Task UpsertStudentStatusChangeAsync(StudentStatusChange change)
    {
        if (ServiceSwap.IsActive) { await ServiceSwap.CurrentSheets!.UpsertStudentStatusChangeAsync(change); return; }
        await _inner.UpsertStudentStatusChangeAsync(change);
        if (_studentStatusChanges is not null)
        {
            var idx = _studentStatusChanges.FindIndex(c => c.Id == change.Id);
            if (idx >= 0) _studentStatusChanges[idx] = change;
            else _studentStatusChanges.Add(change);
        }
    }

    // ---------- News ----------
    public async Task<List<NewsItem>> GetNewsAsync()
    {
        if (ServiceSwap.IsActive) return await ServiceSwap.CurrentSheets!.GetNewsAsync();
        if (_news is not null) return Clone(_news);
        await _gate.WaitAsync();
        try
        {
            _news ??= await _inner.GetNewsAsync();
            return Clone(_news);
        }
        finally { _gate.Release(); }
    }

    public async Task AddNewsAsync(NewsItem news)
    {
        if (ServiceSwap.IsActive) { await ServiceSwap.CurrentSheets!.AddNewsAsync(news); return; }
        await _inner.AddNewsAsync(news);
        _news?.Add(news);
    }

    public async Task UpsertNewsAsync(NewsItem news)
    {
        if (ServiceSwap.IsActive) { await ServiceSwap.CurrentSheets!.UpsertNewsAsync(news); return; }
        await _inner.UpsertNewsAsync(news);
        if (_news is not null)
        {
            var idx = _news.FindIndex(n => n.Id == news.Id);
            if (idx >= 0) _news[idx] = news;
            else _news.Add(news);
        }
    }

    public async Task DeleteNewsAsync(string newsId)
    {
        if (ServiceSwap.IsActive) { await ServiceSwap.CurrentSheets!.DeleteNewsAsync(newsId); return; }
        await _inner.DeleteNewsAsync(newsId);
        _news?.RemoveAll(n => n.Id == newsId);
    }

    // ---------- Deleted recurring-training occurrences (tombstones) ----------
    public async Task<List<string>> GetDeletedOccurrenceIdsAsync()
    {
        if (ServiceSwap.IsActive) return await ServiceSwap.CurrentSheets!.GetDeletedOccurrenceIdsAsync();
        if (_deletedOccurrenceIds is not null) return new List<string>(_deletedOccurrenceIds);
        await _gate.WaitAsync();
        try
        {
            _deletedOccurrenceIds ??= await _inner.GetDeletedOccurrenceIdsAsync();
            return new List<string>(_deletedOccurrenceIds);
        }
        finally { _gate.Release(); }
    }

    public async Task AddDeletedOccurrenceAsync(string occurrenceId)
    {
        if (ServiceSwap.IsActive) { await ServiceSwap.CurrentSheets!.AddDeletedOccurrenceAsync(occurrenceId); return; }
        await _inner.AddDeletedOccurrenceAsync(occurrenceId);
        _deletedOccurrenceIds?.Add(occurrenceId);
    }

    // ---------- Payment Requests ----------
    public async Task<List<PaymentRequest>> GetPaymentRequestsAsync()
    {
        if (ServiceSwap.IsActive) return await ServiceSwap.CurrentSheets!.GetPaymentRequestsAsync();
        if (_paymentRequests is not null) return Clone(_paymentRequests);
        await _gate.WaitAsync();
        try
        {
            _paymentRequests ??= await _inner.GetPaymentRequestsAsync();
            return Clone(_paymentRequests);
        }
        finally { _gate.Release(); }
    }

    public async Task UpsertPaymentRequestAsync(PaymentRequest request)
    {
        if (ServiceSwap.IsActive) { await ServiceSwap.CurrentSheets!.UpsertPaymentRequestAsync(request); return; }
        await _inner.UpsertPaymentRequestAsync(request);
        if (_paymentRequests is not null)
        {
            var idx = _paymentRequests.FindIndex(r => r.Id == request.Id);
            if (idx >= 0) _paymentRequests[idx] = request;
            else _paymentRequests.Add(request);
        }
    }

    // ---------- ICacheControl ----------
    public async Task WarmAsync()
    {
        if (ServiceSwap.IsActive) return; // test mode has everything in memory already
        InvalidateAll();
        var fencers = _inner.GetFencersAsync();
        var trainings = _inner.GetTrainingsAsync();
        var expenses = _inner.GetExpensesAsync(DateTime.MinValue.AddYears(1),
                                               DateTime.MaxValue.AddYears(-1));
        var incomes = _inner.GetIncomesAsync(DateTime.MinValue.AddYears(1),
                                             DateTime.MaxValue.AddYears(-1));
        var notes = _inner.GetMonthNotesAsync();
        var allPayments = _inner.GetAllPaymentsAsync();
        var prices = _inner.GetPriceRulesAsync();
        var statusChanges = _inner.GetStudentStatusChangesAsync();

        await Task.WhenAll(fencers, trainings, expenses, incomes, notes, allPayments, prices, statusChanges);

        _fencers = fencers.Result;
        _trainings = trainings.Result;
        _expenses = expenses.Result;
        _incomes = incomes.Result;
        _monthNotes = notes.Result;
        _payments = allPayments.Result;
        _prices = prices.Result;
        _studentStatusChanges = statusChanges.Result;
    }

    /// <summary>
    /// Background prefetch that only fetches datasets not already cached. Unlike
    /// <see cref="WarmAsync"/> it never invalidates, so calling it while the user
    /// is idle on the home page is safe and won't discard freshly-warmed slices.
    /// Primarily fills the datasets WarmAsync skips (tournament headers, individual
    /// lessons, recurring trainings) plus any others still empty after login.
    /// </summary>
    public async Task PrefetchAsync()
    {
        if (ServiceSwap.IsActive) return; // test mode is fully in-memory already

        var tasks = new List<Task>();

        // Datasets that WarmAsync does NOT cover — these are cold on first
        // navigation to the Tournaments / Trainings pages.
        if (_tournamentHeaders is null)
            tasks.Add(FillTournamentHeadersAsync());
        if (_individualLessons is null)
            tasks.Add(FillIndividualLessonsAsync());
        if (_recurringTrainings is null)
            tasks.Add(FillRecurringTrainingsAsync());

        // Defensive: fill anything WarmAsync would have covered but that is still
        // empty (e.g. login ran before connectivity was available).
        if (_fencers is null)  tasks.Add(FillFencersAsync());
        if (_trainings is null) tasks.Add(FillTrainingsAsync());
        if (_prices is null)   tasks.Add(FillPricesAsync());
        if (_payments is null) tasks.Add(FillPaymentsAsync());
        if (_studentStatusChanges is null) tasks.Add(FillStudentStatusChangesAsync());

        if (tasks.Count > 0)
            await Task.WhenAll(tasks);
    }

    private async Task FillTournamentHeadersAsync()
    {
        var data = await _inner.GetTournamentHeadersAsync();
        await _gate.WaitAsync();
        try { _tournamentHeaders ??= data; }
        finally { _gate.Release(); }
    }

    private async Task FillIndividualLessonsAsync()
    {
        var data = await _inner.GetIndividualLessonsAsync();
        await _gate.WaitAsync();
        try { _individualLessons ??= data; }
        finally { _gate.Release(); }
    }

    private async Task FillRecurringTrainingsAsync()
    {
        var data = await _inner.GetRecurringTrainingsAsync();
        await _gate.WaitAsync();
        try { _recurringTrainings ??= data; }
        finally { _gate.Release(); }
    }

    private async Task FillFencersAsync()
    {
        var data = await _inner.GetFencersAsync();
        await _gate.WaitAsync();
        try { _fencers ??= data; }
        finally { _gate.Release(); }
    }

    private async Task FillTrainingsAsync()
    {
        var data = await _inner.GetTrainingsAsync();
        await _gate.WaitAsync();
        try { _trainings ??= data; }
        finally { _gate.Release(); }
    }

    private async Task FillPricesAsync()
    {
        var data = await _inner.GetPriceRulesAsync();
        await _gate.WaitAsync();
        try { _prices ??= data; }
        finally { _gate.Release(); }
    }

    private async Task FillPaymentsAsync()
    {
        var data = await _inner.GetAllPaymentsAsync();
        await _gate.WaitAsync();
        try { _payments ??= data; }
        finally { _gate.Release(); }
    }

    private async Task FillStudentStatusChangesAsync()
    {
        var data = await _inner.GetStudentStatusChangesAsync();
        await _gate.WaitAsync();
        try { _studentStatusChanges ??= data; }
        finally { _gate.Release(); }
    }

    public void InvalidateAll()
    {
        _fencers = null;
        _trainings = null;
        _expenses = null;
        _incomes = null;
        _monthNotes = null;
        _payments = null;
        _individualLessons = null;
        _recurringTrainings = null;
        _prices = null;
        _paymentRequests = null;
        _news = null;
        _deletedOccurrenceIds = null;
        _studentStatusChanges = null;
    }

    public void InvalidateFencers() => _fencers = null;
    public void InvalidateTrainings() => _trainings = null;
    public void InvalidateExpenses() => _expenses = null;
    public void InvalidateIncomes() => _incomes = null;
    public void InvalidateMonthNotes() => _monthNotes = null;
    public void InvalidateIndividualLessons() => _individualLessons = null;
    public void InvalidateRecurringTrainings() => _recurringTrainings = null;
    public void InvalidatePrices() => _prices = null;
    public void InvalidatePaymentRequests() => _paymentRequests = null;
    public void InvalidateNews() => _news = null;
    public void InvalidateStudentStatusChanges() => _studentStatusChanges = null;

    public void InvalidatePayments(int? year = null, int? month = null) => _payments = null;

    // Defensive copies so callers can mutate what they get back without
    // corrupting the shared cache.
    private static List<T> Clone<T>(List<T> source) => new List<T>(source);
}