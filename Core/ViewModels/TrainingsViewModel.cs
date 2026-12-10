using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JustAnotherHemaClub.Models;
using JustAnotherHemaClub.Services;

namespace JustAnotherHemaClub.ViewModels;

public partial class TrainingsViewModel : ObservableObject
{
    private readonly IGoogleSheetsService _sheets;
    private readonly AuthService _auth;
    private readonly IDialogService _dialogs;

    // Cancels any in-flight LoadAsync when the user navigates away mid-refresh.
    private CancellationTokenSource? _loadCts;

    public ObservableCollection<Fencer> AllFencers { get; } = new();

    // Attendee toggles for the "New training" form
    public ObservableCollection<FencerToggle> NewTrainingAttendees { get; } = new();
    public ObservableCollection<FencerToggle> FilteredAttendees { get; } = new();

    [ObservableProperty] private DateTime trainingDate = DateTime.Today;
    [ObservableProperty] private TimeSpan trainingTime = new(18, 0, 0);
    [ObservableProperty] private TimeSpan trainingEndTime = new(20, 0, 0);
    [ObservableProperty] private string topic = "";
    [ObservableProperty] private string attendeeFilter = "";
    [ObservableProperty] private bool isLoading;

    // --- Recurring training options for the "New training" form ---
    [ObservableProperty] private bool isRecurring;
    [ObservableProperty] private TimeSpan recurringTime = new(18, 0, 0);
    [ObservableProperty] private TimeSpan recurringEndTime = new(20, 0, 0);

    /// <summary>
    /// The form's weekday is derived from the picked TrainingDate, so instructors
    /// pick "the first session on this date" and from then on it repeats weekly.
    /// </summary>
    public DayOfWeek RecurringDayOfWeek => TrainingDate.DayOfWeek;
    public string RecurringSummary =>
        IsRecurring
            ? string.Format(Translations.T("Trainings_RepeatsEvery"),
                WeeklyRuleRow.FullDayName(RecurringDayOfWeek),
                RecurringTime.ToString(@"hh\:mm"),
                RecurringEndTime.ToString(@"hh\:mm"),
                TrainingDate.ToString("yyyy-MM-dd"))
            : "";

    public int SelectedCount => NewTrainingAttendees.Count(t => t.IsAttending);
    public string SelectedCountLabel =>
        string.Format(Translations.T("Trainings_SelectedCount"), SelectedCount, NewTrainingAttendees.Count);

    public ObservableCollection<PastMonthVm> Months { get; } = new();

    public bool IsLoggedInInstructor => _auth.IsLoggedInInstructor;
    public bool IsLoggedInRegularFencer => _auth.IsLoggedInFencer && !_auth.IsLoggedInInstructor;

    /// <summary>
    /// Fencers an instructor can filter the trainings list by. The first entry is
    /// a null-id "All fencers" sentinel. Members never see the picker.
    /// </summary>
    public ObservableCollection<FencerFilterOption> FencerFilterOptions { get; } = new();

    public bool ShowFencerFilter => _auth.IsLoggedInInstructor && FencerFilterOptions.Count > 1;

    [ObservableProperty] private FencerFilterOption? selectedFencerFilter;

    partial void OnSelectedFencerFilterChanged(FencerFilterOption? value)
        => ApplyFencerFilter(value?.Id);

    /// <summary>Applies the current fencer filter to every month's trainings list.</summary>
    private void ApplyFencerFilter(string? fencerId)
    {
        foreach (var month in Months)
            month.ApplyFencerFilter(fencerId);
    }

    public TrainingsViewModel(IGoogleSheetsService sheets, AuthService auth, IDialogService dialogs)
    {
        _sheets = sheets;
        _auth = auth;
        _dialogs = dialogs;
    }

    /// <summary>
    /// Abandons any in-flight <see cref="LoadAsync"/> so navigating away mid-load
    /// doesn't mutate the UI-bound collections after the CollectionView has been
    /// detached (crashes on Android when the RecyclerView has been torn down).
    /// </summary>
    public void CancelLoad() => _loadCts?.Cancel();

    [RelayCommand]
    public async Task LoadAsync(bool showSpinner = false)
    {
        _loadCts?.Cancel();
        _loadCts = new CancellationTokenSource();
        var ct = _loadCts.Token;

        if (showSpinner) IsLoading = true;
        try
        {
            // 3 reads in parallel instead of one-after-another.
            var fencersTask   = _sheets.GetFencersAsync();
            var trainingsTask = _sheets.GetTrainingsAsync();
            var notesTask     = _sheets.GetMonthNotesAsync();
            await Task.WhenAll(fencersTask, trainingsTask, notesTask);

            ct.ThrowIfCancellationRequested();

            // Fencers first so attendee toggles can rebuild against the new list.
            AllFencers.Clear();
            foreach (var f in fencersTask.Result) AllFencers.Add(f);
            RebuildAttendeeToggles();

            var trainings = trainingsTask.Result;
            var notes     = notesTask.Result;
            var myId      = _auth.CurrentFencer?.Id;

            // Snapshot the fencer list as a plain List so the month tree can be
            // built OFF the UI thread (EditableTrainingRow only reads it, it does
            // not retain the ObservableCollection). Building potentially many
            // months × trainings × per-fencer toggles on the dispatcher is what
            // made the first load lag — move it to a background thread and only
            // publish the finished Months collection back on the UI thread.
            var fencerSnapshot = fencersTask.Result.ToList();

            var built = await Task.Run(() =>
            {
                var noteByMonth = notes
                    .GroupBy(n => (n.Year, n.Month))
                    .ToDictionary(g => g.Key, g => g.Last().Note);

                var list = new List<PastMonthVm>();
                var grouped = trainings
                    .GroupBy(s => (s.Date.Year, s.Date.Month))
                    .OrderByDescending(g => g.Key.Year).ThenByDescending(g => g.Key.Month);

                foreach (var g in grouped)
                {
                    var mvm = new PastMonthVm(g.Key.Year, g.Key.Month);
                    if (noteByMonth.TryGetValue(g.Key, out var n)) mvm.Note = n;
                    mvm.IsNoteDirty = false;
                    foreach (var t in g.OrderByDescending(s => s.Date))
                    {
                        var etr = new EditableTrainingRow(t, fencerSnapshot, myId)
                        {
                            AttendAction = AttendTrainingAsync,
                            SaveAction   = SaveTrainingEditAsync,
                            DeleteAction = DeleteTrainingAsync
                        };
                        mvm.AddTraining(etr);
                    }
                    list.Add(mvm);
                }
                return list;
            }, ct);

            // The page may have been navigated away from while we built the tree.
            ct.ThrowIfCancellationRequested();

            // ----- UI-thread publish -----
            Months.Clear();
            foreach (var mv in built) Months.Add(mv);

            // Instructor-only: rebuild the fencer-filter picker from the fencers
            // that actually attended any session in the loaded months (so empty
            // names/ghosts don't clutter it), keeping the current selection if
            // still valid. Members never see it.
            if (_auth.IsLoggedInInstructor)
            {
                var previousId = SelectedFencerFilter?.Id;

                var seen = new HashSet<string>(StringComparer.Ordinal);
                var options = new List<FencerFilterOption>();
                foreach (var mv in built)
                    foreach (var row in mv.AllTrainings)
                        foreach (var id in row.Training.AttendeeFencerIds)
                            if (!string.IsNullOrWhiteSpace(id) && seen.Add(id))
                            {
                                var f = AllFencers.FirstOrDefault(x => x.Id == id);
                                options.Add(new FencerFilterOption(id, f?.DisplayName ?? Fencer.DeletedPlaceholder));
                            }

                var orderedOptions = options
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
        }
        catch (OperationCanceledException)
        {
            // Expected when the user navigates away mid-load — abandon quietly.
        }
        finally { if (showSpinner) IsLoading = false; }
    }

    /// <summary>
    /// Pre-checks the given fencer IDs in the "New training" form
    /// (e.g. when navigating from another page).
    /// </summary>
    public void PreselectAttendees(IEnumerable<string> fencerIds)
    {
        var set = new HashSet<string>(fencerIds);
        foreach (var t in NewTrainingAttendees)
            t.IsAttending = set.Contains(t.Fencer.Id);
        RaiseSelectedCountChanged();
    }

    private void RebuildAttendeeToggles()
    {
        foreach (var t in NewTrainingAttendees)
            t.PropertyChanged -= OnToggleChanged;

        NewTrainingAttendees.Clear();
        foreach (var f in AllFencers.Where(f => f.Active).OrderBy(f => f.Name))
        {
            var t = new FencerToggle(f, false);
            t.PropertyChanged += OnToggleChanged;
            NewTrainingAttendees.Add(t);
        }

        ApplyFilter();
        RaiseSelectedCountChanged();
    }

    private void OnToggleChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(FencerToggle.IsAttending))
            RaiseSelectedCountChanged();
    }

    private void RaiseSelectedCountChanged()
    {
        OnPropertyChanged(nameof(SelectedCount));
        OnPropertyChanged(nameof(SelectedCountLabel));
    }

    partial void OnAttendeeFilterChanged(string value) => ApplyFilter();

    private void ApplyFilter()
    {
        FilteredAttendees.Clear();
        var q = (AttendeeFilter ?? "").Trim();
        IEnumerable<FencerToggle> src = NewTrainingAttendees;
        if (q.Length > 0)
            src = src.Where(t =>
                (t.Fencer.Name ?? "").Contains(q, StringComparison.OrdinalIgnoreCase) ||
                (t.Fencer.Username ?? "").Contains(q, StringComparison.OrdinalIgnoreCase));

        foreach (var t in src) FilteredAttendees.Add(t);
    }

    [RelayCommand]
    private void SelectAllVisibleAttendees()
    {
        foreach (var t in FilteredAttendees) t.IsAttending = true;
    }

    [RelayCommand]
    private void ClearAttendees()
    {
        foreach (var t in NewTrainingAttendees) t.IsAttending = false;
    }

    [RelayCommand]
    public async Task SaveTrainingAsync()
    {
        var startDate = TrainingDate.Date + TrainingTime;
        var endDate   = TrainingDate.Date + TrainingEndTime;

        var t = new TrainingSession
        {
            Date    = startDate,
            EndDate = endDate,
            Topic   = Topic,
            AttendeeFencerIds = NewTrainingAttendees
                .Where(x => x.IsAttending)
                .Select(x => x.Fencer.Id)
                .ToList()
        };
        await _sheets.UpsertTrainingAsync(t);

        if (IsRecurring)
        {
            try
            {
                var rule = new RecurringTrainingRule
                {
                    Id                 = Guid.NewGuid().ToString("N"),
                    DayOfWeek          = TrainingDate.DayOfWeek,
                    TimeOfDay          = RecurringTime,
                    EndTimeOfDay       = RecurringEndTime,
                    Topic              = Topic,
                    StartDate          = TrainingDate.Date.AddDays(7),
                    CreatedByFencerId  = _auth.CurrentFencer?.Id ?? ""
                };
                await _sheets.UpsertRecurringTrainingAsync(rule);
            }
            catch (Exception ex)
            {
                await _dialogs.ShowAsync(
                    Translations.T("Trainings_RecurringNotSavedTitle"),
                    string.Format(Translations.T("Trainings_RecurringNotSavedBody"), ex.Message));
            }
        }

        await LoadAsync(showSpinner: false);

        Topic = "";
        AttendeeFilter = "";
        IsRecurring = false;
    }

    [RelayCommand]
    public async Task SaveTrainingEditAsync(EditableTrainingRow row)
    {
        if (row is null || !row.IsDirty) return;
        var updated = row.ToUpdatedTraining();
        await _sheets.UpsertTrainingAsync(updated);
        row.IsDirty = false;
        row.IsExpanded = false;
    }

    [RelayCommand]
    public async Task SaveMonthNoteAsync(PastMonthVm month)
    {
        if (month is null || !month.IsNoteDirty) return;
        await _sheets.UpsertMonthNoteAsync(new MonthNote
        {
            Year = month.Year,
            Month = month.Month,
            Note = month.Note ?? ""
        });
        month.IsNoteDirty = false;
    }

    [RelayCommand]
    public async Task AttendTrainingAsync(EditableTrainingRow row)
    {
        if (row is null) return;
        var me = _auth.CurrentFencer;
        if (me is null) return;

        // Already attending (per the live UI state)? Nothing to do.
        if (row.CurrentUserAttending) return;

        // Ensure the underlying attendee list contains the current user. It may
        // already be present if it was unticked-but-not-yet-saved in the list,
        // so guard the Add to avoid duplicates.
        if (!row.Training.AttendeeFencerIds.Contains(me.Id))
            row.Training.AttendeeFencerIds.Add(me.Id);

        // Keep the instructor's attendee-toggle in sync so the visible fencer
        // list reflects it and a later Save (which rebuilds AttendeeFencerIds
        // from the toggles) doesn't silently drop the self-attendance.
        var myToggle = row.Fencers.FirstOrDefault(t => t.Fencer.Id == me.Id);

        var wasDirty = row.IsDirty;

        try
        {
            await _sheets.UpsertTrainingAsync(row.Training);
            if (myToggle is not null) myToggle.IsAttending = true;
            row.CurrentUserAttending = true;
            row.IsDirty = wasDirty; // never become dirty just from self-attending
        }
        catch
        {
            row.Training.AttendeeFencerIds.Remove(me.Id);
            throw;
        }
    }

    [RelayCommand]
    public async Task DeleteTrainingAsync(EditableTrainingRow row)
    {
        if (row is null || !_auth.IsLoggedInInstructor) return;

        await _sheets.DeleteTrainingAsync(row.Training.Id);

        // Remove from the in-memory month groups so the UI updates without a full reload.
        foreach (var month in Months)
        {
            if (month.RemoveTraining(row)) break;
        }
    }
}