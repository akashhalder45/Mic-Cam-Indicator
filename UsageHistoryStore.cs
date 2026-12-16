using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace WpfApp1
{
    public class AppUsageEntry
    {
        public string AppName { get; set; } = "Unknown";
        public string? ExePath { get; set; }
        public double CameraSeconds { get; set; }
        public double MicSeconds { get; set; }
        public double TotalSeconds => CameraSeconds + MicSeconds;
    }

    public class DayUsageData
    {
        public Dictionary<string, AppUsageEntry> Apps { get; set; } = new(StringComparer.OrdinalIgnoreCase);

        public double TotalSeconds => Apps.Values.Sum(a => Math.Max(a.CameraSeconds, a.MicSeconds));
        public int AppCount => Apps.Count;
    }

    public static class UsageHistoryStore
    {
        private static readonly string HistoryPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "CamMicIndicator",
            "history.json");

        private static Dictionary<string, DayUsageData> _days = new();
        private static bool _dirty;

        public static void ClearAll()
        {
            _days.Clear();
            _dirty = false;
            try
            {
                if (File.Exists(HistoryPath))
                    File.Delete(HistoryPath);
            }
            catch
            {
                // Ignore delete errors
            }
        }

        public static void Load()
        {
            try
            {
                if (File.Exists(HistoryPath))
                {
                    var json = File.ReadAllText(HistoryPath);
                    _days = JsonSerializer.Deserialize<Dictionary<string, DayUsageData>>(json)
                            ?? new Dictionary<string, DayUsageData>();
                    PruneOldRecords();
                }
            }
            catch
            {
                _days = new Dictionary<string, DayUsageData>();
            }
        }

        public static void RecordTick(DateTime date, string? exePath, bool camActive, bool micActive, double seconds)
        {
            if (!camActive && !micActive)
                return;

            string key = date.ToString("yyyy-MM-dd");
            if (!_days.TryGetValue(key, out var day))
            {
                day = new DayUsageData();
                _days[key] = day;
            }

            string appName = !string.IsNullOrEmpty(exePath)
                ? FormatAppName(Path.GetFileNameWithoutExtension(exePath))
                : "System / App";

            if (!day.Apps.TryGetValue(appName, out var entry))
            {
                entry = new AppUsageEntry { AppName = appName, ExePath = exePath };
                day.Apps[appName] = entry;
            }
            else if (string.IsNullOrEmpty(entry.ExePath) && !string.IsNullOrEmpty(exePath))
            {
                entry.ExePath = exePath;
            }

            if (camActive)
                entry.CameraSeconds += seconds;
            if (micActive)
                entry.MicSeconds += seconds;

            _dirty = true;
        }

        public static void SaveIfDirty()
        {
            if (!_dirty)
                return;

            try
            {
                PruneOldRecords();

                var dir = Path.GetDirectoryName(HistoryPath);
                if (!string.IsNullOrEmpty(dir))
                    Directory.CreateDirectory(dir);

                var json = JsonSerializer.Serialize(_days);
                File.WriteAllText(HistoryPath, json);
                _dirty = false;
            }
            catch
            {
                // Ignore save errors
            }
        }

        private static void PruneOldRecords()
        {
            var cutoff = DateTime.Today.AddDays(-365);
            var expiredKeys = _days.Keys
                .Where(k => DateTime.TryParse(k, out var d) && d < cutoff)
                .ToList();

            foreach (var key in expiredKeys)
                _days.Remove(key);
        }

        public static DayUsageData? GetDay(DateTime date)
        {
            string key = date.ToString("yyyy-MM-dd");
            return _days.TryGetValue(key, out var day) ? day : null;
        }

        public static string FormatAppName(string rawName)
        {
            if (rawName.Equals("WhatsApp.Root", StringComparison.OrdinalIgnoreCase))
                return "WhatsApp";
            if (rawName.Equals("ms-teams", StringComparison.OrdinalIgnoreCase))
                return "Teams";
            return rawName;
        }

        public static string FormatDuration(double totalSeconds)
        {
            if (totalSeconds < 60)
                return $"{(int)totalSeconds}s";
            if (totalSeconds < 3600)
                return $"{(int)(totalSeconds / 60)}m";
            return $"{totalSeconds / 3600.0:0.1}h";
        }
    }
}

