using System;
using System.Windows;
using System.Windows.Media;

namespace Qub
{
    // ---------------------------------------------------------------- Drivers

    public enum DriverKind { Update, Optional, Missing, Problem, Installed }

    public enum DriverPhase { Queued, Downloading, Installing, Installed, Failed }

    public class DriverItem : Observable
    {
        bool isSelected;
        string chipText;
        Brush chipBg, chipFg;

        public string DeviceName { get; set; }
        public string Manufacturer { get; set; }
        public string Category { get; set; }
        public string CurrentVersion { get; set; }
        public string CurrentDate { get; set; }
        public string NewVersion { get; set; }
        public string NewDate { get; set; }
        public string HardwareId { get; set; }
        public string DeviceId { get; set; }
        public string UpdateId { get; set; }
        public DriverKind Kind { get; set; }
        public int ErrorCode { get; set; }

        /// <summary>The Windows Update COM object (IWindowsDriverUpdate) when installable.</summary>
        public object Update { get; set; }

        public bool IsSelectable { get { return Update != null; } }

        public bool IsSelected
        {
            get { return isSelected; }
            set { Set(ref isSelected, value && IsSelectable); }
        }

        public Visibility CheckVisibility { get { return IsSelectable ? Visibility.Visible : Visibility.Hidden; } }
        public Visibility SearchVisibility { get { return !IsSelectable && (Kind == DriverKind.Missing || Kind == DriverKind.Problem) ? Visibility.Visible : Visibility.Collapsed; } }
        public Visibility ChipVisibility { get { return SearchVisibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible; } }

        public string ChipText { get { return chipText; } }
        public Brush ChipBg { get { return chipBg; } }
        public Brush ChipFg { get { return chipFg; } }

        public void ApplyKindChip()
        {
            switch (Kind)
            {
                case DriverKind.Update: SetChip("Update", "#FDEBB0", "#7A5A26"); break;
                case DriverKind.Optional: SetChip("Optional", "#E9E4E0", "#2E2F33"); break;
                case DriverKind.Missing: SetChip("Missing driver", "#F3EAEA", "#7E5A5A"); break;
                case DriverKind.Problem: SetChip("Error " + ErrorCode, "#F3EAEA", "#7E5A5A"); break;
                default: SetChip("Current", "#F5F4F2", "#6E6A66"); break;
            }
        }

        public void SetPhase(DriverPhase phase)
        {
            switch (phase)
            {
                case DriverPhase.Queued: SetChip("Queued", "#E9E4E0", "#2E2F33"); break;
                case DriverPhase.Downloading: SetChip("Downloading", "#0C0F14", "#FFFFFF"); break;
                case DriverPhase.Installing: SetChip("Installing", "#0C0F14", "#FDEBB0"); break;
                case DriverPhase.Installed: SetChip("Installed", "#A87C3A", "#FFFFFF"); break;
                case DriverPhase.Failed: SetChip("Failed", "#F3EAEA", "#7E5A5A"); break;
            }
        }

        public void SetChip(string text, string bg, string fg)
        {
            chipText = text; chipBg = Ui.Hex(bg); chipFg = Ui.Hex(fg);
            Raise("ChipText"); Raise("ChipBg"); Raise("ChipFg");
        }
    }

    // ---------------------------------------------------------------- Programs

    public class AppItem : Observable
    {
        ImageSource icon;

        public string Name { get; set; }
        public string Publisher { get; set; }
        public string Version { get; set; }
        public DateTime InstallDate { get; set; }
        public long SizeBytes { get; set; }
        public string InstallLocation { get; set; }
        public string UninstallString { get; set; }
        public string QuietUninstallString { get; set; }
        public string DisplayIcon { get; set; }
        /// <summary>"HKEY_LOCAL_MACHINE" or "HKEY_CURRENT_USER"</summary>
        public string RegHive { get; set; }
        /// <summary>Path below the hive, e.g. SOFTWARE\WOW6432Node\Microsoft\...\Uninstall\{GUID}</summary>
        public string RegKeyPath { get; set; }

        public string PublisherText { get { return string.IsNullOrEmpty(Publisher) ? "Unknown publisher" : Publisher; } }
        public string SizeText { get { return Fmt.Size(SizeBytes); } }
        public string InstallDateText { get { return InstallDate == DateTime.MinValue ? "—" : InstallDate.ToString("yyyy.MM.dd"); } }
        public string Initial { get { return string.IsNullOrEmpty(Name) ? "?" : Name.Substring(0, 1).ToUpperInvariant(); } }
        public string RegFullPath { get { return RegHive + "\\" + RegKeyPath; } }

        public ImageSource Icon
        {
            get { return icon; }
            set { if (Set(ref icon, value)) Raise("InitialVisibility"); }
        }

        public Visibility InitialVisibility { get { return icon == null ? Visibility.Visible : Visibility.Collapsed; } }
    }

    // ---------------------------------------------------------------- Leftovers

    public enum LeftoverKind { Folder, File, Shortcut, RegistryKey, Service, Task }

    public class LeftoverItem : Observable
    {
        bool isSelected;

        public LeftoverKind Kind { get; set; }
        public string Path { get; set; }
        /// <summary>Service name or scheduled task path, when relevant.</summary>
        public string Extra { get; set; }
        public long SizeBytes { get; set; }
        public bool Safe { get; set; }

        public bool IsSelected
        {
            get { return isSelected; }
            set { Set(ref isSelected, value); }
        }

        public string SizeText { get { return SizeBytes > 0 ? Fmt.Size(SizeBytes) : ""; } }
        public string ChipText { get { return Safe ? "Safe" : "Review"; } }
        public Brush ChipBg { get { return Ui.Hex(Safe ? "#FDEBB0" : "#F3EAEA"); } }
        public Brush ChipFg { get { return Ui.Hex(Safe ? "#7A5A26" : "#7E5A5A"); } }

        public string KindText
        {
            get
            {
                switch (Kind)
                {
                    case LeftoverKind.Folder: return "Folder";
                    case LeftoverKind.File: return "File";
                    case LeftoverKind.Shortcut: return "Shortcut";
                    case LeftoverKind.RegistryKey: return "Registry key";
                    case LeftoverKind.Service: return "Service";
                    default: return "Scheduled task";
                }
            }
        }

        public string KindGlyph
        {
            get
            {
                switch (Kind)
                {
                    case LeftoverKind.Folder: return "";
                    case LeftoverKind.File: return "";
                    case LeftoverKind.Shortcut: return "";
                    case LeftoverKind.RegistryKey: return "";
                    case LeftoverKind.Service: return "";
                    default: return "";
                }
            }
        }
    }

    public class CleanResult
    {
        public int Removed;
        public int Scheduled;
        public int Failed;
    }
}
