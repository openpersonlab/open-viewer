using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Microsoft.Win32;

namespace OpenViewer
{
    public enum ThemeMode
    {
        Dark = 0,
        Light = 1,
        System = 2
    }

    public enum WheelMode
    {
        Zoom = 0,
        Navigate = 1
    }

    public enum BatchResizeMode
    {
        Original = 0,
        MaxLongEdge = 1,
        Percent = 2
    }

    public sealed class AppSettings
    {
        public ThemeMode Theme { get; set; }
        public WheelMode WheelBehavior { get; set; }
        public bool EscClosesWindow { get; set; }
        public bool ShowInfoOverlay { get; set; }
        public bool ShowFilmstrip { get; set; }

        // 일괄 변환 최근 설정
        public BatchResizeMode BatchResize { get; set; }
        public int BatchMaxLongEdge { get; set; }
        public int BatchPercent { get; set; }
        public bool BatchNoUpscale { get; set; }
        public string BatchFormat { get; set; }
        public int BatchJpegQuality { get; set; }
        public bool BatchRenameEnabled { get; set; }
        public string BatchRenamePrefix { get; set; }
        public int BatchRenameStartNumber { get; set; }
        public bool BatchStripExif { get; set; }
        public string BatchSubfolderName { get; set; }

        public AppSettings()
        {
            Theme = ThemeMode.Light;
            WheelBehavior = WheelMode.Zoom;
            EscClosesWindow = false;
            ShowInfoOverlay = false;
            ShowFilmstrip = false;

            BatchResize = BatchResizeMode.MaxLongEdge;
            BatchMaxLongEdge = 1920;
            BatchPercent = 50;
            BatchNoUpscale = true;
            BatchFormat = "JPG";
            BatchJpegQuality = 85;
            BatchRenameEnabled = false;
            BatchRenamePrefix = "사진_";
            BatchRenameStartNumber = 1;
            BatchStripExif = true;
            BatchSubfolderName = "변환결과";
        }

        public static string GetDefaultIniPath()
        {
            try
            {
                string exeDir = AppDomain.CurrentDomain.BaseDirectory;
                string portablePath = Path.Combine(exeDir, "OpenViewer.ini");
                if (File.Exists(portablePath))
                {
                    return portablePath;
                }
                string probe = Path.Combine(exeDir, ".ov_write_probe");
                using (FileStream fs = File.Create(probe))
                {
                }
                File.Delete(probe);
                return portablePath;
            }
            catch
            {
                string appData = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "OpenViewer");
                return Path.Combine(appData, "OpenViewer.ini");
            }
        }

        public static bool IsWindowsDarkTheme()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", false))
                {
                    if (key != null)
                    {
                        object val = key.GetValue("AppsUseLightTheme");
                        if (val is int)
                        {
                            return ((int)val) == 0;
                        }
                    }
                }
            }
            catch
            {
            }
            return true;
        }

        public bool ResolveIsDark()
        {
            if (Theme == ThemeMode.Dark) return true;
            if (Theme == ThemeMode.Light) return false;
            return IsWindowsDarkTheme();
        }

        public static AppSettings Load(string iniPath)
        {
            AppSettings s = new AppSettings();
            if (string.IsNullOrEmpty(iniPath) || !File.Exists(iniPath))
            {
                return s;
            }

            try
            {
                Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                string[] lines = File.ReadAllLines(iniPath, Encoding.UTF8);
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i].Trim();
                    if (line.Length == 0 || line.StartsWith(";") || line.StartsWith("#") || line.StartsWith("["))
                        continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = line.Substring(0, eq).Trim();
                    string v = line.Substring(eq + 1).Trim();
                    map[k] = v;
                }

                s.Theme = ParseEnum<ThemeMode>(map, "Theme", ThemeMode.Light);
                s.WheelBehavior = ParseEnum<WheelMode>(map, "WheelBehavior", WheelMode.Zoom);
                s.EscClosesWindow = ParseBool(map, "EscClosesWindow", false);
                s.ShowInfoOverlay = ParseBool(map, "ShowInfoOverlay", false);
                s.ShowFilmstrip = ParseBool(map, "ShowFilmstrip", false);

                s.BatchResize = ParseEnum<BatchResizeMode>(map, "BatchResize", BatchResizeMode.MaxLongEdge);
                s.BatchMaxLongEdge = Clamp(ParseInt(map, "BatchMaxLongEdge", 1920), 64, 20000);
                s.BatchPercent = Clamp(ParseInt(map, "BatchPercent", 50), 5, 400);
                s.BatchNoUpscale = ParseBool(map, "BatchNoUpscale", true);
                s.BatchFormat = NormalizeBatchFormat(GetString(map, "BatchFormat", "JPG"));
                s.BatchJpegQuality = Clamp(ParseInt(map, "BatchJpegQuality", 85), 50, 98);
                s.BatchRenameEnabled = ParseBool(map, "BatchRenameEnabled", false);
                s.BatchRenamePrefix = GetString(map, "BatchRenamePrefix", "사진_");
                s.BatchRenameStartNumber = Clamp(ParseInt(map, "BatchRenameStartNumber", 1), 0, 999999);
                s.BatchStripExif = ParseBool(map, "BatchStripExif", true);
                string sub = GetString(map, "BatchSubfolderName", "변환결과");
                s.BatchSubfolderName = string.IsNullOrWhiteSpace(sub) ? "변환결과" : sub;
            }
            catch
            {
            }
            return s;
        }

        public void Save(string iniPath)
        {
            if (string.IsNullOrEmpty(iniPath)) return;
            try
            {
                string dir = Path.GetDirectoryName(iniPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                StringBuilder sb = new StringBuilder();
                sb.AppendLine("[General]");
                sb.AppendLine("Theme=" + Theme.ToString());
                sb.AppendLine("WheelBehavior=" + WheelBehavior.ToString());
                sb.AppendLine("EscClosesWindow=" + (EscClosesWindow ? "1" : "0"));
                sb.AppendLine("ShowInfoOverlay=" + (ShowInfoOverlay ? "1" : "0"));
                sb.AppendLine("ShowFilmstrip=" + (ShowFilmstrip ? "1" : "0"));
                sb.AppendLine();
                sb.AppendLine("[Batch]");
                sb.AppendLine("BatchResize=" + BatchResize.ToString());
                sb.AppendLine("BatchMaxLongEdge=" + BatchMaxLongEdge.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("BatchPercent=" + BatchPercent.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("BatchNoUpscale=" + (BatchNoUpscale ? "1" : "0"));
                sb.AppendLine("BatchFormat=" + NormalizeBatchFormat(BatchFormat));
                sb.AppendLine("BatchJpegQuality=" + BatchJpegQuality.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("BatchRenameEnabled=" + (BatchRenameEnabled ? "1" : "0"));
                sb.AppendLine("BatchRenamePrefix=" + (BatchRenamePrefix ?? string.Empty));
                sb.AppendLine("BatchRenameStartNumber=" + BatchRenameStartNumber.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("BatchStripExif=" + (BatchStripExif ? "1" : "0"));
                sb.AppendLine("BatchSubfolderName=" + (string.IsNullOrWhiteSpace(BatchSubfolderName) ? "변환결과" : BatchSubfolderName));

                File.WriteAllText(iniPath, sb.ToString(), new UTF8Encoding(false));
            }
            catch
            {
            }
        }

        private static string GetString(Dictionary<string, string> map, string key, string fallback)
        {
            string val;
            return map.TryGetValue(key, out val) ? val : fallback;
        }

        private static bool ParseBool(Dictionary<string, string> map, string key, bool fallback)
        {
            string val;
            if (!map.TryGetValue(key, out val)) return fallback;
            if (val == "1" || string.Equals(val, "true", StringComparison.OrdinalIgnoreCase)) return true;
            if (val == "0" || string.Equals(val, "false", StringComparison.OrdinalIgnoreCase)) return false;
            return fallback;
        }

        private static int ParseInt(Dictionary<string, string> map, string key, int fallback)
        {
            string val;
            int n;
            if (map.TryGetValue(key, out val) && int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out n))
                return n;
            return fallback;
        }

        private static T ParseEnum<T>(Dictionary<string, string> map, string key, T fallback) where T : struct
        {
            string val;
            T parsed;
            if (map.TryGetValue(key, out val) && Enum.TryParse<T>(val, true, out parsed))
                return parsed;
            return fallback;
        }

        private static int Clamp(int value, int min, int max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }

        private static string NormalizeBatchFormat(string fmt)
        {
            if (string.Equals(fmt, "PNG", StringComparison.OrdinalIgnoreCase)) return "PNG";
            if (string.Equals(fmt, "BMP", StringComparison.OrdinalIgnoreCase)) return "BMP";
            return "JPG";
        }
    }
}
