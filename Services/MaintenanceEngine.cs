using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;
using MouAlaCare.Models;

namespace MouAlaCare.Services
{
    public static class MaintenanceEngine
    {
        // Native Win32 P/Invoke for direct NVMe SMART Log Page 0x02 (100% HVCI & Defender safe)
        private const uint GENERIC_READ = 0x80000000;
        private const uint GENERIC_WRITE = 0x40000000;
        private const uint FILE_SHARE_READ = 0x00000001;
        private const uint FILE_SHARE_WRITE = 0x00000002;
        private const uint OPEN_EXISTING = 3;
        private const uint IOCTL_STORAGE_QUERY_PROPERTY = 0x002D1400;

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern SafeFileHandle CreateFile(
            string lpFileName,
            uint dwDesiredAccess,
            uint dwShareMode,
            IntPtr lpSecurityAttributes,
            uint dwCreationDisposition,
            uint dwFlagsAndAttributes,
            IntPtr hTemplateFile);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool DeviceIoControl(
            SafeFileHandle hDevice,
            uint dwIoControlCode,
            byte[] lpInBuffer,
            int nInBufferSize,
            byte[] lpOutBuffer,
            int nOutBufferSize,
            out int lpBytesReturned,
            IntPtr lpOverlapped);

        private class RawSmartMetrics
        {
            public int? RemainingHealthPct;
            public int? WearPct;
            public double? TempC;
            public ulong? PowerOnHours;
            public long? MediaErrors;
            public string Source;
        }

        // Tier 1: Direct NVMe SMART/Health Information Log (Log Page 0x02) via IOCTL_STORAGE_QUERY_PROPERTY
        private static RawSmartMetrics ReadNvmeDirectSmart(int diskNumber)
        {
            try
            {
                string devicePath = $@"\\.\PhysicalDrive{diskNumber}";
                using (var handle = CreateFile(devicePath, GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero))
                {
                    if (handle == null || handle.IsInvalid) return null;

                    // Try StorageAdapterProtocolSpecificProperty (49) first, then StorageDeviceProtocolSpecificProperty (50)
                    foreach (uint propId in new uint[] { 49, 50 })
                    {
                        byte[] buffer = new byte[1024];
                        BitConverter.GetBytes(propId).CopyTo(buffer, 0);          // PropertyId
                        BitConverter.GetBytes(0u).CopyTo(buffer, 4);              // QueryType = PropertyStandardQuery
                        // STORAGE_PROTOCOL_SPECIFIC_DATA at offset 8 (40 bytes)
                        BitConverter.GetBytes(3u).CopyTo(buffer, 8);              // ProtocolType = ProtocolTypeNvme (3)
                        BitConverter.GetBytes(2u).CopyTo(buffer, 12);             // DataType = NVMeDataTypeLogPage (2)
                        BitConverter.GetBytes(2u).CopyTo(buffer, 16);             // ProtocolDataRequestValue = 0x02 (Health Info)
                        BitConverter.GetBytes(0u).CopyTo(buffer, 20);             // SubValue = 0
                        BitConverter.GetBytes(40u).CopyTo(buffer, 24);            // ProtocolDataOffset = 40
                        BitConverter.GetBytes(512u).CopyTo(buffer, 28);           // ProtocolDataLength = 512

                        if (DeviceIoControl(handle, IOCTL_STORAGE_QUERY_PROPERTY, buffer, buffer.Length, buffer, buffer.Length, out int returned, IntPtr.Zero) && returned >= 560)
                        {
                            int dataOffset = 8 + (int)BitConverter.ToUInt32(buffer, 24);
                            int dataLen = (int)BitConverter.ToUInt32(buffer, 28);
                            if (dataOffset >= 48 && dataLen >= 176 && dataOffset + dataLen <= buffer.Length)
                            {
                                ushort tempKelvin = BitConverter.ToUInt16(buffer, dataOffset + 1);
                                byte pctUsed = buffer[dataOffset + 5];
                                ulong powerOnHours = BitConverter.ToUInt64(buffer, dataOffset + 128);
                                ulong mediaErrors = BitConverter.ToUInt64(buffer, dataOffset + 160);

                                double? tempC = (tempKelvin > 273 && tempKelvin < 400) ? (tempKelvin - 273.0) : (double?)null;
                                int wear = Math.Min(100, (int)pctUsed);
                                int remain = Math.Max(0, 100 - wear);

                                return new RawSmartMetrics
                                {
                                    WearPct = wear,
                                    RemainingHealthPct = remain,
                                    TempC = tempC,
                                    PowerOnHours = powerOnHours > 0 ? powerOnHours : (ulong?)null,
                                    MediaErrors = (long)Math.Min(mediaErrors, (ulong)long.MaxValue),
                                    Source = "NVMe SMART"
                                };
                            }
                        }
                    }
                }
            }
            catch { }
            return null;
        }

        // Tier 2: Direct SATA/AHCI ATAPI SMART Attribute Table via root\WMI MSStorageDriver_ATAPISmartData
        private static Dictionary<int, RawSmartMetrics> ReadSataAtapiSmartMap()
        {
            var result = new Dictionary<int, RawSmartMetrics>();
            try
            {
                // Map Disk Index -> normalized PNPDeviceID via Win32_DiskDrive
                var pnpByIndex = new Dictionary<int, string>();
                using (var s = new ManagementObjectSearcher(@"root\cimv2", "SELECT Index, PNPDeviceID FROM Win32_DiskDrive"))
                {
                    foreach (ManagementObject o in s.Get())
                    {
                        if (o["Index"] != null && o["PNPDeviceID"] != null)
                        {
                            int idx = Convert.ToInt32(o["Index"]);
                            pnpByIndex[idx] = o["PNPDeviceID"].ToString().Trim().ToUpperInvariant();
                        }
                    }
                }

                using (var s = new ManagementObjectSearcher(@"root\WMI", "SELECT InstanceName, VendorSpecific FROM MSStorageDriver_ATAPISmartData"))
                {
                    foreach (ManagementObject o in s.Get())
                    {
                        string inst = (o["InstanceName"]?.ToString() ?? "").Trim().ToUpperInvariant();
                        if (!(o["VendorSpecific"] is byte[] raw) || raw.Length < 362) continue;

                        int matchedIndex = -1;
                        foreach (var kv in pnpByIndex)
                        {
                            if (inst.StartsWith(kv.Value, StringComparison.OrdinalIgnoreCase) ||
                                kv.Value.StartsWith(inst.TrimEnd('0').TrimEnd('_'), StringComparison.OrdinalIgnoreCase))
                            {
                                matchedIndex = kv.Key;
                                break;
                            }
                        }
                        if (matchedIndex < 0) continue;

                        var attrs = new Dictionary<byte, (byte Current, byte Worst, ulong RawVal)>();
                        for (int offset = 2; offset + 12 <= raw.Length; offset += 12)
                        {
                            byte id = raw[offset];
                            if (id == 0) continue;
                            byte current = raw[offset + 3];
                            byte worst = raw[offset + 4];
                            ulong rawVal = 0;
                            for (int b = 0; b < 6; b++)
                                rawVal |= ((ulong)raw[offset + 5 + b]) << (8 * b);
                            attrs[id] = (current, worst, rawVal);
                        }

                        var m = new RawSmartMetrics { Source = "SATA SMART" };

                        // SSD Remaining Life % attributes (priority order matching CrystalDiskInfo)
                        // 231 (0xE7): SSD Life Left | 233 (0xE9): Media Wearout | 245 (0xF5): Remaining Life
                        // 177 (0xB1): Samsung Wear Leveling | 173 (0xAD): WD/SanDisk Wear Leveling | 202 (0xCA): Crucial % Lifetime Used
                        if (attrs.TryGetValue(231, out var a231) && a231.Current <= 100)
                        {
                            m.RemainingHealthPct = a231.Current;
                            m.WearPct = 100 - a231.Current;
                        }
                        else if (attrs.TryGetValue(233, out var a233) && a233.Current <= 100)
                        {
                            m.RemainingHealthPct = a233.Current;
                            m.WearPct = 100 - a233.Current;
                        }
                        else if (attrs.TryGetValue(245, out var a245) && a245.Current <= 100)
                        {
                            m.RemainingHealthPct = a245.Current;
                            m.WearPct = 100 - a245.Current;
                        }
                        else if (attrs.TryGetValue(202, out var a202))
                        {
                            int rem = a202.Current <= 100 ? a202.Current : Math.Max(0, 100 - (int)Math.Min(100, a202.RawVal & 0xFF));
                            m.RemainingHealthPct = rem;
                            m.WearPct = 100 - rem;
                        }
                        else if (attrs.TryGetValue(177, out var a177) && a177.Current <= 100)
                        {
                            m.RemainingHealthPct = a177.Current;
                            m.WearPct = 100 - a177.Current;
                        }
                        else if (attrs.TryGetValue(173, out var a173) && a173.Current <= 100)
                        {
                            m.RemainingHealthPct = a173.Current;
                            m.WearPct = 100 - a173.Current;
                        }

                        // Temperature: 194 (0xC2) or 190 (0xBE)
                        if (attrs.TryGetValue(194, out var a194))
                        {
                            int t = (int)(a194.RawVal & 0xFF);
                            if (t > 5 && t < 110) m.TempC = t;
                        }
                        else if (attrs.TryGetValue(190, out var a190))
                        {
                            int t = (int)(a190.RawVal & 0xFF);
                            if (t > 5 && t < 110) m.TempC = t;
                        }

                        // Power-On Hours: 9 (0x09)
                        if (attrs.TryGetValue(9, out var a9))
                        {
                            ulong hrs = a9.RawVal & 0xFFFFFFFF;
                            if (hrs > 0) m.PowerOnHours = hrs;
                        }

                        // Bad sectors / uncorrectable errors: 5, 197, 198
                        long errs = 0;
                        if (attrs.TryGetValue(5, out var a5)) errs += (long)(a5.RawVal & 0xFFFF);
                        if (attrs.TryGetValue(197, out var a197)) errs += (long)(a197.RawVal & 0xFFFF);
                        if (attrs.TryGetValue(198, out var a198)) errs += (long)(a198.RawVal & 0xFFFF);
                        m.MediaErrors = errs;

                        result[matchedIndex] = m;
                    }
                }
            }
            catch { }
            return result;
        }

        // ====================================================================
        // REAL SMART DISK HEALTH (NVMe IOCTL + SATA ATAPI + Storage WMI)
        // ====================================================================
        private static Dictionary<int, List<string>> GetDiskDriveLettersMap()
        {
            var map = new Dictionary<int, List<string>>();
            try
            {
                using (var drives = new ManagementObjectSearcher(@"root\cimv2", "SELECT Index, DeviceID FROM Win32_DiskDrive"))
                {
                    foreach (ManagementObject drive in drives.Get())
                    {
                        if (drive["Index"] == null) continue;
                        int idx = Convert.ToInt32(drive["Index"]);
                        var letters = new List<string>();
                        try
                        {
                            foreach (ManagementObject part in drive.GetRelated("Win32_DiskPartition"))
                            {
                                foreach (ManagementObject ld in part.GetRelated("Win32_LogicalDisk"))
                                {
                                    string id = ld["DeviceID"]?.ToString();
                                    if (!string.IsNullOrWhiteSpace(id) && !letters.Contains(id))
                                        letters.Add(id);
                                }
                            }
                        }
                        catch { }
                        map[idx] = letters.OrderBy(x => x).ToList();
                    }
                }
            }
            catch { }
            return map;
        }

        public static List<DiskSmartRow> GetDiskSmartInfo(bool arabic)
        {
            var rows = new List<DiskSmartRow>();
            var sataMap = ReadSataAtapiSmartMap();
            var lettersMap = GetDiskDriveLettersMap();

            try
            {
                using (var searcher = new ManagementObjectSearcher(@"ROOT\Microsoft\Windows\Storage",
                    "SELECT DeviceId, FriendlyName, MediaType, BusType, Size, HealthStatus FROM MSFT_PhysicalDisk"))
                {
                    foreach (ManagementObject disk in searcher.Get())
                    {
                        string devId = disk["DeviceId"]?.ToString() ?? "?";
                        int.TryParse(devId, out int diskNum);
                        string model = disk["FriendlyName"]?.ToString()?.Trim() ?? "Physical Disk";
                        int mediaCode = disk["MediaType"] != null ? Convert.ToInt32(disk["MediaType"]) : 0;
                        int busCode = disk["BusType"] != null ? Convert.ToInt32(disk["BusType"]) : 0;
                        ulong sizeBytes = disk["Size"] != null ? Convert.ToUInt64(disk["Size"]) : 0;
                        int healthCode = disk["HealthStatus"] != null ? Convert.ToInt32(disk["HealthStatus"]) : 0;

                        string bus = busCode switch
                        {
                            17 => "NVMe",
                            11 => "SATA",
                            7 => "USB",
                            10 => "SAS",
                            8 => "RAID",
                            3 => "ATA",
                            _ => "Standard"
                        };

                        string media = mediaCode switch
                        {
                            4 => bus == "NVMe" ? "NVMe SSD" : "SSD",
                            3 => "HDD",
                            5 => "SCM",
                            _ => bus == "NVMe" ? "NVMe SSD" : (arabic ? "غير محدد" : "Unspecified")
                        };

                        string health = healthCode switch
                        {
                            0 => arabic ? "سليم (Healthy)" : "Healthy",
                            1 => arabic ? "تحذير (Warning)" : "Warning",
                            2 => arabic ? "تالف (Unhealthy)" : "Unhealthy",
                            _ => arabic ? "غير معروف" : "Unknown"
                        };

                        // 1. Try direct NVMe SMART Log Page 0x02 first (matches CrystalDiskInfo 1:1)
                        RawSmartMetrics rawSmart = (busCode == 17 || media.Contains("NVMe"))
                            ? ReadNvmeDirectSmart(diskNum)
                            : null;

                        // 2. Fallback to SATA ATAPI SMART table if available
                        if (rawSmart == null && sataMap.TryGetValue(diskNum, out var sataSmart))
                        {
                            rawSmart = sataSmart;
                        }

                        // 3. Also read MSFT_StorageReliabilityCounter to fill any missing fields
                        double? tempC = rawSmart?.TempC;
                        int? wearPct = rawSmart?.WearPct;
                        int? remainPct = rawSmart?.RemainingHealthPct;
                        ulong? powerOnHours = rawSmart?.PowerOnHours;
                        long? errTotal = rawSmart?.MediaErrors;

                        try
                        {
                            foreach (ManagementObject rel in disk.GetRelated("MSFT_StorageReliabilityCounter"))
                            {
                                if (!tempC.HasValue && rel["Temperature"] != null)
                                {
                                    double t = Convert.ToDouble(rel["Temperature"]);
                                    if (t > 0 && t < 120) tempC = t;
                                }
                                if (!wearPct.HasValue && rel["Wear"] != null)
                                {
                                    int w = Convert.ToInt32(rel["Wear"]);
                                    // Only trust WMI Wear if > 0 (many drivers report 0 when unsupported)
                                    if (w > 0 && w <= 100)
                                    {
                                        wearPct = w;
                                        remainPct = Math.Max(0, 100 - w);
                                    }
                                }
                                if (!powerOnHours.HasValue && rel["PowerOnHours"] != null)
                                {
                                    ulong h = Convert.ToUInt64(rel["PowerOnHours"]);
                                    if (h > 0) powerOnHours = h;
                                }
                                if (!errTotal.HasValue)
                                {
                                    long e = 0;
                                    if (rel["ReadErrorsTotal"] != null) e += Convert.ToInt64(rel["ReadErrorsTotal"]);
                                    if (rel["WriteErrorsTotal"] != null) e += Convert.ToInt64(rel["WriteErrorsTotal"]);
                                    if (rel["ReadErrorsUncorrected"] != null) e += Convert.ToInt64(rel["ReadErrorsUncorrected"]);
                                    errTotal = e;
                                }
                                break;
                            }
                        }
                        catch { }

                        string remainText;
                        if (remainPct.HasValue)
                        {
                            int w = wearPct ?? Math.Max(0, 100 - remainPct.Value);
                            remainText = arabic ? $"{remainPct.Value}% (استهلاك {w}%)" : $"{remainPct.Value}% (Wear {w}%)";
                        }
                        else if (healthCode == 0)
                        {
                            // Never fake "100%" if the drive/controller didn't report a real SMART wear percentage
                            remainText = arabic ? "سليم (النسبة غير متاحة)" : "Good (N/A)";
                        }
                        else
                        {
                            remainText = "N/A";
                        }

                        rows.Add(new DiskSmartRow
                        {
                            DiskNumber = diskNum,
                            DiskIndex = "Disk " + devId,
                            DriveLetters = lettersMap.TryGetValue(diskNum, out var dl) && dl.Count > 0 ? string.Join(" ", dl) : "-",
                            Model = model,
                            MediaType = media,
                            BusType = bus,
                            SizeText = sizeBytes > 0 ? SystemEngine.FormatBytes(sizeBytes) : "-",
                            HealthStatus = health,
                            HealthRemainText = remainText,
                            TempText = tempC.HasValue ? $"{tempC.Value:N0} °C" : "-",
                            PowerOnHoursText = powerOnHours.HasValue ? (arabic ? $"{powerOnHours.Value:N0} ساعة" : $"{powerOnHours.Value:N0} hrs") : "-",
                            ErrorsText = errTotal.HasValue ? errTotal.Value.ToString("N0") : "-",
                            TemperatureC = tempC,
                            WearPercent = wearPct
                        });
                    }
                }
            }
            catch { }

            return rows.OrderBy(r => r.DiskIndex).ToList();
        }

        public static void AppendSmartHealthFindings(ref int score, List<HealthFinding> findings, bool arabic)
        {
            try
            {
                var disks = GetDiskSmartInfo(arabic);
                var warnDisk = disks.FirstOrDefault(d =>
                    d.HealthStatus.Contains("Warning") || d.HealthStatus.Contains("Unhealthy") ||
                    d.HealthStatus.Contains("تحذير") || d.HealthStatus.Contains("تالف") ||
                    (d.WearPercent.HasValue && d.WearPercent.Value >= 85));

                if (warnDisk != null)
                {
                    score -= 15;
                    findings.Add(new HealthFinding
                    {
                        Level = "WARNING",
                        Title = arabic ? $"تنبيه صحة القرص SMART: {warnDisk.Model}" : $"Disk SMART Warning: {warnDisk.Model}",
                        Detail = $"{warnDisk.HealthStatus} | {warnDisk.HealthRemainText}",
                        FixKey = "smart",
                        ActionLabel = arabic ? "فحص SMART" : "Inspect SMART"
                    });
                }
                else if (disks.Count > 0)
                {
                    findings.Add(new HealthFinding
                    {
                        Level = "OK",
                        Title = arabic ? $"صحة الأقراص SMART سليمة ({disks.Count} قرص)" : $"Disk SMART Health OK ({disks.Count} drive(s))",
                        Detail = string.Join(" | ", disks.Select(d => $"{d.Model} ({d.HealthRemainText}, {d.TempText})")),
                        FixKey = "",
                        ActionLabel = arabic ? "سليم" : "Healthy"
                    });
                }
            }
            catch { }
        }

        // ====================================================================
        // SYSTEM RESTORE POINTS (Defender-safe temp .ps1, MouAla Care branding)
        // ====================================================================
        public static List<RestorePointRow> GetRestorePoints(bool arabic)
        {
            var list = new List<RestorePointRow>();
            try
            {
                using (var searcher = new ManagementObjectSearcher(@"root\default",
                    "SELECT SequenceNumber, Description, CreationTime, RestorePointType FROM SystemRestore"))
                {
                    foreach (ManagementObject obj in searcher.Get())
                    {
                        int seq = obj["SequenceNumber"] != null ? Convert.ToInt32(obj["SequenceNumber"]) : 0;
                        string desc = obj["Description"]?.ToString() ?? "";
                        string rawTime = obj["CreationTime"]?.ToString() ?? "";
                        int typeCode = obj["RestorePointType"] != null ? Convert.ToInt32(obj["RestorePointType"]) : -1;

                        DateTime dt = DateTime.MinValue;
                        try
                        {
                            if (!string.IsNullOrWhiteSpace(rawTime))
                                dt = ManagementDateTimeConverter.ToDateTime(rawTime);
                        }
                        catch { }

                        string typeLabel = typeCode switch
                        {
                            0 => arabic ? "تثبيت برنامج" : "Application Install",
                            1 => arabic ? "إزالة برنامج" : "Application Uninstall",
                            10 => arabic ? "تثبيت تعريف" : "Device Driver Install",
                            12 => arabic ? "تعديل إعدادات" : "Modify Settings",
                            13 => arabic ? "عملية ملغاة" : "Cancelled Operation",
                            16 => arabic ? "نقطة فحص للنظام" : "System Checkpoint",
                            _ => arabic ? "نقطة استعادة" : "Restore Point"
                        };

                        list.Add(new RestorePointRow
                        {
                            SequenceNumber = seq,
                            Description = desc,
                            CreatedDate = dt,
                            CreatedText = dt != DateTime.MinValue ? dt.ToString("yyyy-MM-dd  HH:mm:ss") : rawTime,
                            TypeText = typeLabel
                        });
                    }
                }
            }
            catch { }

            return list.OrderByDescending(x => x.CreatedDate).ThenByDescending(x => x.SequenceNumber).ToList();
        }

        public static async Task<(bool Success, string Message)> CreateRestorePointAsync(string description, bool arabic)
        {
            return await Task.Run(() =>
            {
                try
                {
                    string safeDesc = string.IsNullOrWhiteSpace(description)
                        ? $"MouAla Care ({DateTime.Now:yyyy-MM-dd HH:mm})"
                        : description.Replace("'", "").Replace("\"", "").Trim();

                    try
                    {
                        using (var srKey = Registry.LocalMachine.CreateSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore"))
                        {
                            srKey?.SetValue("SystemRestorePointCreationFrequency", 0, RegistryValueKind.DWord);
                        }
                    }
                    catch { }

                    string ps =
                        "Enable-ComputerRestore -Drive 'C:\\' -ErrorAction SilentlyContinue" + Environment.NewLine +
                        $"Checkpoint-Computer -Description '{safeDesc}' -RestorePointType 'MODIFY_SETTINGS' -ErrorAction Stop" + Environment.NewLine +
                        "Write-Output 'RESTORE_POINT_OK'";

                    var res = SystemEngine.RunHiddenPowerShellScript(ps, 120000);
                    if (res.ExitCode == 0 && (res.StdOut ?? "").Contains("RESTORE_POINT_OK"))
                    {
                        return (true, arabic
                            ? $"تم إنشاء نقطة الاستعادة بنجاح: {safeDesc}"
                            : $"Restore point created successfully: {safeDesc}");
                    }

                    string err = !string.IsNullOrWhiteSpace(res.StdErr) ? res.StdErr.Trim() : (res.StdOut ?? "").Trim();
                    if (string.IsNullOrWhiteSpace(err))
                        err = arabic ? "تعذّر إنشاء نقطة الاستعادة. تأكد من تفعيل حماية النظام على القرص C:." : "Failed to create restore point. Ensure System Protection is enabled on C:.";
                    return (false, err);
                }
                catch (Exception ex)
                {
                    return (false, ex.Message);
                }
            });
        }

        // ====================================================================
        // LIVE VISUAL COMMAND RUNNER (DISM & SFC WITH % PROGRESS PARSING)
        // ====================================================================
        public static async Task<int> RunLiveCommandAsync(
            string fileName,
            string arguments,
            bool useUnicodeOutput,
            Action<string> onOutputLine,
            Action<double> onProgress,
            CancellationToken ct)
        {
            return await Task.Run(() =>
            {
                var psi = new ProcessStartInfo
                {
                    FileName = fileName,
                    Arguments = arguments,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };
                if (useUnicodeOutput)
                {
                    psi.StandardOutputEncoding = Encoding.Unicode;
                    psi.StandardErrorEncoding = Encoding.Unicode;
                }

                using (var proc = new Process { StartInfo = psi })
                {
                    var pctRegex = new Regex(@"(\d+(?:\.\d+)?)\s*%", RegexOptions.Compiled);

                    void HandleLine(string raw)
                    {
                        if (raw == null) return;
                        string clean = raw.Replace("\0", "").Trim();
                        if (string.IsNullOrWhiteSpace(clean)) return;

                        onOutputLine?.Invoke(clean);

                        var m = pctRegex.Match(clean);
                        if (m.Success && double.TryParse(m.Groups[1].Value, NumberStyles.Any, CultureInfo.InvariantCulture, out double pct))
                        {
                            onProgress?.Invoke(Math.Max(0, Math.Min(100, pct)));
                        }
                    }

                    proc.OutputDataReceived += (s, e) => HandleLine(e.Data);
                    proc.ErrorDataReceived += (s, e) => HandleLine(e.Data);

                    proc.Start();
                    proc.BeginOutputReadLine();
                    proc.BeginErrorReadLine();

                    using (ct.Register(() =>
                    {
                        try { if (!proc.HasExited) proc.Kill(true); } catch { }
                    }))
                    {
                        proc.WaitForExit();
                    }

                    return proc.ExitCode;
                }
            }, ct);
        }
    }
}
