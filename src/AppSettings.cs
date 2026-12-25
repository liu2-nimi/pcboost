using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace PCBoost
{
    public sealed class AppSettings
    {
        public List<string> ExcludedProcesses { get; private set; }
        public int PeriodicMinutes { get; set; }

        public AppSettings()
        {
            ExcludedProcesses = new List<string>();
            PeriodicMinutes = 0;
        }

        public static string SettingsDirectory
        {
            get
            {
                string root = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                if (String.IsNullOrEmpty(root)) root = Path.GetTempPath();
                return Path.Combine(root, "PCBoost");
            }
        }

        public static string SettingsPath
        {
            get { return Path.Combine(SettingsDirectory, "settings.ini"); }
        }

        public static List<string> ParseExclusions(string text)
        {
            List<string> names = new List<string>();
            if (String.IsNullOrEmpty(text)) return names;
            string[] parts = text.Split(new char[] { '\r', '\n', ',', ';', '，', '；', '、' },
                StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length && names.Count < 100; i++)
            {
                string value = parts[i] == null ? String.Empty : parts[i].Trim().Trim('"', '\'').Trim();
                if (value.Length == 0) continue;
                if (value.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    value = value.Substring(0, value.Length - 4);
                value = value.Trim().ToLowerInvariant();
                if (value.Length == 0 || value.Length > 80) continue;
                bool bad = false;
                for (int c = 0; c < value.Length; c++)
                {
                    char ch = value[c];
                    if (ch < 32 || ch == '\\' || ch == '/' || ch == ':' || ch == '*' || ch == '?' ||
                        ch == '<' || ch == '>' || ch == '|' || ch == '"')
                    {
                        bad = true;
                        break;
                    }
                }
                if (bad) continue;
                bool exists = false;
                for (int j = 0; j < names.Count; j++)
                {
                    if (String.Equals(names[j], value, StringComparison.OrdinalIgnoreCase)) { exists = true; break; }
                }
                if (!exists) names.Add(value);
            }
            return names;
        }

        public static string FormatExclusions(IEnumerable<string> names)
        {
            if (names == null) return String.Empty;
            List<string> clean = new List<string>();
            foreach (string raw in names)
            {
                List<string> one = ParseExclusions(raw);
                for (int i = 0; i < one.Count; i++)
                {
                    if (!clean.Contains(one[i])) clean.Add(one[i]);
                }
            }
            return String.Join(Environment.NewLine, clean.ToArray());
        }

        public static AppSettings Load()
        {
            return LoadFrom(SettingsPath);
        }

        public static AppSettings LoadFrom(string path)
        {
            AppSettings settings = new AppSettings();
            try
            {
                if (!File.Exists(path)) return settings;
                string[] lines = File.ReadAllLines(path, Encoding.UTF8);
                List<string> excluded = new List<string>();
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i].Trim();
                    if (line.Length == 0 || line.StartsWith("#") || line.StartsWith(";")) continue;
                    int split = line.IndexOf('=');
                    if (split <= 0) continue;
                    string key = line.Substring(0, split).Trim().ToLowerInvariant();
                    string value = line.Substring(split + 1).Trim();
                    if (key == "excluded")
                    {
                        List<string> one = ParseExclusions(value);
                        for (int j = 0; j < one.Count; j++)
                        {
                            if (!excluded.Contains(one[j])) excluded.Add(one[j]);
                        }
                    }
                    else if (key == "periodic_minutes")
                    {
                        int minutes;
                        if (Int32.TryParse(value, out minutes) && minutes >= 0 && minutes <= 1440)
                            settings.PeriodicMinutes = minutes;
                    }
                }
                settings.ExcludedProcesses = excluded;
            }
            catch { }
            return settings;
        }

        public void Save()
        {
            SaveTo(SettingsPath);
        }

        public void SaveTo(string path)
        {
            string dir = Path.GetDirectoryName(path);
            if (!String.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            List<string> lines = new List<string>();
            lines.Add("# PCBoost settings v1");
            lines.Add("periodic_minutes=" + Math.Max(0, Math.Min(1440, PeriodicMinutes)));
            for (int i = 0; i < ExcludedProcesses.Count; i++)
                lines.Add("excluded=" + ExcludedProcesses[i]);
            File.WriteAllLines(path, lines.ToArray(), new UTF8Encoding(false));
        }
    }
}
