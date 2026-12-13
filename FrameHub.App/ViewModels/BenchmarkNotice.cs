using System.Windows.Input;
using FrameHub.App.Controls;
using FrameHub.App.Services;

namespace FrameHub.App.ViewModels;

/// <summary>One button of the benchmark page's notice.</summary>
public sealed record BenchmarkNoticeAction(string Text, ICommand Command, bool StartsRun = false);

/// <summary>What the benchmark page says above its content when a measurement cannot run or has failed.</summary>
/// <param name="Replaces">The panel status line this notice already says, so it is not shown twice.</param>
public sealed record BenchmarkNotice(
    NoticeSeverity Severity, string Title, string Detail,
    BenchmarkNoticeAction Action, BenchmarkNoticeAction? Secondary = null, string? Replaces = null)
{
    internal sealed record State(bool EngineReady, bool MultipleInstances, string? FailureCode, string FailureText);

    internal sealed record Commands(ICommand CheckEngine, ICommand OpenLog, ICommand Start, ICommand Refresh);

    /// <summary>The most blocking problem first: no engine, then a failed run, then an ambiguous game.</summary>
    internal static BenchmarkNotice? For(LocalizationService text, State state, Commands commands)
    {
        if (!state.EngineReady) return EngineMissing(text, commands);
        if (state.FailureCode is not null) return Failed(text, state, commands);
        return state.MultipleInstances ? Ambiguous(text, commands) : null;
    }

    private static BenchmarkNotice EngineMissing(LocalizationService text, Commands commands) => new(
        NoticeSeverity.Error, text.T("Benchmark.Notice.EngineTitle"), text.T("Benchmark.Notice.EngineDetail"),
        new(text.T("Benchmark.Notice.CheckAgain"), commands.CheckEngine),
        new(text.T("Benchmark.Notice.OpenLog"), commands.OpenLog),
        text.T("Benchmark.Error.EngineUnavailable"));

    private static BenchmarkNotice Failed(LocalizationService text, State state, Commands commands)
    {
        bool identityChanged = state.FailureCode == "target_identity_changed";
        return new(
            NoticeSeverity.Error,
            text.T(identityChanged ? "Benchmark.Notice.IdentityTitle" : "Benchmark.Error.Capture"),
            identityChanged ? text.T("Benchmark.Notice.IdentityDetail") : DetailOfFailure(text, state.FailureText),
            new(text.T("Benchmark.Notice.NewRun"), commands.Start, StartsRun: true),
            new(text.T("Benchmark.Notice.OpenLog"), commands.OpenLog),
            state.FailureText);
    }

    private static string DetailOfFailure(LocalizationService text, string failure) =>
        failure == text.T("Benchmark.Error.Capture") ? string.Empty : failure;

    private static BenchmarkNotice Ambiguous(LocalizationService text, Commands commands) => new(
        NoticeSeverity.Warning, text.T("Benchmark.Notice.InstancesTitle"), text.T("Benchmark.Notice.InstancesDetail"),
        new(text.T("Benchmark.Refresh"), commands.Refresh),
        Replaces: text.T("Benchmark.Error.MultipleInstances"));
}
