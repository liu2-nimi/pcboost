using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace PCBoost
{
    public sealed class MemoryInfo
    {
        public ulong TotalBytes { get; set; }
        public ulong AvailableBytes { get; set; }

        public ulong UsedBytes
        {
            get { return TotalBytes > AvailableBytes ? TotalBytes - AvailableBytes : 0; }
        }

        public int UsedPercent
        {
            get
            {
                if (TotalBytes == 0) return 0;
                return (int)Math.Round((double)UsedBytes * 100.0 / TotalBytes);
            }
        }
    }

    public sealed class TrimSummary
    {
        public int ProcessCount { get; set; }
        public int SkippedCount { get; set; }
        public long BytesTrimmed { get; set; }
    }

    public sealed class TempCleanupResult
    {
        public long BytesCleaned { get; set; }
        public int FilesCleaned { get; set; }
        public int SkippedCount { get; set; }
        public int DirectoriesRemoved { get; set; }
    }

    public sealed class BoostResult
    {
        public MemoryInfo Before { get; set; }
        public MemoryInfo After { get; set; }
        public TrimSummary Trim { get; set; }
        public TempCleanupResult Temp { get; set; }
        public bool DnsFlushed { get; set; }
        public TimeSpan Elapsed { get; set; }
        public AdminCleanResult AdminClean { get; set; }
    }

    /// <summary>
    /// Safe, user-mode maintenance: trim working sets, remove old unlocked temp files,
    /// and flush the DNS resolver cache. It never terminates processes or edits the registry.
    /// </summary>
    public static class BoostEngine
    {
        private const int MaxDirectoryDepth = 64;
        private const int TempMaxAgeHours = 24;
        private static readonly char[] DirectorySeparators = new char[]
        {
            Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar
        };

        public static MemoryInfo GetMemoryInfo()
        {
            Native.MEMORYSTATUSEX status = new Native.MEMORYSTATUSEX();
            status.dwLength = (uint)Marshal.SizeOf(typeof(Native.MEMORYSTATUSEX));
            if (!Native.GlobalMemoryStatusEx(ref status))
            {
                return new MemoryInfo();
            }
            return new MemoryInfo
            {
                TotalBytes = status.ullTotalPhys,
                AvailableBytes = status.ullAvailPhys
            };
        }

        /// <summary>
        /// Asks Windows to page out idle working-set pages for every process this account
        /// can open. Running processes keep running; inaccessible/system processes are skipped.
        /// </summary>
        public static TrimSummary TrimWorkingSets()
        {
            TrimSummary summary = new TrimSummary();
            uint counterSize = (uint)Marshal.SizeOf(typeof(Native.PROCESS_MEMORY_COUNTERS));
            int ownPid = Process.GetCurrentProcess().Id;
            Process[] processes = Process.GetProcesses();
            try
            {
                for (int i = 0; i < processes.Length; i++)
                {
                    Process process = processes[i];
                    try
                    {
                        int pid = process.Id;
                        if (pid <= 4 || pid == ownPid)
                        {
                            continue;
                        }

                        IntPtr handle = Native.OpenProcess(
                            Native.PROCESS_QUERY_LIMITED_INFORMATION | Native.PROCESS_SET_QUOTA,
                            false, pid);
                        if (handle == IntPtr.Zero)
                        {
                            summary.SkippedCount++;
                            continue;
                        }

                        try
                        {
                            Native.PROCESS_MEMORY_COUNTERS before;
                            Native.PROCESS_MEMORY_COUNTERS after;
                            if (!Native.GetProcessMemoryInfo(handle, out before, counterSize))
                            {
                                summary.SkippedCount++;
                                continue;
                            }
                            if (!Native.EmptyWorkingSet(handle))
                            {
                                summary.SkippedCount++;
                                continue;
                            }
                            if (Native.GetProcessMemoryInfo(handle, out after, counterSize))
                            {
                                ulong oldSize = before.WorkingSetSize.ToUInt64();
                                ulong newSize = after.WorkingSetSize.ToUInt64();
                                if (oldSize > newSize)
                                {
                                    summary.BytesTrimmed += (long)(oldSize - newSize);
                                }
                            }
                            summary.ProcessCount++;
                        }
                        finally
                        {
                            Native.CloseHandle(handle);
                        }
                    }
                    catch
                    {
                        summary.SkippedCount++;
                    }
                    finally
                    {
                        process.Dispose();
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
            return summary;
        }

        /// <summary>
        /// Deletes only files under <paramref name="root"/> whose last-write time is not newer
        /// than <paramref name="cutoffUtc"/>. Reparse points are never followed; locked files
        /// are skipped. The default app passes Path.GetTempPath() and now minus 24 hours.
        /// </summary>
        public static TempCleanupResult CleanTemp(string root, DateTime cutoffUtc)
        {
            TempCleanupResult result = new TempCleanupResult();
            if (String.IsNullOrWhiteSpace(root)) return result;

            string fullPath;
            try
            {
                fullPath = Path.GetFullPath(root).TrimEnd(DirectorySeparators);
            }
            catch
            {
                return result;
            }

            string pathRoot = Path.GetPathRoot(fullPath);
            if (String.IsNullOrEmpty(pathRoot) || String.IsNullOrEmpty(fullPath)) return result;
            pathRoot = pathRoot.TrimEnd(DirectorySeparators);

            if (String.Equals(fullPath, pathRoot, StringComparison.OrdinalIgnoreCase))
            {
                return result;
            }
            if (IsProtectedLocation(fullPath)) return result;
            if (!Directory.Exists(fullPath)) return result;

            DateTime cutoff = cutoffUtc.Kind == DateTimeKind.Utc
                ? cutoffUtc
                : cutoffUtc.ToUniversalTime();
            CleanDirectory(fullPath, cutoff, result, 0);
            return result;
        }

        private static bool IsProtectedLocation(string fullPath)
        {
            Environment.SpecialFolder[] folders = new Environment.SpecialFolder[]
            {
                Environment.SpecialFolder.Windows,
                Environment.SpecialFolder.System,
                Environment.SpecialFolder.SystemX86,
                Environment.SpecialFolder.UserProfile,
                Environment.SpecialFolder.DesktopDirectory,
                Environment.SpecialFolder.MyDocuments,
                Environment.SpecialFolder.ProgramFiles,
                Environment.SpecialFolder.ProgramFilesX86
            };
            for (int i = 0; i < folders.Length; i++)
            {
                string protectedPath;
                try { protectedPath = Environment.GetFolderPath(folders[i]); }
                catch { protectedPath = String.Empty; }
                if (String.IsNullOrEmpty(protectedPath)) continue;
                try { protectedPath = Path.GetFullPath(protectedPath).TrimEnd(DirectorySeparators); }
                catch { continue; }
                if (String.Equals(fullPath, protectedPath, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        private static void CleanDirectory(string directory, DateTime cutoffUtc,
            TempCleanupResult result, int depth)
        {
            if (depth > MaxDirectoryDepth) return;

            string[] entries;
            try
            {
                entries = Directory.GetFileSystemEntries(directory);
            }
            catch
            {
                result.SkippedCount++;
                return;
            }

            for (int i = 0; i < entries.Length; i++)
            {
                string entry = entries[i];
                FileAttributes attributes;
                try
                {
                    attributes = File.GetAttributes(entry);
                }
                catch
                {
                    result.SkippedCount++;
                    continue;
                }

                if ((attributes & FileAttributes.ReparsePoint) != 0)
                {
                    result.SkippedCount++;
                    continue;
                }

                if ((attributes & FileAttributes.Directory) != 0)
                {
                    bool directoryWasOld = false;
                    try { directoryWasOld = Directory.GetLastWriteTimeUtc(entry) <= cutoffUtc; }
                    catch { }

                    CleanDirectory(entry, cutoffUtc, result, depth + 1);

                    if (directoryWasOld)
                    {
                        try
                        {
                            if (Directory.GetFileSystemEntries(entry).Length == 0)
                            {
                                Directory.Delete(entry, false);
                                result.DirectoriesRemoved++;
                            }
                        }
                        catch (IOException) { }
                        catch (UnauthorizedAccessException) { result.SkippedCount++; }
                    }
                    continue;
                }

                try
                {
                    if (File.GetLastWriteTimeUtc(entry) > cutoffUtc) continue;
                    long length = new FileInfo(entry).Length;
                    File.Delete(entry);
                    result.BytesCleaned += length;
                    result.FilesCleaned++;
                }
                catch (IOException) { result.SkippedCount++; }
                catch (UnauthorizedAccessException) { result.SkippedCount++; }
            }
        }

        /// <summary>Flushes the Windows DNS resolver cache without touching more caches.</summary>
        public static bool FlushDns()
        {
            try
            {
                if (Native.DnsFlushResolverCache()) return true;
            }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }

            try
            {
                ProcessStartInfo start = new ProcessStartInfo("ipconfig.exe", "/flushdns");
                start.UseShellExecute = false;
                start.CreateNoWindow = true;
                start.RedirectStandardOutput = true;
                start.RedirectStandardError = true;
                using (Process process = Process.Start(start))
                {
                    if (process == null) return false;
                    process.BeginOutputReadLine();
                    process.BeginErrorReadLine();
                    if (!process.WaitForExit(8000))
                    {
                        try { process.Kill(); } catch { }
                        return false;
                    }
                    return process.ExitCode == 0;
                }
            }
            catch
            {
                return false;
            }
        }

        /// <summary>Runs all three safe actions in order and reports stage progress.</summary>
        public static BoostResult Run(string tempRoot, Action<int, string> progress)
        {
            return Run(tempRoot, progress, false, false);
        }

        public static BoostResult Run(string tempRoot, Action<int, string> progress, bool adminPlus)
        {
            return Run(tempRoot, progress, adminPlus, adminPlus);
        }

        /// <summary>
        /// Standard three actions plus, when explicitly running elevated, the Plus memory areas.
        /// adminCachePurge=false keeps only the working-set command (used by throttled continuous mode).
        /// </summary>
        public static BoostResult Run(string tempRoot, Action<int, string> progress,
            bool adminPlus, bool adminCachePurge)
        {
            Stopwatch watch = Stopwatch.StartNew();
            BoostResult result = new BoostResult();
            result.Before = GetMemoryInfo();

            Report(progress, 1, "正在整理内存…");
            result.Trim = TrimWorkingSets();
            if (adminPlus)
            {
                Report(progress, 4, "正在执行 Plus 深度内存清理…");
                result.AdminClean = AdminMemoryEngine.Run(adminCachePurge);
            }

            Report(progress, 2, "正在清理 24 小时前的临时文件…");
            string root = String.IsNullOrEmpty(tempRoot) ? Path.GetTempPath() : tempRoot;
            result.Temp = CleanTemp(root, DateTime.UtcNow.AddHours(-TempMaxAgeHours));

            Report(progress, 3, "正在刷新 DNS 缓存…");
            result.DnsFlushed = FlushDns();
            result.After = GetMemoryInfo();

            watch.Stop();
            result.Elapsed = watch.Elapsed;
            return result;
        }

        private static void Report(Action<int, string> progress, int step, string message)
        {
            if (progress != null) progress(step, message);
        }
    }
}
