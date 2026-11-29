using System;
using System.Collections.Generic;

namespace Qub
{
    /// <summary>
    /// Sample data used only by "--snapshot" mode to render the screenshots for the website and README.
    /// Never used during normal operation.
    /// </summary>
    public static class DemoData
    {
        public static SystemInfo System()
        {
            return new SystemInfo
            {
                Device = "Creator 15 Laptop", DeviceSub = "Studio Hardware Co.",
                Windows = "Windows 11 Pro", WindowsSub = "Build 26100  ·  64-bit",
                Cpu = "Intel Core Ultra 7 155H", CpuSub = "16 cores  ·  22 threads",
                Memory = "32 GB", MemorySub = "Installed RAM"
            };
        }

        static DriverItem D(string name, string maker, string cls, string cur, string curDate, string nv, string nvDate, DriverKind kind, bool installable)
        {
            var d = new DriverItem
            {
                DeviceName = name, Manufacturer = maker, Category = cls,
                CurrentVersion = cur, CurrentDate = curDate, NewVersion = nv, NewDate = nvDate,
                Kind = kind, ErrorCode = 10, HardwareId = "PCI\\VEN_0000&DEV_0000",
                Update = installable ? new object() : null
            };
            d.ApplyKindChip();
            d.IsSelected = installable && kind != DriverKind.Optional;
            return d;
        }

        public static DriverScanResult Drivers()
        {
            var r = new DriverScanResult { DeviceCount = 186 };
            r.Available.Add(D("PCI Simple Communications Controller", "Intel Corporation", "System", "Not installed", "", "2406.5.5.0", "2024.08.14", DriverKind.Missing, true));
            r.Available.Add(D("Intel(R) Arc(TM) Graphics", "Intel Corporation", "Display", "31.0.101.5186", "2023.12.20", "32.0.101.6078", "2024.10.02", DriverKind.Update, true));
            r.Available.Add(D("Intel(R) Wi-Fi 6E AX211 160MHz", "Intel Corporation", "Network", "23.10.0.8", "2023.06.30", "23.80.0.4", "2024.09.12", DriverKind.Update, true));
            r.Available.Add(D("Realtek High Definition Audio", "Realtek Semiconductor", "Audio & media", "6.0.9549.1", "2023.07.11", "6.0.9733.1", "2024.07.25", DriverKind.Update, true));
            r.Available.Add(D("Intel(R) Wireless Bluetooth(R)", "Intel Corporation", "Bluetooth", "23.10.0.2", "2023.06.30", "23.80.0.3", "2024.09.12", DriverKind.Update, true));
            r.Available.Add(D("Intel(R) Serial IO I2C Host Controller", "Intel Corporation", "System", "30.100.2237.26", "2022.09.13", "30.100.2417.30", "2024.05.03", DriverKind.Update, true));
            r.Available.Add(D("Precision Touchpad Device", "Synaptics", "Input (HID)", "19.5.35.8", "2023.03.02", "19.5.35.13", "2024.04.18", DriverKind.Optional, true));
            r.Available.Add(D("USB4 Host Router", "Intel Corporation", "USB", "1.0.0.12", "2023.05.09", "1.0.0.15", "2024.06.21", DriverKind.Optional, true));
            r.Missing.Add(r.Available[0]);
            r.Missing.Add(D("Unknown device", "ACPI\\VEN_SMO&DEV_8810", "Other", "Not working", "", "Not on Windows Update", "", DriverKind.Problem, false));
            for (int i = 0; i < 24; i++)
                r.Installed.Add(D("System device " + (i + 1), "Microsoft", "System", "10.0.26100.1", "2006.06.21", "—", "", DriverKind.Installed, false));
            return r;
        }

        static AppItem A(string name, string pub, string ver, int y, int m, int d, long mb)
        {
            return new AppItem
            {
                Name = name, Publisher = pub, Version = ver,
                InstallDate = new DateTime(y, m, d), SizeBytes = mb * 1024 * 1024,
                RegHive = "HKEY_LOCAL_MACHINE", RegKeyPath = "demo\\" + name
            };
        }

        public static List<AppItem> Apps()
        {
            return new List<AppItem>
            {
                A("7-Zip 24.08 (x64)", "Igor Pavlov", "24.08", 2024, 9, 2, 6),
                A("Audacity 3.6.4", "Audacity Team", "3.6.4", 2024, 10, 11, 74),
                A("Blender", "Blender Foundation", "4.2.3", 2024, 10, 21, 1180),
                A("Docker Desktop", "Docker Inc.", "4.35.1", 2024, 11, 4, 3100),
                A("GIMP 2.10.38", "The GIMP Team", "2.10.38", 2024, 5, 19, 412),
                A("Git", "The Git Development Community", "2.47.0", 2024, 10, 9, 340),
                A("Inkscape", "Inkscape Project", "1.4.0", 2024, 10, 14, 520),
                A("LibreOffice 24.8", "The Document Foundation", "24.8.2.1", 2024, 9, 27, 690),
                A("Mozilla Firefox (x64 en-US)", "Mozilla", "132.0.1", 2024, 11, 6, 248),
                A("Notepad++ (64-bit x64)", "Notepad++ Team", "8.7.1", 2024, 10, 30, 15),
                A("OBS Studio", "OBS Project", "30.2.3", 2024, 8, 29, 486),
                A("Python 3.13.0 (64-bit)", "Python Software Foundation", "3.13.150.0", 2024, 10, 8, 102),
                A("VLC media player", "VideoLAN", "3.0.21", 2024, 6, 10, 165)
            };
        }

        static LeftoverItem L(LeftoverKind k, string path, long kb, bool safe)
        {
            return new LeftoverItem { Kind = k, Path = path, SizeBytes = kb * 1024, Safe = safe, IsSelected = safe };
        }

        public static List<LeftoverItem> Leftovers()
        {
            return new List<LeftoverItem>
            {
                L(LeftoverKind.Folder, @"C:\Program Files\OBS Studio", 38400, true),
                L(LeftoverKind.Folder, @"C:\Users\Alex\AppData\Roaming\obs-studio", 12700, true),
                L(LeftoverKind.Folder, @"C:\ProgramData\obs-studio-hook", 2900, true),
                L(LeftoverKind.Shortcut, @"C:\Users\Public\Desktop\OBS Studio.lnk", 2, true),
                L(LeftoverKind.RegistryKey, @"HKEY_CURRENT_USER\SOFTWARE\OBS Studio", 0, true),
                L(LeftoverKind.RegistryKey, @"HKEY_LOCAL_MACHINE\SOFTWARE\OBS Studio", 0, true),
                L(LeftoverKind.RegistryKey, @"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\OBS Studio", 0, true),
                L(LeftoverKind.Service, "OBSVirtualCam  —  C:\\Program Files\\OBS Studio\\bin\\64bit\\obs-virtualcam.exe", 0, false),
                L(LeftoverKind.Task, @"\OBS Studio Update Check", 0, false)
            };
        }
    }
}
