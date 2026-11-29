using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Qub
{
    public static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
            app.Resources.MergedDictionaries.Add((ResourceDictionary)Ui.LoadXaml("Qub.Theme.xaml"));
            app.DispatcherUnhandledException += (s, e) =>
            {
                Log.Write("Unhandled: " + e.Exception);
                MessageBox.Show("Something went wrong:\n\n" + e.Exception.Message + "\n\nDetails were written to:\n" + Log.FilePath,
                    AppInfo.Name, MessageBoxButton.OK, MessageBoxImage.Error);
                e.Handled = true;
            };

            string snapshotDir = null;
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == "--snapshot") snapshotDir = args[i + 1];

            var main = new MainWindow(snapshotDir != null);
            if (snapshotDir != null)
            {
                Snapshot.Run(main, snapshotDir);
                return 0;
            }
            Log.Write("Started " + AppInfo.Name + " " + AppInfo.Version + (AppInfo.IsAdmin() ? " (admin)" : " (not admin)"));
            return app.Run(main.W);
        }
    }

    /// <summary>
    /// Renders the UI with sample data to PNG files (2x scale) for the README and website:
    ///   QUBEssentials.exe --snapshot docs\assets
    /// </summary>
    public static class Snapshot
    {
        public static void Run(MainWindow m, string dir)
        {
            Directory.CreateDirectory(dir);
            var w = m.W;
            w.WindowStartupLocation = WindowStartupLocation.Manual;
            w.Left = -30000; w.Top = 0;
            w.Width = 1280; w.Height = 800;
            w.ShowInTaskbar = false;
            w.ShowActivated = false;
            w.Show();

            m.ApplySystemInfo(DemoData.System());
            m.ApplyApps(DemoData.Apps());
            m.ApplyDriverResult(DemoData.Drivers());

            m.ShowPage("overview");
            Shot(m, Path.Combine(dir, "screen-overview.png"));

            m.ShowPage("drivers");
            m.SetDriverTab("available");
            Shot(m, Path.Combine(dir, "screen-drivers.png"));

            m.ShowPage("apps");
            m.SelectApp(10);
            Shot(m, Path.Combine(dir, "screen-uninstaller.png"));

            m.ShowLeftovers("OBS Studio", DemoData.Leftovers());
            Shot(m, Path.Combine(dir, "screen-leftovers.png"));

            w.Close();
        }

        static void Shot(MainWindow m, string file)
        {
            var el = m.Root;
            el.UpdateLayout();
            Ui.DoEvents();
            el.UpdateLayout();
            int width = (int)Math.Round(el.ActualWidth * 2), height = (int)Math.Round(el.ActualHeight * 2);
            var rtb = new RenderTargetBitmap(width, height, 192, 192, PixelFormats.Pbgra32);
            rtb.Render(el);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(rtb));
            using (var fs = File.Create(file)) enc.Save(fs);
        }
    }
}
