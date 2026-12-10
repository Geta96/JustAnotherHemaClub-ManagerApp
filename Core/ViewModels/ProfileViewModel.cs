using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JustAnotherHemaClub.Services;
using JustAnotherHemaClub.Models;

namespace JustAnotherHemaClub.ViewModels;

public partial class ProfileViewModel : ObservableObject
{
    private readonly AuthService _auth;
    private readonly IGoogleSheetsService _sheets;
    private readonly INotificationSettings? _notifications;
    private readonly ILanguageService? _language;

    // Guards the auto-save hooks below from firing while LoadAsync is
    // populating the bound properties (each setter would otherwise trigger an
    // immediate, pointless save against stale/incoming data).
    private bool _isLoaded;

    [ObservableProperty] private string name = "";
    [ObservableProperty] private string username = "";
    [ObservableProperty] private string email = "";
    [ObservableProperty] private bool isStudent;
    [ObservableProperty] private bool isInstructor;
    [ObservableProperty] private bool isActive;
    [ObservableProperty] private bool gdprAccepted;
    [ObservableProperty] private bool liabilityAccepted;
    [ObservableProperty] private bool notificationsEnabled = true;
    [ObservableProperty] private string hemaRatingsId = "";
    public string HemaRatingsBaseUrl => Fencer.HemaRatingsBaseUrl;
    public bool HasSavedHemaRatingsLink => _auth.CurrentFencer?.HasHemaRatingsProfile ?? false;

    // --- Language picker (Settings card) ---
    public List<string> AvailableLanguages { get; } = new()
    {
        AppLanguage.English.DisplayName(),
        AppLanguage.Hungarian.DisplayName(),
    };

    private string _selectedLanguage = AppLanguage.English.DisplayName();
    public string SelectedLanguage
    {
        get => _selectedLanguage;
        set
        {
            if (SetProperty(ref _selectedLanguage, value) && _isLoaded)
                _ = SaveLanguageAsync(value);
        }
    }

    private async Task SaveLanguageAsync(string displayName)
    {
        if (_language is null) return;
        var language = displayName == AppLanguage.Hungarian.DisplayName()
            ? AppLanguage.Hungarian
            : AppLanguage.English;
        await _language.SetAsync(language);
        StatusMessage = Translations.T("Profile_Saved");
    }

    private bool _instructorNotificationsEnabled = true;
    public bool InstructorNotificationsEnabled
    {
        get => _instructorNotificationsEnabled;
        set
        {
            if (SetProperty(ref _instructorNotificationsEnabled, value) && _isLoaded)
                _ = SaveNotificationsAsync();
        }
    }
    [ObservableProperty] private string? statusMessage;
    [ObservableProperty] private bool isGuest;

    public bool HasStatusMessage => !string.IsNullOrWhiteSpace(StatusMessage);

    partial void OnStatusMessageChanged(string? value) => OnPropertyChanged(nameof(HasStatusMessage));

    public bool IsLoggedInFencer => !IsGuest && _auth.CurrentFencer is not null;

    // --- "Statements" expandable card (GDPR + liability) — expanded by default ---
    private bool _isStatementsExpanded = true;
    public bool IsStatementsExpanded
    {
        get => _isStatementsExpanded;
        set
        {
            if (SetProperty(ref _isStatementsExpanded, value))
                OnPropertyChanged(nameof(StatementsExpandGlyph));
        }
    }

    public string StatementsExpandGlyph => IsStatementsExpanded ? "\u25BE" : "\u25B8";

    private IRelayCommand? _toggleStatementsCommand;
    public IRelayCommand ToggleStatementsCommand =>
        _toggleStatementsCommand ??= new RelayCommand(() => IsStatementsExpanded = !IsStatementsExpanded);

    // --- "Settings" expandable card (student flag + notifications) — expanded by default ---
    private bool _isSettingsExpanded = true;
    public bool IsSettingsExpanded
    {
        get => _isSettingsExpanded;
        set
        {
            if (SetProperty(ref _isSettingsExpanded, value))
                OnPropertyChanged(nameof(SettingsExpandGlyph));
        }
    }

    public string SettingsExpandGlyph => IsSettingsExpanded ? "\u25BE" : "\u25B8";

    private IRelayCommand? _toggleSettingsCommand;
    public IRelayCommand ToggleSettingsCommand =>
        _toggleSettingsCommand ??= new RelayCommand(() => IsSettingsExpanded = !IsSettingsExpanded);

    public ProfileViewModel(
        AuthService auth,
        IGoogleSheetsService sheets,
        INotificationSettings? notifications = null,
        ILanguageService? language = null)
    {
        _auth = auth;
        _sheets = sheets;
        _notifications = notifications;
        _language = language;
        if (_language is not null)
            _selectedLanguage = _language.Current.DisplayName();
    }

    [RelayCommand]
    public Task LoadAsync()
    {
        _isLoaded = false;
        StatusMessage = null;
        IsGuest = _auth.IsGuest;

        var f = _auth.CurrentFencer;
        if (f is null)
        {
            Name = IsGuest ? Translations.T("Profile_GuestName") : "";
            Username = IsGuest ? Translations.T("Profile_GuestUsername") : "";
            Email = "";
            IsStudent = false;
            IsInstructor = false;
            IsActive = false;
            GdprAccepted = false;
            LiabilityAccepted = false;
            NotificationsEnabled = false;
            InstructorNotificationsEnabled = false;
        }
        else
        {
            Name = f.Name ?? "";
            Username = f.Username ?? "";
            Email = f.Email ?? "";
            IsStudent = f.IsStudent;
            IsInstructor = f.IsInstructor;
            IsActive = f.Active;
            GdprAccepted = f.GdprAccepted;
            LiabilityAccepted = f.LiabilityAccepted;
            NotificationsEnabled = _notifications?.IsEnabled(f.Id) ?? true;
            InstructorNotificationsEnabled = _notifications?.IsInstructorEnabled(f.Id) ?? true;
            HemaRatingsId = f.HemaRatingsId ?? "";
        }

        OnPropertyChanged(nameof(IsLoggedInFencer));
        OnPropertyChanged(nameof(HasSavedHemaRatingsLink));
        if (_language is not null)
            _selectedLanguage = _language.Current.DisplayName();
        OnPropertyChanged(nameof(SelectedLanguage));
        // Only now start reacting to further (user-driven) property changes.
        _isLoaded = true;
        return Task.CompletedTask;
    }

    // --- Instant-save hooks: GDPR / liability / student toggle immediately,
    // mirroring the web Profile page (no shared Save button for these). ---
    partial void OnGdprAcceptedChanged(bool value)
    {
        if (!_isLoaded) return;
        _ = SaveFieldAsync(f => f.GdprAccepted = value);
    }

    partial void OnLiabilityAcceptedChanged(bool value)
    {
        if (!_isLoaded) return;
        _ = SaveFieldAsync(f => f.LiabilityAccepted = value);
    }

    partial void OnIsStudentChanged(bool value)
    {
        if (!_isLoaded) return;
        _ = SaveFieldAsync(f => f.IsStudent = value);
    }

    partial void OnNotificationsEnabledChanged(bool value)
    {
        if (!_isLoaded) return;
        _ = SaveNotificationsAsync();
    }

    /// <summary>
    /// Applies a single field change to the current fencer and immediately
    /// persists it (no shared Save button for GDPR / liability / student,
    /// mirroring the web Profile page's auto-save checkboxes).
    /// </summary>
    private async Task SaveFieldAsync(Action<Models.Fencer> apply)
    {
        var f = _auth.CurrentFencer;
        if (f is null) return;

        try
        {
            apply(f);
            await _sheets.UpsertFencerAsync(f);
            StatusMessage = Translations.T("Profile_Saved");
        }
        catch (Exception ex)
        {
            StatusMessage = string.Format(Translations.T("Profile_SaveFailed"), ex.Message);
        }
    }

    [RelayCommand]
    public async Task SaveNameAsync()
    {
        var f = _auth.CurrentFencer;
        if (f is null)
        {
            StatusMessage = Translations.T("Profile_NeedLoginToSave");
            return;
        }

        try
        {
            f.Name = (Name ?? "").Trim();
            await _sheets.UpsertFencerAsync(f);
            StatusMessage = Translations.T("Profile_NameSaved");
        }
        catch (Exception ex)
        {
            StatusMessage = string.Format(Translations.T("Profile_SaveFailed"), ex.Message);
        }
    }

    /// <summary>
    /// Saves the fencer's HEMA Ratings fighter id. Accepts either the bare
    /// numeric id (e.g. "9343") or a pasted full URL, extracting just the
    /// digits so the stored value stays a plain id regardless of what the
    /// user pastes.
    /// </summary>
    [RelayCommand]
    public async Task SaveHemaRatingsAsync()
    {
        var f = _auth.CurrentFencer;
        if (f is null)
        {
            StatusMessage = Translations.T("Profile_NeedLoginToSave");
            return;
        }

        try
        {
            var raw = (HemaRatingsId ?? "").Trim();
            // Pull out digits in case a full link was pasted instead of just the number.
            var digits = new string(raw.Where(char.IsDigit).ToArray());
            f.HemaRatingsId = string.IsNullOrEmpty(digits) ? null : digits;
            HemaRatingsId = f.HemaRatingsId ?? "";
            await _sheets.UpsertFencerAsync(f);
            OnPropertyChanged(nameof(HasSavedHemaRatingsLink));
            StatusMessage = Translations.T("Profile_Saved");
        }
        catch (Exception ex)
        {
            StatusMessage = string.Format(Translations.T("Profile_SaveFailed"), ex.Message);
        }
    }

    private async Task SaveNotificationsAsync()
    {
        if (!_isLoaded) return;
        var f = _auth.CurrentFencer;
        if (f is null || _notifications is null) return;

        try
        {
            if (NotificationsEnabled || (f.IsInstructor && InstructorNotificationsEnabled))
                await _notifications.EnsurePermissionAsync();
            _notifications.SetEnabled(f.Id, NotificationsEnabled);
            if (f.IsInstructor)
                _notifications.SetInstructorEnabled(f.Id, InstructorNotificationsEnabled);
            StatusMessage = Translations.T("Profile_Saved");
        }
        catch (Exception ex)
        {
            StatusMessage = string.Format(Translations.T("Profile_SaveFailed"), ex.Message);
        }
    }
}