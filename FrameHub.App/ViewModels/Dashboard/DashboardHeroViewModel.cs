using System.ComponentModel;
using System.Windows.Input;
using System.Windows.Media;
using FrameHub.App.Helpers;
using FrameHub.App.Services;
using FrameHub.App.ViewModels.Library;
using FrameHub.Core.Models.Library;
using FrameHub.Core.Models.SessionOptimization;
using FrameHub.Core.Services;

namespace FrameHub.App.ViewModels;

/// <summary>A game in the dashboard's quick switcher.</summary>
public sealed record DashboardGameTile(LibraryItem Item, bool IsSelected)
{
    public string Name => Item.DisplayName;
    public string Initials => GameArt.Initials(Item.DisplayName);
}

/// <summary>
/// The chosen game as the dashboard shows it: its art, what will run it and what launching would
/// suspend. The choice itself belongs to the session bar, the rules to the session coordinator.
/// </summary>
public sealed class DashboardHeroViewModel : ViewModelBase, IDisposable
{
    private const int TileCount = 5;

    private readonly LocalizationService _localization;
    private readonly AppRuntimeService _runtime;
    private readonly Func<SessionOptimizationSettings> _sessionSettings;
    private LibraryItem? _artGame;
    private bool _isActive;

    public DashboardHeroViewModel(LocalizationService localization, AppRuntimeService runtime, SessionBarViewModel sessionBar,
        Func<SessionOptimizationSettings> sessionSettings)
    {
        _localization = localization;
        _runtime = runtime;
        _sessionSettings = sessionSettings;
        SessionBar = sessionBar;
        SelectCommand = new RelayCommand(tile => Select(tile as DashboardGameTile), _ => SessionBar.CanChangeGame);
        BenchmarkCommand = new RelayCommand(_ => Request(BenchmarkRequested), _ => CanBenchmark);
        SettingsCommand = new RelayCommand(_ => Request(SettingsRequested));
    }

    public SessionBarViewModel SessionBar { get; }
    public Action<LibraryItem>? BenchmarkRequested { get; set; }
    public Action<LibraryItem>? SettingsRequested { get; set; }
    public ICommand SelectCommand { get; }
    public ICommand BenchmarkCommand { get; }
    public ICommand SettingsCommand { get; }

    private bool CanBenchmark => Game is { Type: LibraryItemType.Game, AllowBenchmark: true };

    public string BenchmarkText => _localization.T("Library.Benchmark");
    public string SettingsText => _localization.T("Dashboard.Hero.GameSettings");
    public string RunningText => _localization.T("Dashboard.Gaming.Running");
    public string ChangeText => _localization.T("Dashboard.Hero.Change");
    public string SetProfileText => _localization.T("Dashboard.Hero.SetProfile");
    public string SessionSettingsText => _localization.T("Dashboard.Hero.SessionSettings");

    /// <summary>The chosen game, for the picture shown when there is no banner.</summary>
    public LibraryItem? Game => SessionBar.SelectedGame;

    /// <summary>A game that could have a CPU profile and has none: the hero offers to set one.</summary>
    public bool NeedsProfile { get; private set; }
    public bool ShowGameActions => !NeedsProfile;

    public string Detail { get; private set; } = string.Empty;
    public string SuspendText { get; private set; } = string.Empty;
    /// <summary>A short window has one line for both what runs the game and how much would be suspended.</summary>
    public string CompactDetail { get; private set; } = string.Empty;
    public bool HasSuspendText => SuspendText.Length > 0;
    public IReadOnlyList<DashboardGameTile> Tiles { get; private set; } = [];
    public bool HasTiles => Tiles.Count > 1;
    public string MoreText { get; private set; } = string.Empty;
    public bool HasMore => MoreText.Length > 0;

    /// <summary>Wide library art of the chosen game; null draws the plain surface.</summary>
    public ImageSource? Art { get; private set; }

    public void Activate()
    {
        if (!_isActive)
        {
            SessionBar.PropertyChanged += OnSessionBarChanged;
            _isActive = true;
        }
        Refresh();
    }

    public void Deactivate()
    {
        SessionBar.PropertyChanged -= OnSessionBarChanged;
        _isActive = false;
    }

    private void Refresh()
    {
        LibraryItem? game = Game;
        Detail = game is null ? string.Empty : DescribeGame(game);
        NeedsProfile = game is { Source: not LibrarySource.Riot } && ProfileService.FindLinked(_runtime.Profiles, game) is null;
        RefreshSuspension(game);
        RefreshTiles(game);
        if (!ReferenceEquals(game, _artGame))
        {
            _artGame = game;
            Art = null;
            if (game != null) _ = LoadArtAsync(game);
        }

        OnPropertyChanged(string.Empty);
    }

    public void Dispose() => Deactivate();

    private void RefreshSuspension(LibraryItem? game)
    {
        if (game is null || SessionBar.ShowSessionList)
        {
            SuspendText = string.Empty;
            CompactDetail = Detail;
            return;
        }

        IReadOnlyList<string> rules = EnabledRuleNames(game);
        SuspendText = DescribeSuspension(rules);
        CompactDetail = rules.Count == 0 ? Detail : $"{Detail} · {CountRules(rules.Count)}";
    }

    private string CountRules(int count) =>
        string.Format(_localization.UiCulture, _localization.T("Dashboard.Hero.SuspendsCount." + PluralForm.Of(count)), count);

    private void OnSessionBarChanged(object? sender, PropertyChangedEventArgs e)
    {
        // An empty name means the bar re-presented everything: game, session state or language.
        if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(SessionBarViewModel.SelectedGame)) Refresh();
    }

    private void Select(DashboardGameTile? tile)
    {
        if (tile != null) SessionBar.SelectedGame = SessionBar.Games.FirstOrDefault(game => game.Id == tile.Item.Id);
    }

    private void Request(Action<LibraryItem>? request)
    {
        if (Game is { } game) request?.Invoke(game);
    }

    /// <summary>The first games, with the chosen one always among them.</summary>
    private void RefreshTiles(LibraryItem? selected)
    {
        var shown = SessionBar.Games.Take(TileCount).ToList();
        var hiddenChoice = SessionBar.Games.Skip(TileCount).FirstOrDefault(game => game.Id == selected?.Id);
        if (hiddenChoice != null) shown[^1] = hiddenChoice;

        Tiles = shown.Select(game => new DashboardGameTile(game, game.Id == selected?.Id)).ToList();
        int hidden = SessionBar.Games.Count - shown.Count;
        MoreText = hidden > 0 ? "+" + hidden : string.Empty;
    }

    private string DescribeGame(LibraryItem game)
    {
        var parts = new List<string> { game.Source == LibrarySource.Riot ? "Riot Games" : game.Source.ToString() };
        if (game.Source != LibrarySource.Riot) parts.Add(DescribeProfile(game));
        return string.Join(" · ", parts);
    }

    private string DescribeProfile(LibraryItem game)
    {
        if (ProfileService.FindLinked(_runtime.Profiles, game) is not { } profile) return _localization.T("Dashboard.Hero.NoProfile");

        (string key, int count) = CpuSelectionLabel.Describe(profile, _runtime.Cores);
        return string.Format(_localization.UiCulture, _localization.T("Dashboard.Hero.Profile"),
            string.Format(_localization.UiCulture, _localization.T(key), count),
            PriorityService.Translate(profile.Priority, _localization.CurrentLanguage).ToLower(_localization.UiCulture));
    }

    private IReadOnlyList<string> EnabledRuleNames(LibraryItem game) =>
        _runtime.SessionOptimizationCoordinator.BuildRules(_sessionSettings(), game)
            .Where(rule => rule.IsEnabled)
            .Select(rule => SessionDisplayText.RuleName(rule.Id, rule.DisplayName, _localization))
            .ToList();

    private string DescribeSuspension(IReadOnlyList<string> rules) =>
        rules.Count == 0
            ? _localization.T("Dashboard.Hero.SuspendsNothing")
            : string.Format(_localization.UiCulture, _localization.T("Dashboard.Hero.Suspends"), string.Join(", ", rules));

    private async Task LoadArtAsync(LibraryItem game)
    {
        ImageSource? art = await GameIconCache.LoadHeroAsync(game);
        if (!ReferenceEquals(_artGame, game)) return;
        Art = art;
        OnPropertyChanged(nameof(Art));
    }
}
