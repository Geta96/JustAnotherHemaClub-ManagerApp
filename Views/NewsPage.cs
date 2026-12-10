using JustAnotherHemaClub.Services;
using JustAnotherHemaClub.ViewModels;

namespace JustAnotherHemaClub.Views;

public class NewsPage : ContentPage
{
    private readonly NewsViewModel _vm;
    private readonly NotificationSyncService _notificationSync;

    public NewsPage(NewsViewModel vm, NotificationSyncService notificationSync)
    {
        _vm = vm;
        _notificationSync = notificationSync;
        BindingContext = _vm;
        SetTranslatedText(this, TitleProperty, "News_Title");

        BuildUi();
    }

    /// <summary>
    /// Binds <paramref name="property"/> on <paramref name="target"/> to the
    /// given <see cref="Translations"/> key via <see cref="LocalizationResourceManager"/>,
    /// so code-built pages (no XAML) re-translate live on language switch just
    /// like the <c>{loc:Translate}</c> markup extension does for XAML pages.
    /// </summary>
    private static void SetTranslatedText(BindableObject target, BindableProperty property, string key) =>
        target.SetBinding(property, new Binding($"[{key}]", source: LocalizationResourceManager.Instance));

    private void BuildUi()
    {
        var wine = GetColor("Wine", Color.FromArgb("#5D1312"));
        var cream = GetColor("Cream", Color.FromArgb("#EEE7D5"));
        var danger = GetColor("DangerRed", Color.FromArgb("#B23A3A"));
        var slate = Color.FromArgb("#476FB5");
        var cardStyle = GetStyle("Card");
        var h1Style = GetStyle("H1");
        var h2Style = GetStyle("H2");
        var captionStyle = GetStyle("Caption");
        var refreshStyle = GetStyle("RefreshIcon");
        var headerTitleStyle = GetStyle("HeaderTitle");
        var headerRefreshStyle = GetStyle("HeaderRefreshIcon");

        // Title + Refresh live in the Shell nav bar (TitleView)
        var headerGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitionCollection(
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto)),
            ColumnSpacing = 8,
            VerticalOptions = LayoutOptions.Fill
        };

        var titleLabel = new Label { VerticalOptions = LayoutOptions.Center, TextColor = cream };
        if (headerTitleStyle is not null) titleLabel.Style = headerTitleStyle;
        SetTranslatedText(titleLabel, Label.TextProperty, "News_Title");
        headerGrid.Add(titleLabel, 0, 0);

        var refreshLabel = new Label { TextColor = cream };
        if (headerRefreshStyle is not null) refreshLabel.Style = headerRefreshStyle;
        else if (refreshStyle is not null) refreshLabel.Style = refreshStyle;
        else refreshLabel.Text = "↻";
        var tap = new TapGestureRecognizer();
        tap.Tapped += async (_, _) => await _vm.LoadAsync();
        refreshLabel.GestureRecognizers.Add(tap);
        headerGrid.Add(refreshLabel, 1, 0);
        Shell.SetTitleView(this, headerGrid);

        // Create news card (instructors only, collapsed by default)
        var createCard = new Border();
        if (cardStyle is not null) createCard.Style = cardStyle;
        createCard.SetBinding(IsVisibleProperty, nameof(NewsViewModel.IsInstructor));

        var createHeaderRow = new Grid
        {
            ColumnDefinitions = new ColumnDefinitionCollection(
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto)),
            ColumnSpacing = 8,
            VerticalOptions = LayoutOptions.Center
        };

        var createHeading = new Label { VerticalOptions = LayoutOptions.Center };
        if (h2Style is not null) createHeading.Style = h2Style;
        SetTranslatedText(createHeading, Label.TextProperty, "News_CreateNews");

        var createChevron = new Label
        {
            TextColor = wine,
            FontSize = 18,
            FontAttributes = FontAttributes.Bold,
            VerticalOptions = LayoutOptions.Center
        };
        createChevron.SetBinding(Label.TextProperty, nameof(NewsViewModel.CreateChevronText));

        createHeaderRow.Add(createHeading, 0, 0);
        createHeaderRow.Add(createChevron, 1, 0);

        var createHeaderTap = new TapGestureRecognizer();
        createHeaderTap.SetBinding(TapGestureRecognizer.CommandProperty, nameof(NewsViewModel.ToggleCreateCommand));
        createHeaderRow.GestureRecognizers.Add(createHeaderTap);

        var titleCap = new Label();
        if (captionStyle is not null) titleCap.Style = captionStyle;
        SetTranslatedText(titleCap, Label.TextProperty, "News_TitleField");

        var titleEntry = new Entry();
        SetTranslatedText(titleEntry, Entry.PlaceholderProperty, "News_TitlePlaceholder");
        titleEntry.SetBinding(Entry.TextProperty, new Binding(nameof(NewsViewModel.NewTitle), BindingMode.TwoWay));

        var bodyCap = new Label();
        if (captionStyle is not null) bodyCap.Style = captionStyle;
        SetTranslatedText(bodyCap, Label.TextProperty, "News_Body");

        var bodyEditor = new Editor
        {
            AutoSize = EditorAutoSizeOption.TextChanges,
            MinimumHeightRequest = 80
        };
        SetTranslatedText(bodyEditor, Editor.PlaceholderProperty, "News_BodyPlaceholder");
        bodyEditor.SetBinding(Editor.TextProperty, new Binding(nameof(NewsViewModel.NewBody), BindingMode.TwoWay));

        var publishBtn = new Button
        {
            BackgroundColor = slate,
            TextColor = cream
        };
        SetTranslatedText(publishBtn, Button.TextProperty, "News_Publish");
        publishBtn.SetBinding(Button.CommandProperty, nameof(NewsViewModel.CreateNewsCommand));

        var statusLbl = new Label();
        if (captionStyle is not null) statusLbl.Style = captionStyle;
        statusLbl.SetBinding(Label.TextProperty, nameof(NewsViewModel.StatusMessage));

        var createFormStack = new VerticalStackLayout
        {
            Spacing = 10,
            Children = { titleCap, titleEntry, bodyCap, bodyEditor, publishBtn, statusLbl }
        };
        createFormStack.SetBinding(IsVisibleProperty, nameof(NewsViewModel.IsCreateExpanded));

        createCard.Content = new VerticalStackLayout
        {
            Spacing = 10,
            Children = { createHeaderRow, createFormStack }
        };

        // Loading indicator
        var loadingIndicator = new ActivityIndicator
        {
            Color = wine,
            HorizontalOptions = LayoutOptions.Center
        };
        loadingIndicator.SetBinding(ActivityIndicator.IsRunningProperty, nameof(NewsViewModel.IsLoading));
        loadingIndicator.SetBinding(IsVisibleProperty, nameof(NewsViewModel.IsLoading));

        // Empty state card
        var emptyCard = new Border();
        if (cardStyle is not null) emptyCard.Style = cardStyle;
        emptyCard.SetBinding(IsVisibleProperty, nameof(NewsViewModel.HasNoNews));
        var emptyLbl = new Label();
        if (captionStyle is not null) emptyLbl.Style = captionStyle;
        SetTranslatedText(emptyLbl, Label.TextProperty, "News_NoNews");
        emptyCard.Content = emptyLbl;

        // News cards list
        var newsStack = new VerticalStackLayout { Spacing = 12 };
        BindableLayout.SetItemsSource(newsStack, _vm.News);
        BindableLayout.SetItemTemplate(newsStack, new DataTemplate(() =>
        {
            var itemCard = new Border();
            if (cardStyle is not null) itemCard.Style = cardStyle;

            // --- Read-only view ---
            var topRow = new Grid
            {
                ColumnDefinitions = new ColumnDefinitionCollection(
                    new ColumnDefinition(GridLength.Star),
                    new ColumnDefinition(GridLength.Auto)),
                ColumnSpacing = 8
            };

            var itemTitle = new Label
            {
                FontSize = 17,
                FontAttributes = FontAttributes.Bold,
                TextColor = wine,
                LineBreakMode = LineBreakMode.WordWrap
            };
            if (h2Style is not null) itemTitle.Style = h2Style;
            itemTitle.SetBinding(Label.TextProperty, nameof(NewsRow.Title));

            var itemDate = new Label { VerticalOptions = LayoutOptions.Start };
            if (captionStyle is not null) itemDate.Style = captionStyle;
            itemDate.SetBinding(Label.TextProperty, nameof(NewsRow.DateText));

            topRow.Add(itemTitle, 0, 0);
            topRow.Add(itemDate, 1, 0);

            var itemBody = new Label
            {
                LineHeight = 1.3,
                LineBreakMode = LineBreakMode.WordWrap
            };
            itemBody.SetBinding(Label.TextProperty, nameof(NewsRow.Body));

            var bottomRow = new Grid
            {
                ColumnDefinitions = new ColumnDefinitionCollection(
                    new ColumnDefinition(GridLength.Star),
                    new ColumnDefinition(GridLength.Auto),
                    new ColumnDefinition(GridLength.Auto)),
                ColumnSpacing = 8
            };

            var authorLbl = new Label { VerticalOptions = LayoutOptions.Center };
            if (captionStyle is not null) authorLbl.Style = captionStyle;
            authorLbl.SetBinding(Label.TextProperty, new MultiBinding
            {
                Bindings = {
                    new Binding($"[News_PostedBy]", source: LocalizationResourceManager.Instance),
                    new Binding(nameof(NewsRow.AuthorName)),
                },
                Converter = new PostedByConverter(),
            });

            var editBtn = new Button
            {
                BackgroundColor = slate,
                TextColor = cream,
                HeightRequest = 36,
                Padding = new Thickness(12, 0),
                IsVisible = _vm.IsInstructor
            };
            SetTranslatedText(editBtn, Button.TextProperty, "News_Edit");
            editBtn.Clicked += (s, _) =>
            {
                if (s is Button b && b.BindingContext is NewsRow r)
                    r.BeginEdit();
            };

            var deleteBtn = new Button
            {
                BackgroundColor = danger,
                TextColor = cream,
                HeightRequest = 36,
                Padding = new Thickness(12, 0),
                IsVisible = _vm.IsInstructor
            };
            SetTranslatedText(deleteBtn, Button.TextProperty, "News_Delete");
            deleteBtn.Clicked += async (s, _) =>
            {
                if (s is Button b && b.BindingContext is NewsRow r)
                    await _vm.DeleteNewsAsync(r);
            };

            bottomRow.Add(authorLbl, 0, 0);
            bottomRow.Add(editBtn, 1, 0);
            bottomRow.Add(deleteBtn, 2, 0);

            var readStack = new VerticalStackLayout
            {
                Spacing = 8,
                Children = { topRow, itemBody, bottomRow }
            };
            readStack.SetBinding(IsVisibleProperty, nameof(NewsRow.IsNotEditing));

            // --- Inline edit view (instructors only) ---
            var editTitleCap = new Label();
            if (captionStyle is not null) editTitleCap.Style = captionStyle;
            SetTranslatedText(editTitleCap, Label.TextProperty, "News_TitleField");

            var editTitleEntry = new Entry();
            SetTranslatedText(editTitleEntry, Entry.PlaceholderProperty, "News_TitlePlaceholder");
            editTitleEntry.SetBinding(Entry.TextProperty, new Binding(nameof(NewsRow.EditTitle), BindingMode.TwoWay));

            var editBodyCap = new Label();
            if (captionStyle is not null) editBodyCap.Style = captionStyle;
            SetTranslatedText(editBodyCap, Label.TextProperty, "News_Body");

            var editBodyEditor = new Editor
            {
                AutoSize = EditorAutoSizeOption.TextChanges,
                MinimumHeightRequest = 80
            };
            SetTranslatedText(editBodyEditor, Editor.PlaceholderProperty, "News_BodyPlaceholder");
            editBodyEditor.SetBinding(Editor.TextProperty, new Binding(nameof(NewsRow.EditBody), BindingMode.TwoWay));

            var editActions = new Grid
            {
                ColumnDefinitions = new ColumnDefinitionCollection(
                    new ColumnDefinition(GridLength.Star),
                    new ColumnDefinition(GridLength.Star)),
                ColumnSpacing = 10
            };

            var cancelBtn = new Button
            {
                BackgroundColor = wine,
                TextColor = cream
            };
            SetTranslatedText(cancelBtn, Button.TextProperty, "Common_Cancel");
            cancelBtn.Clicked += (s, _) =>
            {
                if (s is Button b && b.BindingContext is NewsRow r)
                    r.CancelEdit();
            };

            var saveBtn = new Button
            {
                BackgroundColor = slate,
                TextColor = cream
            };
            SetTranslatedText(saveBtn, Button.TextProperty, "Common_Save");
            saveBtn.Clicked += async (s, _) =>
            {
                if (s is Button b && b.BindingContext is NewsRow r)
                    await _vm.SaveNewsAsync(r);
            };

            editActions.Add(cancelBtn, 0, 0);
            editActions.Add(saveBtn, 1, 0);

            var editStack = new VerticalStackLayout
            {
                Spacing = 8,
                Children = { editTitleCap, editTitleEntry, editBodyCap, editBodyEditor, editActions }
            };
            editStack.SetBinding(IsVisibleProperty, nameof(NewsRow.IsEditing));

            itemCard.Content = new VerticalStackLayout
            {
                Spacing = 8,
                Children = { readStack, editStack }
            };
            return itemCard;
        }));

        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = new Thickness(16, 12, 16, 16),
                Spacing = 14,
                Children = { createCard, loadingIndicator, emptyCard, newsStack }
            }
        };
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await _vm.LoadAsync();
        _ = Task.Run(async () =>
        {
            try { await _notificationSync.CheckAndNotifyAsync(); }
            catch { }
        });
    }

    private static Color GetColor(string key, Color fallback) =>
        Application.Current?.Resources.TryGetValue(key, out var value) == true && value is Color c
            ? c
            : fallback;

    private static Style? GetStyle(string key) =>
        Application.Current?.Resources.TryGetValue(key, out var value) == true && value is Style s
            ? s
            : null;
}

/// <summary>
/// Formats the "Posted by {0}" string using the live-translated format template
/// (values[0], e.g. from Translations key "News_PostedBy") and the author name
/// (values[1]).
/// </summary>
internal sealed class PostedByConverter : IMultiValueConverter
{
    public object Convert(object?[] values, Type targetType, object? parameter, System.Globalization.CultureInfo culture)
    {
        var format = values.Length > 0 ? values[0] as string ?? "{0}" : "{0}";
        var name = values.Length > 1 ? values[1] as string ?? "" : "";
        try { return string.Format(format, name); }
        catch { return name; }
    }

    public object[] ConvertBack(object? value, Type[] targetTypes, object? parameter, System.Globalization.CultureInfo culture) =>
        throw new NotSupportedException();
}
