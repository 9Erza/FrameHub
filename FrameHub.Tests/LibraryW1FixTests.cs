using System.IO;
using FrameHub.App.Services;
using FrameHub.App.ViewModels;
using FrameHub.App.ViewModels.Library;
using FrameHub.Core.Models;
using FrameHub.Core.Models.Library;
using FrameHub.Core.Services;
using FrameHub.Core.Services.Library;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FrameHub.Tests;

/// <summary>
/// W1 B (FH-100-002/003/005/007): Library entry behavior, honest scan naming,
/// selection safety, and localization parity. Presentation wording only — scan,
/// launch, profile, and CPU backend semantics are untouched.
/// </summary>
[TestClass]
public sealed class LibraryW1FixTests
{
    private string _tempDirectory = null!;

    [TestInitialize]
    public void Setup()
    {
        _tempDirectory = Path.Combine(Path.GetTempPath(), "FrameHub.LibraryW1", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDirectory);
    }

    [TestCleanup]
    public void TearDown()
    {
        if (Directory.Exists(_tempDirectory))
        {
            try { Directory.Delete(_tempDirectory, true); } catch { }
        }
    }

    [TestMethod]
    public void ScanAllLabel_IsHonestAboutPlatformScope()
    {
        using var host = CreateHost();
        string en = LocalizationService.Translate("Library.ScanAll", "en");
        string pl = LocalizationService.Translate("Library.ScanAll", "pl");

        Assert.AreNotEqual("Scan all", en, "FH-100-003: ScanAll must not promise custom folders.");
        Assert.AreNotEqual("Skanuj wszystko", pl, "FH-100-003: ScanAll must not promise custom folders.");
        StringAssert.Contains(en, "Steam", "FH-100-003: honest scan label names the platform scope.");
        StringAssert.Contains(en, "Riot", "FH-100-003: honest scan label names the platform scope.");
        StringAssert.Contains(pl, "Steam", "FH-100-003: honest scan label names the platform scope.");
        StringAssert.Contains(pl, "Riot", "FH-100-003: honest scan label names the platform scope.");
        Assert.IsNotNull(host.ViewModel.ScanCustomCommand, "Custom-folder scan must stay a separate action.");
    }

    [TestMethod]
    public void ManageTitle_IsSecondaryManualEntry()
    {
        string en = LocalizationService.Translate("Library.ManageTitle", "en");
        string pl = LocalizationService.Translate("Library.ManageTitle", "pl");

        Assert.AreEqual("Add game or app", en, "FH-100-003: manage section is the secondary manual entry.");
        Assert.AreEqual("Dodaj grę lub aplikację", pl, "FH-100-003: manage section is the secondary manual entry.");
    }

    [TestMethod]
    public void NewHintKeys_ExistInBothLanguages()
    {
        foreach (string key in new[] { "Library.SelectHint", "Library.ConfigureAction", "Library.InspectorTitle" })
        {
            Assert.AreNotEqual(key, LocalizationService.Translate(key, "en"), $"Missing English key: {key}");
            Assert.AreNotEqual(key, LocalizationService.Translate(key, "pl"), $"Missing Polish key: {key}");
        }

        string formatted = string.Format(LocalizationService.Translate("Library.InspectorTitle", "en"), "Doom");
        StringAssert.Contains(formatted, "Doom", "Inspector title must name the selected game.");
    }

    [TestMethod]
    public void ManageForm_StartsCollapsedInPopulatedLibrary()
    {
        using var host = CreateHost();
        Assert.IsTrue(host.ViewModel.HasLibraryItems, "Test precondition: library must be populated.");
        Assert.IsFalse(host.ViewModel.ShowManageLibrary, "FH-100-003: manual form starts collapsed on entry.");
    }

    [TestMethod]
    public void NavigationEntry_CollapsesManageFormWhenPopulated()
    {
        using var host = CreateHost();
        host.ViewModel.ShowManageLibrary = true;

        host.ViewModel.Activate();

        Assert.IsFalse(host.ViewModel.ShowManageLibrary, "FH-100-003: entering a populated library collapses the manual form.");
    }

    [TestMethod]
    public void ManageOpenCommands_NeverToggleClosed()
    {
        using var host = CreateHost();
        host.ViewModel.ShowManageLibrary = true;

        host.ViewModel.OpenManageLibraryCommand.Execute(null);
        Assert.IsTrue(host.ViewModel.ShowManageLibrary, "FH-100-003: opening must not accidentally close the form.");

        host.ViewModel.ShowManageLibrary = false;
        host.ViewModel.OpenManageLibraryCommand.Execute(null);
        Assert.IsTrue(host.ViewModel.ShowManageLibrary, "FH-100-003: open command reveals the form.");

        host.ViewModel.OpenManageLibraryCommand.Execute(null);
        Assert.IsTrue(host.ViewModel.ShowManageLibrary, "FH-100-003: repeated open stays open.");
    }

    [TestMethod]
    public void SelectingGame_NeverLaunchesNorApplies()
    {
        using var host = CreateHost();
        var game = host.Items.First(item => item.Id == "doom");

        host.ViewModel.SelectItemCommand.Execute(game);

        Assert.AreSame(game, host.ViewModel.SelectedItem, "Selection must track the chosen row.");
        Assert.AreEqual(0, host.Launcher.LaunchCalls, "FH-100-007: selection must not launch the game.");
        Assert.IsNull(host.ViewModel.SelectedOptimizationProfile, "FH-100-007: selection must not create or apply a profile.");
        StringAssert.Contains(host.ViewModel.InspectorTitle, game.DisplayName, "FH-100-007: inspector headline names the game.");
    }

    [TestMethod]
    public void SelectingRiotGame_StaysSafe()
    {
        using var host = CreateHost();
        var league = host.Items.First(item => item.Id == "riot-lol");

        host.ViewModel.SelectedItem = league;

        Assert.AreEqual(0, host.Launcher.LaunchCalls, "FH-100-007: selecting a Riot game must not launch anything.");
        Assert.AreEqual("Open in Riot Client", host.ViewModel.LaunchText, "Riot launch wording unchanged.");
        Assert.IsNotNull(host.ViewModel.ApplyProfileButtonTooltip, "Riot protection note must stay visible.");
    }

    [TestMethod]
    public void FilterNoMatch_KeepsPopulatedLibraryState()
    {
        using var host = CreateHost();
        host.ViewModel.SearchText = "zzz-no-such-game-zzz";

        Assert.IsTrue(host.ViewModel.HasLibraryItems, "Filter must not empty the library itself.");
        Assert.IsTrue(host.ViewModel.HasNoFilteredItems, "No-match filter must surface the empty-filter state.");
        Assert.IsFalse(host.ViewModel.HasFilteredItems, "No-match filter must list nothing.");
    }

    [TestMethod]
    public void LibraryViewXaml_KeepsScopedDarkMenuAndHints()
    {
        string? repoRoot = FindRepoRoot();
        if (repoRoot == null)
        {
            Assert.Inconclusive("Repository source root was not discoverable from the test assembly location.");
        }

        string xaml = File.ReadAllText(Path.Combine(repoRoot, "FrameHub.App", "Views", "LibraryView.xaml"));
        StringAssert.Contains(xaml, "LibraryScanContextMenu", "FH-100-002: scoped dark ContextMenu style must exist.");
        StringAssert.Contains(xaml, "LibraryScanMenuItem", "FH-100-002: scoped dark MenuItem style must exist.");
        StringAssert.Contains(xaml, "<ControlTemplate TargetType=\"ContextMenu\">", "FH-100-002: ContextMenu must carry an explicit template (Border + ItemsPresenter), otherwise Aero2 paints the system gutter.");
        StringAssert.Contains(xaml, "<ItemsPresenter", "FH-100-002: ContextMenu template must host an ItemsPresenter.");
        Assert.IsFalse(xaml.Contains("MenuBrush"), "FH-100-002: no system menu brush may be referenced in the scan menu.");
        StringAssert.Contains(xaml, "{Binding SelectHintText}", "FH-100-007: visible selection hint must stay bound.");
        StringAssert.Contains(xaml, "ConfigureActionText", "FH-100-007: discreet row affordance must stay bound.");
        StringAssert.Contains(xaml, "{Binding InspectorTitle}", "FH-100-007: inspector headline must stay bound.");
    }

    [TestMethod]
    public void ProfileEditor_KeepsAllCpuOptionsAndReachableSave()
    {
        string? repoRoot = FindRepoRoot();
        if (repoRoot == null)
        {
            Assert.Inconclusive("Repository source root was not discoverable from the test assembly location.");
        }

        string xaml = File.ReadAllText(Path.Combine(repoRoot, "FrameHub.App", "Views", "LibraryView.xaml"));

        // All CPU editor bindings must survive the FH-100-005 reachability fix.
        foreach (string binding in new[]
        {
            "{Binding CoreMap}",
            "{Binding AvailableOptimizationModes}",
            "{Binding AvailablePriorities}",
            "{Binding SelectAllCoresCommand}",
            "{Binding ClearAllCoresCommand}",
            "{Binding DisableSmtCommand}",
            "{Binding DisableECoresCommand}",
        })
        {
            StringAssert.Contains(xaml, binding, $"FH-100-005: CPU option binding {binding} must be preserved.");
        }

        // Exactly one existing save CTA, still wired to the same command.
        int saveCount = CountOccurrences(xaml, "{Binding CreateUpdateProfileCommand}");
        Assert.AreEqual(1, saveCount, "FH-100-005: the single existing save CTA must stay wired to CreateUpdateProfileCommand (no duplication, no removal).");

        // The CTA is docked below the scrolling editor, so it stays reachable however many cores there are.
        int footer = xaml.IndexOf("x:Name=\"CpuProfileFooter\" DockPanel.Dock=\"Bottom\"", StringComparison.Ordinal);
        int map = xaml.IndexOf("<views:CpuCoreMap", StringComparison.Ordinal);
        int save = xaml.IndexOf("{Binding CreateUpdateProfileCommand}", StringComparison.Ordinal);
        Assert.IsTrue(footer >= 0 && footer < save && save < map, "FH-100-005: the save CTA must sit in the docked footer, not after the core map.");
    }

    [TestMethod]
    public void CreateUpdateProfile_SavesAndReadsBackInIsolatedData()
    {
        // Isolated data dir: profiles.json round-trips through this directory only.
        string? previousDataDir = Environment.GetEnvironmentVariable("FRAMEHUB_DATA_DIR");
        string isolatedDir = Path.Combine(_tempDirectory, "data");
        Directory.CreateDirectory(isolatedDir);
        Environment.SetEnvironmentVariable("FRAMEHUB_DATA_DIR", isolatedDir);
        try
        {
            using var host = CreateHost();
            var game = host.Items.First(item => item.Id == "doom");

            // Dummy process name that cannot match any live process, so the
            // trailing ApplyProfileNow inside the command is a fail-closed no-op.
            game.Item.ProcessName = "FrameHubW1DummyNoSuchProc";
            game.Item.ExecutablePath = @"C:\FrameHubW1Dummy\Game.exe";

            host.ViewModel.SelectItemCommand.Execute(game);
            Assert.IsTrue(host.ViewModel.CreateUpdateProfileCommand.CanExecute(null), "FH-100-005: save CTA must be enabled once a game with a process name is selected.");

            host.ViewModel.CreateUpdateProfileCommand.Execute(null);

            Assert.IsNotNull(host.ViewModel.SelectedOptimizationProfile, "FH-100-005: executing the save CTA must produce a profile.");
            Assert.AreEqual("FrameHubW1DummyNoSuchProc", host.ViewModel.SelectedOptimizationProfile.ProcessName, true, "FH-100-005: saved profile must carry the normalized process identity.");
            Assert.AreNotEqual(0, host.ViewModel.SelectedOptimizationProfile.AffinityMask, "FH-100-005: saved profile must carry a core mask.");
            Assert.IsTrue(host.ViewModel.HasSelectedOptimizationProfile, "FH-100-005: editor must report a linked profile after save.");

            // Runtime re-reads profiles.json from disk after every save, so the
            // in-memory collection below is already the on-disk readback.
            var reread = host.Runtime.Profiles.FirstOrDefault(p => p.Id.Equals(host.ViewModel.SelectedOptimizationProfile.Id, StringComparison.OrdinalIgnoreCase));
            Assert.IsNotNull(reread, "FH-100-005: saved profile must read back from isolated storage.");
            Assert.AreEqual(host.ViewModel.SelectedOptimizationProfile.AffinityMask, reread.AffinityMask, "FH-100-005: read-back mask must match the saved mask.");
            Assert.IsTrue(File.Exists(Path.Combine(isolatedDir, "profiles.json")), "FH-100-005: profiles must persist inside the isolated data dir.");
        }
        finally
        {
            Environment.SetEnvironmentVariable("FRAMEHUB_DATA_DIR", previousDataDir);
        }
    }

    [TestMethod]
    public void LocalizedTypeLabels_PreserveEnumSelection()
    {
        using var host = CreateHost();
        host.ViewModel.NewItemType = LibraryItemType.BackgroundApp;
        host.ViewModel.RefreshTexts();
        Assert.AreEqual(LibraryItemType.BackgroundApp, host.ViewModel.NewItemType);
        foreach (string key in new[] { "Library.Type.Game", "Library.Type.App", "Library.Type.BackgroundApp", "Library.Type.Launcher" })
        {
            Assert.AreNotEqual(key, LocalizationService.Translate(key, "pl"));
            Assert.AreNotEqual(key, LocalizationService.Translate(key, "en"));
        }
    }

    [TestMethod]
    public void FilterSelectionSurvivesTextRefreshWithBoundComboBox()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                using var host = CreateHost();
                var combo = new System.Windows.Controls.ComboBox { ItemsSource = host.ViewModel.FilterLabels, DataContext = host.ViewModel };
                combo.SetBinding(System.Windows.Controls.ComboBox.SelectedIndexProperty,
                    new System.Windows.Data.Binding(nameof(LibraryViewModel.SelectedFilterIndex)) { Mode = System.Windows.Data.BindingMode.TwoWay });
                combo.SelectedIndex = 2;
                Assert.AreEqual(2, host.ViewModel.SelectedFilterIndex);
                host.Localization.SetLanguage("pl");
                host.ViewModel.RefreshTexts();
                Assert.AreEqual(2, host.ViewModel.SelectedFilterIndex);
                Assert.AreEqual(2, combo.SelectedIndex);
                Assert.AreEqual(host.ViewModel.FilterLabels[2], combo.SelectedItem);
            }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(30)));
        if (failure is not null) Assert.Fail(failure.ToString());
    }

    [TestMethod]
    public void LanguageChange_PreservesTypeAndJumpMode()
    {
        using var host = CreateHost();
        host.Localization.SetLanguage("pl");
        host.ViewModel.RefreshTexts();
        host.ViewModel.NewItemType = LibraryItemType.Launcher;
        host.ViewModel.Cs2Optimization.SelectedCs2JumpBindMode = host.ViewModel.Cs2Optimization.Cs2JumpBindModes[1];
        host.Localization.SetLanguage("en");
        host.ViewModel.RefreshTexts();
        Assert.AreEqual(LibraryItemType.Launcher, host.ViewModel.NewItemType);
        Assert.AreEqual("Scroll down", host.ViewModel.Cs2Optimization.SelectedCs2JumpBindMode);
        Assert.AreEqual("Game", host.ViewModel.GameTypeText);
        Assert.AreEqual("Launcher", host.ViewModel.LauncherTypeText);
        host.Localization.SetLanguage("pl");
        host.ViewModel.RefreshTexts();
        Assert.AreEqual("Scroll w dół", host.ViewModel.Cs2Optimization.SelectedCs2JumpBindMode);
        Assert.AreEqual("Gra", host.ViewModel.GameTypeText);
        Assert.AreEqual(LibraryItemType.Launcher, host.ViewModel.NewItemType);
    }

    [TestMethod]
    public void LibraryView_Cs2TabsResolveBindingsOnTheirChildViewModel()
    {
        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !Directory.Exists(Path.Combine(root.FullName, "FrameHub.App", "Views"))) root = root.Parent;
        Assert.IsNotNull(root);
        string xaml = File.ReadAllText(Path.Combine(root.FullName, "FrameHub.App", "Views", "LibraryView.xaml"));
        var tabs = System.Text.RegularExpressions.Regex.Matches(
            xaml,
            @"<TabItem\b(?=[^>]*DataContext=""\{Binding Cs2Optimization\}"")[^>]*>[\s\S]*?</TabItem>");
        Assert.AreEqual(2, tabs.Count);
        Assert.IsFalse(xaml.Contains("Cs2SteamCloudWarningText", StringComparison.Ordinal));

        foreach (System.Text.RegularExpressions.Match tab in tabs)
        {
            string childContext = tab.Value.Replace("DataContext=\"{Binding Cs2Optimization}\"", string.Empty, StringComparison.Ordinal);
            string content = System.Text.RegularExpressions.Regex.Replace(
                childContext,
                @"<DataTemplate\b[\s\S]*?</DataTemplate>",
                string.Empty);
            foreach (System.Text.RegularExpressions.Match binding in System.Text.RegularExpressions.Regex.Matches(
                content,
                @"\{Binding\s+([A-Za-z_][A-Za-z0-9_]*)"))
            {
                string propertyName = binding.Groups[1].Value;
                Assert.IsNotNull(
                    typeof(Cs2OptimizationViewModel).GetProperty(propertyName),
                    $"CS2 tab binding '{propertyName}' must resolve on the child view model.");
            }
        }
    }

    [TestMethod]
    public void CloseDetails_DeselectsWithoutLaunching()
    {
        using var host = CreateHost();
        host.ViewModel.SelectItemCommand.Execute(host.Items[0]);
        host.ViewModel.Cs2Optimization.BackToLibraryCommand.Execute(null);
        Assert.IsNull(host.ViewModel.SelectedItem);
        Assert.AreEqual(0, host.Launcher.LaunchCalls);
    }
    [TestMethod]
    public void FilterChips_CountTheirGames_AndAnUnchangedRefreshKeepsTheList()
    {
        using var host = CreateHost();
        var vm = host.ViewModel;
        int all = vm.Items.Count;

        Assert.AreEqual(all, vm.FilterLabels[0].Count);
        Assert.AreEqual(vm.Items.Count(item => item.IsExecutableMissing), vm.FilterLabels[4].Count);
        StringAssert.Contains(vm.FilterLabels[0].Text, $"· {all}");

        int resets = 0;
        vm.FilteredItems.CollectionChanged += (_, _) => resets++;
        vm.RefreshFilteredItems();
        Assert.AreEqual(0, resets, "A status refresh must not rebuild the grid and lose the scroll position.");

        vm.SearchText = "doom";
        Assert.AreEqual(1, vm.FilteredItems.Count);
        Assert.AreEqual(all, vm.FilterLabels[0].Count, "Chip counts describe the library, not the search.");
    }

    [TestMethod]
    public void CoverTile_StatesTheOneFactThatMatters()
    {
        using var host = CreateHost();
        var doom = host.Items.Single(item => item.Id == "doom");
        var riot = host.Items.Single(item => item.Id == "riot-lol");

        Assert.AreEqual(("File missing", "Warning"), (doom.TileNote, doom.TileTone));
        Assert.AreEqual("DE", doom.Initials);
        Assert.AreEqual("Warning", riot.TileTone);

        doom.Item.ExecutablePath = null;
        Assert.AreEqual(("No profile", "Muted"), (doom.TileNote, doom.TileTone));
        riot.Item.ExecutablePath = null;
        riot.Item.LaunchPath = null;
        Assert.AreEqual(("Riot Client", "Muted"), (riot.TileNote, riot.TileTone));
    }

    private static int CountOccurrences(string text, string value)
    {
        int count = 0;
        int index = 0;
        while ((index = text.IndexOf(value, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += value.Length;
        }

        return count;
    }

    private static string? FindRepoRoot()
    {
        string? directory = Path.GetDirectoryName(typeof(LibraryW1FixTests).Assembly.Location);
        while (directory != null && !Directory.Exists(Path.Combine(directory, "FrameHub.App")))
        {
            directory = Path.GetDirectoryName(directory);
        }

        return directory;
    }

    private Host CreateHost()
    {
        string libraryPath = Path.Combine(_tempDirectory, $"library-{Guid.NewGuid():N}.json");
        var libraryService = new LibraryService(libraryPath);
        libraryService.SaveItems(new[]
        {
            new LibraryItem
            {
                Id = "doom",
                DisplayName = "Doom Eternal",
                Source = LibrarySource.Steam,
                Type = LibraryItemType.Game,
                ProcessName = "DOOMx64",
                ExecutablePath = @"C:\Games\Doom\DOOMx64.exe",
                AllowBenchmark = true
            },
            new LibraryItem
            {
                Id = "riot-lol",
                DisplayName = "League of Legends",
                Source = LibrarySource.Riot,
                Type = LibraryItemType.Game,
                ProcessName = "League of Legends",
                ExecutablePath = @"C:\Riot Games\League of Legends\Game\League of Legends.exe",
                LaunchPath = @"C:\ProgramData\Microsoft\Windows\Start Menu\Programs\Riot Games\League of Legends.lnk",
                AllowBenchmark = false
            }
        });

        var observationProvider = new ProcessObservationSnapshotProvider(
            timeToLive: TimeSpan.Zero,
            enumerate: () => new List<ProcessObservation>(),
            clock: () => DateTimeOffset.UtcNow);
        var scanner = new ProcessScannerService(new ProcessService(), observationProvider);
        var launcher = new CountingLaunchService();

        string settingsPath = Path.Combine(_tempDirectory, $"settings-{Guid.NewGuid():N}.json");
        var runtime = new AppRuntimeService(settingsPath);
        var localization = new LocalizationService(runtime.SettingsService);
        var viewModel = new LibraryViewModel(localization, runtime, libraryService, scanner, launcher);
        return new Host(viewModel, runtime, launcher, viewModel.Items.ToList(), localization);
    }

    private sealed record Host(
        LibraryViewModel ViewModel,
        AppRuntimeService Runtime,
        CountingLaunchService Launcher,
        List<LibraryItemViewModel> Items,
        LocalizationService Localization) : IDisposable
    {
        public void Dispose()
        {
            ViewModel.Dispose();
            Runtime.Dispose();
        }
    }

    private sealed class CountingLaunchService : IAppLibraryLaunchService
    {
        public int LaunchCalls { get; private set; }

        public LibraryLaunchResult Launch(LibraryItem? item)
        {
            LaunchCalls++;
            return LibraryLaunchResult.Ok();
        }
    }
}
