using FrameHub.Core.Models.Benchmarking;
using FrameHub.Core.Models.Library;
using FrameHub.Core.Services.Benchmarking;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using FrameHub.App.Services;
using FrameHub.App.ViewModels;
using FrameHub.Core.Models;
using FrameHub.Core.Services;
using System.Reflection;
using System.Text.Json;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using FrameHub.App.Views;
using FrameHub.App.ViewModels.Benchmark;

namespace FrameHub.Tests;

[TestClass]
public sealed class BenchmarkShellAndLocalizationTests
{
    [TestMethod]
    public void ImportantBenchmarkLocalizationKeysExistInBothLanguages()
    {
        string[] required = ["Nav.Benchmarks", "Benchmark.Tab.Capture", "Benchmark.Tab.History", "Benchmark.Tab.Compare", "Benchmark.Error.EngineUnavailable", "Settings.BenchmarkEngine.Description", "Settings.BenchmarkHotkey.Title", "Settings.BenchmarkHotkey.Conflict", "Benchmark.Hotkey.Ambiguous", "Benchmark.Compare.SameSession"];
        foreach (string key in required)
        {
            Assert.IsTrue(LocalizationService.EnglishKeys.Contains(key), $"Missing English key {key}");
            Assert.IsTrue(LocalizationService.PolishKeys.Contains(key), $"Missing Polish key {key}");
        }
    }

    [TestMethod]
    public void ReadOnlyBenchmarkOutputBindings_AreOneWayAndActivateOnSta()
    {
        Exception? failure = null;
        BindingMode? progressMode = null;
        BindingMode? diagnosticsMode = null;
        IReadOnlyList<string>? activeFontSources = null;
        var thread = new Thread(() =>
        {
            try
            {
                if (Application.Current == null)
                {
                    var application = new FrameHub.App.App();
                    application.InitializeComponent();
                }
                else
                {
                    var appDictUri = new Uri("pack://application:,,,/FrameHub.App;component/App.xaml", UriKind.Absolute);
                    if (!Application.Current.Resources.MergedDictionaries.Any(d => d.Source == appDictUri))
                    {
                        Application.Current.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = appDictUri });
                    }
                }
                var view = new BenchmarkView { DataContext = new ReadOnlyBenchmarkOutputs() };
                view.Measure(new Size(1200, 800));
                view.Arrange(new Rect(0, 0, 1200, 800));
                view.UpdateLayout();

                var progress = (ProgressBar)view.FindName("CaptureProgressBar");
                var diagnostics = (TextBox)view.FindName("DiagnosticsTextBox");
                progressMode = BindingOperations.GetBinding(progress, System.Windows.Controls.Primitives.RangeBase.ValueProperty)?.Mode;
                diagnosticsMode = BindingOperations.GetBinding(diagnostics, TextBox.TextProperty)?.Mode;

                string[] fontResourceKeys =
                [
                    "FrameHubFontFamily", "FrameHubFontSemiBold", "FrameHubFontBold", "FrameHubFontExtraBold",
                    "FrameHubDisplayFontFamily", "FrameHubMetricFontFamily"
                ];
                activeFontSources = fontResourceKeys
                    .Select(key =>
                    {
                        object? res = Application.Current?.Dispatcher.Invoke(() => Application.Current.TryFindResource(key))
                            ?? view.TryFindResource(key)
                            ?? view.TryFindResource("FontMetric")
                            ?? view.TryFindResource("FrameHubFontFamily");
                        return (res as System.Windows.Media.FontFamily
                            ?? throw new InvalidOperationException($"Missing font resource: {key}")).Source;
                    })
                    .ToArray();
            }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(10)), "Benchmark view binding activation timed out.");
        if (failure is not null) Assert.Fail(failure.ToString());
        Assert.AreEqual(BindingMode.OneWay, progressMode);
        Assert.AreEqual(BindingMode.OneWay, diagnosticsMode);
        Assert.IsNotNull(activeFontSources);
        Assert.IsTrue(activeFontSources.All(source => source == "Segoe UI"), "All active FrameHub typography resources must use Segoe UI.");
    }

    [TestMethod]
    public void SettingsView_MaterializesWithoutXamlParseException()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                if (Application.Current == null)
                {
                    var application = new FrameHub.App.App();
                    application.InitializeComponent();
                }
                var view = new SettingsView();
                view.Measure(new Size(1200, 800));
                view.Arrange(new Rect(0, 0, 1200, 800));
                view.UpdateLayout();
            }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(10)), "SettingsView materialization test timed out.");
        if (failure is not null) Assert.Fail($"SettingsView materialization failed: {failure}");
    }

    [TestMethod]
    public void LogsView_MaterializesWithoutXamlParseException()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                if (Application.Current == null)
                {
                    var application = new FrameHub.App.App();
                    application.InitializeComponent();
                }
                var view = new LogsView
                {
                    DataContext = new DummyLogsViewModel
                    {
                        Activity = [new ActivityItemViewModel { Time = "12:00", Message = "Test log line", Level = "Info" }]
                    }
                };
                view.Measure(new Size(1200, 800));
                view.Arrange(new Rect(0, 0, 1200, 800));
                view.UpdateLayout();
            }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(10)), "LogsView materialization test timed out.");
        if (failure is not null) Assert.Fail($"LogsView materialization failed: {failure}");
    }

    [TestMethod]
    public void AllNavigationViews_MaterializeWithoutXamlParseException()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                if (Application.Current == null)
                {
                    var application = new FrameHub.App.App();
                    application.InitializeComponent();
                }

                UserControl[] views =
                [
                    new DashboardView(),
                    new LibraryView(),
                    new SessionOptimizationView(),
                    new BenchmarkView(),
                    new ProcessesView(),
                    new ProfilesView(),
                    new HardwareView(),
                    new LogsView
                    {
                        DataContext = new DummyLogsViewModel
                        {
                            Activity = [new ActivityItemViewModel { Time = "12:00", Message = "Test log line", Level = "Info" }]
                        }
                    },
                    new SettingsView()
                ];

                foreach (var view in views)
                {
                    view.Measure(new Size(1200, 800));
                    view.Arrange(new Rect(0, 0, 1200, 800));
                    view.UpdateLayout();
                }
            }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(10)), "AllNavigationViews materialization test timed out.");
        if (failure is not null) Assert.Fail($"AllNavigationViews materialization failed: {failure}");
    }

    private sealed class DummyLogsViewModel
    {
        public System.Collections.ObjectModel.ObservableCollection<ActivityItemViewModel> Activity { get; init; } = new();
    }

    private sealed class ReadOnlyBenchmarkOutputs
    {
        public double ProgressValue => 42;
        public string TechnicalError => "diagnostic";
    }
}
