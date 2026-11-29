using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Qub
{
    /// <summary>
    /// Finds and removes what a program leaves behind after its uninstaller has run.
    ///
    /// Safety rules:
    ///  * Matching uses whole, normalised names. A folder must be named after the program,
    ///    not just contain a word from it.
    ///  * Generic and vendor names (Microsoft, Common Files, Intel, ...) never match by themselves.
    ///  * Publisher folders are only proposed when the program was their only content (deep mode).
    ///  * System folders, drive roots and profile roots are never proposed.
    ///  * Symbolic links and junctions are removed as links. Their targets are never followed.
    ///  * Files go to the Recycle Bin by default. Registry keys are exported to .reg first.
    /// </summary>
    public static class LeftoverService
    {
        static readonly HashSet<string> Protected = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "microsoft", "microsoftcorporation", "windows", "windowsapps", "commonfiles", "programs", "program", "programfiles",
            "programdata", "appdata", "local", "roaming", "locallow", "temp", "tmp", "packages", "system", "system32", "syswow64",
            "users", "default", "public", "desktop", "documents", "downloads", "startmenu", "classes", "policies", "wow6432node",
            "registeredapplications", "clients", "odbc", "intel", "intelcorporation", "nvidia", "nvidiacorporation", "amd",
            "advancedmicrodevicesinc", "realtek", "google", "googlellc", "adobe", "apple", "appleinc", "oracle", "java", "mozilla",
            "app", "apps", "application", "applications", "bin", "data", "update", "updater", "updates", "setup", "installer", "install",
            "launcher", "tools", "tool", "common", "shared", "files", "software", "service", "services", "x64", "x86", "client",
            "helper", "runtime", "redistributable", "framework", "sdk", "driver", "drivers", "cache", "logs", "log", "config", "settings",
            "uninstall", "unins000", "uninst", "icon", "icons", "main", "core", "plugins", "user", "crashreports", "crashpad"
        };

        class Ctx
        {
            public AppItem App;
            public bool Deep;
            public HashSet<string> Product = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public HashSet<string> Publisher = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public string InstallDir;
            public string ExePath;
            public List<LeftoverItem> Items = new List<LeftoverItem>();
            public HashSet<string> Seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public HashSet<string> NeverTouch = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }

        // ================================================================ SCAN

        public static List<LeftoverItem> Scan(AppItem app, bool deep)
        {
            var c = new Ctx { App = app, Deep = deep };
            BuildTokens(c);
            BuildNeverTouch(c);

            if (c.InstallDir != null && IsDeletableFolder(c, c.InstallDir, true))
                AddFolder(c, c.InstallDir, true);

            ScanFolders(c);
            ScanStartMenuAndDesktop(c);
            ScanRegistry(c);
            if (AppService.StillInstalled(app))
                AddRegistry(c, app.RegFullPath, true);

            if (deep)
            {
                ScanServices(c);
                ScanTasks(c);
            }

            // Never propose a folder that still contains another installed program.
            var others = new List<string>();
            try
            {
                foreach (var other in AppService.LoadInstalled())
                {
                    if (string.Equals(other.RegFullPath, app.RegFullPath, StringComparison.OrdinalIgnoreCase)) continue;
                    string loc = AppService.CleanPath(other.InstallLocation);
                    if (loc != null) others.Add(loc.TrimEnd('\\') + "\\");
                }
            }
            catch { }
            c.Items.RemoveAll(i => i.Kind == LeftoverKind.Folder &&
                others.Any(o => o.StartsWith(i.Path.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)));

            // Drop entries nested inside another proposed folder.
            var folders = c.Items.Where(i => i.Kind == LeftoverKind.Folder).Select(i => i.Path.TrimEnd('\\') + "\\").ToList();
            var result = c.Items.Where(i =>
                !(i.Kind == LeftoverKind.Folder || i.Kind == LeftoverKind.File || i.Kind == LeftoverKind.Shortcut) ||
                !folders.Any(f => i.Path.StartsWith(f, StringComparison.OrdinalIgnoreCase))).ToList();

            foreach (var i in result)
            {
                if (i.Kind == LeftoverKind.Folder) i.SizeBytes = FolderSize(i.Path);
                else if (i.Kind == LeftoverKind.File || i.Kind == LeftoverKind.Shortcut)
                {
                    try { i.SizeBytes = new FileInfo(i.Path).Length; } catch { }
                }
                i.IsSelected = i.Safe;
            }
            return result.OrderBy(i => (int)i.Kind).ThenBy(i => i.Path).ToList();
        }

        static void BuildTokens(Ctx c)
        {
            var app = c.App;
            string cleanName = CleanName(app.Name);
            string cleanPub = CleanPublisher(app.Publisher ?? "");

            AddToken(c.Product, cleanName);
            if (cleanPub.Length > 0 && cleanName.StartsWith(cleanPub + " ", StringComparison.OrdinalIgnoreCase))
                AddToken(c.Product, cleanName.Substring(cleanPub.Length + 1));

            AddToken(c.Publisher, app.Publisher ?? "");
            AddToken(c.Publisher, cleanPub);

            c.InstallDir = AppService.CleanPath(app.InstallLocation);
            if (c.InstallDir != null && !Directory.Exists(c.InstallDir)) c.InstallDir = null;

            // Infer the install folder from the uninstaller / icon path when it carries the program's name.
            if (c.InstallDir == null)
            {
                foreach (var candidate in new[] { ExeFrom(app.UninstallString), ExeFrom(app.DisplayIcon) })
                {
                    if (candidate == null) continue;
                    string dir = Path.GetDirectoryName(candidate);
                    if (dir != null && Directory.Exists(dir) && c.Product.Contains(Norm(Path.GetFileName(dir))))
                    {
                        c.InstallDir = dir;
                        break;
                    }
                }
            }
            if (c.InstallDir != null)
            {
                // An install folder named after a vendor (e.g. "...\NVIDIA Corporation") is a shared
                // container, never a leftover of this one program.
                string dn = Norm(Path.GetFileName(c.InstallDir));
                if (Protected.Contains(dn) || c.Publisher.Contains(dn) || dn.Length < 3) c.InstallDir = null;
                else AddToken(c.Product, Path.GetFileName(c.InstallDir));
            }

            string icon = ExeFrom(app.DisplayIcon);
            if (icon != null && icon.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                c.ExePath = icon;
                if (c.Deep) AddToken(c.Product, Path.GetFileNameWithoutExtension(icon));
            }

            // A publisher token identical to the product (e.g. "Spotify") is treated as product only.
            foreach (var p in c.Product) c.Publisher.Remove(p);
        }

        static void BuildNeverTouch(Ctx c)
        {
            var sf = new[]
            {
                Environment.SpecialFolder.Windows, Environment.SpecialFolder.System, Environment.SpecialFolder.SystemX86,
                Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86,
                Environment.SpecialFolder.CommonProgramFiles, Environment.SpecialFolder.CommonProgramFilesX86,
                Environment.SpecialFolder.CommonApplicationData, Environment.SpecialFolder.ApplicationData,
                Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.UserProfile,
                Environment.SpecialFolder.Desktop, Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.MyDocuments,
                Environment.SpecialFolder.CommonDesktopDirectory, Environment.SpecialFolder.CommonDocuments,
                Environment.SpecialFolder.StartMenu, Environment.SpecialFolder.Programs, Environment.SpecialFolder.CommonStartMenu,
                Environment.SpecialFolder.CommonPrograms, Environment.SpecialFolder.Startup, Environment.SpecialFolder.CommonStartup,
                Environment.SpecialFolder.MyPictures, Environment.SpecialFolder.MyMusic, Environment.SpecialFolder.MyVideos,
                Environment.SpecialFolder.Fonts, Environment.SpecialFolder.Templates
            };
            foreach (var f in sf)
            {
                string p = Environment.GetFolderPath(f);
                if (!string.IsNullOrEmpty(p)) c.NeverTouch.Add(p.TrimEnd('\\'));
            }
            string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            c.NeverTouch.Add(Path.Combine(profile, @"AppData\LocalLow"));
            c.NeverTouch.Add(Path.Combine(profile, "AppData"));
            c.NeverTouch.Add(Path.Combine(profile, "Downloads"));
            c.NeverTouch.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs"));
            c.NeverTouch.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp"));
            c.NeverTouch.Add(Path.GetTempPath().TrimEnd('\\'));
            string usersRoot = Path.GetDirectoryName(profile);
            if (usersRoot != null) c.NeverTouch.Add(usersRoot);
        }

        static bool IsDeletableFolder(Ctx c, string path, bool allowShallow)
        {
            try
            {
                string full = Path.GetFullPath(path).TrimEnd('\\');
                if (c.NeverTouch.Contains(full)) return false;
                string root = Path.GetPathRoot(full);
                if (string.IsNullOrEmpty(root) || full.Length <= root.TrimEnd('\\').Length) return false;
                string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows).TrimEnd('\\') + "\\";
                if ((full + "\\").StartsWith(windows, StringComparison.OrdinalIgnoreCase)) return false;
                int depth = full.Substring(root.Length).Split(new[] { '\\' }, StringSplitOptions.RemoveEmptyEntries).Length;
                if (depth < 2)
                {
                    // e.g. C:\SomeApp. Only allowed when the folder is literally named after the program.
                    if (!allowShallow || !c.Product.Contains(Norm(Path.GetFileName(full)))) return false;
                }
                // Never propose a parent of a protected location.
                foreach (var n in c.NeverTouch)
                    if ((n + "\\").StartsWith(full + "\\", StringComparison.OrdinalIgnoreCase)) return false;
                return true;
            }
            catch { return false; }
        }

        static void ScanFolders(Ctx c)
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var roots = new List<string>
            {
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFilesX86),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                local,
                Path.Combine(local, "Programs"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), @"AppData\LocalLow")
            };
            if (c.Deep) roots.Add(Path.GetTempPath());

            foreach (var root in roots.Where(r => !string.IsNullOrEmpty(r)).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                string[] dirs;
                try { dirs = Directory.GetDirectories(root); } catch { continue; }
                foreach (var dir in dirs)
                {
                    string n = Norm(Path.GetFileName(dir));
                    if (c.Product.Contains(n))
                    {
                        if (IsDeletableFolder(c, dir, false)) AddFolder(c, dir, true);
                    }
                    else if (c.Publisher.Contains(n))
                    {
                        ScanPublisherFolder(c, dir);
                    }
                    else if (c.Deep && StartsWithProduct(c, n))
                    {
                        if (IsDeletableFolder(c, dir, false)) AddFolder(c, dir, false);
                    }
                }
            }
        }

        static void ScanPublisherFolder(Ctx c, string pubDir)
        {
            string[] subs;
            try { subs = Directory.GetDirectories(pubDir); } catch { return; }
            int matched = 0;
            foreach (var sub in subs)
            {
                string n = Norm(Path.GetFileName(sub));
                bool exact = c.Product.Contains(n);
                if (exact || (c.Deep && StartsWithProduct(c, n)))
                {
                    if (IsDeletableFolder(c, sub, false)) { AddFolder(c, sub, exact); matched++; }
                }
            }
            if (c.Deep && matched > 0 && matched == subs.Length)
            {
                bool hasFiles = true;
                try { hasFiles = Directory.GetFiles(pubDir).Length > 0; } catch { }
                if (!hasFiles && IsDeletableFolder(c, pubDir, false)) AddFolder(c, pubDir, false);
            }
        }

        static void ScanStartMenuAndDesktop(Ctx c)
        {
            dynamic shell = null;
            if (c.Deep && c.InstallDir != null)
            {
                try { shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")); } catch { }
            }

            var menuRoots = new[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms)
            };
            foreach (var root in menuRoots.Where(Directory.Exists))
            {
                try
                {
                    foreach (var dir in Directory.GetDirectories(root))
                    {
                        string n = Norm(Path.GetFileName(dir));
                        if (c.Product.Contains(n)) AddFolder(c, dir, true);
                        else if (c.Publisher.Contains(n)) ScanPublisherFolder(c, dir);
                    }
                }
                catch { }
                foreach (var lnk in SafeFiles(root, "*.lnk", true)) ConsiderShortcut(c, lnk, shell);
            }

            var desktops = new[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory)
            };
            foreach (var root in desktops.Where(Directory.Exists))
                foreach (var lnk in SafeFiles(root, "*.lnk", false)) ConsiderShortcut(c, lnk, shell);
        }

        static void ConsiderShortcut(Ctx c, string lnk, dynamic shell)
        {
            string n = Norm(Path.GetFileNameWithoutExtension(lnk));
            if (n.StartsWith("uninstall")) n = n.Substring(9);
            bool match = c.Product.Contains(n) || StartsWithProduct(c, n);
            if (!match && shell != null && c.InstallDir != null)
            {
                try
                {
                    dynamic sc = shell.CreateShortcut(lnk);
                    string target = sc.TargetPath;
                    if (!string.IsNullOrEmpty(target) && target.StartsWith(c.InstallDir + "\\", StringComparison.OrdinalIgnoreCase)) match = true;
                }
                catch { }
            }
            if (match) Add(c, LeftoverKind.Shortcut, lnk, null, true);
        }

        static void ScanRegistry(Ctx c)
        {
            ScanSoftwareKey(c, RegistryHive.CurrentUser, "HKEY_CURRENT_USER", "SOFTWARE");
            ScanSoftwareKey(c, RegistryHive.LocalMachine, "HKEY_LOCAL_MACHINE", "SOFTWARE");
            ScanSoftwareKey(c, RegistryHive.LocalMachine, "HKEY_LOCAL_MACHINE", @"SOFTWARE\WOW6432Node");
        }

        static void ScanSoftwareKey(Ctx c, RegistryHive hive, string hiveName, string path)
        {
            try
            {
                using (var root = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64))
                using (var sw = root.OpenSubKey(path))
                {
                    if (sw == null) return;
                    foreach (var name in sw.GetSubKeyNames())
                    {
                        string n = Norm(name);
                        string full = hiveName + "\\" + path + "\\" + name;
                        if (c.Product.Contains(n)) AddRegistry(c, full, true);
                        else if (c.Publisher.Contains(n))
                        {
                            using (var pub = sw.OpenSubKey(name))
                            {
                                if (pub == null) continue;
                                var children = pub.GetSubKeyNames();
                                int matched = 0;
                                foreach (var child in children)
                                {
                                    string cn = Norm(child);
                                    bool exact = c.Product.Contains(cn);
                                    if (exact || (c.Deep && StartsWithProduct(c, cn)))
                                    {
                                        AddRegistry(c, full + "\\" + child, exact);
                                        matched++;
                                    }
                                }
                                if (c.Deep && matched > 0 && matched == children.Length && pub.ValueCount == 0)
                                    AddRegistry(c, full, false);
                            }
                        }
                        else if (c.Deep && StartsWithProduct(c, n)) AddRegistry(c, full, false);
                    }
                }
            }
            catch (Exception ex) { Log.Write("Registry scan " + path + ": " + ex.Message); }
        }

        static void ScanServices(Ctx c)
        {
            try
            {
                using (var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (var svcs = root.OpenSubKey(@"SYSTEM\CurrentControlSet\Services"))
                {
                    if (svcs == null) return;
                    foreach (var name in svcs.GetSubKeyNames())
                    {
                        try
                        {
                            using (var k = svcs.OpenSubKey(name))
                            {
                                string img = k == null ? null : k.GetValue("ImagePath") as string;
                                if (string.IsNullOrEmpty(img)) continue;
                                img = Environment.ExpandEnvironmentVariables(img);
                                bool byPath = c.InstallDir != null && img.IndexOf(c.InstallDir + "\\", StringComparison.OrdinalIgnoreCase) >= 0;
                                bool byName = c.Product.Contains(Norm(name));
                                if (byPath || byName)
                                    Add(c, LeftoverKind.Service, name + "  —  " + img.Trim('"'), name, false);
                            }
                        }
                        catch { }
                    }
                }
            }
            catch (Exception ex) { Log.Write("Service scan: " + ex.Message); }
        }

        static void ScanTasks(Ctx c)
        {
            string tasksDir = Path.Combine(Environment.SystemDirectory, "Tasks");
            foreach (var file in SafeFiles(tasksDir, "*", true))
            {
                try
                {
                    string rel = file.Substring(tasksDir.Length); // starts with "\"
                    bool byName = c.Product.Contains(Norm(Path.GetFileName(file)));
                    bool byPath = false;
                    if (c.InstallDir != null || c.ExePath != null)
                    {
                        string xml = File.ReadAllText(file);
                        string expanded = Environment.ExpandEnvironmentVariables(xml);
                        byPath = (c.InstallDir != null && expanded.IndexOf(c.InstallDir + "\\", StringComparison.OrdinalIgnoreCase) >= 0) ||
                                 (c.ExePath != null && expanded.IndexOf(c.ExePath, StringComparison.OrdinalIgnoreCase) >= 0);
                    }
                    if (byName || byPath) Add(c, LeftoverKind.Task, rel, rel, false);
                }
                catch { }
            }
        }

        // ------------------------------------------------------------ add helpers

        static void AddFolder(Ctx c, string path, bool safe)
        {
            try
            {
                var attr = File.GetAttributes(path);
                if ((attr & FileAttributes.Directory) == 0) return;
            }
            catch { return; }
            Add(c, LeftoverKind.Folder, path.TrimEnd('\\'), null, safe);
        }

        static void AddRegistry(Ctx c, string fullPath, bool safe)
        {
            Add(c, LeftoverKind.RegistryKey, fullPath, null, safe);
        }

        static void Add(Ctx c, LeftoverKind kind, string path, string extra, bool safe)
        {
            if (!c.Seen.Add(kind + "|" + path)) return;
            c.Items.Add(new LeftoverItem { Kind = kind, Path = path, Extra = extra, Safe = safe });
        }

        // ================================================================ CLEAN

        public static CleanResult Clean(IList<LeftoverItem> items, bool recycle, Action<string> progress)
        {
            var r = new CleanResult();
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
            int n = 0;

            // Services and tasks first (they may hold files open), then files, then registry.
            foreach (var item in items.OrderBy(i => i.Kind == LeftoverKind.Service ? 0 : i.Kind == LeftoverKind.Task ? 1 : i.Kind == LeftoverKind.RegistryKey ? 3 : 2))
            {
                n++;
                progress("Removing " + n + " of " + items.Count + "…");
                try
                {
                    switch (item.Kind)
                    {
                        case LeftoverKind.Service:
                            Ui.RunHidden("sc.exe", "stop \"" + item.Extra + "\"", 15000);
                            string outp = Ui.RunHidden("sc.exe", "delete \"" + item.Extra + "\"", 15000);
                            if (outp.IndexOf("SUCCESS", StringComparison.OrdinalIgnoreCase) >= 0 || outp.IndexOf("1072", StringComparison.Ordinal) >= 0) r.Removed++;
                            else { r.Failed++; Log.Write("Service delete failed: " + item.Extra + " " + outp); }
                            break;

                        case LeftoverKind.Task:
                            string t = Ui.RunHidden("schtasks.exe", "/Delete /TN \"" + item.Extra + "\" /F", 15000);
                            if (t.IndexOf("SUCCESS", StringComparison.OrdinalIgnoreCase) >= 0) r.Removed++;
                            else { r.Failed++; Log.Write("Task delete failed: " + item.Extra + " " + t); }
                            break;

                        case LeftoverKind.Folder:
                            DeleteFolder(item.Path, recycle, r);
                            break;

                        case LeftoverKind.File:
                        case LeftoverKind.Shortcut:
                            DeleteFile(item.Path, recycle, r);
                            break;

                        case LeftoverKind.RegistryKey:
                            BackupRegistry(item.Path, stamp, n);
                            DeleteRegistry(item.Path);
                            r.Removed++;
                            break;
                    }
                    Log.Write("Removed leftover: " + item.KindText + " " + item.Path);
                }
                catch (Exception ex)
                {
                    r.Failed++;
                    Log.Write("Leftover removal failed: " + item.Path + " - " + ex.Message);
                }
            }
            return r;
        }

        static void DeleteFolder(string path, bool recycle, CleanResult r)
        {
            if (!Directory.Exists(path)) { r.Removed++; return; }
            var attr = File.GetAttributes(path);
            if ((attr & FileAttributes.ReparsePoint) != 0)
            {
                Directory.Delete(path, false); // removes the link only
                r.Removed++;
                return;
            }
            if (recycle) SendToRecycleBin(path);
            if (!Directory.Exists(path)) { r.Removed++; return; }

            int scheduled = 0;
            ForceDelete(path, ref scheduled);
            if (scheduled > 0) r.Scheduled++;
            else r.Removed++;
        }

        static void DeleteFile(string path, bool recycle, CleanResult r)
        {
            if (!File.Exists(path)) { r.Removed++; return; }
            if (recycle) SendToRecycleBin(path);
            if (!File.Exists(path)) { r.Removed++; return; }
            try
            {
                File.SetAttributes(path, FileAttributes.Normal);
                File.Delete(path);
                r.Removed++;
            }
            catch
            {
                if (MoveFileEx(path, null, MOVEFILE_DELAY_UNTIL_REBOOT)) r.Scheduled++;
                else r.Failed++;
            }
        }

        static void ForceDelete(string dir, ref int scheduled)
        {
            var attr = File.GetAttributes(dir);
            if ((attr & FileAttributes.ReparsePoint) != 0)
            {
                try { Directory.Delete(dir, false); } catch { }
                return;
            }
            string[] files = new string[0], subs = new string[0];
            try { files = Directory.GetFiles(dir); } catch { }
            try { subs = Directory.GetDirectories(dir); } catch { }

            foreach (var f in files)
            {
                try { File.SetAttributes(f, FileAttributes.Normal); File.Delete(f); }
                catch { if (MoveFileEx(f, null, MOVEFILE_DELAY_UNTIL_REBOOT)) scheduled++; }
            }
            foreach (var s in subs) ForceDelete(s, ref scheduled);
            try
            {
                File.SetAttributes(dir, FileAttributes.Directory);
                Directory.Delete(dir, false);
            }
            catch { if (MoveFileEx(dir, null, MOVEFILE_DELAY_UNTIL_REBOOT)) scheduled++; }
        }

        static void BackupRegistry(string fullPath, string stamp, int index)
        {
            Directory.CreateDirectory(AppInfo.BackupDir);
            string file = Path.Combine(AppInfo.BackupDir, stamp + "_" + index.ToString("000") + ".reg");
            Ui.RunHidden("reg.exe", "export \"" + fullPath + "\" \"" + file + "\" /y", 30000);
        }

        static void DeleteRegistry(string fullPath)
        {
            int slash = fullPath.IndexOf('\\');
            string hiveName = fullPath.Substring(0, slash);
            string sub = fullPath.Substring(slash + 1);
            if (sub.Split('\\').Length < 2) throw new InvalidOperationException("Refusing to delete a top-level key: " + fullPath);
            var hive = hiveName == "HKEY_CURRENT_USER" ? RegistryHive.CurrentUser : RegistryHive.LocalMachine;
            using (var root = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64))
                root.DeleteSubKeyTree(sub, false);
        }

        // ------------------------------------------------------------ name helpers

        public static string Norm(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(s.Length);
            foreach (char ch in s) if (char.IsLetterOrDigit(ch)) sb.Append(char.ToLowerInvariant(ch));
            return sb.ToString();
        }

        static void AddToken(HashSet<string> set, string raw)
        {
            string n = Norm(raw);
            if (n.Length >= 3 && !Protected.Contains(n) && !Regex.IsMatch(n, @"^\d+$")) set.Add(n);
        }

        static bool StartsWithProduct(Ctx c, string n)
        {
            foreach (var p in c.Product)
                if (p.Length >= 5 && n.Length > p.Length && n.StartsWith(p, StringComparison.Ordinal)) return true;
            return false;
        }

        public static string CleanName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            string n = Regex.Replace(name, @"\(.*?\)|\[.*?\]", " ");
            n = Regex.Replace(n, @"\bv?\d+(\.\d+)+[a-z]?\b", " ", RegexOptions.IgnoreCase);
            n = Regex.Replace(n, @"\b(x64|x86|64-bit|32-bit|64bit|32bit|amd64|arm64|win64|win32|version|edition|en-us|setup)\b", " ", RegexOptions.IgnoreCase);
            n = Regex.Replace(n, @"\s+", " ").Trim();
            n = Regex.Replace(n, @"[\s\-–—_:,]+$", "").Trim();
            return n;
        }

        public static string CleanPublisher(string p)
        {
            if (string.IsNullOrEmpty(p)) return "";
            string n = Regex.Replace(p, @"[,.]?\s*\b(inc|llc|ltd|limited|corp|corporation|co|company|gmbh|ag|s\.?a|s\.?r\.?l|b\.?v|pty|plc|technologies|software)\b\.?", " ", RegexOptions.IgnoreCase);
            return Regex.Replace(n, @"\s+", " ").Trim(' ', ',', '.');
        }

        static string ExeFrom(string cmd)
        {
            if (string.IsNullOrWhiteSpace(cmd)) return null;
            string c = Environment.ExpandEnvironmentVariables(cmd.Trim());
            int comma = c.LastIndexOf(',');
            if (comma > 2 && !c.StartsWith("\"")) c = c.Substring(0, comma);
            string file, args;
            AppService.SplitCommand(c, out file, out args);
            file = file.Trim('"');
            return File.Exists(file) ? file : null;
        }

        static IEnumerable<string> SafeFiles(string root, string pattern, bool recursive)
        {
            var stack = new Stack<string>();
            stack.Push(root);
            while (stack.Count > 0)
            {
                string dir = stack.Pop();
                string[] files = null;
                try { files = Directory.GetFiles(dir, pattern); } catch { }
                if (files != null) foreach (var f in files) yield return f;
                if (!recursive) continue;
                try
                {
                    foreach (var d in Directory.GetDirectories(dir))
                    {
                        try { if ((File.GetAttributes(d) & FileAttributes.ReparsePoint) != 0) continue; } catch { continue; }
                        stack.Push(d);
                    }
                }
                catch { }
            }
        }

        static long FolderSize(string path)
        {
            long total = 0;
            int count = 0;
            var stack = new Stack<string>();
            stack.Push(path);
            while (stack.Count > 0 && count < 200000)
            {
                string dir = stack.Pop();
                try
                {
                    foreach (var f in new DirectoryInfo(dir).GetFiles()) { total += f.Length; count++; }
                    foreach (var d in Directory.GetDirectories(dir))
                        if ((File.GetAttributes(d) & FileAttributes.ReparsePoint) == 0) stack.Push(d);
                }
                catch { }
            }
            return total;
        }

        // ------------------------------------------------------------ native

        const int MOVEFILE_DELAY_UNTIL_REBOOT = 0x4;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool MoveFileEx(string existing, string newName, int flags);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SHFILEOPSTRUCT
        {
            public IntPtr hwnd;
            public uint wFunc;
            public string pFrom;
            public string pTo;
            public ushort fFlags;
            public bool fAnyOperationsAborted;
            public IntPtr hNameMappings;
            public string lpszProgressTitle;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHFileOperation(ref SHFILEOPSTRUCT op);

        static void SendToRecycleBin(string path)
        {
            try
            {
                var op = new SHFILEOPSTRUCT
                {
                    wFunc = 0x3, // FO_DELETE
                    pFrom = path + "\0",
                    fFlags = 0x40 | 0x10 | 0x4 | 0x400 // ALLOWUNDO | NOCONFIRMATION | SILENT | NOERRORUI
                };
                SHFileOperation(ref op);
            }
            catch (Exception ex) { Log.Write("Recycle failed: " + path + " " + ex.Message); }
        }
    }
}
