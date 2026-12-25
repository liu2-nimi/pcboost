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
        public bool SystemFileCacheCleared { get; set; }
        public long BytesReleased { get; set; }
        public string Error { get; set; }
    }

    internal static class AdminMode
    {
        private const uint TOKEN_ADJUST_PRIVILEGES = 0x0020;
        private const uint TOKEN_QUERY = 0x0008;
        private const uint SE_PRIVILEGE_ENABLED = 0x00000002;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct STARTUPINFO
        {
            public int cb;
            public string lpReserved;
            public string lpDesktop;
            public string lpTitle;
            public int dwX;
            public int dwY;
            public int dwXSize;
            public int dwYSize;
            public int dwXCountChars;
            public int dwYCountChars;
            public int dwFillAttribute;
            public int dwFlags;
            public short wShowWindow;
            public short cbReserved2;
            public IntPtr lpReserved2;
            public IntPtr hStdInput;
            public IntPtr hStdOutput;
            public IntPtr hStdError;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PROCESS_INFORMATION
        {
            public IntPtr hProcess;
            public IntPtr hThread;
            public int dwProcessId;
            public int dwThreadId;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetShellWindow();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint access, bool inheritHandle, uint processId);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool DuplicateTokenEx(IntPtr existingToken, uint desiredAccess,
            IntPtr tokenAttributes, int impersonationLevel, int tokenType, out IntPtr newToken);

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool CreateProcessWithTokenW(IntPtr token, uint logonFlags,
            string applicationName, string commandLine, uint creationFlags, IntPtr environment,
            string currentDirectory, ref STARTUPINFO startupInfo, out PROCESS_INFORMATION processInformation);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr handle);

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

        // Launches a fresh process with the desktop shell's normal (non-elevated) token.
        // Unlike "explorer.exe <exe>", this never opens a File Explorer window.
        public static bool TryRestartNormal(string executablePath, out int errorCode)
        {
            errorCode = 0;
            IntPtr shellToken = IntPtr.Zero;
            IntPtr normalToken = IntPtr.Zero;
            IntPtr explorer = IntPtr.Zero;
            IntPtr processHandle = IntPtr.Zero;
            IntPtr threadHandle = IntPtr.Zero;
            try
            {
                IntPtr shellWindow = GetShellWindow();
                uint shellProcessId;
                if (shellWindow == IntPtr.Zero || GetWindowThreadProcessId(shellWindow, out shellProcessId) == 0 || shellProcessId == 0)
                {
                    errorCode = -2;
                    return false;
                }
                explorer = OpenProcess(0x1000, false, shellProcessId); // PROCESS_QUERY_LIMITED_INFORMATION
                if (explorer == IntPtr.Zero)
                {
                    errorCode = Marshal.GetLastWin32Error();
                    return false;
                }
                if (!OpenProcessToken(explorer, 0x0001 | 0x0002 | 0x0008, out shellToken))
                {
                    errorCode = Marshal.GetLastWin32Error();
                    return false;
                }
                if (!DuplicateTokenEx(shellToken, 0x02000000, IntPtr.Zero, 2, 1, out normalToken))
                {
                    errorCode = Marshal.GetLastWin32Error();
                    return false;
                }
                STARTUPINFO startup = new STARTUPINFO();
                startup.cb = Marshal.SizeOf(typeof(STARTUPINFO));
                PROCESS_INFORMATION process;
                string commandLine = "\"" + executablePath + "\"";
                bool created = CreateProcessWithTokenW(normalToken, 0x00000001, executablePath,
                    commandLine, 0x00000400, IntPtr.Zero, Path.GetDirectoryName(executablePath),
                    ref startup, out process);
                if (!created)
                {
                    errorCode = Marshal.GetLastWin32Error();
                    return false;
                }
                processHandle = process.hProcess;
                threadHandle = process.hThread;
                return true;
            }
            catch
            {
                errorCode = -1;
                return false;
            }
            finally
            {
                if (threadHandle != IntPtr.Zero) CloseHandle(threadHandle);
                if (processHandle != IntPtr.Zero) CloseHandle(processHandle);
                if (normalToken != IntPtr.Zero) CloseHandle(normalToken);
                if (shellToken != IntPtr.Zero) CloseHandle(shellToken);
                if (explorer != IntPtr.Zero) CloseHandle(explorer);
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
            result.OperationsAttempted = commands.Length + (includeCachePurge ? 1 : 0);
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
            if (includeCachePurge)
            {
                bool cacheCleared = ClearSystemFileCache();
                result.SystemFileCacheCleared = cacheCleared;
                if (cacheCleared)
                {
                    result.OperationsSucceeded++;
                    result.CacheOperationsSucceeded++;
                }
                else if (lastError.Length == 0)
                {
                    lastError = "SetSystemFileCacheSize 失败";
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

        private static bool ClearSystemFileCache()
        {
            try
            {
                return Native.SetSystemFileCacheSize(new IntPtr(-1), new IntPtr(-1), 0);
            }
            catch
            {
                return false;
            }
        }
    }
}
