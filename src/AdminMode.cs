using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;

namespace PCBoost
{
    public sealed class AdminCleanResult
    {
        public bool Attempted { get; set; }
        public bool IsAdministrator { get; set; }
        public int OperationsAttempted { get; set; }
        public int OperationsSucceeded { get; set; }
        public int CacheOperationsSucceeded { get; set; }
        public bool WorkingSetEmptied { get; set; }
        public bool ModifiedListFlushed { get; set; }
        public bool LowPriorityStandbyPurged { get; set; }
        public bool StandbyPurged { get; set; }
        public long BytesReleased { get; set; }
        public string Error { get; set; }
    }

    internal static class AdminMode
    {
        private const uint TOKEN_ADJUST_PRIVILEGES = 0x0020;
        private const uint TOKEN_QUERY = 0x0008;
        private const uint SE_PRIVILEGE_ENABLED = 0x00000002;

        [StructLayout(LayoutKind.Sequential)]
        private struct LUID
        {
            public uint LowPart;
            public int HighPart;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct TOKEN_PRIVILEGES
        {
            public int PrivilegeCount;
            public LUID Luid;
            public uint Attributes;
        }

        [System.Runtime.InteropServices.DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
        private static extern bool LookupPrivilegeValue(string systemName, string name, out LUID luid);

        [System.Runtime.InteropServices.DllImport("advapi32.dll", SetLastError = true)]
        [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
        private static extern bool AdjustTokenPrivileges(IntPtr tokenHandle,
            [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)] bool disableAllPrivileges,
            ref TOKEN_PRIVILEGES newState, int bufferLength, IntPtr previousState, IntPtr returnLength);

        public static bool IsElevated()
        {
            try
            {
                using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
                {
                    WindowsPrincipal principal = new WindowsPrincipal(identity);
                    return principal.IsInRole(WindowsBuiltInRole.Administrator);
                }
            }
            catch
            {
                return false;
            }
        }

        public static bool TryEnablePrivilege(string privilegeName)
        {
            IntPtr token = IntPtr.Zero;
            try
            {
                if (!Native.OpenProcessToken(Native.GetCurrentProcess(),
                    TOKEN_ADJUST_PRIVILEGES | TOKEN_QUERY, out token)) return false;
                LUID luid;
                if (!LookupPrivilegeValue(null, privilegeName, out luid)) return false;
                TOKEN_PRIVILEGES state = new TOKEN_PRIVILEGES();
                state.PrivilegeCount = 1;
                state.Luid = luid;
                state.Attributes = SE_PRIVILEGE_ENABLED;
                bool adjusted = AdjustTokenPrivileges(token, false, ref state, 0, IntPtr.Zero, IntPtr.Zero);
                return adjusted && System.Runtime.InteropServices.Marshal.GetLastWin32Error() == 0;
            }
            catch
            {
                return false;
            }
            finally
            {
                if (token != IntPtr.Zero) Native.CloseHandle(token);
            }
        }

        public static int EnableMemoryPrivileges()
        {
            int enabled = 0;
            if (TryEnablePrivilege("SeDebugPrivilege")) enabled++;
            if (TryEnablePrivilege("SeProfileSingleProcessPrivilege")) enabled++;
            if (TryEnablePrivilege("SeIncreaseQuotaPrivilege")) enabled++;
            return enabled;
        }

        public static bool TryRestartAsAdministrator(string executablePath, out int errorCode)
        {
            errorCode = 0;
            try
            {
                ProcessStartInfo start = new ProcessStartInfo(executablePath);
                start.UseShellExecute = true;
                start.Verb = "runas";
                start.WorkingDirectory = Path.GetDirectoryName(executablePath);
                start.WindowStyle = ProcessWindowStyle.Normal;
                Process launched = Process.Start(start);
                if (launched == null)
                {
                    errorCode = -1;
                    return false;
                }
                return true;
            }
            catch (Win32Exception exception)
            {
                errorCode = exception.NativeErrorCode;
                return false;
            }
            catch
            {
                errorCode = -1;
                return false;
            }
        }

        // Runs through the already-running shell so the new instance gets a normal token.
        public static bool TryRestartNormal(string executablePath, out int errorCode)
        {
            errorCode = 0;
            try
            {
                ProcessStartInfo start = new ProcessStartInfo("explorer.exe",
                    "\"" + executablePath + "\"");
                start.UseShellExecute = true;
                Process.Start(start);
                return true;
            }
            catch (Win32Exception exception)
            {
                errorCode = exception.NativeErrorCode;
                return false;
            }
            catch
            {
                errorCode = -1;
                return false;
            }
        }
    }

    /// <summary>
    /// Administrator-only memory areas. The command values and NtSetSystemInformation class
    /// follow the native calls used by WinMemoryCleaner and Mem Reduct (see README).
    /// </summary>
    public static class AdminMemoryEngine
    {
        public const int SystemMemoryListInformation = 80;
        public const int MemoryFlushModifiedList = 3;
        public const int MemoryEmptyWorkingSets = 2;
        public const int MemoryPurgeStandbyList = 4;
        public const int MemoryPurgeLowPriorityStandbyList = 5;

        public static AdminCleanResult Run(bool includeCachePurge)
        {
            AdminCleanResult result = new AdminCleanResult();
            result.Attempted = true;
            result.IsAdministrator = AdminMode.IsElevated();
            if (!result.IsAdministrator)
            {
                result.Error = "需要管理员权限";
                return result;
            }

            AdminMode.EnableMemoryPrivileges();
            long availableBefore = (long)BoostEngine.GetMemoryInfo().AvailableBytes;
            int[] commands = includeCachePurge
                ? new int[] { MemoryFlushModifiedList, MemoryEmptyWorkingSets,
                    MemoryPurgeLowPriorityStandbyList, MemoryPurgeStandbyList }
                : new int[] { MemoryEmptyWorkingSets };
            result.OperationsAttempted = commands.Length;
            string lastError = String.Empty;
            for (int i = 0; i < commands.Length; i++)
            {
                int command = commands[i];
                bool ok = ApplyCommand(command);
                if (command == MemoryFlushModifiedList) result.ModifiedListFlushed = ok;
                else if (command == MemoryEmptyWorkingSets) result.WorkingSetEmptied = ok;
                else if (command == MemoryPurgeLowPriorityStandbyList) result.LowPriorityStandbyPurged = ok;
                else if (command == MemoryPurgeStandbyList) result.StandbyPurged = ok;
                if (ok)
                {
                    result.OperationsSucceeded++;
                    if (command != MemoryEmptyWorkingSets) result.CacheOperationsSucceeded++;
                }
                else if (lastError.Length == 0)
                {
                    lastError = "NtSetSystemInformation(" + command + ") 失败";
                }
            }
            long availableAfter = (long)BoostEngine.GetMemoryInfo().AvailableBytes;
            result.BytesReleased = availableAfter > availableBefore
                ? (long)(availableAfter - availableBefore) : 0;
            result.Error = result.OperationsSucceeded == result.OperationsAttempted
                ? String.Empty : lastError;
            return result;
        }

        private static bool ApplyCommand(int command)
        {
            IntPtr buffer = System.Runtime.InteropServices.Marshal.AllocHGlobal(4);
            try
            {
                System.Runtime.InteropServices.Marshal.WriteInt32(buffer, command);
                uint status = Native.NtSetSystemInformation(SystemMemoryListInformation, buffer, 4);
                return status == 0;
            }
            catch
            {
                return false;
            }
            finally
            {
                System.Runtime.InteropServices.Marshal.FreeHGlobal(buffer);
            }
        }
    }
}
