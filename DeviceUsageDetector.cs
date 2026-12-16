using System;
using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace WpfApp1
{
    public static class DeviceUsageDetector
    {
        private const string ConsentStoreBase = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore";

        public static (bool InUse, string? ExePath) GetWebcamUsage()
        {
            return GetCapabilityUsage("webcam");
        }

        public static (bool InUse, string? ExePath) GetMicUsage()
        {
            return WasapiMicDetector.GetMicrophoneUsage();
        }

        private static (bool InUse, string? ExePath) GetCapabilityUsage(string capability)
        {
            var hkcu = GetCapabilityUsage(Registry.CurrentUser, capability);
            if (hkcu.InUse)
                return hkcu;

            return GetCapabilityUsage(Registry.LocalMachine, capability);
        }

        private static (bool InUse, string? ExePath) GetCapabilityUsage(RegistryKey root, string capability)
        {
            try
            {
                using var baseKey = root.OpenSubKey($@"{ConsentStoreBase}\{capability}");
                if (baseKey == null)
                    return (false, null);

                return CheckSubKeys(baseKey, isNonPackaged: false);
            }
            catch
            {
                // Ignore registry access errors
            }

            return (false, null);
        }

        private static (bool InUse, string? ExePath) CheckSubKeys(RegistryKey parentKey, bool isNonPackaged)
        {
            foreach (var subKeyName in parentKey.GetSubKeyNames())
            {
                bool childIsNonPackaged = isNonPackaged || subKeyName.Equals("NonPackaged", StringComparison.OrdinalIgnoreCase);

                try
                {
                    using var subKey = parentKey.OpenSubKey(subKeyName);
                    if (subKey == null)
                        continue;

                    var startObj = subKey.GetValue("LastUsedTimeStart");
                    var stopObj = subKey.GetValue("LastUsedTimeStop");

                    if (startObj is long start && stopObj is long stop && start > 0 && stop == 0)
                    {
                        string? exePath = null;
                        if (childIsNonPackaged)
                        {
                            exePath = subKeyName.Replace('#', '\\');
                            string procName = Path.GetFileNameWithoutExtension(exePath);
                            if (!string.IsNullOrEmpty(procName) && Process.GetProcessesByName(procName).Length == 0)
                                continue;
                        }
                        else
                        {
                            exePath = ResolvePackagedAppExe(subKeyName);
                        }

                        return (true, exePath);
                    }

                    var nested = CheckSubKeys(subKey, childIsNonPackaged);
                    if (nested.InUse)
                        return nested;
                }
                catch
                {
                    // Ignore individual key errors
                }
            }

            return (false, null);
        }

        private static string? ResolvePackagedAppExe(string packageFamilyName)
        {
            try
            {
                string prefix = packageFamilyName.Split('_')[0];
                string normalizedPrefix = prefix.Replace("-", "").Replace(".", "");

                foreach (var proc in Process.GetProcesses())
                {
                    try
                    {
                        string normalizedProc = proc.ProcessName.Replace("-", "").Replace(".", "");
                        if (normalizedProc.Contains(normalizedPrefix, StringComparison.OrdinalIgnoreCase)
                            || normalizedPrefix.Contains(normalizedProc, StringComparison.OrdinalIgnoreCase))
                        {
                            string? path = proc.MainModule?.FileName;
                            if (!string.IsNullOrEmpty(path))
                                return path;
                        }
                    }
                    catch
                    {
                        // Ignore access denied on system processes
                    }
                    finally
                    {
                        proc.Dispose();
                    }
                }
            }
            catch
            {
                // Ignore enumeration errors
            }

            return null;
        }
    }
}

