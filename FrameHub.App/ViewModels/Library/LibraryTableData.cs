using FrameHub.Core.Models;
using FrameHub.Core.Models.Benchmarking;

namespace FrameHub.App.ViewModels.Library;

/// <summary>The newest completed capture of one game, as the library table shows it.</summary>
public sealed record LibraryLastCapture(double AverageFps, DateTime StartUtc)
{
    /// <summary>Reduces the stored history to one capture per library item.</summary>
    public static IReadOnlyDictionary<string, LibraryLastCapture> NewestPerGame(IEnumerable<BenchmarkHistoryEntry> sessions)
    {
        var newest = new Dictionary<string, LibraryLastCapture>(StringComparer.OrdinalIgnoreCase);
        foreach (BenchmarkHistoryEntry entry in sessions.OrderByDescending(session => session.Metadata.StartUtc))
        {
            if (entry.Metadata.Status != BenchmarkSessionStatus.Completed) continue;
            if (entry.Summary?.PrimaryPresentedMetrics is not { AverageFps: { } fps }) continue;
            newest.TryAdd(entry.Metadata.Game.LibraryItemId, new LibraryLastCapture(fps, entry.Metadata.StartUtc));
        }

        return newest;
    }
}

/// <summary>Names a profile's CPU selection the way the presets name it.</summary>
public static class CpuSelectionLabel
{
    public static (string Key, int Count) Describe(ProcessProfile profile, IReadOnlyList<CoreInfo> cores)
    {
        if (!profile.ApplyCoreOptimization || profile.AffinityMask == 0) return ("Library.Cpu.PriorityOnly", 0);

        var selected = cores.Where(core => core.Index < 64 && (profile.AffinityMask & (1L << core.Index)) != 0).ToList();
        if (selected.Count == cores.Count) return ("Library.Cpu.All", selected.Count);
        if (IsExactly(selected, cores, core => !core.IsThread)) return ("Library.Cpu.NoSmt", selected.Count);
        if (IsExactly(selected, cores, core => !core.IsECore))
            return ("Library.Cpu.PCores", selected.Select(core => core.CoreIndex).Distinct().Count());

        return ("Library.Cpu.Threads", selected.Count);
    }

    private static bool IsExactly(List<CoreInfo> selected, IReadOnlyList<CoreInfo> cores, Func<CoreInfo, bool> preset)
    {
        var wanted = cores.Where(preset).ToList();
        return wanted.Count < cores.Count && wanted.SequenceEqual(selected);
    }
}
