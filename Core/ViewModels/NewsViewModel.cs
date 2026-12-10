using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JustAnotherHemaClub.Models;
using JustAnotherHemaClub.Services;

namespace JustAnotherHemaClub.ViewModels;

public class NewsRow : ObservableObject
{
    public NewsItem Item { get; }
    public string AuthorName { get; }
    public string DateText => Item.CreatedAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
    public string Title => Item.Title;
    public string Body => Item.Body;

    private bool _isEditing;
    public bool IsEditing
    {
        get => _isEditing;
        set
        {
            if (SetProperty(ref _isEditing, value))
                OnPropertyChanged(nameof(IsNotEditing));
        }
    }

    public bool IsNotEditing => !_isEditing;

    private string _editTitle;
    public string EditTitle
    {
        get => _editTitle;
        set => SetProperty(ref _editTitle, value);
    }

    private string _editBody;
    public string EditBody
    {
        get => _editBody;
        set => SetProperty(ref _editBody, value);
    }

    public NewsRow(NewsItem item, string authorName)
    {
        Item = item;
        AuthorName = authorName;
        _editTitle = item.Title;
        _editBody = item.Body;
    }

    public void BeginEdit()
    {
        EditTitle = Item.Title;
        EditBody = Item.Body;
        IsEditing = true;
    }

    public void CancelEdit()
    {
        EditTitle = Item.Title;
        EditBody = Item.Body;
        IsEditing = false;
    }
}

public partial class NewsViewModel : ObservableObject
{
    private readonly IGoogleSheetsService _sheets;
    private readonly ICacheControl _cache;
    private readonly AuthService _auth;
    private readonly Func<Task>? _onNewsCreated;

    public ObservableCollection<NewsRow> News { get; } = new();

    private bool _isLoading;
    public bool IsLoading
    {
        get => _isLoading;
        set
        {
            if (SetProperty(ref _isLoading, value))
                OnPropertyChanged(nameof(HasNoNews));
        }
    }

    private string _newTitle = "";
    public string NewTitle
    {
        get => _newTitle;
        set => SetProperty(ref _newTitle, value);
    }

    private string _newBody = "";
    public string NewBody
    {
        get => _newBody;
        set => SetProperty(ref _newBody, value);
    }

    private string? _statusMessage;
    public string? StatusMessage
    {
        get => _statusMessage;
        set => SetProperty(ref _statusMessage, value);
    }

    private bool _isCreateExpanded;
    public bool IsCreateExpanded
    {
        get => _isCreateExpanded;
        set
        {
            if (SetProperty(ref _isCreateExpanded, value))
                OnPropertyChanged(nameof(CreateChevronText));
        }
    }

    public string CreateChevronText => IsCreateExpanded ? "\u25BE" : "\u25B8";

    public bool IsInstructor => _auth.IsLoggedInInstructor;
    public bool HasNoNews => !IsLoading && News.Count == 0;

    private IRelayCommand? _toggleCreateCommand;
    public IRelayCommand ToggleCreateCommand => _toggleCreateCommand ??= new RelayCommand(() => IsCreateExpanded = !IsCreateExpanded);

    private IAsyncRelayCommand? _loadCommand;
    public IAsyncRelayCommand LoadCommand => _loadCommand ??= new AsyncRelayCommand(LoadAsync);

    private IAsyncRelayCommand? _createNewsCommand;
    public IAsyncRelayCommand CreateNewsCommand => _createNewsCommand ??= new AsyncRelayCommand(CreateNewsAsync);

    private IAsyncRelayCommand<NewsRow?>? _saveNewsCommand;
    public IAsyncRelayCommand<NewsRow?> SaveNewsCommand => _saveNewsCommand ??= new AsyncRelayCommand<NewsRow?>(SaveNewsAsync);

    private IAsyncRelayCommand<NewsRow?>? _deleteNewsCommand;
    public IAsyncRelayCommand<NewsRow?> DeleteNewsCommand => _deleteNewsCommand ??= new AsyncRelayCommand<NewsRow?>(DeleteNewsAsync);

    public NewsViewModel(
        IGoogleSheetsService sheets,
        ICacheControl cache,
        AuthService auth,
        Func<Task>? onNewsCreated = null)
    {
        _sheets = sheets;
        _cache = cache;
        _auth = auth;
        _onNewsCreated = onNewsCreated;

        News.CollectionChanged += (_, __) => OnPropertyChanged(nameof(HasNoNews));
    }

    public async Task LoadAsync()
    {
        IsLoading = true;
        StatusMessage = null;
        OnPropertyChanged(nameof(IsInstructor));

        try
        {
            _cache.InvalidateNews();
            var newsTask = _sheets.GetNewsAsync();
            var fencersTask = _sheets.GetFencersAsync();
            await Task.WhenAll(newsTask, fencersTask);

            var names = fencersTask.Result.ToDictionary(f => f.Id, f => f.DisplayName);

            News.Clear();
            foreach (var n in newsTask.Result.OrderByDescending(x => x.CreatedAtUtc))
            {
                var author = names.GetValueOrDefault(n.CreatedByFencerId, Translations.T("News_InstructorFallback"));
                News.Add(new NewsRow(n, author));
            }
        }
        catch (Exception ex)
        {
            StatusMessage = string.Format(Translations.T("News_FailedToLoad"), ex.Message);
        }
        finally
        {
            IsLoading = false;
        }
    }

    public async Task CreateNewsAsync()
    {
        if (!IsInstructor) return;

        var title = (NewTitle ?? "").Trim();
        var body = (NewBody ?? "").Trim();
        if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(body))
        {
            StatusMessage = Translations.T("News_TitleBodyRequired");
            return;
        }

        try
        {
            var item = new NewsItem
            {
                Title = title,
                Body = body,
                CreatedByFencerId = _auth.CurrentFencer?.Id ?? "",
                CreatedAtUtc = DateTime.UtcNow
            };

            await _sheets.AddNewsAsync(item);
            _cache.InvalidateNews();

            NewTitle = "";
            NewBody = "";
            IsCreateExpanded = false;
            await LoadAsync();
            StatusMessage = Translations.T("News_Published");

            if (_onNewsCreated is not null)
                await _onNewsCreated();
        }
        catch (Exception ex)
        {
            StatusMessage = string.Format(Translations.T("News_CouldNotPublish"), ex.Message);
        }
    }

    public async Task SaveNewsAsync(NewsRow? row)
    {
        if (!IsInstructor || row is null) return;

        var title = (row.EditTitle ?? "").Trim();
        var body = (row.EditBody ?? "").Trim();
        if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(body))
        {
            StatusMessage = Translations.T("News_TitleBodyRequired");
            return;
        }

        try
        {
            row.Item.Title = title;
            row.Item.Body = body;

            await _sheets.UpsertNewsAsync(row.Item);
            _cache.InvalidateNews();
            row.IsEditing = false;
            await LoadAsync();
            StatusMessage = Translations.T("News_Updated");
        }
        catch (Exception ex)
        {
            StatusMessage = string.Format(Translations.T("News_CouldNotUpdate"), ex.Message);
        }
    }

    public async Task DeleteNewsAsync(NewsRow? row)
    {
        if (!IsInstructor || row is null) return;

        try
        {
            await _sheets.DeleteNewsAsync(row.Item.Id);
            _cache.InvalidateNews();
            await LoadAsync();
            StatusMessage = Translations.T("News_Deleted");
        }
        catch (Exception ex)
        {
            StatusMessage = string.Format(Translations.T("News_CouldNotDelete"), ex.Message);
        }
    }
}
