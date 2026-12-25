using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using PCBoost;

namespace PCBoost.Tests
{
    internal static class EngineTestsProgram
    {
        private static int _passed;
        private static int _failed;

        private static void Check(bool condition, string name)
        {
            if (condition)
            {
                _passed++;
                Console.WriteLine("PASS  " + name);
            }
            else
            {
                _failed++;
                Console.WriteLine("FAIL  " + name);
            }
        }

        private static void WriteTimedFile(string path, int bytes, DateTime utcTime)
        {
            byte[] data = new byte[bytes];
            for (int i = 0; i < bytes; i++) data[i] = (byte)(i % 251);
            File.WriteAllBytes(path, data);
            File.SetLastWriteTimeUtc(path, utcTime);
        }

        private static bool TryCreateJunction(string link, string target)
        {
            try
            {
                ProcessStartInfo start = new ProcessStartInfo("cmd.exe",
                    "/c mklink /J \"" + link + "\" \"" + target + "\"");
                start.UseShellExecute = false;
                start.CreateNoWindow = true;
                start.RedirectStandardOutput = true;
                start.RedirectStandardError = true;
                using (Process process = Process.Start(start))
                {
                    string output = process.StandardOutput.ReadToEnd();
                    string error = process.StandardError.ReadToEnd();
                    process.WaitForExit();
                    if (process.ExitCode != 0 || !Directory.Exists(link))
                    {
                        Console.WriteLine("JUNCTION_UNAVAILABLE " + error.Trim());
                        return false;
                    }
                    return true;
                }
            }
            catch (Exception exception)
            {
                Console.WriteLine("JUNCTION_UNAVAILABLE " + exception.Message);
                return false;
            }
        }

        private static void RunJanitorPolicyChecks()
        {
            const long workingSet = 64L * 1024L * 1024L;
            TimeSpan age = TimeSpan.FromMinutes(31);
            Check(ProcessJanitor.IsEligibleForIdleClose("idlehelper", 5000, 100, 1, 1, true, false,
                age, 0.0, workingSet), "idle windowless same-user process eligible");
            Check(!ProcessJanitor.IsEligibleForIdleClose("idlehelper", 5000, 100, 1, 1, true, true,
                age, 0.0, workingSet), "visible window makes process ineligible");
            Check(!ProcessJanitor.IsEligibleForIdleClose("idlehelper", 5000, 100, 1, 1, false, false,
                age, 0.0, workingSet), "other-user process ineligible");
            Check(!ProcessJanitor.IsEligibleForIdleClose("idlehelper", 5000, 100, 2, 1, true, false,
                age, 0.0, workingSet), "other-session process ineligible");
            Check(!ProcessJanitor.IsEligibleForIdleClose("idlehelper", 5000, 100, 1, 1, true, false,
                TimeSpan.FromMinutes(29), 0.0, workingSet), "young process ineligible");
            Check(!ProcessJanitor.IsEligibleForIdleClose("idlehelper", 5000, 100, 1, 1, true, false,
                age, 0.041, workingSet), "active CPU process ineligible");
            Check(!ProcessJanitor.IsEligibleForIdleClose("idlehelper", 5000, 100, 1, 1, true, false,
                age, 0.0, 32L * 1024L * 1024L - 1L), "small working set ineligible");
            Check(!ProcessJanitor.IsEligibleForIdleClose("idlehelper", 100, 100, 1, 1, true, false,
                age, 0.0, workingSet), "current process ineligible");
            Check(!ProcessJanitor.IsEligibleForIdleClose("idlehelper", 4, 100, 1, 1, true, false,
                age, 0.0, workingSet), "system PID ineligible");
            Check(!ProcessJanitor.IsEligibleForIdleClose("explorer.exe", 5000, 100, 1, 1, true, false,
                age, 0.0, workingSet), "protected process name ineligible");
            Check(!ProcessJanitor.IsEligibleForIdleClose("svchost", 5000, 100, 1, 1, true, false,
                age, 0.0, workingSet), "svchost protected");
            Check(!ProcessJanitor.IsEligibleForIdleClose("  ", 5000, 100, 1, 1, true, false,
                age, 0.0, workingSet), "empty process name ineligible");
            Check(ProcessJanitor.IsEligibleForIdleClose("idlehelper.exe", 5000, 100, 1, 1, true, false,
                TimeSpan.FromMinutes(30), 0.04, 32L * 1024L * 1024L), "exact policy boundaries accepted");
            Check(!ProcessJanitor.IsEligibleForIdleClose("idlehelper", 5000, 100, 1, 1, true, false,
                TimeSpan.FromMinutes(31), 0.0, 0), "zero working set ineligible");
        }

        private static void RunJanitorProcessChecks()
        {
            List<IdleProcessInfo> listed = ProcessJanitor.FindCandidates();
            Check(listed != null, "idle scan returns a list");
            bool listedSafe = listed != null;
            if (listed != null)
            {
                foreach (IdleProcessInfo item in listed)
                {
                    if (item == null || item.Pid <= 4 || item.Age.TotalMinutes < ProcessJanitor.MinAgeMinutes ||
                        item.WorkingSetBytes < ProcessJanitor.MinWorkingSetBytes)
                    {
                        listedSafe = false;
                    }
                }
                Console.WriteLine("METRIC idle_candidates=" + listed.Count);
            }
            Check(listedSafe, "scanned candidates satisfy age and size thresholds");

            Process dummy = null;
            try
            {
                ProcessStartInfo start = new ProcessStartInfo(
                    Path.Combine(Environment.SystemDirectory, "ping.exe"), "-n 30 127.0.0.1");
                start.UseShellExecute = false;
                start.CreateNoWindow = true;
                start.RedirectStandardOutput = true;
                start.RedirectStandardError = true;
                dummy = Process.Start(start);
                Check(dummy != null, "dummy background process started");
                if (dummy == null) return;
                System.Threading.Thread.Sleep(250);
                DateTime startedUtc = dummy.StartTime.ToUniversalTime();
                IdleProcessInfo candidate = new IdleProcessInfo();
                candidate.Pid = dummy.Id;
                candidate.Name = dummy.ProcessName;
                candidate.WorkingSetBytes = dummy.WorkingSet64;
                candidate.Age = DateTime.UtcNow - startedUtc;
                candidate.StartTicksUtc = startedUtc.Ticks;
                List<IdleProcessInfo> one = new List<IdleProcessInfo>();
                one.Add(candidate);

                ProcessCleanupResult guard = ProcessJanitor.CloseCandidates(one);
                Check(guard.ClosedCount == 0 && guard.FailedCount == 1 && !dummy.HasExited,
                    "fresh process rejected by public close guard");

                IdleProcessInfo wrong = new IdleProcessInfo();
                wrong.Pid = candidate.Pid;
                wrong.Name = candidate.Name;
                wrong.WorkingSetBytes = candidate.WorkingSetBytes;
                wrong.Age = candidate.Age;
                wrong.StartTicksUtc = candidate.StartTicksUtc + 123456789L;
                List<IdleProcessInfo> wrongList = new List<IdleProcessInfo>();
                wrongList.Add(wrong);
                ProcessCleanupResult mismatch = ProcessJanitor.CloseCandidatesCore(wrongList, false);
                Check(mismatch.ClosedCount == 0 && mismatch.FailedCount == 1 && !dummy.HasExited,
                    "start-time mismatch rejected before close");

                ProcessCleanupResult closed = ProcessJanitor.CloseCandidatesCore(one, false);
                bool exited = dummy.WaitForExit(2000);
                Check(closed.ClosedCount == 1 && closed.FailedCount == 0 && exited,
                    "verified dummy process closed through janitor");
            }
            catch (Exception exception)
            {
                Check(false, "process janitor check exception: " + exception.Message);
            }
            finally
            {
                try { if (dummy != null && !dummy.HasExited) dummy.Kill(); } catch { }
                try { if (dummy != null) dummy.Dispose(); } catch { }
            }
        }

        private static void RunDeepCleanPolicyChecks()
        {
            string appPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                "SomeVendor", "SomeApp", "helper.exe");
            string windowsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                "System32", "helper.exe");
            Check(ProcessJanitor.IsEligibleForDeepClean("helper", 5000, 100, 1, 1, true, false, appPath),
                "deep clean accepts non-system same-user process");
            Check(ProcessJanitor.IsEligibleForDeepClean("douyin", 5000, 100, 1, 1, true, true, appPath),
                "deep clean accepts visible-window non-system app");
            Check(!ProcessJanitor.IsEligibleForDeepClean("helper", 5000, 100, 1, 1, false, false, appPath),
                "deep clean rejects other-user process");
            Check(!ProcessJanitor.IsEligibleForDeepClean("helper", 5000, 100, 2, 1, true, false, appPath),
                "deep clean rejects other-session process");
            Check(!ProcessJanitor.IsEligibleForDeepClean("helper", 100, 100, 1, 1, true, false, appPath),
                "deep clean rejects current process");
            Check(!ProcessJanitor.IsEligibleForDeepClean("helper", 4, 100, 1, 1, true, false, appPath),
                "deep clean rejects system PID");
            Check(!ProcessJanitor.IsEligibleForDeepClean("powershell", 5000, 100, 1, 1, true, false, appPath),
                "deep clean rejects protected names even outside Windows");
            Check(!ProcessJanitor.IsEligibleForDeepClean("svchost", 5000, 100, 1, 1, true, false, appPath),
                "deep clean rejects svchost");
            Check(!ProcessJanitor.IsEligibleForDeepClean("deepseek harness", 5000, 100, 1, 1, true, false, appPath),
                "deep clean protects the running harness");
            Check(!ProcessJanitor.IsEligibleForDeepClean("helper", 5000, 100, 1, 1, true, false, null),
                "deep clean rejects missing image path");
            Check(!ProcessJanitor.IsEligibleForDeepClean("helper", 5000, 100, 1, 1, true, false, windowsPath),
                "deep clean rejects Windows-directory image");
            Check(!ProcessJanitor.IsEligibleForDeepClean("helper", 5000, 100, 1, 1, true, false,
                windowsPath.ToUpperInvariant()), "deep clean Windows-path check is case-insensitive");
            Check(!ProcessJanitor.IsEligibleForDeepClean("  ", 5000, 100, 1, 1, true, false, appPath),
                "deep clean rejects empty process name");
            Check(ProcessJanitor.IsEligibleForDeepClean("helper.exe", 5000, 100, 1, 1, true, false, appPath),
                "deep clean accepts .exe-suffixed non-system name");
            string storeAppPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                "WindowsApps", "SomeVendor.App", "helper.exe");
            Check(!ProcessJanitor.IsEligibleForDeepClean("helper", 5000, 100, 1, 1, true, false, storeAppPath),
                "deep clean rejects Windows Store app image");
        }

        private static void RunDeepCleanProcessChecks()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "pcboost-deepclean-" + Guid.NewGuid().ToString("N"));
            Process dummy = null;
            Process systemDummy = null;
            try
            {
                Directory.CreateDirectory(tempDir);
                string dummyExe = Path.Combine(tempDir, "pcboostdeeptest.exe");
                File.Copy(Path.Combine(Environment.SystemDirectory, "ping.exe"), dummyExe);
                ProcessStartInfo start = new ProcessStartInfo(dummyExe, "-n 30 127.0.0.1");
                start.UseShellExecute = false;
                start.CreateNoWindow = true;
                start.RedirectStandardOutput = true;
                start.RedirectStandardError = true;
                dummy = Process.Start(start);
                Check(dummy != null, "deep clean dummy non-system process started");
                if (dummy == null) return;
                System.Threading.Thread.Sleep(250);

                DateTime startedUtc = dummy.StartTime.ToUniversalTime();
                IdleProcessInfo candidate = new IdleProcessInfo();
                candidate.Pid = dummy.Id;
                candidate.Name = dummy.ProcessName;
                candidate.WorkingSetBytes = dummy.WorkingSet64;
                candidate.Age = DateTime.UtcNow - startedUtc;
                candidate.StartTicksUtc = startedUtc.Ticks;

                List<IdleProcessInfo> listed = ProcessJanitor.FindDeepCleanCandidates();
                bool found = false;
                bool listedSafe = listed != null;
                if (listed != null)
                {
                    foreach (IdleProcessInfo item in listed)
                    {
                        if (item == null || item.Pid <= 4) listedSafe = false;
                        else if (item.Pid == dummy.Id) found = true;
                    }
                    Console.WriteLine("METRIC deep_clean_candidates=" + listed.Count);
                }
                Check(listedSafe, "deep clean scan returns only valid candidates");
                Check(found, "deep clean scan finds windowless non-system dummy");

                IdleProcessInfo wrong = new IdleProcessInfo();
                wrong.Pid = candidate.Pid;
                wrong.Name = candidate.Name;
                wrong.WorkingSetBytes = candidate.WorkingSetBytes;
                wrong.Age = candidate.Age;
                wrong.StartTicksUtc = candidate.StartTicksUtc + 123456789L;
                List<IdleProcessInfo> wrongList = new List<IdleProcessInfo>();
                wrongList.Add(wrong);
                ProcessCleanupResult mismatch = ProcessJanitor.CloseDeepCleanCandidates(wrongList);
                Check(mismatch.ClosedCount == 0 && mismatch.FailedCount == 1 && !dummy.HasExited,
                    "deep clean start-time mismatch rejected before close");

                ProcessStartInfo systemStart = new ProcessStartInfo(
                    Path.Combine(Environment.SystemDirectory, "ping.exe"), "-n 30 127.0.0.1");
                systemStart.UseShellExecute = false;
                systemStart.CreateNoWindow = true;
                systemStart.RedirectStandardOutput = true;
                systemStart.RedirectStandardError = true;
                systemDummy = Process.Start(systemStart);
                Check(systemDummy != null, "deep clean system-path guard dummy started");
                if (systemDummy != null)
                {
                    System.Threading.Thread.Sleep(200);
                    DateTime systemStarted = systemDummy.StartTime.ToUniversalTime();
                    IdleProcessInfo systemCandidate = new IdleProcessInfo();
                    systemCandidate.Pid = systemDummy.Id;
                    systemCandidate.Name = systemDummy.ProcessName;
                    systemCandidate.WorkingSetBytes = systemDummy.WorkingSet64;
                    systemCandidate.Age = DateTime.UtcNow - systemStarted;
                    systemCandidate.StartTicksUtc = systemStarted.Ticks;
                    List<IdleProcessInfo> systemList = new List<IdleProcessInfo>();
                    systemList.Add(systemCandidate);
                    ProcessCleanupResult systemGuard = ProcessJanitor.CloseDeepCleanCandidates(systemList);
                    Check(systemGuard.ClosedCount == 0 && systemGuard.FailedCount == 1 && !systemDummy.HasExited,
                        "deep clean refuses Windows-directory process");
                }

                List<IdleProcessInfo> one = new List<IdleProcessInfo>();
                one.Add(candidate);
                ProcessCleanupResult closed = ProcessJanitor.CloseDeepCleanCandidates(one);
                bool exited = dummy.WaitForExit(2000);
                Check(closed.ClosedCount == 1 && closed.FailedCount == 0 && exited,
                    "confirmed windowless non-system dummy closed through deep clean");
            }
            catch (Exception exception)
            {
                Check(false, "deep clean process check exception: " + exception);
            }
            finally
            {
                try { if (dummy != null && !dummy.HasExited) dummy.Kill(); } catch { }
                try { if (dummy != null) dummy.Dispose(); } catch { }
                try { if (systemDummy != null && !systemDummy.HasExited) systemDummy.Kill(); } catch { }
                try { if (systemDummy != null) systemDummy.Dispose(); } catch { }
                try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); } catch { }
            }
        }

        private static void RunAdminPlusChecks()
        {
            string appPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                "SomeVendor", "SomeApp", "helper.exe");
            string windowsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                "System32", "helper.exe");
            Check(ProcessJanitor.IsEligibleForDeepCleanPlus("helper", 5000, 100, 2, false, appPath),
                "Plus deep clean accepts other-session interactive windowless app");
            Check(!ProcessJanitor.IsEligibleForDeepCleanPlus("helper", 5000, 100, 0, false, appPath),
                "Plus deep clean rejects session-0 services");
            Check(ProcessJanitor.IsEligibleForDeepCleanPlus("helper", 5000, 100, 2, true, appPath),
                "Plus deep clean accepts visible-window non-system app");
            Check(!ProcessJanitor.IsEligibleForDeepCleanPlus("svchost", 5000, 100, 2, false, appPath),
                "Plus deep clean rejects protected names even in interactive session");
            Check(!ProcessJanitor.IsEligibleForDeepCleanPlus("deepseek harness", 5000, 100, 2, false, appPath),
                "Plus deep clean protects the running harness");
            Check(!ProcessJanitor.IsEligibleForDeepCleanPlus("helper", 5000, 100, 2, false, windowsPath),
                "Plus deep clean rejects Windows-directory image");
            Check(!ProcessJanitor.IsEligibleForDeepCleanPlus("helper", 100, 100, 2, false, appPath),
                "Plus deep clean rejects current process");
            Check(!ProcessJanitor.IsEligibleForDeepCleanPlus("helper", 4, 100, 2, false, appPath),
                "Plus deep clean rejects system PID");
            Check(!ProcessJanitor.IsEligibleForDeepCleanPlus("helper", 5000, 100, 2, false, null),
                "Plus deep clean rejects missing image path");

            bool elevated = AdminMode.IsElevated();
            bool role;
            using (System.Security.Principal.WindowsIdentity identity =
                System.Security.Principal.WindowsIdentity.GetCurrent())
            {
                role = new System.Security.Principal.WindowsPrincipal(identity).IsInRole(
                    System.Security.Principal.WindowsBuiltInRole.Administrator);
            }
            Check(elevated == role, "AdminMode.IsElevated matches Windows role");
            Console.WriteLine("METRIC admin_elevated=" + (elevated ? "true" : "false"));
            if (!elevated)
            {
                AdminCleanResult blocked = AdminMemoryEngine.Run(true);
                Check(blocked.Attempted && !blocked.IsAdministrator &&
                    blocked.OperationsAttempted == 0 && blocked.OperationsSucceeded == 0 &&
                    !String.IsNullOrEmpty(blocked.Error),
                    "Plus memory engine is a no-op without elevation");
            }
        }

        private static void RunSettingsAndExclusionChecks()
        {
            string settingsPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
                "settings-test-" + Guid.NewGuid().ToString("N") + ".ini");
            try
            {
                List<string> parsed = AppSettings.ParseExclusions(
                    " Douyin.exe, WeChat；notepad\nDOUYIN , bad/name, \"firefox\" ; ; ");
                Check(parsed.Count == 4, "settings exclusions parsed into 4 names");
                Check(parsed.Contains("douyin") && parsed.Contains("wechat") && parsed.Contains("firefox"),
                    "settings exclusion names normalized");
                Check(!parsed.Contains("bad/name"), "settings rejects path-like exclusion");
                Check(AppSettings.ParseExclusions("douyin, DOUYIN.EXE").Count == 1,
                    "settings exclusion duplicate removed");
                Check(AppSettings.ParseExclusions(null).Count == 0, "settings null exclusions accepted");

                AppSettings settings = new AppSettings();
                settings.ExcludedProcesses.AddRange(new string[] { "douyin", "wechat" });
                settings.PeriodicMinutes = 30;
                settings.SaveTo(settingsPath);
                Check(File.Exists(settingsPath), "settings file written");
                AppSettings loaded = AppSettings.LoadFrom(settingsPath);
                Check(loaded.ExcludedProcesses.Count == 2 && loaded.ExcludedProcesses.Contains("douyin") &&
                    loaded.ExcludedProcesses.Contains("wechat"), "settings exclusions round trip");
                Check(loaded.PeriodicMinutes == 30, "settings periodic minutes round trip");

                ProcessJanitor.SetExcludedNames(loaded.ExcludedProcesses);
                string appPath = "C:\\Apps\\helper.exe";
                Check(!ProcessJanitor.IsEligibleForDeepClean("douyin", 5000, 100, 1, 1, true, true, appPath),
                    "excluded name blocked in deep clean");
                Check(!ProcessJanitor.IsEligibleForDeepCleanPlus("douyin", 5000, 100, 2, false, appPath),
                    "excluded name blocked in deep clean Plus");
                Check(!ProcessJanitor.IsEligibleForIdleClose("douyin", 5000, 100, 1, 1, true, false,
                    TimeSpan.FromMinutes(45), 0, 100L * 1024L * 1024L), "excluded name blocked in idle close");
                Check(ProcessJanitor.IsEligibleForDeepClean("notepad", 5000, 100, 1, 1, true, true, appPath),
                    "non-excluded name still eligible");
                Check(ProcessJanitor.GetExcludedNames().Length == 2, "exclusion list stored globally");
                ProcessJanitor.SetExcludedNames(new string[0]);
                Check(ProcessJanitor.GetExcludedNames().Length == 0, "exclusion list can be cleared");
            }
            catch (Exception exception)
            {
                Check(false, "settings checks exception: " + exception.Message);
            }
            finally
            {
                try { if (File.Exists(settingsPath)) File.Delete(settingsPath); } catch { }
                try { ProcessJanitor.SetExcludedNames(new string[0]); } catch { }
            }
        }

        private static void RunAutoPolicyChecks()
        {
            DateTime t0 = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            AutoBoostPolicy defaults = new AutoBoostPolicy(85, 3, TimeSpan.FromMinutes(10));
            Check(defaults.ThresholdPercent == 85 && defaults.RequiredConsecutive == 3 && defaults.Cooldown == TimeSpan.FromMinutes(10),
                "auto policy stores threshold, streak and cooldown");
            Check(!defaults.HasTriggered && defaults.ConsecutiveHigh == 0, "auto policy starts idle");
            Check(!defaults.Observe(84, t0) && !defaults.Observe(84, t0.AddSeconds(1)) && defaults.ConsecutiveHigh == 0,
                "auto policy ignores below-threshold samples");
            Check(!defaults.Observe(85, t0.AddSeconds(2)) && defaults.ConsecutiveHigh == 1,
                "auto policy counts first high sample");
            Check(!defaults.Observe(90, t0.AddSeconds(3)) && defaults.ConsecutiveHigh == 2,
                "auto policy waits before second high sample");
            Check(defaults.Observe(95, t0.AddSeconds(4)) && defaults.ConsecutiveHigh == 0 && defaults.HasTriggered,
                "auto policy triggers on third consecutive high sample and resets streak");
            Check(defaults.LastTriggerUtc == t0.AddSeconds(4), "auto policy records trigger time");
            Check(!defaults.Observe(99, t0.AddSeconds(5)) && defaults.ConsecutiveHigh == 0,
                "auto policy resets counter during cooldown");
            Check(!defaults.Observe(99, t0.AddMinutes(10).AddSeconds(3)),
                "auto policy suppresses trigger before cooldown ends");
            DateTime afterCooldown = t0.AddSeconds(4).AddMinutes(10);
            Check(!defaults.Observe(99, afterCooldown) && defaults.ConsecutiveHigh == 1,
                "auto policy starts a fresh streak after cooldown");
            Check(!defaults.Observe(99, afterCooldown.AddSeconds(1)) && defaults.Observe(99, afterCooldown.AddSeconds(2)),
                "auto policy allows a second trigger after cooldown and three samples");
            DateTime skew = defaults.LastTriggerUtc;
            Check(!defaults.Observe(99, skew.AddSeconds(-5)) && defaults.ConsecutiveHigh == 0,
                "auto policy treats backward clock skew as cooldown");

            AutoBoostPolicy dip = new AutoBoostPolicy(85, 3, TimeSpan.FromMinutes(5));
            dip.Observe(90, t0);
            dip.Observe(90, t0.AddSeconds(1));
            dip.Observe(70, t0.AddSeconds(2));
            Check(dip.ConsecutiveHigh == 0, "auto policy resets streak after a below-threshold sample");
            Check(!dip.Observe(90, t0.AddSeconds(3)) && !dip.Observe(90, t0.AddSeconds(4)) && dip.Observe(90, t0.AddSeconds(5)),
                "auto policy requires three fresh high samples after a dip");

            AutoBoostPolicy edge = new AutoBoostPolicy(100, 1, TimeSpan.Zero);
            Check(edge.Observe(100, t0), "auto policy threshold is inclusive at 100 and single-sample mode works");
            Check(!edge.Observe(99, t0.AddSeconds(1)), "auto policy rejects 99 with threshold 100");
            Check(edge.Observe(100, t0.AddSeconds(2)), "auto policy with zero cooldown can trigger again");

            bool rejectedLow = false;
            try { new AutoBoostPolicy(0, 3, TimeSpan.Zero); } catch (ArgumentOutOfRangeException) { rejectedLow = true; }
            Check(rejectedLow, "auto policy rejects threshold 0");
            bool rejectedHigh = false;
            try { new AutoBoostPolicy(101, 3, TimeSpan.Zero); } catch (ArgumentOutOfRangeException) { rejectedHigh = true; }
            Check(rejectedHigh, "auto policy rejects threshold 101");
            bool rejectedStreak = false;
            try { new AutoBoostPolicy(85, 0, TimeSpan.Zero); } catch (ArgumentOutOfRangeException) { rejectedStreak = true; }
            Check(rejectedStreak, "auto policy rejects zero required samples");
            bool rejectedCooldown = false;
            try { new AutoBoostPolicy(85, 3, TimeSpan.FromSeconds(-1)); } catch (ArgumentOutOfRangeException) { rejectedCooldown = true; }
            Check(rejectedCooldown, "auto policy rejects negative cooldown");
        }

        [STAThread]
        private static int Main(string[] args)
        {
            Console.OutputEncoding = Encoding.UTF8;
            string baseDirectory = args.Length > 0
                ? Path.GetFullPath(args[0])
                : Path.Combine(Path.GetTempPath(), "PCBoostTests-" + Guid.NewGuid().ToString("N"));
            string root = Path.Combine(baseDirectory, "Temp");
            string outside = Path.Combine(baseDirectory, "Outside");
            string link = Path.Combine(root, "linked");

            try
            {
                Directory.CreateDirectory(root);
                Directory.CreateDirectory(outside);

                DateTime now = DateTime.UtcNow;
                DateTime old = now.AddHours(-72);
                DateTime cutoff = now.AddHours(-24);
                string oldFile = Path.Combine(root, "old.tmp");
                string newFile = Path.Combine(root, "new.tmp");
                string nestedDirectory = Path.Combine(root, "nested");
                string nestedOldFile = Path.Combine(nestedDirectory, "old2.tmp");
                string oldEmptyDirectory = Path.Combine(root, "old-empty");
                string outsideFile = Path.Combine(outside, "outside-old.tmp");

                WriteTimedFile(oldFile, 20000, old);
                WriteTimedFile(newFile, 123, now);
                Directory.CreateDirectory(nestedDirectory);
                WriteTimedFile(nestedOldFile, 4096, old);
                Directory.CreateDirectory(oldEmptyDirectory);
                Directory.SetLastWriteTimeUtc(oldEmptyDirectory, old);
                WriteTimedFile(outsideFile, 8192, old);

                bool junctionCreated = TryCreateJunction(link, outside);
                if (junctionCreated)
                {
                    FileAttributes linkAttributes = File.GetAttributes(link);
                    Check((linkAttributes & FileAttributes.ReparsePoint) != 0, "junction is a reparse point");
                }

                TempCleanupResult cleanup = BoostEngine.CleanTemp(root, cutoff);
                Check(!File.Exists(oldFile), "old temp file removed");
                Check(File.Exists(newFile), "recent temp file kept");
                Check(!File.Exists(nestedOldFile), "old nested temp file removed");
                Check(File.Exists(outsideFile), "junction target file untouched");
                Check(!junctionCreated || Directory.Exists(link), "junction itself kept");
                Check(!Directory.Exists(oldEmptyDirectory), "old empty temp directory removed");
                Check(cleanup.FilesCleaned == 2, "cleanup reports exactly two removed files");
                Check(cleanup.BytesCleaned == 24096, "cleanup reports exact removed bytes");
                Check(cleanup.DirectoriesRemoved == 1, "cleanup reports exactly one removed directory");

                TempCleanupResult refused = BoostEngine.CleanTemp(Path.GetPathRoot(root), cutoff);
                Check(refused.FilesCleaned == 0, "drive root is refused");

                MemoryInfo memory = BoostEngine.GetMemoryInfo();
                Check(memory.TotalBytes > 0, "memory total is readable");
                Check(memory.AvailableBytes <= memory.TotalBytes, "available memory within total");
                Check(memory.UsedPercent >= 0 && memory.UsedPercent <= 100, "memory percent within range");

                TrimSummary trim = BoostEngine.TrimWorkingSets();
                Check(trim.ProcessCount > 0, "working-set trim touched at least one process");
                Check(trim.BytesTrimmed > 0, "working-set trim reported savings");

                bool dnsFlushed = BoostEngine.FlushDns();
                Check(dnsFlushed, "DNS resolver cache flush succeeded");

                bool[] stages = new bool[4];
                BoostResult run = BoostEngine.Run(root, delegate(int step, string message)
                {
                    if (step >= 1 && step <= 3) stages[step] = true;
                });
                Check(stages[1] && stages[2] && stages[3], "full run reports all three stages");
                Check(run.Before != null && run.After != null, "full run captures before/after memory");
                Check(run.Trim != null && run.Temp != null, "full run captures all results");
                Check(run.Elapsed.TotalMilliseconds >= 0, "full run captures duration");

                Console.WriteLine("METRIC total_mb=" +
                    (run.Before.TotalBytes / 1024UL / 1024UL).ToString(CultureInfo.InvariantCulture));
                Console.WriteLine("METRIC memory_before_pct=" + run.Before.UsedPercent +
                    " memory_after_pct=" + run.After.UsedPercent);
                Console.WriteLine("METRIC trim_processes=" + trim.ProcessCount +
                    " skipped=" + trim.SkippedCount + " trimmed_kb=" + (trim.BytesTrimmed / 1024L));
                Console.WriteLine("METRIC cleanup_files=" + cleanup.FilesCleaned +
                    " cleanup_bytes=" + cleanup.BytesCleaned +
                    " skipped_entries=" + cleanup.SkippedCount);
                Console.WriteLine("METRIC full_run_ms=" +
                    run.Elapsed.TotalMilliseconds.ToString("0", CultureInfo.InvariantCulture));

                RunJanitorPolicyChecks();
                RunJanitorProcessChecks();
                RunDeepCleanPolicyChecks();
                RunDeepCleanProcessChecks();
                RunAdminPlusChecks();
                RunAutoPolicyChecks();
                RunSettingsAndExclusionChecks();
            }
            catch (Exception exception)
            {
                Check(false, "unexpected exception: " + exception);
            }
            finally
            {
                try
                {
                    if (Directory.Exists(link)) Directory.Delete(link, false);
                }
                catch { }
                try
                {
                    if (Directory.Exists(root)) Directory.Delete(root, true);
                }
                catch { }
                try
                {
                    if (Directory.Exists(outside)) Directory.Delete(outside, true);
                }
                catch { }
                try
                {
                    if (Directory.Exists(baseDirectory)) Directory.Delete(baseDirectory, true);
                }
                catch { }
            }

            Console.WriteLine("RESULT passed=" + _passed + " failed=" + _failed);
            return _failed == 0 ? 0 : 1;
        }
    }
}
