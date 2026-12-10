using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JustAnotherHemaClub.Models;
using JustAnotherHemaClub.Services;

namespace JustAnotherHemaClub.ViewModels;

public partial class WeeklyRuleRow : ObservableObject
{
    public RecurringTrainingRule Rule { get; }

    [ObservableProperty] private string topic;
    [ObservableProperty] private TimeSpan timeOfDay;
    [ObservableProperty] private TimeSpan endTimeOfDay;
    [ObservableProperty] private DateTime startDate;
    [ObservableProperty] private bool hasEndDate;
    [ObservableProperty] private DateTime endDate;
    [ObservableProperty] private bool isDirty;

    // Compact-by-default header; expand to edit / read details.
    [ObservableProperty] private bool isExpanded;
    public string ExpandGlyph => IsExpanded ? "▾" : "▸";

    public string DayName => FullDayName(Rule.DayOfWeek);

    public static string FullDayName(DayOfWeek day)
    {
        var culture = Translations.CurrentLanguage == AppLanguage.Hungarian
            ? new System.Globalization.CultureInfo("hu-HU")
            : System.Globalization.CultureInfo.InvariantCulture;
        return culture.DateTimeFormat.GetDayName(day);
    }

    public string Summary =>
        string.Format(Translations.T("Trainings_EveryDayTime"), DayName, TimeOfDay.ToString(@"hh\:mm"), EndTimeOfDay.ToString(@"hh\:mm")) +
        (HasEndDate ? " " + string.Format(Translations.T("Trainings_Until"), EndDate.ToString("yyyy-MM-dd")) : "");

    public WeeklyRuleRow(RecurringTrainingRule r)
    {
        Rule = r;
        topic = r.Topic;
        timeOfDay = r.TimeOfDay;
        endTimeOfDay = r.EndTimeOfDay == default
            ? r.TimeOfDay.Add(TimeSpan.FromMinutes(90))
            : r.EndTimeOfDay;
        startDate = r.StartDate;
        hasEndDate = r.EndDate.HasValue;
        endDate = r.EndDate ?? DateTime.Today.AddMonths(1);
    }

    partial void OnTopicChanged(string value) { MarkDirty(); }
    partial void OnTimeOfDayChanged(TimeSpan value) { MarkDirty(); RaiseSummary(); }
    partial void OnEndTimeOfDayChanged(TimeSpan value) { MarkDirty(); RaiseSummary(); }
    partial void OnStartDateChanged(DateTime value) { MarkDirty(); }
    partial void OnHasEndDateChanged(bool value) { MarkDirty(); RaiseSummary(); }
    partial void OnEndDateChanged(DateTime value) { MarkDirty(); RaiseSummary(); }
    partial void OnIsExpandedChanged(bool value) => OnPropertyChanged(nameof(ExpandGlyph));

    [RelayCommand]
    private void ToggleExpanded() => IsExpanded = !IsExpanded;

    private void MarkDirty() => IsDirty = true;
    private void RaiseSummary() => OnPropertyChanged(nameof(Summary));

    public RecurringTrainingRule ToUpdatedRule()
    {
        Rule.Topic = Topic ?? "";
        Rule.TimeOfDay = TimeOfDay;
        Rule.EndTimeOfDay = EndTimeOfDay;
        Rule.StartDate = StartDate;
        Rule.EndDate = HasEndDate ? EndDate : null;
        return Rule;
    }
}

public partial class WeeklyViewModel : ObservableObject
{
    private readonly IGoogleSheetsService _sheets;
    private readonly AuthService _auth;
    private readonly IDialogService _dialogs;

    // Cancels any in-flight LoadAsync when the user navigates away mid-refresh.
    private CancellationTokenSource? _loadCts;

    public ObservableCollection<WeeklyRuleRow> Rules { get; } = new();

    [ObservableProperty] private bool isLoading;

    public bool IsLoggedInInstructor => _auth.IsLoggedInInstructor;
    public bool IsNotLoggedInInstructor => !_auth.IsLoggedInInstructor;
    public bool HasNoRules => Rules.Count == 0;

    public WeeklyViewModel(IGoogleSheetsService sheets, AuthService auth, IDialogService dialogs)
    {
        _sheets = sheets;
        _auth = auth;
        _dialogs = dialogs;

        // Keep HasNoRules accurate whenever the collection changes (add, remove, clear, etc.).
        Rules.CollectionChanged += (_, __) => NotifyHasNoRules();
    }

    /// <summary>Abandons any in-flight <see cref="LoadAsync"/> when navigating away mid-load.</summary>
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
            var rules = await _sheets.GetRecurringTrainingsAsync();

            ct.ThrowIfCancellationRequested();

            var ordered = rules
                .OrderBy(r => ((int)r.DayOfWeek + 6) % 7)
                .ThenBy(r => r.TimeOfDay);

            Rules.Clear();
            foreach (var r in ordered) Rules.Add(new WeeklyRuleRow(r));

            NotifyHasNoRules(); // belt-and-braces; CollectionChanged handles it too
        }
        catch (OperationCanceledException)
        {
            // Expected when the user navigates away mid-load — abandon quietly.
        }
        finally { if (showSpinner) IsLoading = false; }
    }

    [RelayCommand]
    private async Task SaveRuleAsync(WeeklyRuleRow row)
    {
        if (row is null || !row.IsDirty || !IsLoggedInInstructor) return;
        await _sheets.UpsertRecurringTrainingAsync(row.ToUpdatedRule());
        row.IsDirty = false;
        row.IsExpanded = false;
    }

    [RelayCommand]
    private async Task DeleteRuleAsync(WeeklyRuleRow row)
    {
        if (row is null || !IsLoggedInInstructor) return;

        var ok = await _dialogs.ConfirmAsync(
            Translations.T("Trainings_DeleteRecurringTitle"),
            string.Format(Translations.T("Trainings_DeleteRecurringBody"), row.Rule.DayOfWeek, row.TimeOfDay.ToString(@"hh\:mm")),
            Translations.T("Trainings_Delete"), Translations.T("Common_Cancel"));
        if (!ok) return;

        await _sheets.DeleteRecurringTrainingAsync(row.Rule.Id);
        Rules.Remove(row);
    }

    // call from LoadAsync after populating Rules, and after Add/Remove:
    private void NotifyHasNoRules() => OnPropertyChanged(nameof(HasNoRules));
}