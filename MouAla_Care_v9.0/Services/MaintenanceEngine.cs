using System.IO;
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
        private static RawSmartMetrics ReadNvmeDirectSmart(int diskNumber, StringBuilder diag = null)
        {
            try
            {
                string devicePath = $@"\\.\PhysicalDrive{diskNumber}";
                var handle = CreateFile(devicePath, GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
                if (handle == null || handle.IsInvalid)
                {
                    handle?.Dispose();
                    handle = CreateFile(devicePath, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
                }
                using (handle)
                {
                    if (handle == null || handle.IsInvalid)
                    {
                        diag?.AppendLine($"  NVMe IOCTL Disk {diskNumber}: CreateFile failed (Win32Error={Marshal.GetLastWin32Error()})");
                        return null;
                    }

                    // Try StorageAdapterProtocolSpecificProperty (49) & StorageDeviceProtocolSpecificProperty (50),
                    // with NamespaceId = 0 and 0xFFFFFFFF (NVME_NAMESPACE_ALL)
                    foreach (uint propId in new uint[] { 49, 50 })
                    {
                        foreach (uint subVal in new uint[] { 0u, 0xFFFFFFFFu })
                        {
                            byte[] inBuf = new byte[1024];
                            byte[] outBuf = new byte[1024];

                            BitConverter.GetBytes(propId).CopyTo(inBuf, 0);          // PropertyId
                            BitConverter.GetBytes(0u).CopyTo(inBuf, 4);              // QueryType = PropertyStandardQuery
                            // STORAGE_PROTOCOL_SPECIFIC_DATA at offset 8 (40 bytes)
                            BitConverter.GetBytes(3u).CopyTo(inBuf, 8);              // ProtocolType = ProtocolTypeNvme (3)
                            BitConverter.GetBytes(2u).CopyTo(inBuf, 12);             // DataType = NVMeDataTypeLogPage (2)
                            BitConverter.GetBytes(2u).CopyTo(inBuf, 16);             // ProtocolDataRequestValue = 0x02 (Health Info)
                            BitConverter.GetBytes(subVal).CopyTo(inBuf, 20);         // ProtocolDataRequestSubValue
                            BitConverter.GetBytes(40u).CopyTo(inBuf, 24);            // ProtocolDataOffset = 40
                            BitConverter.GetBytes(512u).CopyTo(inBuf, 28);           // ProtocolDataLength = 512

                            if (!DeviceIoControl(handle, IOCTL_STORAGE_QUERY_PROPERTY, inBuf, inBuf.Length, outBuf, outBuf.Length, out int returned, IntPtr.Zero))
                                continue;

                            if (returned < 224) continue;

                            uint outProto = BitConverter.ToUInt32(outBuf, 8);
                            uint outDataType = BitConverter.ToUInt32(outBuf, 12);
                            uint relOffset = BitConverter.ToUInt32(outBuf, 24);
                            uint dataLen = BitConverter.ToUInt32(outBuf, 28);
                            int dataOffset = 8 + (int)relOffset;

                            if (outProto != 3 || outDataType != 2 || dataOffset < 48 || dataLen < 176 || dataOffset + (int)dataLen > outBuf.Length)
                                continue;

                            ushort tempKelvin = BitConverter.ToUInt16(outBuf, dataOffset + 1);
                            byte availSpare = outBuf[dataOffset + 3];
                            byte pctUsed = outBuf[dataOffset + 5];
                            ulong powerCyclesLo = BitConverter.ToUInt64(outBuf, dataOffset + 112);
                            ulong powerOnHoursLo = BitConverter.ToUInt64(outBuf, dataOffset + 128);
                            ulong powerOnHoursHi = BitConverter.ToUInt64(outBuf, dataOffset + 136);
                            ulong mediaErrorsLo = BitConverter.ToUInt64(outBuf, dataOffset + 160);
                            ulong mediaErrorsHi = BitConverter.ToUInt64(outBuf, dataOffset + 168);

                            // Guard against all-zero unpopulated buffers returned by some bridge/RAID drivers
                            bool hasRealSignal = (tempKelvin >= 250 && tempKelvin <= 420)
                                || (availSpare >= 1 && availSpare <= 100)
                                || powerCyclesLo > 0
                                || (powerOnHoursHi == 0 && powerOnHoursLo > 0);
                            if (!hasRealSignal)
                            {
                                diag?.AppendLine($"  NVMe IOCTL Disk {diskNumber} (prop={propId}, sub={subVal:X}): returned empty/zero payload");
                                continue;
                            }

                            double? tempC = null;
                            if (tempKelvin >= 283 && tempKelvin <= 378) // 10°C .. 105°C
                                tempC = Math.Round(tempKelvin - 273.15);

                            int wear = Math.Min(100, (int)pctUsed);
                            int remain = Math.Max(0, 100 - wear);

                            ulong? poh = (powerOnHoursHi == 0 && powerOnHoursLo > 0 && powerOnHoursLo < 250_000)
                                ? powerOnHoursLo
                                : (ulong?)null;

                            long? errs = (mediaErrorsHi == 0 && mediaErrorsLo < 1_000_000_000)
                                ? (long)mediaErrorsLo
                                : (long?)null;

                            diag?.AppendLine($"  NVMe IOCTL Disk {diskNumber} OK (prop={propId}, sub={subVal:X}): TempK={tempKelvin} ({tempC}°C), Spare={availSpare}%, Wear={wear}%, POH={poh}, Errs={errs}");

                            return new RawSmartMetrics
                            {
                                WearPct = wear,
                                RemainingHealthPct = remain,
                                TempC = tempC,
                                PowerOnHours = poh,
                                MediaErrors = errs,
                                Source = "NVMe SMART"
                            };
                        }
                    }
                    diag?.AppendLine($"  NVMe IOCTL Disk {diskNumber}: no supported protocol query succeeded");
                }
            }
            catch (Exception ex)
            {
                diag?.AppendLine($"  NVMe IOCTL Disk {diskNumber}: exception {ex.Message}");
            }
            return null;
        }

        // Tier 2: Direct SATA/AHCI ATAPI SMART Attribute Table via root\WMI MSStorageDriver_ATAPISmartData
        private static Dictionary<int, (RawSmartMetrics Metrics, bool HasWearAttr, int? WearAttrRemain, int? WearAttrUsed)> ReadSataAtapiSmartMap(StringBuilder diag = null)
        {
            var result = new Dictionary<int, (RawSmartMetrics, bool, int?, int?)>();
            try
            {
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
                        bool hasWear = false;
                        int? wearRem = null;
                        int? wearUsed = null;

                        // SSD Remaining Life % attributes (only applied to SSDs in GetDiskSmartInfo, never HDDs)
                        if (attrs.TryGetValue(231, out var a231) && a231.Current <= 100 && (a231.Current > 0 || a231.RawVal > 0))
                        {
                            hasWear = true; wearRem = a231.Current; wearUsed = 100 - a231.Current;
                        }
                        else if (attrs.TryGetValue(233, out var a233) && a233.Current <= 100 && a233.Current > 0)
                        {
                            hasWear = true; wearRem = a233.Current; wearUsed = 100 - a233.Current;
                        }
                        else if (attrs.TryGetValue(230, out var a230) && a230.Current <= 100 && a230.Current > 0)
                        {
                            hasWear = true; wearRem = a230.Current; wearUsed = 100 - a230.Current;
                        }
                        else if (attrs.TryGetValue(245, out var a245) && a245.Current <= 100 && a245.Current > 0)
                        {
                            hasWear = true; wearRem = a245.Current; wearUsed = 100 - a245.Current;
                        }
                        else if (attrs.TryGetValue(202, out var a202))
                        {
                            int rem = a202.Current <= 100 && a202.Current > 0
                                ? a202.Current
                                : Math.Max(0, 100 - (int)Math.Min(100, a202.RawVal & 0xFF));
                            hasWear = true; wearRem = rem; wearUsed = 100 - rem;
                        }
                        else if (attrs.TryGetValue(177, out var a177) && a177.Current <= 100 && a177.Current > 0)
                        {
                            hasWear = true; wearRem = a177.Current; wearUsed = 100 - a177.Current;
                        }
                        else if (attrs.TryGetValue(173, out var a173) && a173.Current <= 100 && a173.Current > 0)
                        {
                            hasWear = true; wearRem = a173.Current; wearUsed = 100 - a173.Current;
                        }

                        // Temperature: 194 (0xC2) or 190 (0xBE) — 1..105 °C (0 is treated as unsupported)
                        if (attrs.TryGetValue(194, out var a194))
                        {
                            int t = (int)(a194.RawVal & 0xFF);
                            if (t >= 1 && t <= 105) m.TempC = t;
                        }
                        else if (attrs.TryGetValue(190, out var a190))
                        {
                            int t = (int)(a190.RawVal & 0xFF);
                            if (t >= 1 && t <= 105) m.TempC = t;
                        }

                        // Power-On Hours: 9 (0x09) — guard against vendor-packed high bytes / bogus huge values
                        if (attrs.TryGetValue(9, out var a9))
                        {
                            ulong hrs32 = a9.RawVal & 0xFFFFFFFF;
                            ulong hrs16 = a9.RawVal & 0xFFFF;
                            if (hrs32 > 0 && hrs32 < 250_000) m.PowerOnHours = hrs32;
                            else if (hrs16 > 0 && hrs16 < 100_000) m.PowerOnHours = hrs16;
                        }

                        // Bad sectors / uncorrectable errors: only set if at least one error attribute exists
                        bool hasErrAttr = false;
                        long errs = 0;
                        if (attrs.TryGetValue(5, out var a5))   { hasErrAttr = true; errs += (long)(a5.RawVal & 0xFFFF); }
                        if (attrs.TryGetValue(197, out var a197)) { hasErrAttr = true; errs += (long)(a197.RawVal & 0xFFFF); }
                        if (attrs.TryGetValue(198, out var a198)) { hasErrAttr = true; errs += (long)(a198.RawVal & 0xFFFF); }
                        if (hasErrAttr) m.MediaErrors = errs;

                        diag?.AppendLine($"  SATA WMI Disk {matchedIndex}: Attrs={attrs.Count}, Temp={m.TempC}°C, POH={m.PowerOnHours}, WearRem={wearRem}%, Errs={m.MediaErrors}");
                        result[matchedIndex] = (m, hasWear, wearRem, wearUsed);
                    }
                }
            }
            catch (Exception ex)
            {
                diag?.AppendLine($"  SATA WMI error: {ex.Message}");
            }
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

        private static readonly object _smartCacheLock = new object();
        private static List<DiskSmartRow> _cachedSmartRows;
        private static DateTime _lastSmartFetchUtc = DateTime.MinValue;
        private static bool _lastSmartArabic;

        public static List<DiskSmartRow> GetDiskSmartInfo(bool arabic, bool forceRefresh = false)
        {
            lock (_smartCacheLock)
            {
                if (!forceRefresh && _cachedSmartRows != null && _lastSmartArabic == arabic &&
                    (DateTime.UtcNow - _lastSmartFetchUtc).TotalSeconds < 60)
                {
                    return _cachedSmartRows.ToList();
                }
                var fresh = GetDiskSmartInfoCore(arabic, null);
                _cachedSmartRows = fresh;
                _lastSmartArabic = arabic;
                _lastSmartFetchUtc = DateTime.UtcNow;
                return fresh.ToList();
            }
        }

        public static string GetSmartDiagnosticsReport(bool arabic)
        {
            var diag = new StringBuilder();
            diag.AppendLine(arabic ? "=== تقرير اختبار حساسات SMART الخام ===" : "=== Raw SMART Sensor Diagnostics Report ===");
            diag.AppendLine($"Time: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            diag.AppendLine();
            var rows = GetDiskSmartInfoCore(arabic, diag);
            diag.AppendLine();
            diag.AppendLine(arabic ? $"إجمالي الأقراص المكتشفة: {rows.Count}" : $"Total physical disks detected: {rows.Count}");
            foreach (var r in rows)
                diag.AppendLine($" • {r.DiskIndex} ({r.DriveLetters}) | {r.Model} | {r.MediaType} ({r.BusType}) | Source={r.Source} | Life={r.HealthRemainText} | Temp={r.TempText} | POH={r.PowerOnHoursText} | Errs={r.ErrorsText}");
            return diag.ToString();
        }

        private static List<DiskSmartRow> GetDiskSmartInfoCore(bool arabic, StringBuilder diag)
        {
            var rows = new List<DiskSmartRow>();
            var sataMap = ReadSataAtapiSmartMap(diag);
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
                        int healthCode = disk["HealthStatus"] != null ? Convert.ToInt32(disk["HealthStatus"]) : 5;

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
                        bool isHdd = mediaCode == 3;
                        bool isSsd = mediaCode == 4 || busCode == 17 || media.Contains("SSD");

                        string health = healthCode switch
                        {
                            0 => arabic ? "سليم (Healthy)" : "Healthy",
                            1 => arabic ? "تحذير (Warning)" : "Warning",
                            2 => arabic ? "تالف (Unhealthy)" : "Unhealthy",
                            _ => arabic ? "غير معروف" : "Unknown"
                        };

                        diag?.AppendLine($"Disk {devId}: Model='{model}', Media={media} (code={mediaCode}), Bus={bus} (code={busCode}), HealthCode={healthCode}");

                        // 1. Try direct NVMe SMART Log Page 0x02 first
                        RawSmartMetrics rawSmart = (busCode == 17 || media.Contains("NVMe"))
                            ? ReadNvmeDirectSmart(diskNum, diag)
                            : null;

                        double? tempC = rawSmart?.TempC;
                        int? wearPct = rawSmart?.WearPct;
                        int? remainPct = rawSmart?.RemainingHealthPct;
                        ulong? powerOnHours = rawSmart?.PowerOnHours;
                        long? errTotal = rawSmart?.MediaErrors;
                        string source = rawSmart?.Source;

                        // 2. Fallback to SATA ATAPI SMART table if available
                        if (rawSmart == null && sataMap.TryGetValue(diskNum, out var sataEntry))
                        {
                            tempC = sataEntry.Metrics.TempC;
                            powerOnHours = sataEntry.Metrics.PowerOnHours;
                            errTotal = sataEntry.Metrics.MediaErrors;
                            source = sataEntry.Metrics.Source;
                            // Apply SSD wear attributes ONLY to SSDs, never mechanical HDDs
                            if (!isHdd && sataEntry.HasWearAttr)
                            {
                                remainPct = sataEntry.WearAttrRemain;
                                wearPct = sataEntry.WearAttrUsed;
                            }
                        }

                        // 3. Fallback to MSFT_StorageReliabilityCounter with strict range validation
                        try
                        {
                            foreach (ManagementObject rel in disk.GetRelated("MSFT_StorageReliabilityCounter"))
                            {
                                bool usedRel = false;
                                if (!tempC.HasValue && rel["Temperature"] != null)
                                {
                                    double t = Convert.ToDouble(rel["Temperature"]);
                                    if (t >= 1 && t <= 105) { tempC = Math.Round(t); usedRel = true; }
                                }
                                if (isSsd && !wearPct.HasValue && rel["Wear"] != null)
                                {
                                    int w = Convert.ToInt32(rel["Wear"]);
                                    if (w >= 0 && w <= 100)
                                    {
                                        wearPct = w;
                                        remainPct = Math.Max(0, 100 - w);
                                        usedRel = true;
                                    }
                                }
                                if (!powerOnHours.HasValue && rel["PowerOnHours"] != null)
                                {
                                    ulong h = Convert.ToUInt64(rel["PowerOnHours"]);
                                    if (h > 0 && h < 250_000) { powerOnHours = h; usedRel = true; }
                                }
                                if (!errTotal.HasValue)
                                {
                                    bool anyErrField = false;
                                    long e = 0;
                                    bool hasTotalField = rel["ReadErrorsTotal"] != null || rel["WriteErrorsTotal"] != null;
                                    if (rel["ReadErrorsTotal"] != null)        { anyErrField = true; e += Convert.ToInt64(rel["ReadErrorsTotal"]); }
                                    if (rel["WriteErrorsTotal"] != null)       { anyErrField = true; e += Convert.ToInt64(rel["WriteErrorsTotal"]); }
                                    // Uncorrected is a subset of total; only use it when totals are unavailable.
                                    if (!hasTotalField && rel["ReadErrorsUncorrected"] != null) { anyErrField = true; e += Convert.ToInt64(rel["ReadErrorsUncorrected"]); }
                                    if (anyErrField && e >= 0 && e < 1_000_000_000) { errTotal = e; usedRel = true; }
                                }
                                if (usedRel && string.IsNullOrEmpty(source)) source = "Storage WMI";
                                diag?.AppendLine($"  StorageReliability Disk {devId}: Temp={rel["Temperature"]}, Wear={rel["Wear"]}, POH={rel["PowerOnHours"]}, ReadErr={rel["ReadErrorsTotal"]}");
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
                        else if (isHdd && healthCode == 0)
                        {
                            remainText = arabic ? "سليم (قرص ميكانيكي)" : "Healthy (HDD)";
                        }
                        else if (healthCode == 0)
                        {
                            remainText = arabic ? "سليم (غير مدعوم)" : "Good (N/A)";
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
                            Source = string.IsNullOrEmpty(source) ? (arabic ? "أساسي" : "Basic") : source,
                            TemperatureC = tempC,
                            WearPercent = wearPct
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                diag?.AppendLine($"MSFT_PhysicalDisk error: {ex.Message}");
            }

            return rows.OrderBy(r => r.DiskNumber).ToList();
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

        // SECURITY (v9.4.0): Reject/strip quotes (including Unicode curly quotes U+2018..U+201F),
        // control chars, and PowerShell metacharacters before interpolating into Checkpoint-Computer.
        public static string SanitizeRestorePointDescription(string description)
        {
            string fallback = $"MouAla Care ({DateTime.Now:yyyy-MM-dd HH:mm})";
            if (string.IsNullOrWhiteSpace(description)) return fallback;

            var sb = new StringBuilder();
            foreach (char ch in description.Trim())
            {
                if (char.IsControl(ch)) continue;
                if ("'\"`$;&|<>^%(){}".IndexOf(ch) >= 0) continue;
                if (ch >= '\u2018' && ch <= '\u201F') continue;
                sb.Append(ch);
                if (sb.Length >= 100) break;
            }
            string cleaned = sb.ToString().Trim();
            return string.IsNullOrWhiteSpace(cleaned) ? fallback : cleaned;
        }

        public static async Task<(bool Success, string Message)> CreateRestorePointAsync(string description, bool arabic)
        {
            return await Task.Run(() =>
            {
                try
                {
                    string safeDesc = SanitizeRestorePointDescription(description);

                    // Do not permanently disable Windows' restore-point frequency safeguard.
                    string systemDrive = Path.GetPathRoot(Environment.SystemDirectory);
                    if (string.IsNullOrWhiteSpace(systemDrive) || systemDrive.Length != 3 || systemDrive[1] != ':')
                        systemDrive = @"C:\";
                    string ps =
                        $"Enable-ComputerRestore -Drive '{systemDrive}' -ErrorAction SilentlyContinue" + Environment.NewLine +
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
                        err = arabic ? "تعذّر إنشاء نقطة الاستعادة. تأكد من تفعيل حماية النظام على قرص النظام." : "Failed to create restore point. Ensure System Protection is enabled on the system drive.";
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
            System.Collections.Generic.IEnumerable<string> arguments,
            bool useUnicodeOutput,
            Action<string> onOutputLine,
            Action<double> onProgress,
            CancellationToken ct)
        {
            return await Task.Run(() =>
            {
                string exe = SystemEngine.ResolveExe(fileName);
                if (exe == null)
                {
                    onOutputLine?.Invoke("Executable not found or not allowed: " + fileName);
                    return -1;
                }
                var psi = new ProcessStartInfo
                {
                    FileName = exe,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                    WorkingDirectory = SystemEngine.SystemDir
                };
                if (arguments != null)
                    foreach (string argument in arguments) psi.ArgumentList.Add(argument ?? string.Empty);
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
