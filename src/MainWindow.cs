using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Qub
{
    public class MainWindow
    {
        public readonly Window W;
        readonly bool demo;

        // Data
        readonly ObservableCollection<DriverItem> drvAvailable = new ObservableCollection<DriverItem>();
        readonly ObservableCollection<DriverItem> drvMissing = new ObservableCollection<DriverItem>();
        readonly ObservableCollection<DriverItem> drvInstalled = new ObservableCollection<DriverItem>();
        readonly ObservableCollection<AppItem> apps = new ObservableCollection<AppItem>();
        readonly ObservableCollection<LeftoverItem> leftovers = new ObservableCollection<LeftoverItem>();
        ICollectionView appsView;
        bool scanned, appsLoaded, busy;
        TaskCompletionSource<bool> confirmTcs, busyTcs;
        DispatcherTimer toastTimer;

        // Controls
        RadioButton navOverview, navDrivers, navApps, navAbout, tabAvailable, tabMissing, tabInstalled, sortName, sortSize, sortDate;
        FrameworkElement pageOverview, pageDrivers, pageApps, pageAbout, drvEmpty, drvBusy, appsBusy, overlay, toast, loEmpty;
        FrameworkElement dlgLeftovers, dlgBusy, dlgConfirm, busyButtons;
        Border rootBorder;
        TextBlock crumb, drvBusyText, drvEmptyTitle, drvEmptyText, drvEmptyGlyph, statDevices, statUpdates, statMissing, statLastScan;
        TextBlock drvSelCount, drvProgressText, appsCount, appSelName, ovDriverStat, ovAppStat, toastText;
        TextBlock loTitle, loSub, busyTitle, busyText, cfTitle, cfText, cfGlyph, drvScanText;
        ListBox drvList, appList, loList;
        CheckBox drvSelectAll, drvRestorePoint, appCleanJunk, loSelectAll, loRecycle;
        Button btnMax, drvScanBtn, drvInstallBtn, appUninstallBtn, appDeepBtn, appsRefreshBtn, loDelete, busyContinue, busyCancel, cfYes, cfNo;
        ProgressBar drvProgress;
        TextBox appSearch;

        public MainWindow(bool demo)
        {
            this.demo = demo;
            W = (Window)Ui.LoadXaml("Qub.MainWindow.xaml");
            FindControls();
            Wire();

            ((TextBlock)W.FindName("VersionText")).Text = "Version " + AppInfo.Version;
            ((TextBlock)W.FindName("AboutVersion")).Text = AppInfo.Version;
            ((TextBlock)W.FindName("AboutDataDir")).Text = AppInfo.DataDir;
            if (!demo && !AppInfo.IsAdmin())
            {
                ((TextBlock)W.FindName("AdminText")).Text = "Limited mode (not admin)";
                ((System.Windows.Shapes.Ellipse)W.FindName("AdminDot")).Fill = Ui.Hex("#B08A8A");
            }

            drvList.ItemsSource = drvAvailable;
            appsView = CollectionViewSource.GetDefaultView(apps);
            appsView.Filter = FilterApp;
            appsView.SortDescriptions.Add(new SortDescription("Name", ListSortDirection.Ascending));
            appList.ItemsSource = appsView;
            loList.ItemsSource = leftovers;
            UpdateDriverTabs();

            W.SourceInitialized += (s, e) => RoundCorners();
            if (!demo) W.Loaded += (s, e) => { LoadSystemInfo(); LoadApps(); };
        }

        T Find<T>(string name) where T : class
        {
            var o = W.FindName(name) as T;
            if (o == null) throw new InvalidOperationException("Control not found: " + name);
            return o;
        }

        void FindControls()
        {
            rootBorder = Find<Border>("RootBorder");
            navOverview = Find<RadioButton>("NavOverview"); navDrivers = Find<RadioButton>("NavDrivers");
            navApps = Find<RadioButton>("NavApps"); navAbout = Find<RadioButton>("NavAbout");
            pageOverview = Find<FrameworkElement>("PageOverview"); pageDrivers = Find<FrameworkElement>("PageDrivers");
            pageApps = Find<FrameworkElement>("PageApps"); pageAbout = Find<FrameworkElement>("PageAbout");
            crumb = Find<TextBlock>("Crumb");
            btnMax = Find<Button>("BtnMax");

            ovDriverStat = Find<TextBlock>("OvDriverStat"); ovAppStat = Find<TextBlock>("OvAppStat");

            drvScanBtn = Find<Button>("DrvScanBtn"); drvScanText = Find<TextBlock>("DrvScanText");
            statDevices = Find<TextBlock>("StatDevices"); statUpdates = Find<TextBlock>("StatUpdates");
            statMissing = Find<TextBlock>("StatMissing"); statLastScan = Find<TextBlock>("StatLastScan");
            tabAvailable = Find<RadioButton>("TabAvailable"); tabMissing = Find<RadioButton>("TabMissing"); tabInstalled = Find<RadioButton>("TabInstalled");
            drvSelectAll = Find<CheckBox>("DrvSelectAll"); drvList = Find<ListBox>("DrvList");
            drvEmpty = Find<FrameworkElement>("DrvEmpty"); drvEmptyTitle = Find<TextBlock>("DrvEmptyTitle");
            drvEmptyText = Find<TextBlock>("DrvEmptyText"); drvEmptyGlyph = Find<TextBlock>("DrvEmptyGlyph");
            drvBusy = Find<FrameworkElement>("DrvBusy"); drvBusyText = Find<TextBlock>("DrvBusyText");
            drvRestorePoint = Find<CheckBox>("DrvRestorePoint"); drvProgressText = Find<TextBlock>("DrvProgressText");
            drvSelCount = Find<TextBlock>("DrvSelCount"); drvInstallBtn = Find<Button>("DrvInstallBtn"); drvProgress = Find<ProgressBar>("DrvProgress");

            appsRefreshBtn = Find<Button>("AppsRefreshBtn"); appSearch = Find<TextBox>("AppSearch"); appsCount = Find<TextBlock>("AppsCount");
            sortName = Find<RadioButton>("SortName"); sortSize = Find<RadioButton>("SortSize"); sortDate = Find<RadioButton>("SortDate");
            appList = Find<ListBox>("AppList"); appsBusy = Find<FrameworkElement>("AppsBusy");
            appSelName = Find<TextBlock>("AppSelName"); appCleanJunk = Find<CheckBox>("AppCleanJunk");
            appUninstallBtn = Find<Button>("AppUninstallBtn"); appDeepBtn = Find<Button>("AppDeepBtn");

            toast = Find<FrameworkElement>("Toast"); toastText = Find<TextBlock>("ToastText");
            overlay = Find<FrameworkElement>("Overlay");
            dlgLeftovers = Find<FrameworkElement>("DlgLeftovers"); dlgBusy = Find<FrameworkElement>("DlgBusy"); dlgConfirm = Find<FrameworkElement>("DlgConfirm");
            loTitle = Find<TextBlock>("LoTitle"); loSub = Find<TextBlock>("LoSub"); loList = Find<ListBox>("LoList"); loEmpty = Find<FrameworkElement>("LoEmpty");
            loSelectAll = Find<CheckBox>("LoSelectAll"); loRecycle = Find<CheckBox>("LoRecycle"); loDelete = Find<Button>("LoDelete");
            busyTitle = Find<TextBlock>("BusyTitle"); busyText = Find<TextBlock>("BusyText"); busyButtons = Find<FrameworkElement>("BusyButtons");
            busyContinue = Find<Button>("BusyContinue"); busyCancel = Find<Button>("BusyCancel");
            cfTitle = Find<TextBlock>("CfTitle"); cfText = Find<TextBlock>("CfText"); cfGlyph = Find<TextBlock>("CfGlyph");
            cfYes = Find<Button>("CfYes"); cfNo = Find<Button>("CfNo");
        }

        void Wire()
        {
            Find<Button>("BtnMin").Click += (s, e) => W.WindowState = WindowState.Minimized;
            btnMax.Click += (s, e) => W.WindowState = W.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            Find<Button>("BtnClose").Click += (s, e) => W.Close();
            W.StateChanged += (s, e) =>
            {
                bool max = W.WindowState == WindowState.Maximized;
                var t = SystemParameters.WindowResizeBorderThickness;
                rootBorder.Margin = max ? new Thickness(t.Left + 1, t.Top + 1, t.Right + 1, t.Bottom + 1) : new Thickness(0);
                btnMax.Content = max ? "" : "";
            };

            navOverview.Checked += (s, e) => ShowPage("overview");
            navDrivers.Checked += (s, e) => ShowPage("drivers");
            navApps.Checked += (s, e) => ShowPage("apps");
            navAbout.Checked += (s, e) => ShowPage("about");

            Find<Button>("OvScanBtn").Click += (s, e) => { navDrivers.IsChecked = true; ScanDrivers(); };
            Find<Button>("OvAppsBtn").Click += (s, e) => navApps.IsChecked = true;

            drvScanBtn.Click += (s, e) => ScanDrivers();
            tabAvailable.Checked += (s, e) => UpdateDriverTabs();
            tabMissing.Checked += (s, e) => UpdateDriverTabs();
            tabInstalled.Checked += (s, e) => UpdateDriverTabs();
            drvSelectAll.Click += (s, e) =>
            {
                bool on = drvSelectAll.IsChecked == true;
                foreach (var d in CurrentDriverList()) if (d.IsSelectable) d.IsSelected = on;
            };
            drvInstallBtn.Click += (s, e) => InstallDrivers();
            drvList.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(OnDriverRowButton));

            appsRefreshBtn.Click += (s, e) => LoadApps();
            appSearch.TextChanged += (s, e) => { appsView.Refresh(); UpdateAppsCount(); };
            sortName.Checked += (s, e) => SortApps("Name", ListSortDirection.Ascending);
            sortSize.Checked += (s, e) => SortApps("SizeBytes", ListSortDirection.Descending);
            sortDate.Checked += (s, e) => SortApps("InstallDate", ListSortDirection.Descending);
            appList.SelectionChanged += (s, e) => UpdateAppSelection();
            appList.MouseDoubleClick += (s, e) => { if (appList.SelectedItem != null) Uninstall(false); };
            appUninstallBtn.Click += (s, e) => Uninstall(false);
            appDeepBtn.Click += (s, e) => Uninstall(true);

            loSelectAll.Click += (s, e) => { bool on = loSelectAll.IsChecked == true; foreach (var l in leftovers) l.IsSelected = on; };
            Find<Button>("LoSkip").Click += (s, e) => { HideOverlay(); LoadApps(); };
            loDelete.Click += (s, e) => DeleteLeftovers();

            busyContinue.Click += (s, e) => { if (busyTcs != null) busyTcs.TrySetResult(true); };
            busyCancel.Click += (s, e) => { if (busyTcs != null) busyTcs.TrySetResult(false); };
            cfYes.Click += (s, e) => { HideOverlay(); if (confirmTcs != null) confirmTcs.TrySetResult(true); };
            cfNo.Click += (s, e) => { HideOverlay(); if (confirmTcs != null) confirmTcs.TrySetResult(false); };

            Find<Button>("AboutGithubBtn").Click += (s, e) => AppInfo.Open(AppInfo.RepoUrl);
            Find<Button>("AboutSiteBtn").Click += (s, e) => AppInfo.Open(AppInfo.SiteUrl);
            Find<Button>("AboutFolderBtn").Click += (s, e) => { Directory.CreateDirectory(AppInfo.BackupDir); AppInfo.Open(AppInfo.BackupDir); };

            W.Closing += (s, e) =>
            {
                if (busy && !demo)
                {
                    var r = MessageBox.Show(W, "A task is still running. Close QUB Essentials anyway?", AppInfo.Name, MessageBoxButton.YesNo, MessageBoxImage.Warning);
                    if (r != MessageBoxResult.Yes) e.Cancel = true;
                }
            };
        }

        // ================================================================ NAVIGATION

        public void ShowPage(string page)
        {
            pageOverview.Visibility = page == "overview" ? Visibility.Visible : Visibility.Collapsed;
            pageDrivers.Visibility = page == "drivers" ? Visibility.Visible : Visibility.Collapsed;
            pageApps.Visibility = page == "apps" ? Visibility.Visible : Visibility.Collapsed;
            pageAbout.Visibility = page == "about" ? Visibility.Visible : Visibility.Collapsed;
            string title = page == "drivers" ? "Drivers" : page == "apps" ? "Uninstaller" : page == "about" ? "About" : "Overview";
            crumb.Text = "QUB Essentials  /  " + title;
            var nav = page == "drivers" ? navDrivers : page == "apps" ? navApps : page == "about" ? navAbout : navOverview;
            if (nav.IsChecked != true) nav.IsChecked = true;
            if (page == "apps" && !appsLoaded && !demo) LoadApps();
        }

        void RoundCorners()
        {
            try
            {
                var hwnd = new WindowInteropHelper(W).Handle;
                int pref = 2; // DWMWCP_ROUND
                DwmSetWindowAttribute(hwnd, 33, ref pref, sizeof(int));
            }
            catch { }
        }

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        // ================================================================ OVERVIEW

        async void LoadSystemInfo()
        {
            var info = await Task.Run(() => SystemInfo.Read());
            ApplySystemInfo(info);
        }

        public void ApplySystemInfo(SystemInfo i)
        {
            Find<TextBlock>("SysDevice").Text = i.Device; Find<TextBlock>("SysDeviceSub").Text = i.DeviceSub;
            Find<TextBlock>("SysWindows").Text = i.Windows; Find<TextBlock>("SysWindowsSub").Text = i.WindowsSub;
            Find<TextBlock>("SysCpu").Text = i.Cpu; Find<TextBlock>("SysCpuSub").Text = i.CpuSub;
            Find<TextBlock>("SysMemory").Text = i.Memory; Find<TextBlock>("SysMemorySub").Text = i.MemorySub;
        }

        // ================================================================ DRIVERS

        async void ScanDrivers()
        {
            if (busy) return;
            SetBusy(true);
            drvEmpty.Visibility = Visibility.Collapsed;
            drvBusy.Visibility = Visibility.Visible;
            drvList.Visibility = Visibility.Collapsed;
            drvBusyText.Text = "Preparing scan…";

            DriverScanResult result = null;
            Exception error = null;
            await Task.Run(() =>
            {
                try
                {
                    result = demo ? DemoData.Drivers() : DriverService.Scan(msg =>
                        W.Dispatcher.BeginInvoke(new Action(() => drvBusyText.Text = msg)));
                }
                catch (Exception ex) { error = ex; }
            });

            drvBusy.Visibility = Visibility.Collapsed;
            drvList.Visibility = Visibility.Visible;
            SetBusy(false);

            if (error != null)
            {
                Log.Write("Scan failed: " + error);
                Toast("The scan could not finish: " + error.Message);
                UpdateDriverTabs();
                return;
            }
            ApplyDriverResult(result);
            if (result.UpdateError != null)
                await Alert("Windows Update unavailable",
                    "Devices were scanned, but Windows Update could not be reached, so no new drivers are listed.\n\nCheck your internet connection and that the Windows Update service is enabled.\n\nDetails: " + result.UpdateError);
        }

        public void ApplyDriverResult(DriverScanResult r)
        {
            scanned = true;
            Fill(drvAvailable, r.Available);
            Fill(drvMissing, r.Missing);
            Fill(drvInstalled, r.Installed);
            foreach (var d in r.Available.Concat(r.Missing).Distinct())
            {
                d.PropertyChanged -= OnDriverChanged;
                d.PropertyChanged += OnDriverChanged;
            }
            statDevices.Text = r.DeviceCount.ToString();
            statUpdates.Text = r.Available.Count.ToString();
            statMissing.Text = r.Missing.Count.ToString();
            statLastScan.Text = DateTime.Now.ToString("HH:mm") + "  ·  Today";
            drvScanText.Text = "Scan again";
            ovDriverStat.Text = r.Available.Count + " updates  ·  " + r.Missing.Count + " missing  ·  scanned " + DateTime.Now.ToString("HH:mm");
            UpdateDriverTabs();
            UpdateDriverSelection();
        }

        static void Fill<T>(ObservableCollection<T> target, IEnumerable<T> items)
        {
            target.Clear();
            foreach (var i in items) target.Add(i);
        }

        void OnDriverChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == "IsSelected") UpdateDriverSelection();
        }

        IEnumerable<DriverItem> CurrentDriverList()
        {
            return tabMissing.IsChecked == true ? drvMissing : tabInstalled.IsChecked == true ? drvInstalled : drvAvailable;
        }

        void UpdateDriverTabs()
        {
            tabAvailable.Content = scanned ? "Available   " + drvAvailable.Count : "Available";
            tabMissing.Content = scanned ? "Missing   " + drvMissing.Count : "Missing";
            tabInstalled.Content = scanned ? "Installed   " + drvInstalled.Count : "Installed";

            var list = tabMissing.IsChecked == true ? drvMissing : tabInstalled.IsChecked == true ? drvInstalled : drvAvailable;
            drvList.ItemsSource = list;
            drvSelectAll.Visibility = tabInstalled.IsChecked == true ? Visibility.Collapsed : Visibility.Visible;

            if (drvBusy.Visibility == Visibility.Visible) return;
            bool empty = list.Count == 0;
            drvEmpty.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
            if (!scanned)
            {
                drvEmptyGlyph.Text = "";
                drvEmptyTitle.Text = "No scan yet";
                drvEmptyText.Text = "Run a scan to check your hardware for missing and outdated drivers.";
            }
            else if (tabAvailable.IsChecked == true)
            {
                drvEmptyGlyph.Text = "";
                drvEmptyTitle.Text = "You're up to date";
                drvEmptyText.Text = "Windows Update has no newer drivers for this PC right now.";
            }
            else if (tabMissing.IsChecked == true)
            {
                drvEmptyGlyph.Text = "";
                drvEmptyTitle.Text = "Every device has a driver";
                drvEmptyText.Text = "No missing or failing drivers were found.";
            }
            else
            {
                drvEmptyGlyph.Text = "";
                drvEmptyTitle.Text = "No drivers listed";
                drvEmptyText.Text = "Installed drivers could not be read.";
            }
            UpdateDriverSelection();
        }

        void UpdateDriverSelection()
        {
            int n = drvAvailable.Count(d => d.IsSelected);
            drvSelCount.Text = n == 0 ? "Nothing selected" : n + (n == 1 ? " driver selected" : " drivers selected");
            drvInstallBtn.IsEnabled = n > 0 && !busy;
            var selectable = CurrentDriverList().Where(d => d.IsSelectable).ToList();
            drvSelectAll.IsChecked = selectable.Count > 0 && selectable.All(d => d.IsSelected);
            drvSelectAll.IsEnabled = selectable.Count > 0;
        }

        void OnDriverRowButton(object sender, RoutedEventArgs e)
        {
            var b = e.OriginalSource as Button;
            if (b == null || !"search".Equals(b.Tag)) return;
            var d = b.DataContext as DriverItem;
            if (d == null) return;
            string q = (d.HardwareId ?? d.DeviceName) + " driver";
            AppInfo.Open("https://www.google.com/search?q=" + Uri.EscapeDataString(q));
        }

        async void InstallDrivers()
        {
            if (busy) return;
            var selected = drvAvailable.Where(d => d.IsSelected && d.IsSelectable).ToList();
            if (selected.Count == 0) return;

            bool go = await Confirm("Install " + selected.Count + (selected.Count == 1 ? " driver?" : " drivers?"),
                "The selected drivers will be downloaded from Windows Update and installed one by one. Your screen or network may drop out for a moment while display and network drivers are replaced.",
                "Download & install", "");
            if (!go) return;

            SetBusy(true);
            bool restore = drvRestorePoint.IsChecked == true;
            drvProgress.Visibility = Visibility.Visible;
            drvProgress.Maximum = selected.Count;
            drvProgress.Value = 0;
            DriverInstallSummary summary = null;

            await Task.Run(() =>
            {
                if (restore)
                {
                    Post(() => drvProgressText.Text = "Creating a system restore point…");
                    bool ok = DriverService.CreateRestorePoint("QUB Essentials - before driver installation");
                    if (!ok) Post(() => Toast("A restore point could not be created (System Protection may be off). Continuing."));
                }
                int done = 0;
                summary = DriverService.Install(selected, (item, phase) => Post(() =>
                {
                    item.SetPhase(phase);
                    if (phase == DriverPhase.Downloading) drvProgressText.Text = "Downloading " + item.DeviceName + "…";
                    else if (phase == DriverPhase.Installing) drvProgressText.Text = "Installing " + item.DeviceName + "…";
                    else if (phase == DriverPhase.Installed || phase == DriverPhase.Failed)
                    {
                        done++;
                        drvProgress.Value = done;
                    }
                }));
            });

            SetBusy(false);
            drvProgress.Visibility = Visibility.Hidden;
            foreach (var d in selected) d.IsSelected = false;
            drvProgressText.Text = summary.Succeeded + " installed" + (summary.Failed > 0 ? ", " + summary.Failed + " failed (see log)" : "") + ".";
            UpdateDriverSelection();

            if (summary.RebootRequired)
            {
                bool restart = await Confirm("Restart to finish",
                    "Some drivers need a restart to finish installing. Save your work, then restart now or later.", "Restart now", "");
                if (restart) Ui.RunHidden("shutdown.exe", "/r /t 5 /c \"QUB Essentials: finishing driver installation\"", 5000);
            }
            else Toast(summary.Succeeded + (summary.Succeeded == 1 ? " driver" : " drivers") + " installed" + (summary.Failed > 0 ? ", " + summary.Failed + " failed." : "."));
        }

        // ================================================================ PROGRAMS

        async void LoadApps()
        {
            if (demo) return;
            appsBusy.Visibility = Visibility.Visible;
            var list = await Task.Run(() => AppService.LoadInstalled());
            ApplyApps(list);
            appsBusy.Visibility = Visibility.Collapsed;
            var copy = list.ToList();
            await Task.Run(() =>
            {
                foreach (var a in copy)
                {
                    var img = AppService.LoadIcon(a);
                    if (img != null) a.Icon = img;
                }
            });
        }

        public void ApplyApps(List<AppItem> list)
        {
            appsLoaded = true;
            Fill(apps, list);
            UpdateAppsCount();
            ovAppStat.Text = list.Count + " programs installed  ·  " + Fmt.Size(list.Sum(a => a.SizeBytes)) + " reported";
            UpdateAppSelection();
        }

        bool FilterApp(object o)
        {
            string q = appSearch == null ? "" : appSearch.Text.Trim();
            if (q.Length == 0) return true;
            var a = (AppItem)o;
            return (a.Name ?? "").IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0 ||
                   (a.Publisher ?? "").IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0;
        }

        void SortApps(string prop, ListSortDirection dir)
        {
            appsView.SortDescriptions.Clear();
            appsView.SortDescriptions.Add(new SortDescription(prop, dir));
        }

        void UpdateAppsCount()
        {
            int visible = appsView.Cast<object>().Count();
            appsCount.Text = visible == apps.Count ? apps.Count + " programs" : visible + " of " + apps.Count + " programs";
        }

        void UpdateAppSelection()
        {
            var a = appList.SelectedItem as AppItem;
            appSelName.Text = a == null ? "Select a program to uninstall" : a.Name + (string.IsNullOrEmpty(a.Publisher) ? "" : "   ·   " + a.Publisher);
            appUninstallBtn.IsEnabled = a != null && !busy;
            appDeepBtn.IsEnabled = a != null && !busy;
        }

        public void SelectApp(int index)
        {
            appList.SelectedIndex = index;
            appList.UpdateLayout();
            if (appList.SelectedItem != null) appList.ScrollIntoView(appList.SelectedItem);
        }

        async void Uninstall(bool deep)
        {
            var app = appList.SelectedItem as AppItem;
            if (app == null || busy) return;
            bool clean = deep || appCleanJunk.IsChecked == true;

            bool go = await Confirm(
                (deep ? "Deep uninstall " : "Uninstall ") + app.Name + "?",
                deep
                    ? "The program's own uninstaller runs first. Then QUB Essentials searches folders, app data, registry, shortcuts, services and scheduled tasks for anything left behind. You choose what is removed."
                    : "The program's own uninstaller will open." + (clean ? " Afterwards, QUB Essentials looks for leftover files and registry entries for you to review." : ""),
                deep ? "Deep uninstall" : "Uninstall", "");
            if (!go) return;

            SetBusy(true);
            try
            {
                Process p = null;
                try { p = AppService.StartUninstaller(app); }
                catch (Exception ex) { Log.Write("Uninstaller start failed: " + ex.Message); }

                if (p == null)
                {
                    if (!deep)
                    {
                        await Alert("Uninstaller not available", "The uninstaller for " + app.Name + " could not be started. Use Deep uninstall to force-remove its files and registry entries.");
                        return;
                    }
                    bool force = await Confirm("Force removal?",
                        "The uninstaller for " + app.Name + " could not be started. QUB Essentials can still search for its files and registry entries so you can remove them.",
                        "Force remove", "");
                    if (!force) return;
                }
                else
                {
                    ShowBusy("Uninstalling " + app.Name, "Follow the steps in the uninstaller window. QUB Essentials continues automatically when it finishes.", true);
                    bool finished = await WaitForUninstall(app, p);
                    if (!finished) { HideOverlay(); return; }
                }

                bool still = AppService.StillInstalled(app);
                if (!clean)
                {
                    HideOverlay();
                    Toast(still ? app.Name + " still appears to be installed. The uninstaller may have been cancelled." : app.Name + " was uninstalled.");
                    LoadApps();
                    return;
                }
                if (still && !deep)
                {
                    HideOverlay();
                    bool scanAnyway = await Confirm("Still installed?",
                        app.Name + " still appears in the installed programs list, so the uninstaller may have been cancelled. Scan for leftovers anyway?",
                        "Scan anyway", "");
                    if (!scanAnyway) { LoadApps(); return; }
                }

                ShowBusy("Scanning for leftovers",
                    "Looking through program folders, app data, the registry and shortcuts" + (deep ? ", plus services and scheduled tasks" : "") + "…", false);
                var found = await Task.Run(() => LeftoverService.Scan(app, deep));
                ShowLeftovers(app.Name, found);
            }
            finally
            {
                SetBusy(false);
            }
        }

        async Task<bool> WaitForUninstall(AppItem app, Process p)
        {
            busyTcs = new TaskCompletionSource<bool>();
            var tcs = busyTcs;
            var _ = Task.Run(async () =>
            {
                try
                {
                    while (!tcs.Task.IsCompleted && !p.WaitForExit(500)) { }
                }
                catch { }
                int ticks = 0;
                while (!tcs.Task.IsCompleted)
                {
                    if (!AppService.StillInstalled(app)) { tcs.TrySetResult(true); break; }
                    if (ticks == 3)
                        Post(() => busyText.Text = "The uninstaller window has closed. If it is still running in another window, finish it there. If you cancelled it, press Cancel.");
                    ticks++;
                    await Task.Delay(1000);
                }
            });
            return await tcs.Task;
        }

        public void ShowLeftovers(string appName, List<LeftoverItem> found)
        {
            leftovers.Clear();
            foreach (var l in found)
            {
                l.PropertyChanged += (s, e) => { if (e.PropertyName == "IsSelected") UpdateLeftoverSelection(); };
                leftovers.Add(l);
            }
            long total = found.Sum(f => f.SizeBytes);
            loTitle.Text = found.Count == 0 ? "All clean" : "Leftovers found";
            loSub.Text = found.Count == 0
                ? appName + " left nothing behind that we could find."
                : appName + "   ·   " + found.Count + " items" + (total > 0 ? "   ·   " + Fmt.Size(total) : "") + ". Review the list and choose what to remove.";
            loEmpty.Visibility = found.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            loSelectAll.Visibility = found.Count == 0 ? Visibility.Hidden : Visibility.Visible;
            UpdateLeftoverSelection();
            ShowDialog(dlgLeftovers);
        }

        void UpdateLeftoverSelection()
        {
            int n = leftovers.Count(l => l.IsSelected);
            loDelete.Content = n == 0 ? "Delete selected" : "Delete " + n + (n == 1 ? " item" : " items");
            loDelete.IsEnabled = n > 0;
            loSelectAll.IsChecked = leftovers.Count > 0 && n == leftovers.Count;
        }

        async void DeleteLeftovers()
        {
            var sel = leftovers.Where(l => l.IsSelected).ToList();
            if (sel.Count == 0) return;
            bool recycle = loRecycle.IsChecked == true;
            SetBusy(true);
            ShowBusy("Removing leftovers", "Starting…", false);
            var result = await Task.Run(() => LeftoverService.Clean(sel, recycle, msg => Post(() => busyText.Text = msg)));
            SetBusy(false);
            HideOverlay();
            string msgText = "Removed " + result.Removed + (result.Removed == 1 ? " item" : " items");
            if (result.Scheduled > 0) msgText += ". " + result.Scheduled + " will be removed when you restart";
            if (result.Failed > 0) msgText += ". " + result.Failed + " could not be removed (see log)";
            Toast(msgText + ".");
            LoadApps();
        }

        // ================================================================ DIALOGS & STATE

        void SetBusy(bool on)
        {
            busy = on;
            drvScanBtn.IsEnabled = !on;
            appsRefreshBtn.IsEnabled = !on;
            UpdateDriverSelection();
            UpdateAppSelection();
        }

        void ShowDialog(FrameworkElement dlg)
        {
            dlgLeftovers.Visibility = dlg == dlgLeftovers ? Visibility.Visible : Visibility.Collapsed;
            dlgBusy.Visibility = dlg == dlgBusy ? Visibility.Visible : Visibility.Collapsed;
            dlgConfirm.Visibility = dlg == dlgConfirm ? Visibility.Visible : Visibility.Collapsed;
            overlay.Visibility = Visibility.Visible;
        }

        void HideOverlay()
        {
            overlay.Visibility = Visibility.Collapsed;
        }

        void ShowBusy(string title, string text, bool withButtons)
        {
            busyTitle.Text = title;
            busyText.Text = text;
            busyButtons.Visibility = withButtons ? Visibility.Visible : Visibility.Collapsed;
            ShowDialog(dlgBusy);
        }

        Task<bool> Confirm(string title, string text, string yes, string glyph = "")
        {
            cfTitle.Text = title;
            cfText.Text = text;
            cfYes.Content = yes;
            cfGlyph.Text = glyph;
            cfNo.Visibility = Visibility.Visible;
            confirmTcs = new TaskCompletionSource<bool>();
            ShowDialog(dlgConfirm);
            return confirmTcs.Task;
        }

        Task<bool> Alert(string title, string text)
        {
            var t = Confirm(title, text, "OK", "");
            cfNo.Visibility = Visibility.Collapsed;
            return t;
        }

        void Toast(string message)
        {
            toastText.Text = message;
            toast.Visibility = Visibility.Visible;
            if (toastTimer == null)
            {
                toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
                toastTimer.Tick += (s, e) => { toast.Visibility = Visibility.Collapsed; toastTimer.Stop(); };
            }
            toastTimer.Stop();
            toastTimer.Start();
        }

        void Post(Action a)
        {
            W.Dispatcher.BeginInvoke(a);
        }

        // ================================================================ SNAPSHOT SUPPORT

        public void SetDriverTab(string tab)
        {
            (tab == "missing" ? tabMissing : tab == "installed" ? tabInstalled : tabAvailable).IsChecked = true;
        }

        public FrameworkElement Root { get { return rootBorder; } }
    }
}
