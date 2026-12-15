using System;

namespace MouAlaCare.Models
{
    public class AppSettings
    {
        public bool IsArabic { get; set; } = true;
        public bool IsDarkTheme { get; set; } = true;
        public string AccentColor { get; set; } = "Cyan";
    }

    public class HardwareSnapshot
    {
        public string CpuName { get; set; } = "Processor";
        public double CpuLoad { get; set; }
        public string GpuName { get; set; } = "Graphics Adapter";
        public double? GpuLoadPercent { get; set; }
        public double RamPercent { get; set; }
        public double RamUsedGB { get; set; }
        public double RamTotalGB { get; set; }
        public string DriveName { get; set; } = "System Drive (C:)";
        public double DrivePercent { get; set; }
        public double DriveFreeGB { get; set; }
        public double DriveTotalGB { get; set; }
        public string OsCaption { get; set; } = "Windows";
        public string BoardName { get; set; } = "Motherboard";
        public string UptimeText { get; set; } = "--";
    }

    public class PcIdentitySummary
    {
        public string ComputerName { get; set; }
        public string DomainOrWorkgroup { get; set; }
        public bool IsDomainJoined { get; set; }
        public string EthernetMac { get; set; }
        public string PrimaryIp { get; set; }
        public string DiskSummary { get; set; }
    }



    public class PrinterInfoRow
    {
        public string Name { get; set; }
        public string PortName { get; set; }
        public string DriverName { get; set; }
        public bool Shared { get; set; }
        public string SharedText { get; set; }
        public string ShareName { get; set; }
        public string Status { get; set; }
        public bool IsDefault { get; set; }
        public string DefaultText { get; set; }
    }

    public class AdminMemberRow
    {
        public string Name { get; set; }
        public string ObjectClass { get; set; }
        public string PrincipalSource { get; set; }
        public string Sid { get; set; }
    }

    public class SecurityEventRow
    {
        public string Time { get; set; }
        public int EventId { get; set; }
        public string EventLabel { get; set; }
        public string Summary { get; set; }
        public string FullMessage { get; set; }
    }

    public class ActiveConnectionRow
    {
        public string Protocol { get; set; }
        public string LocalAddress { get; set; }
        public string RemoteAddress { get; set; }
        public string RemoteIpOnly { get; set; }
        public string State { get; set; }
        public int Pid { get; set; }
        public string ProcessName { get; set; }
    }

    public class DiskSmartRow
    {
        public int DiskNumber { get; set; }
        public string DiskIndex { get; set; }
        public string DriveLetters { get; set; }
        public string Model { get; set; }
        public string MediaType { get; set; }
        public string BusType { get; set; }
        public string SizeText { get; set; }
        public string HealthStatus { get; set; }
        public string HealthRemainText { get; set; }
        public string TempText { get; set; }
        public string PowerOnHoursText { get; set; }
        public string ErrorsText { get; set; }
        public string Source { get; set; } = "-";
        public double? TemperatureC { get; set; }
        public int? WearPercent { get; set; }
    }

    public class RestorePointRow
    {
        public int SequenceNumber { get; set; }
        public string CreatedText { get; set; }
        public string Description { get; set; }
        public string TypeText { get; set; }
        public DateTime CreatedDate { get; set; }
    }

    public class HealthFinding
    {
        public string Level { get; set; }
        public string Title { get; set; }
        public string Detail { get; set; }
        public string FixKey { get; set; }
        public string ActionLabel { get; set; }
    }

    public class ProcessRow
    {
        public int Pid { get; set; }
        public string Name { get; set; }
        public double MemoryMB { get; set; }
        public double? CpuPercent { get; set; }
        public string CpuText => CpuPercent.HasValue ? CpuPercent.Value.ToString("N1") + " %" : "--";
        public int Threads { get; set; }
        public string MemoryText => MemoryMB.ToString("N1") + " MB";
    }

    public class StartupAppRow
    {
        public string Name { get; set; }
        public string State { get; set; }
        public string Scope { get; set; }
        public string Command { get; set; }
        public bool IsHkcu { get; set; }
        public bool IsDisabled { get; set; }
    }

    public class ServiceRow
    {
        public string Name { get; set; }
        public string DisplayName { get; set; }
        public string State { get; set; }
        public string StartMode { get; set; }
    }

    public class DriverRow
    {
        public string Device { get; set; }
        public string Status { get; set; }
        public string Provider { get; set; }
        public string Version { get; set; }
        public string Date { get; set; }
        public string Inf { get; set; }
    }

    public class AdapterRow
    {
        public string Name { get; set; }
        public string Status { get; set; }
        public string Speed { get; set; }
        public string IPv4 { get; set; }
        public string Mac { get; set; }
    }

    public class LicenseInfo
    {
        public string WindowsEdition { get; set; } = "Unknown";
        public string WindowsStatus { get; set; } = "Unknown";
        public string PartialKey { get; set; } = "N/A";
        public string OemKey { get; set; } = "";
    }

    public class CleanupCategory
    {
        public string Key { get; set; }
        public string NameEn { get; set; }
        public string NameAr { get; set; }
        public string[] Paths { get; set; }
        public string Filter { get; set; }
        public bool IsRecycleBin { get; set; }
        public int MinAgeHours { get; set; }
        public bool IsChecked { get; set; }
        public double Bytes { get; set; }
        public string SizeText { get; set; } = "-";
        public string PathsSummary { get; set; }
    }

    public class BsodCrashRow
    {
        public string Time { get; set; }
        public string Type { get; set; }
        public string Source { get; set; }
        public string LogName { get; set; }
        public string EventId { get; set; }
        public string Severity { get; set; }
        public string Assessment { get; set; }
        public string Detail { get; set; }
    }

    public class WingetAppRow
    {
        public string Name { get; set; }
        public string Id { get; set; }
        public string Version { get; set; }
        public string Source { get; set; }
    }

    public class TweakItem : System.ComponentModel.INotifyPropertyChanged
    {
        private bool _isSelected;
        public bool IsSelected
        {
            get => _isSelected;
            set
            {
                if (_isSelected != value)
                {
                    _isSelected = value;
                    PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(IsSelected)));
                }
            }
        }

        public string Id { get; set; }
        public string CatKey { get; set; }
        public string Category { get; set; }
        public string Name { get; set; }
        public string Description { get; set; }
        public string Risk { get; set; } // "safe", "confirm", "danger"
        public string RiskLabel { get; set; }
        public bool IsDesktopPreset { get; set; }
        public bool IsLaptopPreset { get; set; }
        public bool IsPrivacyUiPreset { get; set; }
        public bool RequiresExplorerRestart { get; set; }

        private bool _isApplied;
        public bool IsApplied
        {
            get => _isApplied;
            set
            {
                if (_isApplied != value)
                {
                    _isApplied = value;
                    PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(IsApplied)));
                    PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(StatusText)));
                }
            }
        }

        private string _statusText = "";
        public string StatusText
        {
            get => _statusText;
            set
            {
                if (_statusText != value)
                {
                    _statusText = value;
                    PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(StatusText)));
                }
            }
        }

        public event System.ComponentModel.PropertyChangedEventHandler PropertyChanged;
    }

    public class PublicIpInfo
    {
        public bool Success { get; set; }
        public string Ip { get; set; } = "-";
        public string Country { get; set; } = "-";
        public string City { get; set; } = "-";
        public string Isp { get; set; } = "-";
        public string ActiveVpnAdapter { get; set; } = "";
        public string Error { get; set; } = "";
    }

    public class WireGuardTunnelRow
    {
        public string Name { get; set; }
        public string CountryCode { get; set; }
        public string CountryDisplay { get; set; }
        public string ConfigPath { get; set; }
        public string Endpoint { get; set; }
        public string StateText { get; set; }
        public bool IsActive { get; set; }
    }

    public class VpnGateServerRow
    {
        public string HostName { get; set; }
        public string Ip { get; set; }
        public long Score { get; set; }
        public int PingMs { get; set; }
        public string PingText { get; set; }
        public double SpeedMbps { get; set; }
        public string SpeedText { get; set; }
        public string CountryLong { get; set; }
        public string CountryCode { get; set; }
        public string CountryDisplay { get; set; }
        public int Sessions { get; set; }
        public string OpenVpnBase64 { get; set; }
    }

    public class WindowsVpnRow
    {
        public string Name { get; set; }
        public string ServerAddress { get; set; }
        public string TunnelType { get; set; }
        public string Status { get; set; }
        public bool IsConnected { get; set; }
    }
}
