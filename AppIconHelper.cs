using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WpfApp1
{
    public static class AppIconHelper
    {
        private static readonly string IconCacheDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "CamMicIndicator",
            "icons");

        public static ImageSource? GetAppIcon(string? exePath, string? appName = null)
        {
            if (string.IsNullOrEmpty(exePath) && !string.IsNullOrEmpty(appName))
            {
                exePath = ResolveFallbackExePath(appName);
            }

            ImageSource? loaded = null;

            if (!string.IsNullOrEmpty(exePath) && File.Exists(exePath))
            {
                if (exePath.Contains(@"\WindowsApps\", StringComparison.OrdinalIgnoreCase))
                    loaded = TryGetWindowsAppsLogo(exePath);

                loaded ??= TryExtractExeIcon(exePath);
            }

            if (loaded != null && !string.IsNullOrEmpty(appName))
            {
                SaveToCache(appName, loaded);
                return loaded;
            }

            if (!string.IsNullOrEmpty(appName))
                return LoadFromCache(appName) ?? LoadEmbeddedAppIcon(appName);

            return null;
        }

        private static ImageSource? TryExtractExeIcon(string exePath)
        {
            try
            {
                using var icon = System.Drawing.Icon.ExtractAssociatedIcon(exePath);
                if (icon == null)
                    return null;

                var src = Imaging.CreateBitmapSourceFromHIcon(
                    icon.Handle,
                    Int32Rect.Empty,
                    BitmapSizeOptions.FromEmptyOptions());
                src.Freeze();
                return src;
            }
            catch
            {
                return null;
            }
        }

        private static void SaveToCache(string appName, ImageSource image)
        {
            try
            {
                if (image is not BitmapSource bmp)
                    return;

                Directory.CreateDirectory(IconCacheDir);
                string path = Path.Combine(IconCacheDir, $"{SanitizeFileName(appName)}.png");
                if (File.Exists(path))
                    return;

                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bmp));
                using var fs = File.Create(path);
                encoder.Save(fs);
            }
            catch
            {
                // Ignore cache write errors
            }
        }

        private static ImageSource? LoadFromCache(string appName)
        {
            try
            {
                string path = Path.Combine(IconCacheDir, $"{SanitizeFileName(appName)}.png");
                if (!File.Exists(path))
                    return null;

                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.UriSource = new Uri(path, UriKind.Absolute);
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.EndInit();
                bmp.Freeze();
                return bmp;
            }
            catch
            {
                return null;
            }
        }

        private static ImageSource? LoadEmbeddedAppIcon(string appName)
        {
            if (!appName.Equals("WhatsApp", StringComparison.OrdinalIgnoreCase))
                return null;

            try
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.UriSource = new Uri("pack://application:,,,/Resources/whatsapp.png", UriKind.Absolute);
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.EndInit();
                bmp.Freeze();
                return bmp;
            }
            catch
            {
                return null;
            }
        }

        private static string SanitizeFileName(string name)
        {
            foreach (char c in Path.GetInvalidFileNameChars())
                name = name.Replace(c, '_');
            return name;
        }

        private static ImageSource? TryGetWindowsAppsLogo(string exePath)
        {
            try
            {
                string? dir = Path.GetDirectoryName(exePath);
                for (int depth = 0; depth < 3 && !string.IsNullOrEmpty(dir); depth++)
                {
                    string assetsDir = Path.Combine(dir, "Assets");
                    if (!Directory.Exists(assetsDir))
                        assetsDir = Path.Combine(dir, "Images");

                    if (Directory.Exists(assetsDir))
                    {
                        var pngs = Directory.GetFiles(assetsDir, "*.png", SearchOption.AllDirectories);
                        var best = pngs
                            .Where(p => !p.Contains("contrast", StringComparison.OrdinalIgnoreCase))
                            .OrderByDescending(p => p.Contains("targetsize-48", StringComparison.OrdinalIgnoreCase)
                                                 || p.Contains("targetsize-64", StringComparison.OrdinalIgnoreCase)
                                                 || p.Contains("scale-200", StringComparison.OrdinalIgnoreCase))
                            .ThenByDescending(p => p.Contains("Square44x44", StringComparison.OrdinalIgnoreCase)
                                                || p.Contains("AppList", StringComparison.OrdinalIgnoreCase)
                                                || p.Contains("StoreLogo", StringComparison.OrdinalIgnoreCase))
                            .ThenBy(p => p.Contains("targetsize-16", StringComparison.OrdinalIgnoreCase)
                                      || p.Contains("targetsize-20", StringComparison.OrdinalIgnoreCase))
                            .FirstOrDefault();

                        if (!string.IsNullOrEmpty(best))
                        {
                            var bmp = new BitmapImage();
                            bmp.BeginInit();
                            bmp.UriSource = new Uri(best, UriKind.Absolute);
                            bmp.CacheOption = BitmapCacheOption.OnLoad;
                            bmp.DecodePixelWidth = 32;
                            bmp.EndInit();
                            bmp.Freeze();
                            return bmp;
                        }
                    }

                    dir = Path.GetDirectoryName(dir);
                }
            }
            catch
            {
                // Fallback to ExtractAssociatedIcon
            }

            return null;
        }

        private static string? ResolveFallbackExePath(string appName)
        {
            string procLookup = appName.Equals("WhatsApp", StringComparison.OrdinalIgnoreCase)
                ? "WhatsApp.Root"
                : appName.Equals("Teams", StringComparison.OrdinalIgnoreCase)
                    ? "ms-teams"
                    : appName;

            try
            {
                var path = Process.GetProcessesByName(procLookup).FirstOrDefault()?.MainModule?.FileName;
                if (!string.IsNullOrEmpty(path))
                    return path;
            }
            catch
            {
                // Ignore access denied
            }

            if (appName.Equals("chrome", StringComparison.OrdinalIgnoreCase))
            {
                string[] chromePaths =
                {
                    @"C:\Program Files\Google\Chrome\Application\chrome.exe",
                    @"C:\Program Files (x86)\Google\Chrome\Application\chrome.exe"
                };
                return chromePaths.FirstOrDefault(File.Exists);
            }

            if (appName.Equals("msedge", StringComparison.OrdinalIgnoreCase))
            {
                string[] edgePaths =
                {
                    @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe",
                    @"C:\Program Files\Microsoft\Edge\Application\msedge.exe"
                };
                return edgePaths.FirstOrDefault(File.Exists);
            }

            if (appName.Equals("WhatsApp", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    using var packagesKey = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                        @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages");
                    if (packagesKey != null)
                    {
                        foreach (var subName in packagesKey.GetSubKeyNames())
                        {
                            if (subName.Contains("WhatsAppDesktop", StringComparison.OrdinalIgnoreCase))
                            {
                                using var sub = packagesKey.OpenSubKey(subName);
                                if (sub?.GetValue("PackageRootFolder") is string root && Directory.Exists(root))
                                {
                                    var exe = Path.Combine(root, "WhatsApp.Root.exe");
                                    if (File.Exists(exe))
                                        return exe;
                                }
                            }
                        }
                    }
                }
                catch
                {
                    // Ignore registry errors
                }
            }

            return null;
        }
    }
}
