using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using FrameHub.Core.Helpers;
using FrameHub.Core.Logging;
using FrameHub.Core.Models;
using FrameHub.Core.Models.Benchmarking;
using Microsoft.Win32.SafeHandles;

namespace FrameHub.Core.Services
{
    public interface IProcessPriorityAccessor
    {
        ProcessPriorityClass? Priority { get; set; }
        bool MatchesIdentity(BenchmarkProcessIdentity expected);
    }

    /// <summary>
    /// Safe wrapper around process priority, affinity and CPU Sets APIs.
    /// </summary>
    public class ProcessService
    {
        private static readonly ILogger _logger = LoggerService.Instance;

        private static readonly HashSet<string> SystemProcessBlacklist = new(StringComparer.OrdinalIgnoreCase)
        {
            "svchost", "taskhostw", "explorer", "sihost", "searchhost",
            "startmenuexperiencehost", "runtimebroker", "applicationframehost",
            "shellhost", "system", "idle", "conhost", "wmiprvse", "ctfmon",
            "fontdrvhost", "dwm", "spoolsv", "lsass", "csrss", "smss", "winlogon",
            "services", "registry", "securityhealthservice", "audiodg", "taskmgr"
        };

        public bool IsUserProcess(Process p)
        {
            try
            {
                if (p.Id <= 4 || p.HasExited) return false;
                if (p.SessionId == 0) return false;
                if (SystemProcessBlacklist.Contains(p.ProcessName)) return false;

                return true;
            }
            catch (Exception ex)
            {
                _logger.Debug($"Could not classify process as user process: {ex.Message}");
                return false;
            }
        }

        private const uint PROCESS_SET_INFORMATION = 0x0200;
        private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint GetPriorityClass(IntPtr hProcess);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetPriorityClass(IntPtr hProcess, uint dwPriorityClass);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetProcessAffinityMask(IntPtr hProcess, out UIntPtr lpProcessAffinityMask, out UIntPtr lpSystemAffinityMask);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetProcessAffinityMask(IntPtr hProcess, UIntPtr dwProcessAffinityMask);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetProcessTimes(
            IntPtr hProcess,
            out System.Runtime.InteropServices.ComTypes.FILETIME creationTime,
            out System.Runtime.InteropServices.ComTypes.FILETIME exitTime,
            out System.Runtime.InteropServices.ComTypes.FILETIME kernelTime,
            out System.Runtime.InteropServices.ComTypes.FILETIME userTime);

        private static bool TryGetProcessStartTimeUtc(IntPtr processHandle, out DateTime startTimeUtc)
        {
            startTimeUtc = default;
            if (!GetProcessTimes(processHandle, out var creationTime, out _, out _, out _))
            {
                return false;
            }

            try
            {
                long fileTime = ((long)(uint)creationTime.dwHighDateTime << 32) | (uint)creationTime.dwLowDateTime;
                startTimeUtc = DateTime.FromFileTimeUtc(fileTime);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public Func<int, IProcessPriorityAccessor?>? ProcessPriorityAccessorForTesting { get; set; }

        public virtual ProcessPriorityClass? GetPriority(int pid) => GetPriority(pid, null);

        public virtual ProcessPriorityClass? GetPriority(BenchmarkProcessIdentity expectedIdentity)
        {
            ArgumentNullException.ThrowIfNull(expectedIdentity);
            return GetPriority(expectedIdentity.ProcessId, expectedIdentity);
        }

        public virtual ProcessPriorityClass? GetPriority(int pid, BenchmarkProcessIdentity? expectedIdentity)
        {
            try
            {
                if (ProcessPriorityAccessorForTesting != null)
                {
                    return VerifiedTestAccessor(pid, expectedIdentity, _logger.Debug)?.Priority;
                }

                using SafeProcessHandle? process = OpenVerified(pid, PROCESS_QUERY_LIMITED_INFORMATION, expectedIdentity, _logger.Debug);
                if (process == null) return null;

                uint priorityClass = GetPriorityClass(process.DangerousGetHandle());
                if (priorityClass == 0)
                {
                    _logger.Debug($"GetPriorityClass failed for PID {pid}: {Marshal.GetLastWin32Error()}");
                    return null;
                }

                return (ProcessPriorityClass)priorityClass;
            }
            catch (Exception ex)
            {
                _logger.Debug($"Could not read priority for PID {pid}: {ex.Message}");
                return null;
            }
        }

        public virtual bool SetPriority(int pid, ProcessPriorityClass priority) => SetPriority(pid, priority, null);

        public virtual bool SetPriority(BenchmarkProcessIdentity expectedIdentity, ProcessPriorityClass priority)
        {
            ArgumentNullException.ThrowIfNull(expectedIdentity);
            return SetPriority(expectedIdentity.ProcessId, priority, expectedIdentity);
        }

        public virtual bool SetPriority(int pid, ProcessPriorityClass priority, BenchmarkProcessIdentity? expectedIdentity)
        {
            try
            {
                if (ProcessPriorityAccessorForTesting != null)
                {
                    IProcessPriorityAccessor? accessor = VerifiedTestAccessor(pid, expectedIdentity, _logger.Warn);
                    if (accessor == null) return false;
                    accessor.Priority = priority;
                    return true;
                }

                using SafeProcessHandle? process = OpenVerified(
                    pid, PROCESS_SET_INFORMATION | PROCESS_QUERY_LIMITED_INFORMATION, expectedIdentity, _logger.Warn);
                if (process == null) return false;

                if (SetPriorityClass(process.DangerousGetHandle(), (uint)priority)) return true;
                _logger.Warn($"SetPriorityClass failed for PID {pid}: {Marshal.GetLastWin32Error()}");
                return false;
            }
            catch (Exception ex)
            {
                _logger.Warn($"Failed to set priority for PID {pid}: {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// Holds the process instance identified by <paramref name="key"/> open. Windows cannot give
        /// its PID to another process while the result is undisposed, so identity checked while
        /// pinned stays true for later PID-based calls. Null when that instance is gone.
        /// </summary>
        public virtual IDisposable? PinProcess(ProcessInstanceKey key)
        {
            if (key.ProcessId <= 0) return null;

            SafeProcessHandle? process = OpenVerified(key.ProcessId, PROCESS_QUERY_LIMITED_INFORMATION, null, _logger.Debug);
            if (process == null || HasStartTime(process, key.StartTimeUtc)) return process;

            process.Dispose();
            return null;
        }

        private IProcessPriorityAccessor? VerifiedTestAccessor(int pid, BenchmarkProcessIdentity? expected, Action<string> report)
        {
            IProcessPriorityAccessor? accessor = ProcessPriorityAccessorForTesting!(pid);
            if (accessor == null) return null;
            if (expected == null || accessor.MatchesIdentity(expected)) return accessor;

            report($"Process identity mismatch or process recycled for PID {pid}.");
            return null;
        }

        /// <summary>Opens the process, verifying on that same handle that it is the expected instance.</summary>
        private static SafeProcessHandle? OpenVerified(int pid, uint access, BenchmarkProcessIdentity? expected, Action<string> report)
        {
            IntPtr handle = NativeMethods.OpenProcess(access, false, pid);
            if (handle == IntPtr.Zero)
            {
                report($"OpenProcess failed for PID {pid}: {Marshal.GetLastWin32Error()}");
                return null;
            }

            var process = new SafeProcessHandle(handle, ownsHandle: true);
            if (expected == null || IsExpectedInstance(process, pid, expected)) return process;

            report($"Process identity mismatch or process recycled for PID {pid}.");
            process.Dispose();
            return null;
        }

        private static bool IsExpectedInstance(SafeProcessHandle handle, int pid, BenchmarkProcessIdentity expected)
        {
            if (!HasStartTime(handle, expected.StartTimeUtc)) return false;

            try
            {
                using var process = Process.GetProcessById(pid);
                return MatchesExpectedIdentity(process, expected);
            }
            catch (Exception ex)
            {
                _logger.Debug($"Could not verify PID {pid}: {ex.Message}");
                return false;
            }
        }

        private static bool HasStartTime(SafeProcessHandle process, DateTime expectedStartUtc) =>
            expectedStartUtc != default
            && TryGetProcessStartTimeUtc(process.DangerousGetHandle(), out DateTime actual)
            && actual == expectedStartUtc;

        public static bool MatchesIdentityCore(
            BenchmarkProcessIdentity expected,
            int actualPid,
            string? actualProcessName,
            DateTime actualStartTimeUtc,
            string? actualExecutablePath)
        {
            if (expected == null || expected.ProcessId != actualPid) return false;
            if (expected.StartTimeUtc == default || expected.StartTimeUtc != actualStartTimeUtc) return false;

            return SameProcessName(expected.ProcessName, actualProcessName)
                && SatisfiesExpectedPath(expected.ExecutablePath, actualExecutablePath);
        }

        private static bool SameProcessName(string? expected, string? actual)
        {
            if (string.IsNullOrWhiteSpace(expected) || string.IsNullOrWhiteSpace(actual)) return false;
            return string.Equals(
                ProfileService.NormalizeProcessName(expected),
                ProfileService.NormalizeProcessName(actual),
                StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>No expected path accepts any; otherwise the actual path must be readable and equal.</summary>
        private static bool SatisfiesExpectedPath(string? expected, string? actual)
        {
            if (string.IsNullOrWhiteSpace(expected)) return true;
            if (string.IsNullOrWhiteSpace(actual)) return false;

            string? expectedPath = ProfileService.NormalizeExecutablePath(expected);
            return expectedPath != null
                && string.Equals(expectedPath, ProfileService.NormalizeExecutablePath(actual), StringComparison.OrdinalIgnoreCase);
        }

        public static bool MatchesExpectedIdentity(Process proc, BenchmarkProcessIdentity expected)
        {
            if (proc == null || expected == null) return false;
            if (proc.Id != expected.ProcessId) return false;

            try
            {
                if (proc.HasExited) return false;

                DateTime startUtc;
                try
                {
                    startUtc = proc.StartTime.ToUniversalTime();
                }
                catch
                {
                    return false;
                }

                string procName;
                try
                {
                    procName = proc.ProcessName;
                }
                catch
                {
                    return false;
                }

                string? execPath = Benchmarking.ProcessExecutablePathResolver.TryGetPath(proc);

                return MatchesIdentityCore(expected, proc.Id, procName, startUtc, execPath);
            }
            catch
            {
                return false;
            }
        }

        public virtual (bool Success, long Mask, OptimizationMode Mode, string Source, string Message) GetCurrentCoreSelection(int pid, Dictionary<int, uint> cpuSetMap)
        {
            if (pid <= 0)
            {
                return (false, 0, OptimizationMode.CpuSets, "None", "Invalid PID.");
            }

            if (TryReadProcessDefaultCpuSets(pid, cpuSetMap, out long cpuSetMask, out string cpuSetMessage) && cpuSetMask != 0)
            {
                return (true, cpuSetMask, OptimizationMode.CpuSets, "CpuSets", cpuSetMessage);
            }

            try
            {
                using var proc = Process.GetProcessById(pid);
                long affinityMask = proc.ProcessorAffinity.ToInt64();
                if (affinityMask != 0)
                {
                    return (true, affinityMask, OptimizationMode.Affinity, "Affinity", "Read current processor affinity.");
                }

                return (false, 0, OptimizationMode.CpuSets, "Affinity", "Processor affinity mask is empty.");
            }
            catch (Exception ex)
            {
                _logger.Debug($"Failed to read current CPU selection for PID {pid}: {ex.Message}");
                return (false, 0, OptimizationMode.CpuSets, "None", ex.Message);
            }
        }

        private bool TryReadProcessDefaultCpuSets(int pid, Dictionary<int, uint> cpuSetMap, out long mask, out string message)
        {
            mask = 0;
            message = "No process CPU Sets assigned.";

            if (cpuSetMap.Count == 0)
            {
                message = "CPU Set map is empty.";
                return false;
            }

            IntPtr hProc = NativeMethods.OpenProcess(NativeMethods.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (hProc == IntPtr.Zero)
            {
                int error = System.Runtime.InteropServices.Marshal.GetLastWin32Error();
                message = $"OpenProcess for CPU Sets query failed: {error}.";
                return false;
            }

            try
            {
                uint[]? cpuSetIds = ReadDefaultCpuSetIds(hProc, ref message);
                if (cpuSetIds == null) return false;

                mask = LogicalProcessorMask(cpuSetIds, cpuSetMap);
                message = mask == 0
                    ? "Process CPU Sets are assigned, but they do not map to visible logical processors."
                    : "Read current process CPU Sets.";

                return mask != 0;
            }
            catch (Exception ex)
            {
                _logger.Debug($"Failed to read CPU Sets for PID {pid}: {ex.Message}");
                message = ex.Message;
                return false;
            }
            finally
            {
                NativeMethods.CloseHandle(hProc);
            }
        }

        /// <summary>Null when the process has no default CPU Sets or they cannot be read.</summary>
        private static uint[]? ReadDefaultCpuSetIds(IntPtr process, ref string message)
        {
            bool initialRead = NativeMethods.GetProcessDefaultCpuSets(process, null, 0, out uint requiredCount);
            if (requiredCount == 0)
            {
                if (!initialRead) message = $"GetProcessDefaultCpuSets failed: {Marshal.GetLastWin32Error()}.";
                return null;
            }

            var cpuSetIds = new uint[(int)requiredCount];
            if (NativeMethods.GetProcessDefaultCpuSets(process, cpuSetIds, requiredCount, out _)) return cpuSetIds;

            message = $"GetProcessDefaultCpuSets buffer read failed: {Marshal.GetLastWin32Error()}.";
            return null;
        }

        private static long LogicalProcessorMask(uint[] cpuSetIds, Dictionary<int, uint> cpuSetMap)
        {
            var logicalByCpuSetId = cpuSetMap
                .GroupBy(x => x.Value)
                .ToDictionary(g => g.Key, g => g.First().Key);

            long mask = 0;
            foreach (uint cpuSetId in cpuSetIds)
            {
                if (logicalByCpuSetId.TryGetValue(cpuSetId, out int logicalIndex) && logicalIndex is >= 0 and < 64)
                {
                    mask |= 1L << logicalIndex;
                }
            }

            return mask;
        }


        public virtual string ApplyCoreOptimization(int pid, long mask, OptimizationMode mode, Dictionary<int, uint> cpuSetMap)
        {
            if (mask == 0) return "ERR_EMPTY_MASK";

#pragma warning disable CS0618
            if ((int)mode == 2)
            {
                _logger.Warn("Legacy Exclusive mode detected. Falling back to Affinity.");
                mode = OptimizationMode.Affinity;
            }
#pragma warning restore CS0618

            try
            {
                return mode switch
                {
                    OptimizationMode.Affinity => ApplyAffinityMode(pid, mask),
                    OptimizationMode.CpuSets => ApplyCpuSetsMode(pid, mask, cpuSetMap),
                    _ => "ERR_UNKNOWN_MODE"
                };
            }
            catch (Exception ex)
            {
                _logger.Warn($"Failed to apply core optimization to PID {pid}: {ex.Message}");
                return $"ERR_EXC: {ex.Message}";
            }
        }

        private string ApplyAffinityMode(int pid, long mask)
        {
            using var proc = Process.GetProcessById(pid);
            proc.ProcessorAffinity = (IntPtr)mask;
            ClearCpuSets(pid);
            return "OK_AFFINITY";
        }

        private string ApplyCpuSetsMode(int pid, long mask, Dictionary<int, uint> cpuSetMap)
        {
            if (cpuSetMap.Count == 0)
            {
                return "ERR_CPUSET_MAP_EMPTY";
            }

            uint[] selectedCpuSetIds = ConvertMaskToCpuSetIds(mask, cpuSetMap);
            if (selectedCpuSetIds.Length == 0)
            {
                return "ERR_NO_VALID_CPUSETS";
            }

            IntPtr hProc = NativeMethods.OpenProcess(NativeMethods.PROCESS_SET_LIMITED_INFORMATION, false, pid);
            if (hProc == IntPtr.Zero)
            {
                int error = System.Runtime.InteropServices.Marshal.GetLastWin32Error();
                return $"ERR_OPEN_PROCESS_{error}";
            }

            try
            {
                // CPU Sets are intersected with the hard affinity mask. A restricted mask left
                // behind by an earlier Affinity-mode apply (or a session override being
                // restored) would silently narrow or override the CPU Set selection, so the
                // affinity is widened back to the system mask first.
                ResetRestrictedAffinity(pid);

                bool ok = NativeMethods.SetProcessDefaultCpuSets(hProc, selectedCpuSetIds, (uint)selectedCpuSetIds.Length);
                if (!ok)
                {
                    int error = System.Runtime.InteropServices.Marshal.GetLastWin32Error();
                    return $"ERR_CPUSETS_{error}";
                }

                return $"OK_CPUSETS_{selectedCpuSetIds.Length}";
            }
            finally
            {
                NativeMethods.CloseHandle(hProc);
            }
        }

        /// <summary>
        /// Returns the affinity mask that must be written to lift a restriction, or null when
        /// nothing should change: the process already uses the full system mask, or the masks
        /// are unavailable (a multi-group process reports 0 and is left untouched).
        /// </summary>
        public static ulong? ComputeAffinityResetMask(ulong processMask, ulong systemMask)
        {
            if (processMask == 0 || systemMask == 0) return null;
            return processMask == systemMask ? null : systemMask;
        }

        private void ResetRestrictedAffinity(int pid)
        {
            IntPtr hProc = NativeMethods.OpenProcess(PROCESS_SET_INFORMATION | PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (hProc == IntPtr.Zero)
            {
                _logger.Debug($"OpenProcess failed for PID {pid} during affinity reset: {Marshal.GetLastWin32Error()}");
                return;
            }

            try
            {
                if (!GetProcessAffinityMask(hProc, out UIntPtr processMask, out UIntPtr systemMask)) return;
                ulong? reset = ComputeAffinityResetMask(processMask.ToUInt64(), systemMask.ToUInt64());
                if (reset is null) return;
                if (!SetProcessAffinityMask(hProc, new UIntPtr(reset.Value)))
                {
                    _logger.Warn($"Could not widen affinity before applying CPU Sets for PID {pid}: {Marshal.GetLastWin32Error()}");
                }
            }
            catch (Exception ex)
            {
                _logger.Debug($"Affinity reset skipped for PID {pid}: {ex.Message}");
            }
            finally
            {
                NativeMethods.CloseHandle(hProc);
            }
        }

        private void ClearCpuSets(int pid)
        {
            IntPtr hProc = NativeMethods.OpenProcess(NativeMethods.PROCESS_SET_LIMITED_INFORMATION, false, pid);
            if (hProc == IntPtr.Zero) return;

            try
            {
                NativeMethods.SetProcessDefaultCpuSets(hProc, Array.Empty<uint>(), 0);
            }
            catch (Exception ex)
            {
                _logger.Debug($"Could not clear CPU Sets for PID {pid}: {ex.Message}");
            }
            finally
            {
                NativeMethods.CloseHandle(hProc);
            }
        }

        private uint[] ConvertMaskToCpuSetIds(long mask, Dictionary<int, uint> cpuSetMap)
        {
            var ids = new List<uint>();
            int maxIndex = Math.Min(cpuSetMap.Keys.DefaultIfEmpty(-1).Max(), 63);

            for (int i = 0; i <= maxIndex; i++)
            {
                if ((mask & (1L << i)) != 0 && cpuSetMap.TryGetValue(i, out uint cpuSetId))
                {
                    ids.Add(cpuSetId);
                }
            }

            return ids.Distinct().ToArray();
        }
    }
}
