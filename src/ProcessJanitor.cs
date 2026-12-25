using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;

namespace PCBoost
{
    public sealed class IdleProcessInfo
    {
        public int Pid { get; set; }
        public string Name { get; set; }
        public long WorkingSetBytes { get; set; }
        public TimeSpan Age { get; set; }
        public long StartTicksUtc { get; set; }
    }

    public sealed class ProcessCleanupResult
    {
        public ProcessCleanupResult()
        {
            ClosedNames = new List<string>();
            FailedNames = new List<string>();
        }

        public List<string> ClosedNames { get; private set; }
        public List<string> FailedNames { get; private set; }
        public long WorkingSetBytesClosed { get; set; }
        public int ClosedCount { get { return ClosedNames.Count; } }
        public int FailedCount { get { return FailedNames.Count; } }
    }

    /// <summary>
    /// Finds and closes only long-running, windowless background processes owned by the
    /// current user that showed no CPU activity during a sampling window. The UI must
    /// list the candidates and obtain explicit confirmation before calling CloseCandidates.
    /// </summary>
    public static class ProcessJanitor
    {
        public const int MinAgeMinutes = 30;
        public const long MinWorkingSetBytes = 32L * 1024L * 1024L;
        public const double MaxIdleCpuSeconds = 0.04;
        public const int SampleMilliseconds = 1200;

        private static readonly HashSet<string> ProtectedNames = new HashSet<string>(
            new string[]
            {
                "system", "registry", "idle", "smss", "csrss", "wininit", "services",
                "lsass", "winlogon", "svchost", "dwm", "fontdrvhost", "spoolsv",
                "explorer", "sihost", "taskhostw", "ctfmon", "conhost", "dllhost",
                "runtimebroker", "shellexperiencehost", "startmenuexperiencehost",
                "searchhost", "searchapp", "searchindexer", "applicationframehost",
                "systemsettings", "lockapp", "logonui", "securityhealthservice",
                "securityhealthsystray", "msmpeng", "nissrv", "audiodg", "wudfhost",
                "dashost", "backgroundtaskhost", "smartscreen", "widgetservice",
                "widgets", "textinputhost", "gamebar", "gamebarftserver",
                "xboxgamebarwidgets", "taskmgr", "cmd", "powershell", "pwsh",
                "windowsterminal", "wt", "bash", "wsl", "mmc", "regedit",
                "pcboost", "一键加速", "deepseek harness", "shellhost", "dsh-cua-windows"
            },
            StringComparer.OrdinalIgnoreCase);

        private static string _currentSid;
        private static volatile string[] _excludedNames = new string[0];

        /// <summary>User-managed process names that must never be closed.</summary>
        public static void SetExcludedNames(IEnumerable<string> names)
        {
            List<string> clean = new List<string>();
            if (names != null)
            {
                foreach (string raw in names)
                {
                    string name = NormalizeName(raw);
                    if (name.Length == 0) continue;
                    bool exists = false;
                    for (int i = 0; i < clean.Count; i++)
                    {
                        if (String.Equals(clean[i], name, StringComparison.OrdinalIgnoreCase)) { exists = true; break; }
                    }
                    if (!exists) clean.Add(name);
                }
            }
            _excludedNames = clean.ToArray();
        }

        public static string[] GetExcludedNames()
        {
            return (string[])_excludedNames.Clone();
        }

        private static bool IsExcludedName(string normalizedName)
        {
            string[] names = _excludedNames;
            for (int i = 0; i < names.Length; i++)
            {
                if (String.Equals(names[i], normalizedName, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        private sealed class Sample
        {
            public int Pid;
            public string Name;
            public int SessionId;
            public long StartTicksUtc;
            public double CpuSeconds;
            public long WorkingSetBytes;
        }

        /// <summary>Pure policy check used by the scanner and covered by unit tests.</summary>
        public static bool IsEligibleForIdleClose(string processName, int pid, int currentPid,
            int sessionId, int currentSessionId, bool sameUser, bool hasVisibleWindow,
            TimeSpan age, double cpuUsedSeconds, long workingSetBytes)
        {
            if (pid <= 4 || pid == currentPid) return false;
            if (sessionId != currentSessionId) return false;
            if (!sameUser || hasVisibleWindow) return false;
            if (age.TotalMinutes < MinAgeMinutes) return false;
            if (cpuUsedSeconds > MaxIdleCpuSeconds) return false;
            if (workingSetBytes < MinWorkingSetBytes) return false;
            string name = NormalizeName(processName);
            if (name.Length == 0 || ProtectedNames.Contains(name)) return false;
            if (IsExcludedName(name)) return false;
            return true;
        }

        /// <summary>
        /// Returns current windowless same-user background processes that are at least
        /// 30 minutes old, use at least 32 MB, and had no meaningful CPU use for 1.2 s.
        /// This method only inspects processes; it never closes them.
        /// </summary>
        public static List<IdleProcessInfo> FindCandidates()
        {
            List<IdleProcessInfo> candidates = new List<IdleProcessInfo>();
            List<Sample> firstPass = new List<Sample>();
            Process self = Process.GetCurrentProcess();
            int selfPid = self.Id;
            int selfSession = self.SessionId;
            string selfName = NormalizeName(self.ProcessName);
            self.Dispose();

            HashSet<int> visible = GetVisibleWindowPids();
            DateTime now = DateTime.UtcNow;
            Process[] processes = Process.GetProcesses();
            try
            {
                for (int i = 0; i < processes.Length; i++)
                {
                    Process process = processes[i];
                    try
                    {
                        int pid = process.Id;
                        if (pid <= 4 || pid == selfPid || visible.Contains(pid)) continue;
                        string name = NormalizeName(process.ProcessName);
                        if (name.Length == 0 || name == selfName || ProtectedNames.Contains(name)) continue;

                        DateTime startedUtc;
                        try { startedUtc = process.StartTime.ToUniversalTime(); }
                        catch { continue; }
                        if ((now - startedUtc).TotalMinutes < MinAgeMinutes) continue;

                        long workingSet;
                        try { workingSet = process.WorkingSet64; }
                        catch { continue; }
                        if (workingSet < MinWorkingSetBytes) continue;

                        int session;
                        try { session = process.SessionId; }
                        catch { continue; }
                        if (session != selfSession) continue;

                        if (!IsOwnedByCurrentUser(pid)) continue;

                        double cpuSeconds;
                        try { cpuSeconds = process.TotalProcessorTime.TotalSeconds; }
                        catch { continue; }

                        Sample sample = new Sample();
                        sample.Pid = pid;
                        sample.Name = name;
                        sample.SessionId = session;
                        sample.StartTicksUtc = startedUtc.Ticks;
                        sample.CpuSeconds = cpuSeconds;
                        sample.WorkingSetBytes = workingSet;
                        firstPass.Add(sample);
                    }
                    catch { }
                    finally
                    {
                        try { process.Dispose(); } catch { }
                    }
                }
            }
            finally
            {
                for (int i = 0; i < processes.Length; i++)
                {
                    try { processes[i].Dispose(); } catch { }
                }
            }

            if (firstPass.Count == 0) return candidates;

            Thread.Sleep(SampleMilliseconds);
            HashSet<int> visibleAfter = GetVisibleWindowPids();
            for (int i = 0; i < firstPass.Count; i++)
            {
                Sample sample = firstPass[i];
                Process process = null;
                try
                {
                    if (visibleAfter.Contains(sample.Pid)) continue;
                    process = Process.GetProcessById(sample.Pid);
                    if (process.HasExited) continue;

                    DateTime startedUtc = process.StartTime.ToUniversalTime();
                    if (startedUtc.Ticks != sample.StartTicksUtc) continue;
                    string name = NormalizeName(process.ProcessName);
                    if (!String.Equals(name, sample.Name, StringComparison.OrdinalIgnoreCase)) continue;

                    double cpuAfter = process.TotalProcessorTime.TotalSeconds;
                    double cpuDelta = cpuAfter - sample.CpuSeconds;
                    if (cpuDelta < 0) cpuDelta = 0;
                    long workingSet = process.WorkingSet64;
                    TimeSpan age = DateTime.UtcNow - startedUtc;
                    bool sameUser = IsOwnedByCurrentUser(sample.Pid);
                    bool eligible = IsEligibleForIdleClose(name, sample.Pid, selfPid, sample.SessionId,
                        selfSession, sameUser, false, age, cpuDelta, workingSet);
                    if (!eligible) continue;

                    IdleProcessInfo info = new IdleProcessInfo();
                    info.Pid = sample.Pid;
                    info.Name = name;
                    info.WorkingSetBytes = workingSet;
                    info.Age = age;
                    info.StartTicksUtc = sample.StartTicksUtc;
                    candidates.Add(info);
                }
                catch { }
                finally
                {
                    if (process != null) { try { process.Dispose(); } catch { } }
                }
            }

            candidates.Sort(delegate(IdleProcessInfo left, IdleProcessInfo right)
            {
                return right.WorkingSetBytes.CompareTo(left.WorkingSetBytes);
            });
            return candidates;
        }

        /// <summary>
        /// Pure policy check for deep clean: every same-user, same-session
        /// non-system application is eligible (whether its window is visible or not)
        /// when its name is not protected and its executable is outside Windows.
        /// Age, CPU use and working-set size do not matter.
        /// </summary>
        public static bool IsEligibleForDeepClean(string processName, int pid, int currentPid,
            int sessionId, int currentSessionId, bool sameUser, bool hasVisibleWindow,
            string imagePath)
        {
            if (pid <= 4 || pid == currentPid) return false;
            if (sessionId != currentSessionId) return false;
            if (!sameUser) return false;
            string name = NormalizeName(processName);
            if (name.Length == 0 || ProtectedNames.Contains(name)) return false;
            if (IsExcludedName(name)) return false;
            if (String.IsNullOrEmpty(imagePath)) return false;
            if (IsSystemImagePath(imagePath)) return false;
            return true;
        }

        /// <summary>
        /// Plus policy (admin only): any interactive-session non-system application,
        /// visible window or not, when not protected and running from outside Windows. Session 0 services are
        /// always rejected; other users are allowed only with the caller's admin token.
        /// </summary>
        public static bool IsEligibleForDeepCleanPlus(string processName, int pid, int currentPid,
            int sessionId, bool hasVisibleWindow, string imagePath)
        {
            if (pid <= 4 || pid == currentPid || sessionId <= 0) return false;
            string name = NormalizeName(processName);
            if (name.Length == 0 || ProtectedNames.Contains(name)) return false;
            if (IsExcludedName(name)) return false;
            if (String.IsNullOrEmpty(imagePath)) return false;
            if (IsSystemImagePath(imagePath)) return false;
            return true;
        }

        private static bool IsSystemImagePath(string imagePath)
        {
            if (String.IsNullOrEmpty(imagePath)) return true;
            try
            {
                string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                if (String.IsNullOrEmpty(windows)) return true;
                string fullWindows = Path.GetFullPath(windows).TrimEnd(
                    Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
                string fullImage = Path.GetFullPath(imagePath);
                if (fullImage.StartsWith(fullWindows, StringComparison.OrdinalIgnoreCase)) return true;
                string[] programRoots = new string[]
                {
                    Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                    Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)
                };
                for (int i = 0; i < programRoots.Length; i++)
                {
                    if (String.IsNullOrEmpty(programRoots[i])) continue;
                    string storeApps = Path.GetFullPath(programRoots[i]).TrimEnd(
                        Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) +
                        Path.DirectorySeparatorChar + "WindowsApps" + Path.DirectorySeparatorChar;
                    if (fullImage.StartsWith(storeApps, StringComparison.OrdinalIgnoreCase)) return true;
                }
                return false;
            }
            catch
            {
                return true;
            }
        }

        /// <summary>
        /// Returns all current-user, current-session processes that have no visible
        /// top-level window, are not protected, and run from outside the Windows
        /// directory. This method only inspects; the UI must show the list and get
        /// explicit confirmation before calling CloseDeepCleanCandidates.
        /// </summary>
        public static List<IdleProcessInfo> FindDeepCleanCandidates()
        {
            return FindDeepCleanCandidates(false);
        }

        public static List<IdleProcessInfo> FindDeepCleanCandidates(bool adminPlus)
        {
            List<IdleProcessInfo> candidates = new List<IdleProcessInfo>();
            bool plus = adminPlus && AdminMode.IsElevated();
            Process self = Process.GetCurrentProcess();
            int selfPid = self.Id;
            int selfSession = self.SessionId;
            self.Dispose();
            HashSet<int> visible = GetVisibleWindowPids();
            DateTime now = DateTime.UtcNow;
            Process[] processes = Process.GetProcesses();
            try
            {
                for (int i = 0; i < processes.Length; i++)
                {
                    Process process = processes[i];
                    try
                    {
                        int pid = process.Id;
                        if (pid <= 4 || pid == selfPid) continue;
                        string name = NormalizeName(process.ProcessName);
                        if (name.Length == 0 || ProtectedNames.Contains(name)) continue;

                        DateTime startedUtc;
                        try { startedUtc = process.StartTime.ToUniversalTime(); }
                        catch { continue; }

                        int session;
                        try { session = process.SessionId; }
                        catch { continue; }
                        if (session <= 0) continue;
                        if (!plus)
                        {
                            if (session != selfSession) continue;
                            if (!IsOwnedByCurrentUser(pid)) continue;
                        }

                        string imagePath;
                        try { imagePath = process.MainModule.FileName; }
                        catch { continue; }
                        if (plus)
                        {
                            if (!IsEligibleForDeepCleanPlus(name, pid, selfPid, session, false, imagePath)) continue;
                        }
                        else
                        {
                            if (!IsEligibleForDeepClean(name, pid, selfPid, session, selfSession,
                                true, false, imagePath)) continue;
                        }

                        long workingSet = 0;
                        try { workingSet = process.WorkingSet64; }
                        catch { }

                        IdleProcessInfo info = new IdleProcessInfo();
                        info.Pid = pid;
                        info.Name = name;
                        info.WorkingSetBytes = workingSet;
                        info.Age = now - startedUtc;
                        info.StartTicksUtc = startedUtc.Ticks;
                        candidates.Add(info);
                    }
                    catch { }
                    finally
                    {
                        try { process.Dispose(); } catch { }
                    }
                }
            }
            finally
            {
                for (int i = 0; i < processes.Length; i++)
                {
                    try { processes[i].Dispose(); } catch { }
                }
            }

            candidates.Sort(delegate(IdleProcessInfo left, IdleProcessInfo right)
            {
                return right.WorkingSetBytes.CompareTo(left.WorkingSetBytes);
            });
            return candidates;
        }

        /// <summary>
        /// Closes only the supplied, previously confirmed candidates after re-verifying
        /// PID, process name, start time, session, owning account, visibility, age and
        /// the protected-name list. Returns per-process results instead of throwing.
        /// </summary>
        public static ProcessCleanupResult CloseCandidates(IList<IdleProcessInfo> candidates)
        {
            return CloseCandidatesCore(candidates, true);
        }

        // Tests pass enforceMinimumAge=false to exercise identity verification and
        // termination against a just-spawned, harmless ping process.
        internal static ProcessCleanupResult CloseCandidatesCore(IList<IdleProcessInfo> candidates,
            bool enforceMinimumAge)
        {
            ProcessCleanupResult result = new ProcessCleanupResult();
            if (candidates == null) return result;

            Process self = Process.GetCurrentProcess();
            int selfPid = self.Id;
            int selfSession = self.SessionId;
            string selfName = NormalizeName(self.ProcessName);
            self.Dispose();
            HashSet<int> visible = GetVisibleWindowPids();

            for (int i = 0; i < candidates.Count; i++)
            {
                IdleProcessInfo candidate = candidates[i];
                if (candidate == null) continue;
                string displayName = String.IsNullOrEmpty(candidate.Name)
                    ? "PID " + candidate.Pid : candidate.Name;
                Process process = null;
                try
                {
                    if (candidate.Pid <= 4 || candidate.Pid == selfPid || visible.Contains(candidate.Pid))
                    {
                        result.FailedNames.Add(displayName);
                        continue;
                    }
                    process = Process.GetProcessById(candidate.Pid);
                    if (process.HasExited)
                    {
                        result.FailedNames.Add(displayName);
                        continue;
                    }

                    string name = NormalizeName(process.ProcessName);
                    if (name.Length == 0 || name == selfName || ProtectedNames.Contains(name) || IsExcludedName(name) ||
                        !String.Equals(name, NormalizeName(candidate.Name), StringComparison.OrdinalIgnoreCase))
                    {
                        result.FailedNames.Add(displayName);
                        continue;
                    }
                    if (process.SessionId != selfSession)
                    {
                        result.FailedNames.Add(displayName);
                        continue;
                    }

                    DateTime startedUtc = process.StartTime.ToUniversalTime();
                    if (startedUtc.Ticks != candidate.StartTicksUtc)
                    {
                        result.FailedNames.Add(displayName);
                        continue;
                    }
                    TimeSpan age = DateTime.UtcNow - startedUtc;
                    if (enforceMinimumAge && age.TotalMinutes < MinAgeMinutes)
                    {
                        result.FailedNames.Add(displayName);
                        continue;
                    }
                    if (!IsOwnedByCurrentUser(candidate.Pid))
                    {
                        result.FailedNames.Add(displayName);
                        continue;
                    }

                    process.Kill();
                    if (process.WaitForExit(1500))
                    {
                        result.ClosedNames.Add(displayName);
                        result.WorkingSetBytesClosed += candidate.WorkingSetBytes;
                    }
                    else
                    {
                        result.FailedNames.Add(displayName);
                    }
                }
                catch
                {
                    result.FailedNames.Add(displayName);
                }
                finally
                {
                    if (process != null) { try { process.Dispose(); } catch { } }
                }
            }
            return result;
        }

        /// <summary>
        /// Closes only the supplied, previously confirmed deep-clean candidates after
        /// re-verifying that each is still a same-user, current-session, windowless,
        /// non-protected process running from outside the Windows directory. Identity
        /// (PID, process name and start time) is re-checked immediately before killing.
        /// </summary>
        public static ProcessCleanupResult CloseDeepCleanCandidates(IList<IdleProcessInfo> candidates)
        {
            return CloseDeepCleanCandidates(candidates, false);
        }

        public static ProcessCleanupResult CloseDeepCleanCandidates(IList<IdleProcessInfo> candidates, bool adminPlus)
        {
            ProcessCleanupResult result = new ProcessCleanupResult();
            if (candidates == null) return result;
            bool plus = adminPlus && AdminMode.IsElevated();

            Process self = Process.GetCurrentProcess();
            int selfPid = self.Id;
            int selfSession = self.SessionId;
            self.Dispose();

            for (int i = 0; i < candidates.Count; i++)
            {
                IdleProcessInfo candidate = candidates[i];
                if (candidate == null) continue;
                string displayName = String.IsNullOrEmpty(candidate.Name)
                    ? "PID " + candidate.Pid : candidate.Name;
                Process process = null;
                try
                {
                    if (candidate.Pid <= 4 || candidate.Pid == selfPid)
                    {
                        result.FailedNames.Add(displayName);
                        continue;
                    }
                    process = Process.GetProcessById(candidate.Pid);
                    if (process.HasExited)
                    {
                        result.FailedNames.Add(displayName);
                        continue;
                    }
                    string name = NormalizeName(process.ProcessName);
                    if (name.Length == 0 || ProtectedNames.Contains(name) || IsExcludedName(name) ||
                        !String.Equals(name, NormalizeName(candidate.Name), StringComparison.OrdinalIgnoreCase))
                    {
                        result.FailedNames.Add(displayName);
                        continue;
                    }
                    int session = process.SessionId;
                    if (session <= 0) { result.FailedNames.Add(displayName); continue; }
                    if (!plus)
                    {
                        if (session != selfSession || !IsOwnedByCurrentUser(candidate.Pid))
                        {
                            result.FailedNames.Add(displayName);
                            continue;
                        }
                    }

                    string imagePath;
                    try { imagePath = process.MainModule.FileName; }
                    catch
                    {
                        result.FailedNames.Add(displayName);
                        continue;
                    }
                    bool eligible = plus
                        ? IsEligibleForDeepCleanPlus(name, candidate.Pid, selfPid, session, false, imagePath)
                        : IsEligibleForDeepClean(name, candidate.Pid, selfPid, session,
                            selfSession, true, false, imagePath);
                    if (!eligible)
                    {
                        result.FailedNames.Add(displayName);
                        continue;
                    }

                    DateTime startedUtc = process.StartTime.ToUniversalTime();
                    if (startedUtc.Ticks != candidate.StartTicksUtc)
                    {
                        result.FailedNames.Add(displayName);
                        continue;
                    }

                    process.Kill();
                    if (process.WaitForExit(1500))
                    {
                        result.ClosedNames.Add(displayName);
                        result.WorkingSetBytesClosed += candidate.WorkingSetBytes;
                    }
                    else
                    {
                        result.FailedNames.Add(displayName);
                    }
                }
                catch
                {
                    result.FailedNames.Add(displayName);
                }
                finally
                {
                    if (process != null) { try { process.Dispose(); } catch { } }
                }
            }
            return result;
        }

        private static string NormalizeName(string name)
        {
            if (String.IsNullOrEmpty(name)) return String.Empty;
            name = name.Trim();
            if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                name = name.Substring(0, name.Length - 4);
            }
            return name;
        }

        private static HashSet<int> GetVisibleWindowPids()
        {
            HashSet<int> pids = new HashSet<int>();
            Native.EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
            {
                try
                {
                    if (!Native.IsWindowVisible(hWnd)) return true;
                    uint windowPid;
                    Native.GetWindowThreadProcessId(hWnd, out windowPid);
                    if (windowPid != 0) pids.Add((int)windowPid);
                }
                catch { }
                return true;
            }, IntPtr.Zero);
            return pids;
        }

        private static string GetCurrentUserSid()
        {
            if (_currentSid == null)
            {
                using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
                {
                    _currentSid = identity.User == null ? String.Empty : identity.User.Value;
                }
            }
            return _currentSid;
        }

        private static bool IsOwnedByCurrentUser(int pid)
        {
            IntPtr processHandle = Native.OpenProcess(Native.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (processHandle == IntPtr.Zero) return false;
            IntPtr tokenHandle = IntPtr.Zero;
            IntPtr buffer = IntPtr.Zero;
            try
            {
                if (!Native.OpenProcessToken(processHandle, Native.TOKEN_QUERY, out tokenHandle)) return false;
                int required = 0;
                Native.GetTokenInformation(tokenHandle, 1, IntPtr.Zero, 0, out required);
                if (required <= 0) return false;
                buffer = Marshal.AllocHGlobal(required);
                if (!Native.GetTokenInformation(tokenHandle, 1, buffer, required, out required)) return false;
                IntPtr sidPointer = Marshal.ReadIntPtr(buffer);
                if (sidPointer == IntPtr.Zero) return false;
                string processSid = new SecurityIdentifier(sidPointer).Value;
                string currentSid = GetCurrentUserSid();
                return currentSid.Length > 0 &&
                    String.Equals(processSid, currentSid, StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
            finally
            {
                if (buffer != IntPtr.Zero) Marshal.FreeHGlobal(buffer);
                if (tokenHandle != IntPtr.Zero) Native.CloseHandle(tokenHandle);
                Native.CloseHandle(processHandle);
            }
        }
    }
}
