using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Management;
using System.Reflection;
using System.Text.RegularExpressions;

namespace Qub
{
    public class DriverScanResult
    {
        public List<DriverItem> Available = new List<DriverItem>();
        public List<DriverItem> Missing = new List<DriverItem>();
        public List<DriverItem> Installed = new List<DriverItem>();
        public int DeviceCount;
        public string UpdateError;
    }

    public class DriverInstallSummary
    {
        public int Succeeded;
        public int Failed;
        public bool RebootRequired;
    }

    /// <summary>
    /// Finds devices and drivers through WMI and finds driver updates through the
    /// Windows Update Agent API (the same source Windows itself uses).
    /// </summary>
    public static class DriverService
    {
        class Device
        {
            public string Id, Name, Class, Manufacturer;
            public string[] HardwareIds = new string[0];
            public int ErrorCode;
        }

        class SignedDriver
        {
            public string DeviceId, Name, Class, Manufacturer, Version;
            public DateTime Date;
        }

        static object session;

        static readonly HashSet<string> NoiseClasses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "VOLUMESNAPSHOT", "VOLUME", "LEGACYDRIVER", "SOFTWAREDEVICE", "SOFTWARECOMPONENT", "PRINTQUEUE", "WPD"
        };

        // Codes that are not driver problems: 22 = disabled by user, 45 = not connected.
        static readonly HashSet<int> IgnoredCodes = new HashSet<int> { 0, 22, 45 };

        public static DriverScanResult Scan(Action<string> progress)
        {
            var result = new DriverScanResult();

            progress("Reading hardware devices…");
            var devices = ReadDevices();
            result.DeviceCount = devices.Count;

            var hwToDevice = new Dictionary<string, Device>(StringComparer.OrdinalIgnoreCase);
            foreach (var d in devices)
                foreach (var hw in d.HardwareIds)
                    if (!hwToDevice.ContainsKey(hw)) hwToDevice[hw] = d;

            progress("Reading installed drivers…");
            var signed = ReadSignedDrivers();
            var byDevice = new Dictionary<string, SignedDriver>(StringComparer.OrdinalIgnoreCase);
            foreach (var s in signed)
                if (s.DeviceId != null && !byDevice.ContainsKey(s.DeviceId)) byDevice[s.DeviceId] = s;

            foreach (var s in signed)
            {
                if (string.IsNullOrEmpty(s.Name) || string.IsNullOrEmpty(s.Version) || NoiseClasses.Contains(s.Class ?? "")) continue;
                var item = new DriverItem
                {
                    DeviceName = s.Name,
                    Manufacturer = s.Manufacturer ?? "",
                    Category = PrettyClass(s.Class),
                    CurrentVersion = s.Version,
                    CurrentDate = DateText(s.Date),
                    NewVersion = "—",
                    NewDate = "",
                    DeviceId = s.DeviceId,
                    Kind = DriverKind.Installed
                };
                item.ApplyKindChip();
                result.Installed.Add(item);
            }
            result.Installed = result.Installed.OrderBy(i => i.Category).ThenBy(i => i.DeviceName).ToList();

            progress("Checking Windows Update for drivers. This can take a minute…");
            var coveredDevices = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                dynamic ses = GetSession();
                dynamic searcher = ses.CreateUpdateSearcher();
                try { searcher.Online = true; } catch { }
                try { searcher.ServerSelection = 2; } catch { } // ssWindowsUpdate
                dynamic found = searcher.Search("IsInstalled=0 and Type='Driver' and IsHidden=0");
                object updates = found.Updates;
                int count = (int)((dynamic)updates).Count;
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                for (int i = 0; i < count; i++)
                {
                    dynamic u = ComItem(updates, i);
                    string updateId = S(() => u.Identity.UpdateID) ?? Guid.NewGuid().ToString();
                    if (!seen.Add(updateId)) continue;

                    string title = S(() => u.Title) ?? "Driver update";
                    var item = new DriverItem
                    {
                        Update = (object)u,
                        UpdateId = updateId,
                        DeviceName = S(() => u.DriverModel) ?? title,
                        Manufacturer = S(() => u.DriverManufacturer) ?? "",
                        Category = PrettyClass(S(() => u.DriverClass)),
                        HardwareId = S(() => u.DriverHardwareID),
                        NewVersion = VersionFromTitle(title),
                        CurrentVersion = "—",
                        CurrentDate = ""
                    };
                    try { item.NewDate = DateText((DateTime)u.DriverVerDate); } catch { item.NewDate = ""; }

                    bool browseOnly = false;
                    try { browseOnly = (bool)u.BrowseOnly; } catch { }

                    Device dev;
                    if (item.HardwareId != null && hwToDevice.TryGetValue(item.HardwareId, out dev))
                    {
                        item.DeviceId = dev.Id;
                        coveredDevices.Add(dev.Id);
                        SignedDriver sd;
                        if (byDevice.TryGetValue(dev.Id, out sd))
                        {
                            item.CurrentVersion = sd.Version ?? "—";
                            item.CurrentDate = DateText(sd.Date);
                        }
                        if (dev.ErrorCode == 28)
                        {
                            item.Kind = DriverKind.Missing;
                            item.CurrentVersion = "Not installed";
                            if (!string.IsNullOrEmpty(dev.Name)) item.DeviceName = dev.Name;
                        }
                        else item.Kind = browseOnly ? DriverKind.Optional : DriverKind.Update;
                    }
                    else item.Kind = browseOnly ? DriverKind.Optional : DriverKind.Update;

                    item.ApplyKindChip();
                    item.IsSelected = item.Kind != DriverKind.Optional;
                    result.Available.Add(item);
                    if (item.Kind == DriverKind.Missing) result.Missing.Add(item);
                }
            }
            catch (Exception ex)
            {
                result.UpdateError = ex.InnerException != null ? ex.InnerException.Message : ex.Message;
                Log.Write("Windows Update search failed: " + ex);
            }

            progress("Checking for devices without working drivers…");
            foreach (var d in devices)
            {
                if (IgnoredCodes.Contains(d.ErrorCode) || coveredDevices.Contains(d.Id)) continue;
                var item = new DriverItem
                {
                    DeviceName = string.IsNullOrEmpty(d.Name) ? "Unknown device" : d.Name,
                    Manufacturer = string.IsNullOrEmpty(d.Manufacturer) ? (d.HardwareIds.Length > 0 ? d.HardwareIds[0] : d.Id) : d.Manufacturer,
                    Category = PrettyClass(d.Class),
                    CurrentVersion = d.ErrorCode == 28 ? "Not installed" : "Not working",
                    CurrentDate = "",
                    NewVersion = "Not on Windows Update",
                    NewDate = "",
                    DeviceId = d.Id,
                    HardwareId = d.HardwareIds.Length > 0 ? d.HardwareIds[0] : d.Id,
                    ErrorCode = d.ErrorCode,
                    Kind = d.ErrorCode == 28 ? DriverKind.Missing : DriverKind.Problem
                };
                item.ApplyKindChip();
                result.Missing.Add(item);
            }

            result.Available = result.Available
                .OrderBy(a => a.Kind == DriverKind.Missing ? 0 : a.Kind == DriverKind.Update ? 1 : 2)
                .ThenBy(a => a.DeviceName).ToList();
            return result;
        }

        public static DriverInstallSummary Install(IList<DriverItem> items, Action<DriverItem, DriverPhase> report)
        {
            var summary = new DriverInstallSummary();
            dynamic ses = GetSession();
            Type collType = Type.GetTypeFromProgID("Microsoft.Update.UpdateColl");

            foreach (var item in items) report(item, DriverPhase.Queued);

            foreach (var item in items)
            {
                try
                {
                    dynamic u = item.Update;
                    try { if (!(bool)u.EulaAccepted) u.AcceptEula(); } catch { }

                    object coll = Activator.CreateInstance(collType);
                    ((dynamic)coll).Add(u);

                    report(item, DriverPhase.Downloading);
                    dynamic downloader = ses.CreateUpdateDownloader();
                    SetRef(downloader, "Updates", coll);
                    dynamic dr = downloader.Download();
                    int code = Convert.ToInt32((object)dr.ResultCode);
                    if (code != 2 && code != 3) throw new Exception("Download failed (result " + code + ")");

                    report(item, DriverPhase.Installing);
                    dynamic installer = ses.CreateUpdateInstaller();
                    SetRef(installer, "Updates", coll);
                    try { installer.ForceQuiet = true; } catch { }
                    dynamic ir = installer.Install();
                    code = Convert.ToInt32((object)ir.ResultCode);
                    try { if ((bool)ir.RebootRequired) summary.RebootRequired = true; } catch { }
                    if (code != 2 && code != 3) throw new Exception("Install failed (result " + code + ")");

                    summary.Succeeded++;
                    report(item, DriverPhase.Installed);
                    Log.Write("Installed driver: " + item.DeviceName + " " + item.NewVersion);
                }
                catch (Exception ex)
                {
                    summary.Failed++;
                    report(item, DriverPhase.Failed);
                    Log.Write("Driver install failed: " + item.DeviceName + " - " + ex);
                }
            }
            return summary;
        }

        /// <summary>Creates a system restore point. Returns false when System Protection is off.</summary>
        public static bool CreateRestorePoint(string description)
        {
            try
            {
                var scope = new ManagementScope(@"\\.\root\default");
                using (var mc = new ManagementClass(scope, new ManagementPath("SystemRestore"), null))
                {
                    var p = mc.GetMethodParameters("CreateRestorePoint");
                    p["Description"] = description;
                    p["RestorePointType"] = 10;   // DEVICE_DRIVER_INSTALL
                    p["EventType"] = 100;         // BEGIN_SYSTEM_CHANGE
                    var outp = mc.InvokeMethod("CreateRestorePoint", p, null);
                    return outp != null && Convert.ToUInt32(outp["ReturnValue"]) == 0;
                }
            }
            catch (Exception ex)
            {
                Log.Write("Restore point failed: " + ex.Message);
                return false;
            }
        }

        // ------------------------------------------------------------ helpers

        static object GetSession()
        {
            if (session == null)
            {
                Type t = Type.GetTypeFromProgID("Microsoft.Update.Session");
                if (t == null) throw new InvalidOperationException("Windows Update Agent is not available on this PC.");
                dynamic s = Activator.CreateInstance(t);
                try { s.ClientApplicationID = AppInfo.Name; } catch { }
                session = s;
            }
            return session;
        }

        static List<Device> ReadDevices()
        {
            var list = new List<Device>();
            try
            {
                using (var searcher = new ManagementObjectSearcher("SELECT DeviceID, Name, PNPClass, Manufacturer, HardwareID, ConfigManagerErrorCode FROM Win32_PnPEntity"))
                foreach (ManagementObject mo in searcher.Get())
                {
                    using (mo)
                    {
                        var d = new Device
                        {
                            Id = mo["DeviceID"] as string,
                            Name = mo["Name"] as string,
                            Class = mo["PNPClass"] as string,
                            Manufacturer = mo["Manufacturer"] as string,
                            HardwareIds = (mo["HardwareID"] as string[]) ?? new string[0]
                        };
                        try { d.ErrorCode = Convert.ToInt32(mo["ConfigManagerErrorCode"]); } catch { }
                        if (d.Id != null) list.Add(d);
                    }
                }
            }
            catch (Exception ex) { Log.Write("Device scan failed: " + ex.Message); }
            return list;
        }

        static List<SignedDriver> ReadSignedDrivers()
        {
            var list = new List<SignedDriver>();
            try
            {
                using (var searcher = new ManagementObjectSearcher("SELECT DeviceID, DeviceName, DeviceClass, Manufacturer, DriverVersion, DriverDate FROM Win32_PnPSignedDriver"))
                foreach (ManagementObject mo in searcher.Get())
                {
                    using (mo)
                    {
                        var s = new SignedDriver
                        {
                            DeviceId = mo["DeviceID"] as string,
                            Name = mo["DeviceName"] as string,
                            Class = mo["DeviceClass"] as string,
                            Manufacturer = mo["Manufacturer"] as string,
                            Version = mo["DriverVersion"] as string
                        };
                        string date = mo["DriverDate"] as string;
                        if (!string.IsNullOrEmpty(date))
                        {
                            try { s.Date = ManagementDateTimeConverter.ToDateTime(date); } catch { }
                        }
                        list.Add(s);
                    }
                }
            }
            catch (Exception ex) { Log.Write("Driver list failed: " + ex.Message); }
            return list;
        }

        static object ComItem(object collection, int index)
        {
            return collection.GetType().InvokeMember("Item", BindingFlags.GetProperty, null, collection, new object[] { index });
        }

        static void SetRef(object target, string property, object value)
        {
            try
            {
                target.GetType().InvokeMember(property, BindingFlags.PutRefDispProperty, null, target, new[] { value });
            }
            catch
            {
                target.GetType().InvokeMember(property, BindingFlags.SetProperty, null, target, new[] { value });
            }
        }

        static string S(Func<object> getter)
        {
            try
            {
                object o = getter();
                if (o == null) return null;
                string s = o.ToString().Trim();
                return s.Length == 0 ? null : s;
            }
            catch { return null; }
        }

        static string DateText(DateTime d)
        {
            return d == DateTime.MinValue || d.Year < 1990 ? "" : d.ToString("yyyy.MM.dd");
        }

        static string VersionFromTitle(string title)
        {
            if (string.IsNullOrEmpty(title)) return "—";
            var m = Regex.Match(title, @"(\d+(\.\d+){1,4})\s*$");
            if (m.Success) return m.Groups[1].Value;
            m = Regex.Match(title, @"\d+(\.\d+){2,4}");
            return m.Success ? m.Value : "New version";
        }

        public static string PrettyClass(string cls)
        {
            if (string.IsNullOrEmpty(cls)) return "Other";
            switch (cls.ToUpperInvariant())
            {
                case "DISPLAY": return "Display";
                case "NET": return "Network";
                case "MEDIA": return "Audio & media";
                case "AUDIOENDPOINT": return "Audio endpoint";
                case "BLUETOOTH": return "Bluetooth";
                case "USB": return "USB";
                case "HIDCLASS": return "Input (HID)";
                case "KEYBOARD": return "Keyboard";
                case "MOUSE": return "Mouse";
                case "SYSTEM": return "System";
                case "HDC": return "Storage controller";
                case "SCSIADAPTER": return "Storage controller";
                case "DISKDRIVE": return "Disk drive";
                case "CAMERA": return "Camera";
                case "IMAGE": return "Imaging";
                case "PRINTER": return "Printer";
                case "MONITOR": return "Monitor";
                case "BIOMETRIC": return "Biometric";
                case "FIRMWARE": return "Firmware";
                case "SECURITYDEVICES": return "Security device";
                case "PROCESSOR": return "Processor";
                case "BATTERY": return "Battery";
                case "SENSOR": return "Sensor";
                case "EXTENSION": return "Extension";
                case "SOFTWARECOMPONENT": return "Software component";
                case "PORTS": return "Ports";
                case "COMPUTER": return "Computer";
                default:
                    var ti = CultureInfo.InvariantCulture.TextInfo;
                    return ti.ToTitleCase(cls.ToLowerInvariant());
            }
        }
    }
}
