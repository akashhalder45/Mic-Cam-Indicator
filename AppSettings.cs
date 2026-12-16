using System;
using System.IO;
using System.Text.Json;

namespace WpfApp1
{
    public enum IndicatorColor
    {
        Red,
        Green,
        Blue,
        Yellow,
        RGB
    }

    public enum IndicatorShape
    {
        Circle,
        Square,
        Triangle
    }

    public class AppSettings
    {
        public IndicatorColor WebcamColor { get; set; } = IndicatorColor.Green;
        public IndicatorShape Shape { get; set; } = IndicatorShape.Circle;
        public bool ShowDynamicIsland { get; set; } = true;

        private static readonly string SettingsPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "CamMicIndicator",
            "settings.json");

        public static AppSettings Load()
        {
            try
            {
                if (File.Exists(SettingsPath))
                {
                    var json = File.ReadAllText(SettingsPath);
                    return JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();
                }
            }
            catch
            {
                // Fallback to defaults
            }

            return new AppSettings();
        }

        public void Save()
        {
            try
            {
                var dir = Path.GetDirectoryName(SettingsPath);
                if (!string.IsNullOrEmpty(dir))
                    Directory.CreateDirectory(dir);

                var json = JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(SettingsPath, json);
            }
            catch
            {
                // Ignore save errors
            }
        }
    }
}

