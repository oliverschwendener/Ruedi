using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Ruedi.Core.Actions;
using Ruedi.Core.Hotkeys;
using Ruedi.Core.Imaging;
using Ruedi.Core.Input;
using Ruedi.Core.Search;
using Ruedi.Core.Settings;
using Ruedi.Services;
using Windows.Graphics.Imaging;
using Windows.Security.Cryptography;

namespace Ruedi.ViewModels;

/// <summary>
/// The launcher's state: query, results from all providers, selection, action panel. Knows nothing about any
/// particular source; everything source-specific comes through <see cref="ISearchProvider"/>.
/// </summary>
/// <remarks>
/// Querying, ranking and sectioning happen in <see cref="SearchAggregator"/> (Core, tested); this class turns its
/// snapshots into rows, sections and icons.
/// </remarks>
public sealed partial class LauncherViewModel : ObservableObject, IDisposable
{

    private readonly IReadOnlyList<ISearchProvider> _providers;
    private readonly SettingsService _settings;
    private readonly SearchAggregator _aggregator;
    // The rows of the shown snapshot, so a row (and its state) survives as long as its result is unchanged.
    private Dictionary<string, ResultItem> _itemsById = new(StringComparer.OrdinalIgnoreCase);
    // Icons by provider and icon key, so results that share an icon load it once. Null: no icon could be loaded.
    private readonly Dictionary<(string Provider, string Key), ImageSource?> _icons = [];
    private string? _shownQuery;
    private bool _iconLoopRunning;
    private List<ActionItem> _allActions = [];
    private readonly DispatcherQueueTimer _statusTimer;

    internal LauncherViewModel(IReadOnlyList<ISearchProvider> providers, SettingsService settings)
    {
        _providers = providers;
        _settings = settings;
        Layout = new ResultLayout(settings.ResultSize);
        // Both live as long as the app; the open launcher resizes its rows right away.
        settings.AppearanceChanged += (_, _) => Layout.Apply(settings.ResultSize);
        _aggregator = new SearchAggregator(
            providers,
            settings.IsFavorite,
            onError: static (provider, ex) => System.Diagnostics.Debug.WriteLine($"Provider {provider.Id} failed: {ex}"),
            isEnabled: id => settings.Feature(id).IsEnabled,
            isHidden: settings.IsHidden)
        {
            Grouping = settings.Grouping,
        };
        _aggregator.Updated += (_, snapshot) => Show(snapshot);

        // Shown again on the settings page (the launcher stays open behind it): back in the list right away.
        settings.HiddenChanged += (_, _) => _aggregator.Recompose();

        // Highlighting turned on or off, or the results grouped differently: the open launcher's list follows (it
        // stays open behind the settings window).
        settings.AppearanceChanged += (_, _) =>
        {
            _aggregator.Grouping = settings.Grouping;
            _aggregator.Recompose();
        };

        // The layout changed: the open launcher collapses or expands right away.
        settings.AppearanceChanged += (_, _) => UpdateCollapsed();

        // Fuzzy matching changed: sources filter on their own, so they're asked again.
        settings.MatchingChanged += (_, _) => _aggregator.Search(Query);

        // A source turned on or off in the settings shows up or disappears right away.
        foreach (var provider in providers)
        {
            settings.Feature(provider.Id).Changed += (_, key) =>
            {
                if (key == FeatureSettings.EnabledKey)
                {
                    _aggregator.Search(Query);
                }
            };
        }

        Query = string.Empty;
        Results = [];
        SelectedIndex = -1;
        ActionQuery = string.Empty;
        Actions = [];
        SelectedActionIndex = -1;
        ActionPanelTitle = string.Empty;
        UpdateCollapsed();

        _statusTimer = DispatcherQueue.GetForCurrentThread().CreateTimer();
        _statusTimer.Interval = StatusDuration;
        _statusTimer.IsRepeating = false;
        _statusTimer.Tick += (_, _) =>
        {
            TransientStatus = null;
            IsStatusError = false;
            _lastHidden = null; // The offer to undo goes with the message.
        };
    }

    // The result hidden last and whether it was a favorite, while the status line offers to undo that.
    private (string Id, bool WasFavorite)? _lastHidden;

    // Long enough to read "Hidden · Ctrl+Z to undo" and react to it.
    private static readonly TimeSpan UndoOfferDuration = TimeSpan.FromSeconds(6);
    private static readonly TimeSpan StatusDuration = TimeSpan.FromSeconds(2.5);

    /// <summary>
    /// Physical pixel size used when extracting icons (set from the display scale): always for the largest result size,
    /// so a smaller one shows the same icons scaled down, and switching sizes needs no reload.
    /// </summary>
    public int IconPixelSize { get; set; } = ResultMetrics.LargestIconSize * 2;

    /// <summary>Row and icon size of the result list (the "Search result size" setting).</summary>
    public ResultLayout Layout { get; }

    /// <summary>Where the user dragged the launcher to; null until they do.</summary>
    public LauncherPosition? MovedPosition => _settings.LauncherPosition;

    /// <summary>Remembers where the user dragged the launcher to, so it opens there next time.</summary>
    public void RememberPosition(int x, int y) => _settings.SetLauncherPosition(x, y);

    /// <summary>Forgets the dragged-to position; the launcher opens in its usual spot again.</summary>
    public void ForgetPosition() => _settings.ResetLauncherPosition();

    [ObservableProperty]
    public partial string Query { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(
        nameof(StatusText), nameof(EmptyStateVisibility), nameof(EmptyStateText), nameof(PrimaryActionTitle),
        nameof(EditorResult), nameof(OutputText), nameof(OutputLabel), nameof(NoticeIsOpen), nameof(NoticeTitle),
        nameof(NoticeMessage), nameof(NoticeActionTitle), nameof(NoticeActionVisibility))]
    public partial IReadOnlyList<ResultItem> Results { get; set; }

    // ----- Text editor layout (ScopeLayout.TextEditor): the first result fills the output box, or a notice bar -----

    public bool IsEditorLayout => Scope?.Layout == ScopeLayout.TextEditor;

    public Visibility EditorVisibility => IsEditorLayout ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>The result list and the header's search line; the editor has its own input box instead.</summary>
    public Visibility ListVisibility => IsEditorLayout ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>The result the editor shows: the first one. Its actions are the editor's (Ctrl+Enter, Ctrl+K).</summary>
    public ResultItem? EditorResult => IsEditorLayout && Results.Count > 0 ? Results[0] : null;

    /// <summary>The answer's title in the output box ("Good morning"); empty while there is none or a notice instead.</summary>
    public string OutputText => EditorResult is { Result.IsNotice: false } item ? item.Title : string.Empty;

    /// <summary>The answer's subtitle above the output box ("Deutsch → English").</summary>
    public string OutputLabel => EditorResult is { Result.IsNotice: false } item ? item.Subtitle : string.Empty;

    public bool NoticeIsOpen => EditorResult is { Result.IsNotice: true };

    public string NoticeTitle => EditorResult is { Result.IsNotice: true } item ? item.Title : string.Empty;

    public string NoticeMessage => EditorResult is { Result.IsNotice: true } item ? item.Subtitle : string.Empty;

    /// <summary>The notice's main action as its button's text ("Open settings"); none without an action.</summary>
    public string NoticeActionTitle =>
        EditorResult is { Result.IsNotice: true } item && ActionsFor(item) is [var primary, ..] ? TitleOf(item, primary) : string.Empty;

    public Visibility NoticeActionVisibility => NoticeActionTitle.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>The key that runs the main action, for the footer: Enter in the list, Ctrl+Enter in the editor.</summary>
    public string PrimaryActionKey => Loc.Shortcut(IsEditorLayout ? LauncherKeyMap.EditorRun : new HotkeyGesture(HotkeyModifiers.None, 0x0D));

    /// <summary>
    /// The same results split into sections, each shown with its header. Always set before
    /// <see cref="Results"/>, so a Results change sees matching sections.
    /// </summary>
    public IReadOnlyList<ResultSection> ResultSections { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PrimaryActionTitle))]
    public partial int SelectedIndex { get; set; }

    /// <summary>What Enter does to the selected result ("Open", "Copy result", …), for the footer's hint.</summary>
    public string PrimaryActionTitle =>
        SelectedItem is { } item && ActionsFor(item) is [var primary, ..] ? TitleOf(item, primary) : Loc.Get("Hint_Open");

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText), nameof(EmptyStateVisibility), nameof(SearchIconVisibility))]
    public partial bool IsLoading { get; set; }

    /// <summary>The magnifier gives way to a spinner while results are loading.</summary>
    public Visibility SearchIconVisibility => IsLoading ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>The magnifier's place belongs to the search line: the text editor layout has none.</summary>
    public Visibility SearchIconSlotVisibility => IsEditorLayout ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>Short-lived confirmation (e.g. "Copied to clipboard") that replaces the status text.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText), nameof(StatusIconVisibility), nameof(StatusErrorIconVisibility))]
    public partial string? TransientStatus { get; private set; }

    /// <summary>The <see cref="TransientStatus"/> reports a failure (error icon instead of the check mark).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusIconVisibility), nameof(StatusErrorIconVisibility))]
    public partial bool IsStatusError { get; private set; }

    public Visibility StatusIconVisibility =>
        TransientStatus is null || IsStatusError ? Visibility.Collapsed : Visibility.Visible;

    public Visibility StatusErrorIconVisibility =>
        TransientStatus is not null && IsStatusError ? Visibility.Visible : Visibility.Collapsed;

    public void ShowTransientStatus(string text, bool isError = false) => ShowTransientStatus(text, StatusDuration, isError);

    private void ShowTransientStatus(string text, TimeSpan duration, bool isError = false)
    {
        _lastHidden = null; // A newer message replaces the offer to undo.
        if (TransientStatus == text)
        {
            // The same message again (a second failure): clear it first, so the live region announces it again.
            TransientStatus = null;
        }

        IsStatusError = isError;
        TransientStatus = text;
        _statusTimer.Stop();
        _statusTimer.Interval = duration;
        _statusTimer.Start();
    }

    public string StatusText =>
        TransientStatus ?? (IsLoading && Results.Count == 0 ? Loc.Get("Status_Loading")
        : string.IsNullOrWhiteSpace(Query) ? (Results.Count == 1 ? Loc.Get("Status_OneItem") : Loc.Format("Status_ItemCount", Results.Count))
        : Results.Count == 1 ? Loc.Get("Status_OneResult")
        : Loc.Format("Status_ResultCount", Results.Count));

    public Visibility EmptyStateVisibility =>
        Results.Count == 0 && !IsLoading && !IsEditorLayout && !IsCollapsed ? Visibility.Visible : Visibility.Collapsed;

    // ----- Collapsed to the search bar (LauncherLayout.Collapsed, while nothing is typed) -----

    // The user pressed ↓ in the collapsed launcher: the list shows until the query changes or the launcher closes.
    private bool _expandedByUser;

    /// <summary>Only the search bar shows (<see cref="LauncherCollapse.IsCollapsed"/>); the window shrinks to it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ResultsVisibility), nameof(ExpandedVisibility), nameof(EmptyStateVisibility))]
    public partial bool IsCollapsed { get; private set; }

    /// <summary>The result list: not in the text editor layout (it has its own), nor while collapsed.</summary>
    public Visibility ResultsVisibility => IsEditorLayout || IsCollapsed ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>Everything below the search bar (the divider, the footer): hidden while collapsed.</summary>
    public Visibility ExpandedVisibility => IsCollapsed ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>↓ in the collapsed launcher: shows the list with the top result selected.</summary>
    public void Expand()
    {
        _expandedByUser = true;
        UpdateCollapsed();
        SelectFirst();
    }

    /// <summary>The launcher closed: next time it opens collapsed again (if the layout says so).</summary>
    public void ResetExpansion()
    {
        _expandedByUser = false;
        UpdateCollapsed();
    }

    private void UpdateCollapsed() =>
        IsCollapsed = LauncherCollapse.IsCollapsed(_settings.Layout, Query, Scope is not null, IsActionPanelOpen, _expandedByUser);

    public string EmptyStateText =>
        string.IsNullOrWhiteSpace(Query) ? Loc.Get(Scope is null ? "Empty_NothingFound" : "Empty_TypeToSearch")
        : Loc.Format("Empty_NoMatch", Query.Trim());

    // ----- Scopes (a source's search of its own, see SearchScope) -----

    /// <summary>The scope shown, or null for the main search.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(
        nameof(IsInScope), nameof(BackButtonVisibility), nameof(ScopeTitle),
        nameof(SearchPlaceholder), nameof(EscapeHintText), nameof(EmptyStateText),
        nameof(HasScopeChoice), nameof(ScopeChoiceVisibility), nameof(SettingsHintVisibility), nameof(MainChoiceTitle),
        nameof(SearchIconSlotVisibility), nameof(IsEditorLayout), nameof(EditorVisibility), nameof(ListVisibility),
        nameof(EmptyStateVisibility), nameof(PrimaryActionKey), nameof(ResultsVisibility))]
    public partial SearchScope? Scope { get; private set; }

    partial void OnScopeChanged(SearchScope? value) => UpdateCollapsed();

    public bool IsInScope => Scope is not null;

    // ----- The scope's options (a translation's source and target language): drop-downs next to its name -----

    /// <summary>A drop-down per option of the scope, in its order; set when a scope opens, kept while options are picked.</summary>
    public ObservableCollection<ScopeChoiceViewModel> ScopeChoices { get; } = [];

    public bool HasScopeChoice => ScopeChoiceCount > 0;

    /// <summary>How many options the scope has: Ctrl+L opens the main one, Ctrl+Shift+L another.</summary>
    public int ScopeChoiceCount => Scope?.AllChoices.Count ?? 0;

    /// <summary>The drop-down Ctrl+L opens (the main option), or -1.</summary>
    public int MainChoiceIndex => Scope is { MainChoice: { } main } scope ? IndexOfChoice(scope, main) : -1;

    /// <summary>The drop-down Ctrl+Shift+L opens (the other option), or -1.</summary>
    public int OtherChoiceIndex => Scope is { OtherChoice: { } other } scope ? IndexOfChoice(scope, other) : -1;

    private static int IndexOfChoice(SearchScope scope, ScopeChoice choice)
    {
        for (var i = 0; i < scope.AllChoices.Count; i++)
        {
            if (scope.AllChoices[i].Id == choice.Id)
            {
                return i;
            }
        }

        return -1;
    }

    public Visibility ScopeChoiceVisibility => HasScopeChoice ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>The footer has room for one of them: the scope option's shortcut, else the settings one.</summary>
    public Visibility SettingsHintVisibility => HasScopeChoice ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>"Strg+L" on a German keyboard.</summary>
    public string ScopeChoiceShortcut { get; } = Loc.Shortcut(LauncherActions.OpenScopeChoice);

    /// <summary>"Target language": the main option's hint in the footer.</summary>
    public string MainChoiceTitle => Scope?.MainChoice?.Title ?? string.Empty;

    /// <summary>An option was picked in a drop-down: search again with it.</summary>
    private void PickChoice(string choiceId, string value)
    {
        if (Scope is not { } scope || _aggregator.ScopeId is not { } providerId)
        {
            return;
        }

        var picked = scope.Pick(choiceId, value);
        _aggregator.SetScope(providerId, picked);
        Scope = picked;
        _aggregator.Search(Query);
    }

    /// <summary>One drop-down per option of the scope just opened (none in the main search).</summary>
    private void ShowChoicesOf(SearchScope? scope)
    {
        ScopeChoices.Clear();
        foreach (var choice in scope?.AllChoices ?? [])
        {
            ScopeChoices.Add(new ScopeChoiceViewModel(choice, PickChoice));
        }
    }

    public Visibility BackButtonVisibility => IsInScope ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>The scope's name next to the search box ("Google", "Files and folders").</summary>
    public string ScopeTitle => Scope?.Name ?? string.Empty;

    public string SearchPlaceholder => Scope?.Placeholder ?? Loc.Get("Search_Placeholder");

    /// <summary>What Esc does, for the footer: close the launcher, or go back from a scope.</summary>
    public string EscapeHintText => Loc.Get(IsInScope ? "Hint_Back" : "Hint_Close");

    // What the main search showed when a scope was entered, to come back to it.
    private string _mainQuery = string.Empty;

    /// <summary>
    /// Opens the scope whose entry <paramref name="item"/> is: with an empty search box, or, for a query entry, with
    /// what was typed in the main search.
    /// </summary>
    public void EnterScope(ResultItem item)
    {
        if (ScopeEntries.ScopeOf(item.Result) is not { } scope)
        {
            return;
        }

        _mainQuery = Query;
        _aggregator.SetScope(item.Result.ProviderId, scope);
        Scope = scope;
        ShowChoicesOf(scope);
        SetQuery(ScopeEntries.QueryOf(item.Result));
    }

    /// <summary>Back to the main search, as it was when the scope was entered. Nothing happens in the main search.</summary>
    public void LeaveScope()
    {
        if (Scope is null)
        {
            return;
        }

        _aggregator.SetScope(null, null);
        Scope = null;
        ShowChoicesOf(null);
        SetQuery(_mainQuery);
    }

    /// <summary>Sets the query and searches, also when it's the same text (the place changed, so the results do).</summary>
    private void SetQuery(string query)
    {
        if (Query == query)
        {
            _aggregator.Search(query);
        }
        else
        {
            Query = query; // OnQueryChanged searches.
        }
    }

    public ResultItem? SelectedItem =>
        SelectedIndex >= 0 && SelectedIndex < Results.Count ? Results[SelectedIndex] : null;

    partial void OnQueryChanged(string value)
    {
        // Typing (or clearing what was typed) undoes ↓: an empty query collapses again.
        _expandedByUser = false;
        UpdateCollapsed();
        _aggregator.Search(value);
    }

    public void MoveSelection(int delta)
    {
        if (Results.Count == 0)
        {
            return;
        }

        var index = SelectedIndex < 0 ? 0 : SelectedIndex + delta;
        SelectedIndex = Math.Clamp(index, 0, Results.Count - 1);
    }

    public void SelectFirst() => SelectedIndex = Results.Count > 0 ? 0 : -1;

    public void SelectLast() => SelectedIndex = Results.Count - 1;


    // ----- Actions -----

    /// <summary>
    /// All actions available for <paramref name="item"/> right now, primary first: the provider's (which may depend
    /// on files) plus the favorite toggle, where the result can be a favorite.
    /// </summary>
    public IReadOnlyList<ResultAction> ActionsFor(ResultItem item)
    {
        // A scope's entry has one action, the launcher's: open the scope. The source doesn't know about it.
        var actions = ScopeEntries.IsEntry(item.Result) ? [LauncherActions.EnterScope] : ProviderOf(item).GetActions(item.Result);
        return item.Result.CanBeFavorite ? LauncherActions.Compose(actions, item.IsFavorite) : actions;
    }

    /// <summary>Runs a provider action (not a launcher action like the favorite toggle) on <paramref name="item"/>.</summary>
    public Task<ActionOutcome> RunProviderActionAsync(ResultItem item, ResultAction action) =>
        ActionPolicy.RunGuardedAsync(() => ProviderOf(item).RunActionAsync(item.Result, action));

    /// <summary>The localized title of <paramref name="action"/>, from whoever owns it: the launcher or the provider.</summary>
    public string TitleOf(ResultItem item, ResultAction action) =>
        LauncherActions.IsLauncherAction(action) ? Loc.Get(action.TitleKey) : ProviderOf(item).GetActionTitle(action);

    /// <summary>The question to ask before running <paramref name="action"/> (see <see cref="ActionPolicy.NeedsConfirmation"/>).</summary>
    public ActionConfirmation ConfirmationOf(ResultItem item, ResultAction action) => ProviderOf(item).GetConfirmation(action);

    private ISearchProvider ProviderOf(ResultItem item) =>
        _providers.First(p => p.Id == item.Result.ProviderId);


    // ----- Action panel (Ctrl+K) -----

    [ObservableProperty]
    public partial bool IsActionPanelOpen { get; private set; }

    partial void OnIsActionPanelOpenChanged(bool value) => UpdateCollapsed();

    /// <summary>The result the open panel acts on (fixed while the panel is open).</summary>
    public ResultItem? ActionTarget { get; private set; }

    [ObservableProperty]
    public partial string ActionPanelTitle { get; private set; }

    [ObservableProperty]
    public partial string ActionQuery { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NoActionsVisibility))]
    public partial IReadOnlyList<ActionItem> Actions { get; private set; }

    [ObservableProperty]
    public partial int SelectedActionIndex { get; set; }

    public Visibility NoActionsVisibility => Actions.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

    public ActionItem? SelectedAction =>
        SelectedActionIndex >= 0 && SelectedActionIndex < Actions.Count ? Actions[SelectedActionIndex] : null;

    /// <summary>Opens the panel for the selected result. Returns false when nothing is selected.</summary>
    public bool OpenActionPanel()
    {
        if (SelectedItem is not { } item)
        {
            return false;
        }

        ActionTarget = item;
        ActionPanelTitle = item.Title;
        _allActions = ActionsFor(item).Select(a => new ActionItem(a, TitleOf(item, a))).ToList();
        ActionQuery = string.Empty;
        ApplyActionFilter();
        IsActionPanelOpen = true;
        return true;
    }

    public void CloseActionPanel()
    {
        IsActionPanelOpen = false;
        ActionTarget = null;
    }

    public void MoveActionSelection(int delta)
    {
        if (Actions.Count > 0)
        {
            SelectedActionIndex = Math.Clamp((SelectedActionIndex < 0 ? 0 : SelectedActionIndex + delta), 0, Actions.Count - 1);
        }
    }

    partial void OnActionQueryChanged(string value) => ApplyActionFilter();

    private void ApplyActionFilter()
    {
        // Empty query keeps the natural order (primary action first); typing ranks by title.
        Actions = string.IsNullOrWhiteSpace(ActionQuery)
            ? _allActions
            : SearchRanking.Filter(_allActions, ActionQuery, static a => a.Title);
        SelectedActionIndex = Actions.Count > 0 ? 0 : -1;
    }


    // ----- Results -----

    /// <summary>Runs the first (empty) query; results arrive as providers load.</summary>
    public void Start() => _aggregator.Search(Query);

    /// <summary>
    /// Shows a snapshot. A new query selects the top result; a later snapshot for the same query (a slower source
    /// answered, a favorite was toggled) keeps the selected row selected, so it doesn't change under the user.
    /// </summary>
    private void Show(SearchSnapshot snapshot)
    {
        var keepSelected = snapshot.Query == _shownQuery ? SelectedItem : null;
        _shownQuery = snapshot.Query;

        var items = new Dictionary<string, ResultItem>(StringComparer.OrdinalIgnoreCase);
        ResultItem ItemFor(SearchResult result)
        {
            if (!_itemsById.TryGetValue(result.Id, out var item) || item.Result != result)
            {
                item = new ResultItem(result, Layout);
                // A known icon shows right away instead of flashing the placeholder.
                if (result.IconKey is { } key && _icons.TryGetValue((result.ProviderId, key), out var icon))
                {
                    item.Icon = icon;
                    item.IconRequested = true;
                }
            }

            item.IsFavorite = result.CanBeFavorite && _settings.IsFavorite(result.Id);
            item.ShowMatch(snapshot.Query, _settings.HighlightMatches);
            items[result.Id] = item;
            return item;
        }

        var sections = snapshot.Sections
            .Select(section => new ResultSection(SectionTitle(section), section.Results.Select(ItemFor)))
            .ToList();
        _itemsById = items;

        ResultSections = sections;
        Results = sections.SelectMany(static s => s).ToList();
        IsLoading = !snapshot.IsComplete;

        var index = keepSelected is null ? -1 : Results.ToList().IndexOf(keepSelected);
        if (index >= 0)
        {
            SelectedIndex = index;
        }
        else
        {
            SelectFirst();
        }

        OnPropertyChanged(nameof(EmptyStateText));
        _ = LoadIconsAsync();
    }

    /// <summary>"Favorites" for the favorites section, "Results" for the one list of all sources; otherwise the source's name.</summary>
    private string SectionTitle(SearchSection section) => section.Kind switch
    {
        SearchSectionKind.Favorites => Loc.Get("Section_Favorites"),
        SearchSectionKind.All => Loc.Get("Section_All"),
        SearchSectionKind.Source => _providers.First(p => p.Id == section.ProviderId).DisplayName,
        _ => throw new ArgumentOutOfRangeException(nameof(section)),
    };

    /// <summary>
    /// Marks or unmarks <paramref name="item"/> as favorite. The list re-sorts (favorites first) and the
    /// selection follows the item, so the user sees where it went. Returns the new state.
    /// </summary>
    public bool ToggleFavorite(ResultItem item)
    {
        item.IsFavorite = _settings.ToggleFavorite(item.Id);
        _aggregator.Recompose();
        return item.IsFavorite;
    }

    /// <summary>
    /// Hides <paramref name="item"/> for good (until shown again in the settings). The row below it takes its place
    /// in the selection, and the status line offers to undo for a few seconds (<see cref="CanUndoHide"/>).
    /// </summary>
    public void Hide(ResultItem item)
    {
        var index = SelectedIndex;
        var wasFavorite = _settings.Hide(item.Id); // Raises HiddenChanged: the list recomposes without it.
        if (Results.Count > 0)
        {
            SelectedIndex = Math.Clamp(index, 0, Results.Count - 1);
        }

        ShowTransientStatus(Loc.Format(ActionPolicy.HiddenStatusKey, Loc.Shortcut(LauncherActions.UndoHide)), UndoOfferDuration);
        _lastHidden = (item.Id, wasFavorite);
    }

    /// <summary>A result was just hidden, and the status line still says so: Ctrl+Z shows it again.</summary>
    public bool CanUndoHide => _lastHidden is not null && TransientStatus is not null;

    /// <summary>Shows the result hidden last again (a favorite again, if it was one) and selects it.</summary>
    public void UndoHide()
    {
        if (_lastHidden is not { } hidden)
        {
            return;
        }

        _settings.Unhide(hidden.Id, favorite: hidden.WasFavorite); // Raises HiddenChanged: the list recomposes.
        var index = Results.ToList().FindIndex(r => string.Equals(r.Id, hidden.Id, StringComparison.OrdinalIgnoreCase));
        if (index >= 0)
        {
            SelectedIndex = index;
        }

        ShowTransientStatus(Loc.Get("Status_Unhidden"));
    }

    public void Dispose() => _aggregator.Dispose();


    // ----- Icons -----

    /// <summary>Loads missing icons one by one in the background, current results first.</summary>
    private async Task LoadIconsAsync()
    {
        if (_iconLoopRunning)
        {
            return;
        }

        _iconLoopRunning = true;
        try
        {
            while (true)
            {
                var next = Results.FirstOrDefault(static i => !i.IconRequested);
                if (next is null)
                {
                    break;
                }

                next.IconRequested = true;
                if (next.Result.IconKey is not { } iconKey)
                {
                    continue;
                }

                var cacheKey = (next.Result.ProviderId, iconKey);
                if (!_icons.TryGetValue(cacheKey, out var icon))
                {
                    var pixels = await LoadIconPixelsAsync(ProviderOf(next), iconKey);
                    icon = pixels is null ? null : await CreateImageSourceAsync(pixels);
                    _icons[cacheKey] = icon;
                }

                next.Icon = icon;
            }
        }
        finally
        {
            _iconLoopRunning = false;
        }
    }

    private async Task<IconPixels?> LoadIconPixelsAsync(ISearchProvider provider, string iconKey)
    {
        try
        {
            return await provider.LoadIconAsync(iconKey, IconPixelSize, CancellationToken.None);
        }
#pragma warning disable CA1031 // Providers are independent features: a failing icon shows the placeholder.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            System.Diagnostics.Debug.WriteLine($"Icon {provider.Id}:{iconKey} failed: {ex.Message}");
            return null;
        }
    }

    private static async Task<SoftwareBitmapSource?> CreateImageSourceAsync(IconPixels pixels)
    {
        try
        {
            var buffer = CryptographicBuffer.CreateFromByteArray(pixels.Bgra);
            // Not disposed: SoftwareBitmapSource keeps reading it whenever list items are re-realized;
            // closing it causes RO_E_CLOSED crashes in the media pipeline.
#pragma warning disable CA2000 // See above: the bitmap must outlive this method.
            var bitmap = SoftwareBitmap.CreateCopyFromBuffer(
                buffer, BitmapPixelFormat.Bgra8, pixels.Width, pixels.Height, BitmapAlphaMode.Premultiplied);
#pragma warning restore CA2000
            var source = new SoftwareBitmapSource();
            await source.SetBitmapAsync(bitmap);
            return source;
        }
#pragma warning disable CA1031 // Decoding foreign image data: a bad icon shows the placeholder.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            System.Diagnostics.Debug.WriteLine($"Icon conversion failed: {ex.Message}");
            return null;
        }
    }
}
