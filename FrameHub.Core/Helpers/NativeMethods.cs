using System;
using System.Runtime.InteropServices;

namespace FrameHub.Core.Helpers
{
    /// <summary>
    /// Low-level Windows API declarations used by the app.
    /// Keep this file focused on documented Kernel32 APIs only.
    /// </summary>
    public static class NativeMethods
    {
        public const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
        public const uint PROCESS_SET_LIMITED_INFORMATION = 0x2000;

        /// <summary>Physical memory of this machine in bytes; false when Windows cannot report it.</summary>
        public static bool TryGetPhysicalMemory(out ulong totalBytes, out ulong availableBytes)
        {
            var status = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
            bool read = GlobalMemoryStatusEx(ref status) && status.ullTotalPhys > 0;
            totalBytes = read ? status.ullTotalPhys : 0;
            availableBytes = read ? status.ullAvailPhys : 0;
            return read;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr OpenProcess(uint processAccess, bool bInheritHandle, int processId);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool CloseHandle(IntPtr hObject);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool GetSystemCpuSetInformation(
            IntPtr information,
            uint bufferLength,
            out uint returnedLength,
            IntPtr hProcess,
            uint flags);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool SetProcessDefaultCpuSets(
            IntPtr hProcess,
            uint[]? cpuSetIds,
            uint cpuSetIdCount);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "QueryFullProcessImageNameW")]
        public static extern bool QueryFullProcessImageName(
            IntPtr hProcess,
            uint flags,
            [Out] char[] exeName,
            ref uint size);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool GetProcessDefaultCpuSets(
            IntPtr hProcess,
            [Out] uint[]? cpuSetIds,
            uint cpuSetIdCount,
            out uint requiredIdCount);
    }
}
