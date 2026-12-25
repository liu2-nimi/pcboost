using System;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace PCBoost
{
    internal static class Program
    {
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool AttachConsole(uint dwProcessId);

        [STAThread]
        private static int Main(string[] args)
        {
            if (args != null && args.Length > 0)
            {
                try { AttachConsole(0xFFFFFFFFu); } catch { }
                try
                {
                    UTF8Encoding utf8 = new UTF8Encoding(false);
                    StreamWriter stdout = new StreamWriter(Console.OpenStandardOutput(), utf8);
                    stdout.AutoFlush = true;
                    Console.SetOut(stdout);
                    StreamWriter stderr = new StreamWriter(Console.OpenStandardError(), utf8);
                    stderr.AutoFlush = true;
                    Console.SetError(stderr);
                }
                catch { }
            }
            bool boost = false;
            bool auto = false;
            bool json = false;
            bool help = false;
            bool autoOptionSeen = false;
            int threshold = 85;
            int intervalSeconds = 5;
            int cooldownMinutes = 10;
            int everyMinutes = 0;
            bool everySeen = false;
            if (args != null)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    string arg = args[i] ?? String.Empty;
                    if (String.Equals(arg, "--boost", StringComparison.OrdinalIgnoreCase)) boost = true;
                    else if (String.Equals(arg, "--auto", StringComparison.OrdinalIgnoreCase)) auto = true;
                    else if (String.Equals(arg, "--json", StringComparison.OrdinalIgnoreCase)) json = true;
                    else if (String.Equals(arg, "--help", StringComparison.OrdinalIgnoreCase) ||
                             String.Equals(arg, "-h", StringComparison.OrdinalIgnoreCase) ||
                             String.Equals(arg, "/?", StringComparison.OrdinalIgnoreCase)) help = true;
                    else if (String.Equals(arg, "--threshold", StringComparison.OrdinalIgnoreCase))
                    {
                        autoOptionSeen = true;
                        if (!TryReadInt(args, ref i, "--threshold", 1, 100, out threshold)) return 2;
                    }
                    else if (String.Equals(arg, "--interval", StringComparison.OrdinalIgnoreCase))
                    {
                        autoOptionSeen = true;
                        if (!TryReadInt(args, ref i, "--interval", 1, 60, out intervalSeconds)) return 2;
                    }
                    else if (String.Equals(arg, "--cooldown", StringComparison.OrdinalIgnoreCase))
                    {
                        autoOptionSeen = true;
                        if (!TryReadInt(args, ref i, "--cooldown", 1, 1440, out cooldownMinutes)) return 2;
                    }
                    else if (String.Equals(arg, "--every", StringComparison.OrdinalIgnoreCase))
                    {
                        autoOptionSeen = true;
                        if (!TryReadInt(args, ref i, "--every", 1, 1440, out everyMinutes)) return 2;
                        everySeen = true;
                    }
                    else
                    {
                        Console.Error.WriteLine("未知参数: " + arg);
                        PrintHelp();
                        return 2;
                    }
                }
            }

            if (help)
            {
                PrintHelp();
                return 0;
            }
            if (boost && auto)
            {
                Console.Error.WriteLine("--boost 与 --auto 不能同时使用");
                return 2;
            }
            if (autoOptionSeen && !auto)
            {
                Console.Error.WriteLine("--threshold / --interval / --cooldown / --every 只能与 --auto 一起使用");
                return 2;
            }
            if (boost) return RunCli(json);
            if (auto)
            {
                try
                {
                    AutoBoostPolicy policy = new AutoBoostPolicy(threshold, 3, TimeSpan.FromMinutes(cooldownMinutes));
                    int periodicMinutes = everyMinutes;
                    if (!everySeen)
                    {
                        try { periodicMinutes = AppSettings.Load().PeriodicMinutes; }
                        catch { periodicMinutes = 0; }
                    }
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    AutoGuardContext guard = new AutoGuardContext(policy, intervalSeconds * 1000, json, periodicMinutes);
                    Application.Run(guard);
                    return 0;
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine("自动守护启动失败: " + ex.Message);
                    return 1;
                }
            }
            if (json)
            {
                Console.Error.WriteLine("--json 必须与 --boost 或 --auto 一起使用");
                return 2;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
            return 0;
        }

        private static bool TryReadInt(string[] args, ref int index, string name, int min, int max, out int value)
        {
            value = 0;
            if (args == null || index + 1 >= args.Length)
            {
                Console.Error.WriteLine(name + " 需要一个整数参数");
                return false;
            }
            if (!Int32.TryParse(args[index + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out value) ||
                value < min || value > max)
            {
                Console.Error.WriteLine(name + " 必须是 " + min + " 到 " + max + " 之间的整数");
                return false;
            }
            index++;
            return true;
        }

        private static int RunCli(bool json)
        {
            try
            {
                BoostResult result = BoostEngine.Run(Path.GetTempPath(), null);
                if (json) Console.WriteLine(BuildJson(result));
                else PrintHuman(result);
                return 0;
            }
            catch (Exception ex)
            {
                if (json) Console.WriteLine("{\"ok\":false,\"error\":\"" + EscapeJson(ex.Message) + "\"}");
                else Console.Error.WriteLine("加速失败: " + ex.Message);
                return 1;
            }
        }

        private static void PrintHelp()
        {
            Console.WriteLine("一键加速（PC Boost）");
            Console.WriteLine("用法:");
            Console.WriteLine("  一键加速.exe                  打开图形界面");
            Console.WriteLine("  一键加速.exe --boost          命令行安全清理（不关闭任何进程）");
            Console.WriteLine("  一键加速.exe --boost --json   输出单行 JSON，退出码 0 成功 / 1 失败");
            Console.WriteLine("  一键加速.exe --auto           自动守护：托盘常驻，内存连续 3 次达到阈值后自动安全清理");
            Console.WriteLine("  一键加速.exe --auto --threshold 85 --interval 5 --cooldown 10");
            Console.WriteLine("                                 阈值 1-100%，采样间隔 1-60 秒，冷却 1-1440 分钟");
            Console.WriteLine("  一键加速.exe --auto --every 30  另外每 30 分钟做一次安全整理（1-1440 分钟）");
            Console.WriteLine("  一键加速.exe --auto --json    自动守护并输出 NDJSON 事件流（guard_started / boost_started / boost_finished）");
            Console.WriteLine("  一键加速.exe --help           显示本帮助");
            Console.WriteLine("自动守护支持托盘图标与全局热键 Ctrl+Alt+B；右键托盘可打开主窗口、立即加速或退出。");
            Console.WriteLine("未指定 --every 时使用设置（%APPDATA%\\PCBoost\\settings.ini）中的周期；0 表示关闭。");
            Console.WriteLine("命令行与自动守护只整理内存、清理 24 小时前的临时文件并刷新 DNS 缓存，不关闭任何进程。");
        }

        private static void PrintHuman(BoostResult result)
        {
            Console.WriteLine("一键加速 · 安全命令行模式");
            Console.WriteLine("内存占用: " + result.Before.UsedPercent + "% -> " + result.After.UsedPercent +
                              "%（整理 " + FormatBytes(result.Trim.BytesTrimmed) + " / " +
                              result.Trim.ProcessCount + " 个进程）");
            Console.WriteLine("临时文件: 清理 " + FormatBytes(result.Temp.BytesCleaned) + " / " +
                              result.Temp.FilesCleaned + " 个文件（跳过 " + result.Temp.SkippedCount + " 项）");
            Console.WriteLine("DNS 缓存: " + (result.DnsFlushed ? "已刷新" : "刷新失败"));
            Console.WriteLine("用时 " + result.Elapsed.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture) +
                              " 秒 · 未关闭任何进程");
        }

        private static string BuildJson(BoostResult r)
        {
            StringBuilder sb = new StringBuilder(512);
            sb.Append("{\"ok\":true,\"mode\":\"safe-cli\",\"processes_closed\":0");
            sb.Append(",\"elapsed_ms\":").Append(r.Elapsed.TotalMilliseconds.ToString("0", CultureInfo.InvariantCulture));
            sb.Append(",\"memory\":{\"total_bytes\":").Append(r.Before.TotalBytes);
            sb.Append(",\"before_used_percent\":").Append(r.Before.UsedPercent);
            sb.Append(",\"after_used_percent\":").Append(r.After.UsedPercent);
            sb.Append(",\"before_available_bytes\":").Append(r.Before.AvailableBytes);
            sb.Append(",\"after_available_bytes\":").Append(r.After.AvailableBytes).Append("}");
            sb.Append(",\"trim\":{\"bytes_trimmed\":").Append(r.Trim.BytesTrimmed);
            sb.Append(",\"processes_trimmed\":").Append(r.Trim.ProcessCount);
            sb.Append(",\"processes_skipped\":").Append(r.Trim.SkippedCount).Append("}");
            sb.Append(",\"temp\":{\"bytes_cleaned\":").Append(r.Temp.BytesCleaned);
            sb.Append(",\"files_cleaned\":").Append(r.Temp.FilesCleaned);
            sb.Append(",\"directories_removed\":").Append(r.Temp.DirectoriesRemoved);
            sb.Append(",\"skipped\":").Append(r.Temp.SkippedCount).Append("}");
            sb.Append(",\"dns_flushed\":").Append(r.DnsFlushed ? "true" : "false").Append("}");
            return sb.ToString();
        }

        private static string FormatBytes(long bytes)
        {
            if (bytes < 1024) return bytes + " B";
            double value = bytes;
            string[] units = new string[] { "KB", "MB", "GB", "TB" };
            int unit = 0;
            do
            {
                value /= 1024.0;
                unit++;
            }
            while (value >= 1024.0 && unit < units.Length);
            return value.ToString("0.##", CultureInfo.InvariantCulture) + " " + units[unit - 1];
        }

        private static string EscapeJson(string value)
        {
            if (value == null) return String.Empty;
            StringBuilder sb = new StringBuilder(value.Length + 8);
            foreach (char c in value)
            {
                if (c == '"' || c == '\\') sb.Append('\\').Append(c);
                else if (c == '\n') sb.Append("\\n");
                else if (c == '\r') sb.Append("\\r");
                else if (c == '\t') sb.Append("\\t");
                else if (c < ' ' || c > 127) sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                else sb.Append(c);
            }
            return sb.ToString();
        }
    }
}
