using System;
using System.Management;

namespace Qub
{
    public class SystemInfo
    {
        public string Device = "—", DeviceSub = " ";
        public string Windows = "—", WindowsSub = " ";
        public string Cpu = "—", CpuSub = " ";
        public string Memory = "—", MemorySub = " ";

        public static SystemInfo Read()
        {
            var s = new SystemInfo();
            try
            {
                using (var q = new ManagementObjectSearcher("SELECT Manufacturer, Model, TotalPhysicalMemory FROM Win32_ComputerSystem"))
                foreach (ManagementObject mo in q.Get())
                {
                    s.Device = (Convert.ToString(mo["Model"]) ?? "").Trim();
                    s.DeviceSub = (Convert.ToString(mo["Manufacturer"]) ?? "").Trim();
                    ulong mem = Convert.ToUInt64(mo["TotalPhysicalMemory"]);
                    s.Memory = Math.Round(mem / 1073741824.0) + " GB";
                    s.MemorySub = "Installed RAM";
                }
            }
            catch { }
            try
            {
                using (var q = new ManagementObjectSearcher("SELECT Caption, BuildNumber, OSArchitecture FROM Win32_OperatingSystem"))
                foreach (ManagementObject mo in q.Get())
                {
                    s.Windows = (Convert.ToString(mo["Caption"]) ?? "").Replace("Microsoft ", "").Trim();
                    s.WindowsSub = "Build " + mo["BuildNumber"] + "  ·  " + mo["OSArchitecture"];
                }
            }
            catch { }
            try
            {
                using (var q = new ManagementObjectSearcher("SELECT Name, NumberOfCores, NumberOfLogicalProcessors FROM Win32_Processor"))
                foreach (ManagementObject mo in q.Get())
                {
                    s.Cpu = System.Text.RegularExpressions.Regex.Replace(Convert.ToString(mo["Name"]) ?? "", @"\s+", " ")
                        .Replace("(R)", "").Replace("(TM)", "").Replace(" CPU", "").Trim();
                    s.CpuSub = mo["NumberOfCores"] + " cores  ·  " + mo["NumberOfLogicalProcessors"] + " threads";
                    break;
                }
            }
            catch { }
            return s;
        }
    }
}
