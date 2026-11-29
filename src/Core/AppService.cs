using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace Qub
{
    /// <summary>Reads installed programs from the registry and launches their uninstallers.</summary>
    public static class AppService
    {
        const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
        const string UninstallKey32 = @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall";

        public static List<AppItem> LoadInstalled()
        {
            var list = new List<AppItem>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Read(RegistryHive.LocalMachine, UninstallKey, list, seen);
            Read(RegistryHive.LocalMachine, UninstallKey32, list, seen);
            Read(RegistryHive.CurrentUser, UninstallKey, list, seen);
            return list.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        static void Read(RegistryHive hive, string path, List<AppItem> list, HashSet<string> seen)
        {
            try
            {
                using (var root = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64))
                using (var key = root.OpenSubKey(path))
                {
                    if (key == null) return;
                    foreach (string sub in key.GetSubKeyNames())
                    {
                        try
                        {
                            using (var k = key.OpenSubKey(sub))
                            {
                                if (k == null) continue;
                                string name = Str(k, "DisplayName");
                                if (string.IsNullOrWhiteSpace(name)) continue;
                                if (Int(k, "SystemComponent") == 1) continue;
                                if (!string.IsNullOrEmpty(Str(k, "ParentKeyName"))) continue;
                                string release = Str(k, "ReleaseType") ?? "";
                                if (release.IndexOf("Update", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                    release.IndexOf("Hotfix", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                                string uninstall = Str(k, "UninstallString");
                                string quiet = Str(k, "QuietUninstallString");
                                if (string.IsNullOrWhiteSpace(uninstall) && string.IsNullOrWhiteSpace(quiet)) continue;

                                string version = Str(k, "DisplayVersion") ?? "";
                                if (!seen.Add(name.Trim() + "|" + version)) continue;

                                var app = new AppItem
                                {
                                    Name = name.Trim(),
                                    Publisher = (Str(k, "Publisher") ?? "").Trim(),
                                    Version = version.Length == 0 ? "—" : version,
                                    InstallLocation = CleanPath(Str(k, "InstallLocation")),
                                    UninstallString = uninstall,
                                    QuietUninstallString = quiet,
                                    DisplayIcon = Str(k, "DisplayIcon"),
                                    RegHive = hive == RegistryHive.LocalMachine ? "HKEY_LOCAL_MACHINE" : "HKEY_CURRENT_USER",
                                    RegKeyPath = path + "\\" + sub,
                                    SizeBytes = Math.Max(0, Int(k, "EstimatedSize")) * 1024L
                                };
                                app.InstallDate = ParseDate(Str(k, "InstallDate"));
                                list.Add(app);
                            }
                        }
                        catch (Exception ex) { Log.Write("Skip uninstall entry " + sub + ": " + ex.Message); }
                    }
                }
            }
            catch (Exception ex) { Log.Write("Read uninstall key failed: " + path + " " + ex.Message); }
        }

        public static ImageSource LoadIcon(AppItem app)
        {
            try
            {
                string path = IconPath(app);
                if (path == null) return null;
                using (var icon = System.Drawing.Icon.ExtractAssociatedIcon(path))
                {
                    if (icon == null) return null;
                    var src = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                    src.Freeze();
                    return src;
                }
            }
            catch { return null; }
        }

        static string IconPath(AppItem app)
        {
            string p = app.DisplayIcon;
            if (!string.IsNullOrWhiteSpace(p))
            {
                p = Environment.ExpandEnvironmentVariables(p.Trim());
                int comma = p.LastIndexOf(',');
                if (comma > 2) p = p.Substring(0, comma);
                p = p.Trim().Trim('"');
                if (File.Exists(p)) return p;
            }
            return null;
        }

        /// <summary>Starts the program's own uninstaller. Returns null when nothing could be started.</summary>
        public static Process StartUninstaller(AppItem app)
        {
            string cmd = !string.IsNullOrWhiteSpace(app.UninstallString) ? app.UninstallString : app.QuietUninstallString;
            if (string.IsNullOrWhiteSpace(cmd)) return null;
            cmd = Environment.ExpandEnvironmentVariables(cmd.Trim());

            string file, args;
            if (cmd.IndexOf("msiexec", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                var m = Regex.Match(cmd, @"\{[0-9A-Fa-f\-]{36}\}");
                if (m.Success) { file = "msiexec.exe"; args = "/x " + m.Value; }
                else SplitCommand(cmd, out file, out args);
            }
            else SplitCommand(cmd, out file, out args);

            ProcessStartInfo psi;
            bool isMsi = file.Equals("msiexec.exe", StringComparison.OrdinalIgnoreCase);
            if (isMsi || File.Exists(file))
            {
                psi = new ProcessStartInfo(file, args) { UseShellExecute = true };
                if (!isMsi)
                {
                    string dir = Path.GetDirectoryName(file);
                    if (!string.IsNullOrEmpty(dir)) psi.WorkingDirectory = dir;
                }
            }
            else
            {
                psi = new ProcessStartInfo("cmd.exe", "/c \"" + cmd + "\"") { UseShellExecute = false, CreateNoWindow = true };
            }
            Log.Write("Starting uninstaller for " + app.Name + ": " + psi.FileName + " " + psi.Arguments);
            return Process.Start(psi);
        }

        public static bool StillInstalled(AppItem app)
        {
            try
            {
                var hive = app.RegHive == "HKEY_CURRENT_USER" ? RegistryHive.CurrentUser : RegistryHive.LocalMachine;
                using (var root = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64))
                using (var k = root.OpenSubKey(app.RegKeyPath))
                    return k != null;
            }
            catch { return false; }
        }

        // ------------------------------------------------------------ helpers

        public static void SplitCommand(string cmd, out string file, out string args)
        {
            cmd = cmd.Trim();
            if (cmd.StartsWith("\""))
            {
                int end = cmd.IndexOf('"', 1);
                if (end > 0)
                {
                    file = cmd.Substring(1, end - 1);
                    args = cmd.Substring(end + 1).Trim();
                    return;
                }
            }
            int idx = cmd.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            if (idx > 0)
            {
                file = cmd.Substring(0, idx + 4);
                args = cmd.Substring(idx + 4).Trim();
                return;
            }
            file = cmd;
            args = "";
        }

        public static string CleanPath(string p)
        {
            if (string.IsNullOrWhiteSpace(p)) return null;
            p = Environment.ExpandEnvironmentVariables(p.Trim().Trim('"')).TrimEnd('\\', '/');
            return p.Length < 3 ? null : p;
        }

        static string Str(RegistryKey k, string name)
        {
            object v = k.GetValue(name);
            return v == null ? null : v.ToString();
        }

        static int Int(RegistryKey k, string name)
        {
            object v = k.GetValue(name);
            if (v == null) return 0;
            try { return Convert.ToInt32(v); } catch { return 0; }
        }

        static DateTime ParseDate(string s)
        {
            DateTime d;
            if (!string.IsNullOrEmpty(s) && DateTime.TryParseExact(s.Trim(), "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d))
                return d;
            return DateTime.MinValue;
        }
    }
}
