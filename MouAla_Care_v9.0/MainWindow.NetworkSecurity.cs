using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MouAlaCare.Models;
using MouAlaCare.Services;

namespace MouAlaCare
{
    public partial class MainWindow
    {
        private string _secAuditView = "admins";
        private List<AdminMemberRow> _cachedAdmins = new List<AdminMemberRow>();
        private List<SecurityEventRow> _cachedSecEvents = new List<SecurityEventRow>();
        private List<ActiveConnectionRow> _cachedConnections = new List<ActiveConnectionRow>();

        private TextBlock _secSummaryTxt;
        private ContentControl _secTableHost;
        private DataGrid _secConnectionsGrid;

        private void OpenSecurityAuditTab(string viewKey)
        {
            _secAuditView = viewKey;
            ShowPage("security");
        }

        #region SECTION 4A: UNIFIED NETWORK, DNS, IT SHORTCUTS & VALIDATED PORT TESTER
        private UIElement BuildNetworkPage()
        {
            var sp = new StackPanel();
            sp.Children.Add(MakeSectionHeader(L("🌐 Network Adapters & Fast DNS Switcher", "🌐 كروت الشبكة ومبدّل DNS السريع")));

            var grid = new DataGrid { Style = (Style)FindResource("McDataGrid"), Height = 155, Margin = new Thickness(0, 0, 0, 8) };
            grid.Columns.Add(new DataGridTextColumn { Header = L("Adapter", "الكرت"), Binding = new System.Windows.Data.Binding("Name"), Width = 200 });
            grid.Columns.Add(new DataGridTextColumn { Header = L("Status", "الحالة"), Binding = new System.Windows.Data.Binding("Status"), Width = 100 });
            grid.Columns.Add(new DataGridTextColumn { Header = "IPv4", Binding = new System.Windows.Data.Binding("IPv4"), Width = 140 });
            grid.Columns.Add(new DataGridTextColumn { Header = L("Speed", "السرعة"), Binding = new System.Windows.Data.Binding("Speed"), Width = 110 });
            grid.Columns.Add(new DataGridTextColumn { Header = "MAC", Binding = new System.Windows.Data.Binding("Mac"), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
            sp.Children.Add(grid);

            async Task ReloadAdaptersAsync()
            {
                var rows = await Task.Run(() => SystemEngine.GetNetworkAdapters());
                grid.ItemsSource = rows;
            }
            _ = ReloadAdaptersAsync();

            var nicBar = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
            nicBar.Children.Add(MakeBtnAsync(
                L("🔀 Switch to Selected Adapter", "🔀 التبديل إلى الكرت المحدد"),
                L("Enables the selected network adapter and disables other physical adapters (e.g., switch Ethernet ↔ Wi-Fi)", "يفعّل كرت الشبكة المحدد من الجدول ويوقف باقي كروت الشبكة الفيزيائية للتبديل إليه"),
                "confirm", async () =>
                {
                    if (!(grid.SelectedItem is AdapterRow sel) || string.IsNullOrWhiteSpace(sel.Name))
                    {
                        ShowToast(L("Select a network adapter from the table above first.", "اختر كرت الشبكة المطلوب من الجدول بالأعلى أولاً."), isError: true);
                        return;
                    }
                    if (!Confirm(L($"Switch active network adapter to '{sel.Name}'?\n(This will enable '{sel.Name}' and disable other physical adapters.)",
                                   $"التبديل إلى كرت الشبكة '{sel.Name}'؟\n(سيتم تفعيل '{sel.Name}' وتعطيل باقي كروت الشبكة الفيزيائية الأخرى.)")))
                        return;
                    bool ar = _settings.IsArabic;
                    var res = await RunWithLoadingAsync(
                        L($"Switching to {sel.Name}...", $"جاري التبديل إلى {sel.Name}..."),
                        () => Task.Run(() => ItEngineerEngine.SwitchToNetworkAdapter(sel.Name, ar)));
                    Log(res.Message);
                    ShowToast(res.Message, isError: !res.Success);
                    await Task.Delay(1200);
                    await ReloadAdaptersAsync();
                }, true, 240));

            nicBar.Children.Add(MakeBtnAsync(
                L("↻ Refresh Adapters", "↻ تحديث الكروت"),
                L("Reloads network adapters list", "يعيد تحميل قائمة كروت الشبكة"),
                "safe", () => ReloadAdaptersAsync(), false, 165));
            sp.Children.Add(nicBar);

            string SelectedNicName() => (grid.SelectedItem as AdapterRow)?.Name;

            var dnsBar = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
            dnsBar.Children.Add(MakeBtn("Cloudflare (1.1.1.1)", L("Apply Cloudflare fast DNS", "تفعيل Cloudflare DNS السريع"), "confirm", () => { _ = ApplyDnsAsync("1.1.1.1", "1.0.0.1", SelectedNicName()); }, false, 175));
            dnsBar.Children.Add(MakeBtn("Google (8.8.8.8)", L("Apply Google Public DNS", "تفعيل Google DNS"), "confirm", () => { _ = ApplyDnsAsync("8.8.8.8", "8.8.4.4", SelectedNicName()); }, false, 160));
            dnsBar.Children.Add(MakeBtn("Quad9 (9.9.9.9)", L("Apply Quad9 Security DNS", "تفعيل Quad9 الأمني"), "confirm", () => { _ = ApplyDnsAsync("9.9.9.9", "149.112.112.112", SelectedNicName()); }, false, 160));
            dnsBar.Children.Add(MakeBtn(L("🛡 Family Safe DNS (1.1.1.3)", "🛡 DNS حجب الإباحية (1.1.1.3)"), L("Cloudflare for Families (1.1.1.3 / 1.0.0.3) — blocks adult content & malware", "يحجب المواقع الإباحية والضارة عبر Cloudflare Family (1.1.1.3 / 1.0.0.3)"), "confirm", () => { _ = ApplyDnsAsync("1.1.1.3", "1.0.0.3", SelectedNicName()); }, false, 225));
            dnsBar.Children.Add(MakeBtn(L("🚫 AdBlock DNS (AdGuard)", "🚫 DNS حجب الإعلانات (AdGuard)"), L("AdGuard DNS (94.140.14.14 / 94.140.15.15) — blocks ads & trackers", "يحجب الإعلانات والمتتبعات عبر AdGuard DNS (94.140.14.14 / 94.140.15.15)"), "confirm", () => { _ = ApplyDnsAsync("94.140.14.14", "94.140.15.15", SelectedNicName()); }, false, 225));
            dnsBar.Children.Add(MakeBtn(L("Auto DNS (DHCP)", "DNS تلقائي"), L("Restore router automatic DNS", "استعادة DNS التلقائي"), "confirm", () =>
            {
                string nic = SelectedNicName();
                bool useSingle = !string.IsNullOrWhiteSpace(nic) && ItEngineerEngine.IsSafeAdapterName(nic);
                string msg = useSingle
                    ? L($"Reset DNS to DHCP on '{nic}'?", $"إعادة DNS للوضع التلقائي على الكرت '{nic}'؟")
                    : L("Reset DNS to DHCP on all active adapters?", "إعادة DNS للوضع التلقائي على جميع الكروت النشطة؟");
                if (Confirm(msg))
                {
                    _ = ResetDnsAsync(useSingle ? nic : null);
                }
            }, false, 155));
            sp.Children.Add(dnsBar);

            sp.Children.Add(MakeSectionHeader(L("🛠 IT Network Engineer Quick Shortcuts", "🛠 اختصارات مهندس الشبكات والدعم الفني")));
            var wp = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
            wp.Children.Add(MakeBtn(L("🔌 Network Adapters (ncpa.cpl)", "🔌 كروت الشبكة (ncpa.cpl)"), L("Opens Network Connections to set Static IP / DNS", "يفتح كروت الشبكة لضبط IP الثابت وDNS"), "safe",
                () => SystemEngine.RunTool("ncpa.cpl"), false, 230));
            wp.Children.Add(MakeBtn(L("📋 Full IP Config (/all)", "📋 فحص IP الشامل (/all)"), L("Displays full IP, Gateway, DNS & MAC details", "يعرض تفاصيل IP وGateway وDNS وMAC"), "safe",
                () => SystemEngine.RunConsoleTool("ipconfig.exe", new[] { "/all" }, "IP Configuration"), false, 200));
            wp.Children.Add(MakeBtn(L("🔄 Full Network Reset", "🔄 إعادة ضبط الشبكة بالكامل"), L("Flushes DNS, resets Winsock & TCP/IP stack", "يفرّغ DNS ويعيد ضبط Winsock وTCP/IP"), "confirm", () =>
            {
                if (Confirm(L("Reset DNS, Winsock & TCP/IP stack?", "إعادة ضبط الشبكة (DNS + Winsock + IP)؟")))
                    SystemEngine.RunConsoleTools(new[] { ("ipconfig.exe", new[] { "/flushdns" }), ("netsh.exe", new[] { "winsock", "reset" }), ("netsh.exe", new[] { "int", "ip", "reset" }) }, "Network Reset");
            }, false, 215));
            wp.Children.Add(MakeBtn(L("📂 Shared Folders (fsmgmt)", "📂 المجلدات المشاركة (fsmgmt)"), L("Inspects active SMB shares and open sessions", "يعرض المجلدات المشاركة والجلسات المفتوحة"), "safe",
                () => SystemEngine.RunTool("fsmgmt.msc"), false, 225));
            wp.Children.Add(MakeBtn(L("🌐 Proxy / Internet Options", "🌐 خيارات الإنترنت والبروكسي"), L("Opens inetcpl.cpl", "يفتح إعدادات البروكسي والشهادات"), "safe",
                () => SystemEngine.RunTool("inetcpl.cpl"), false, 215));
            wp.Children.Add(MakeBtn(L("🔄 Group Policy (gpupdate)", "🔄 تحديث الدومين (gpupdate)"), L("Runs gpupdate /force", "يحدّث سياسات الدومين فوراً"), "confirm",
                () => SystemEngine.RunConsoleTool("gpupdate.exe", new[] { "/force" }, "GPUpdate"), false, 215));
            wp.Children.Add(MakeBtn(L("💻 Remote Desktop (mstsc)", "💻 سطح المكتب البعيد (RDP)"), L("Opens Remote Desktop Connection", "يفتح أداة الاتصال عن بُعد"), "safe",
                () => SystemEngine.RunTool("mstsc.exe"), false, 210));
            wp.Children.Add(MakeBtn(L("🌐 Active Connections", "🌐 الاتصالات النشطة (netstat)"), L("Opens Security Audit active connections view", "يعرض الاتصالات النشطة واسم كل عملية"), "safe",
                () => OpenSecurityAuditTab("netstat"), false, 215));
            sp.Children.Add(wp);

            sp.Children.Add(MakeSectionHeader(L("🔎 Printer / Server Port Tester & Ping (SMB 445 / Printer 9100 / RDP 3389 / HTTP)", "🔎 فحص بورتات الطابعات والسيرفرات والـ Ping (445 / 9100 / 3389 / 80 / 443)")));
            var portCard = new Border { Style = (Style)FindResource("McCard") };
            var portStack = new StackPanel();
            var row = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            var hostBox = new TextBox { Style = (Style)FindResource("McTextBox"), Width = 230, Height = 40, Margin = new Thickness(0, 0, 10, 8), Text = "192.168.1.1" };
            var outBox = new TextBox
            {
                Style = (Style)FindResource("McTextBox"),
                Height = 140,
                IsReadOnly = true,
                AcceptsReturn = true,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalContentAlignment = VerticalAlignment.Top,
                FontFamily = new FontFamily("Consolas"),
                FlowDirection = FlowDirection.LeftToRight,
                Text = L("Enter a printer/server IP or hostname above and click 'Test IT Ports' or 'Ping'.", "أدخل عنوان IP أو اسم السيرفر/الطابعة بالأعلى واضغط 'فحص البورتات' أو 'Ping'.")
            };

            bool ValidateHost(out string cleanHost)
            {
                cleanHost = hostBox.Text.Trim();
                if (!ItEngineerEngine.IsValidHostOrIp(cleanHost))
                {
                    MessageBox.Show(L("Please enter a valid IP address or hostname (no spaces or special characters).", "أدخل عنوان IP أو اسم مضيف صالحاً بدون مسافات أو رموز خاصة."), "MouAla Care", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return false;
                }
                return true;
            }

            row.Children.Add(hostBox);
            row.Children.Add(MakeBtnAsync(L("🔎 Test IT Ports", "🔎 فحص البورتات"), L("Tests TCP 80, 443, 445 (SMB), 3389 (RDP), 9100 (Printer)", "يفحص بورتات 80 و 443 و 445 و 3389 و 9100"), "safe", async () =>
            {
                if (!ValidateHost(out string h)) return;
                outBox.Text = L("Testing ports...", "جارٍ فحص البورتات...");
                outBox.Text = await ItEngineerEngine.TestTcpPortsAsync(h, new[] { 80, 443, 445, 3389, 9100 });
            }, true, 165));

            row.Children.Add(MakeBtnAsync("Ping (4x)", L("Run 4-sample ping test", "اختبار Ping سريع"), "safe", async () =>
            {
                if (!ValidateHost(out string h)) return;
                outBox.Text = L("Pinging...", "جارٍ الفحص...");
                outBox.Text = await Task.Run(() => SystemEngine.RunQuickPing(h));
            }, false, 115));

            row.Children.Add(MakeBtn(L("📡 Ping -t", "📡 Ping مستمر"), L("Opens continuous ping -t in CMD", "يفتح Ping مستمر في CMD"), "safe", () =>
            {
                if (!ValidateHost(out string h)) return;
                SystemEngine.RunConsoleTool("ping.exe", new[] { "-t", h }, "Ping " + h);
            }, false, 145));

            row.Children.Add(MakeBtn("PathPing", L("Analyze per-hop packet loss", "تحليل فقد الحزم عبر المسار"), "safe", () =>
            {
                if (!ValidateHost(out string h)) return;
                SystemEngine.RunConsoleTool("pathping.exe", new[] { "-n", h }, "PathPing " + h);
            }, false, 120));

            row.Children.Add(MakeBtn(L("ARP & MAC", "جدول ARP"), L("Show local ARP table & MACs", "عرض جدول الأجهزة المحلية"), "safe",
                () => SystemEngine.RunConsoleTools(new[] { ("arp.exe", new[] { "-a" }), ("getmac.exe", new[] { "/v" }) }, "ARP & MAC"), false, 125));

            portStack.Children.Add(row);
            portStack.Children.Add(outBox);
            portCard.Child = portStack;
            sp.Children.Add(portCard);

            return sp;
        }

        private async Task ApplyDnsAsync(string p1, string p2, string selectedAdapter = null)
        {
            // Defense in depth: DNS values must be literal IP addresses, never PowerShell fragments.
            if (!System.Net.IPAddress.TryParse(p1, out _) || !System.Net.IPAddress.TryParse(p2, out _))
            {
                ShowToast(L("Invalid DNS server address.", "عنوان خادم DNS غير صالح."), isError: true);
                return;
            }
            bool useSingle = !string.IsNullOrWhiteSpace(selectedAdapter) && ItEngineerEngine.IsSafeAdapterName(selectedAdapter);
            string prompt = useSingle
                ? L($"Set DNS on selected adapter '{selectedAdapter}' to {p1}, {p2}?", $"تغيير DNS على الكرت المحدد '{selectedAdapter}' إلى {p1}, {p2}؟")
                : L($"Set all active adapters DNS to {p1}, {p2}?", $"تغيير DNS على جميع الكروت النشطة إلى {p1}, {p2}؟");
            if (!Confirm(prompt)) return;

            string adapterPart = useSingle
                ? $"Set-DnsClientServerAddress -InterfaceAlias '{selectedAdapter.Replace("'", "''")}' -ServerAddresses @('{p1}','{p2}') -ErrorAction Stop"
                : $"$adapters = @(Get-NetAdapter | Where-Object Status -eq 'Up'); if ($adapters.Count -eq 0) {{ throw 'No active network adapters found.' }}; foreach ($adapter in $adapters) {{ Set-DnsClientServerAddress -InterfaceIndex $adapter.ifIndex -ServerAddresses @('{p1}','{p2}') -ErrorAction Stop }}";
            string ps =
                "$ErrorActionPreference = 'Stop'" + Environment.NewLine +
                "try {" + Environment.NewLine +
                adapterPart + Environment.NewLine +
                "& \"$env:WINDIR\\System32\\ipconfig.exe\" /flushdns | Out-Null" + Environment.NewLine +
                "if ($LASTEXITCODE -ne 0) { throw \"ipconfig /flushdns failed with exit code $LASTEXITCODE\" }" + Environment.NewLine +
                "Write-Output 'DNS_OK'" + Environment.NewLine +
                "} catch { Write-Error $_; exit 1 }";

            var res = await RunWithLoadingAsync(
                L("Applying DNS settings...", "جارٍ تطبيق إعدادات DNS..."),
                () => Task.Run(() => SystemEngine.RunHiddenPowerShellScript(ps, 30000)));
            bool ok = res.ExitCode == 0 && (res.StdOut ?? "").Contains("DNS_OK");
            if (ok)
            {
                string msg = L($"DNS updated to {p1}, {p2}" + (useSingle ? $" on {selectedAdapter}." : " on all active adapters."),
                               $"تم تحديث DNS إلى {p1}، {p2}" + (useSingle ? $" على {selectedAdapter}." : " على جميع الكروت النشطة."));
                Log(msg);
                ShowToast(msg);
            }
            else
            {
                string detail = !string.IsNullOrWhiteSpace(res.StdErr) ? res.StdErr.Trim() : (res.StdOut ?? "").Trim();
                string msg = L("Failed to update DNS. ", "فشل تحديث DNS. ") + detail;
                Log(msg);
                ShowToast(msg, isError: true, durationMs: 6000);
            }
        }

        private async Task ResetDnsAsync(string selectedAdapter = null)
        {
            bool useSingle = !string.IsNullOrWhiteSpace(selectedAdapter) && ItEngineerEngine.IsSafeAdapterName(selectedAdapter);
            string adapterPart = useSingle
                ? $"Set-DnsClientServerAddress -InterfaceAlias '{selectedAdapter.Replace("'", "''")}' -ResetServerAddresses -ErrorAction Stop"
                : "$adapters = @(Get-NetAdapter | Where-Object Status -eq 'Up'); if ($adapters.Count -eq 0) { throw 'No active network adapters found.' }; foreach ($adapter in $adapters) { Set-DnsClientServerAddress -InterfaceIndex $adapter.ifIndex -ResetServerAddresses -ErrorAction Stop }";
            string ps =
                "$ErrorActionPreference = 'Stop'" + Environment.NewLine +
                "try {" + Environment.NewLine +
                adapterPart + Environment.NewLine +
                "& \"$env:WINDIR\\System32\\ipconfig.exe\" /flushdns | Out-Null" + Environment.NewLine +
                "if ($LASTEXITCODE -ne 0) { throw \"ipconfig /flushdns failed with exit code $LASTEXITCODE\" }" + Environment.NewLine +
                "Write-Output 'DNS_OK'" + Environment.NewLine +
                "} catch { Write-Error $_; exit 1 }";

            var res = await RunWithLoadingAsync(
                L("Resetting DNS to DHCP...", "جارٍ إعادة DNS إلى DHCP..."),
                () => Task.Run(() => SystemEngine.RunHiddenPowerShellScript(ps, 30000)));
            bool ok = res.ExitCode == 0 && (res.StdOut ?? "").Contains("DNS_OK");
            string msg = ok
                ? L("DNS reset to DHCP.", "تمت إعادة DNS إلى الوضع التلقائي DHCP.")
                : L("Failed to reset DNS. ", "فشل إعادة DNS. ") + (!string.IsNullOrWhiteSpace(res.StdErr) ? res.StdErr.Trim() : (res.StdOut ?? "").Trim());
            Log(msg);
            ShowToast(msg, isError: !ok, durationMs: ok ? 3500 : 6000);
        }
        #endregion

        #region SECTION 4B: SECURITY & INTRUSION AUDIT
        private UIElement BuildSecurityPage()
        {
            var sp = new StackPanel();
            sp.Children.Add(MakeSectionHeader(L("🛡 Security & Defender Controls", "🛡 مركز الأمان والحماية")));

            var wp = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            wp.Children.Add(MakeBtn(L("🛡 Windows Security", "🛡 تطبيق أمان ويندوز"), L("Opens Windows Security app", "يفتح أمان ويندوز"), "safe", () => SystemEngine.RunTool("windowsdefender:"), true, 200));
            wp.Children.Add(MakeBtn(L("Update Defender Sigs", "تحديث تعريفات الفيروسات"), L("Updates Microsoft Defender definitions", "يحدّث قاعدة بيانات Defender"), "safe", () => SystemEngine.RunPowerShell("try { Update-MpSignature -ErrorAction Stop; Write-Host 'Definitions updated!' -ForegroundColor Green } catch { Write-Host ('Failed to update definitions: ' + $_.Exception.Message) -ForegroundColor Red }", "Defender Update"), false, 210));
            wp.Children.Add(MakeBtn(L("Defender Quick Scan", "فحص سريع للفيروسات"), L("Starts Defender Quick Scan", "يبدأ فحصاً سريعاً عبر Defender"), "confirm", () => { if (Confirm(L("Start Defender Quick Scan?", "بدء فحص سريع؟"))) SystemEngine.RunPowerShell("Start-MpScan -ScanType QuickScan", "Defender Scan"); }, false, 200));
            wp.Children.Add(MakeBtn(L("Firewall Console (wf.msc)", "الجدار الناري المتقدم"), L("Opens wf.msc", "يفتح الجدار الناري المتقدم"), "safe", () => SystemEngine.RunTool("wf.msc"), false, 210));
            sp.Children.Add(wp);

            sp.Children.Add(MakeSectionHeader(L("🕵 Intrusion & Security Audit (Administrators / Security Log / Active Connections)", "🕵 فحص الاختراق والأمان المتقدم (حسابات المسؤولين / سجل الأمان / الاتصالات النشطة)")));

            var card = new Border { Style = (Style)FindResource("McCard"), Margin = new Thickness(0, 0, 0, 12) };
            var stack = new StackPanel();

            _secSummaryTxt = new TextBlock
            {
                Text = L("Scanning Administrators, Security Event Log & Active Connections...", "جارٍ فحص حسابات المسؤولين وسجل الأمان والاتصالات النشطة..."),
                Foreground = (Brush)FindResource("AccentBrush"),
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 10)
            };
            stack.Children.Add(_secSummaryTxt);

            var bar = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
            bar.Children.Add(MakeBtn(L("🔍 Run Full Audit", "🔍 تشغيل الفحص الشامل"), L("Scans Local Administrators, Security Events (4625/4720/4732) & ESTABLISHED connections", "يفحص حسابات المسؤولين وسجل الاختراق والاتصالات النشطة دفعة واحدة"), "safe", () => _ = RefreshAllSecurityAuditAsync(), true, 195));
            bar.Children.Add(MakeBtn(L("👤 Administrators", "👤 حسابات المسؤولين"), L("Lists local Administrators group members", "يعرض حسابات المسؤولين"), "safe", () => { _secAuditView = "admins"; RenderSecurityAuditView(); }, _secAuditView == "admins", 175));
            bar.Children.Add(MakeBtn(L("🚨 Security Log (4625/4720/4732)", "🚨 سجل الاختراق (4625/4720/4732)"), L("Checks last 50 failed logons, created accounts, and group additions", "يفحص آخر 50 محاولة دخول فاشلة أو إنشاء حساب أو تعديل مجموعة"), "safe", () => { _secAuditView = "events"; RenderSecurityAuditView(); }, _secAuditView == "events", 235));
            bar.Children.Add(MakeBtn(L("🌐 Active Connections", "🌐 الاتصالات النشطة"), L("Shows ESTABLISHED connections with Process Name & PID", "يعرض الاتصالات النشطة حالياً مع اسم البرنامج ورقم PID"), "safe", () => { _secAuditView = "netstat"; RenderSecurityAuditView(); }, _secAuditView == "netstat", 205));
            stack.Children.Add(bar);

            _secTableHost = new ContentControl();
            stack.Children.Add(_secTableHost);
            card.Child = stack;
            sp.Children.Add(card);

            _ = RefreshAllSecurityAuditAsync();
            return sp;
        }

        private async Task RefreshAllSecurityAuditAsync()
        {
            if (_secSummaryTxt != null)
                _secSummaryTxt.Text = L("Scanning Administrators, Security Event Log (4625/4720/4732) & Active Connections...",
                                        "جارٍ فحص حسابات المسؤولين وسجل الأمان (4625/4720/4732) والاتصالات النشطة...");

            bool isAr = _settings.IsArabic;
            var tAdmins = Task.Run(() => SecurityAuditEngine.GetLocalAdministrators());
            var tEvents = Task.Run(() => SecurityAuditEngine.GetSecurityAuditEvents(isAr));
            var tConns = Task.Run(() => SecurityAuditEngine.GetEstablishedConnections());

            await Task.WhenAll(tAdmins, tEvents, tConns);

            _cachedAdmins = tAdmins.Result;
            _cachedSecEvents = tEvents.Result;
            _cachedConnections = tConns.Result;

            Dispatcher.Invoke(() =>
            {
                if (_secSummaryTxt != null)
                {
                    _secSummaryTxt.Text = L(
                        $"Audit Ready  •  Administrators: {_cachedAdmins.Count}  |  Security Events (4625/4720/4732): {_cachedSecEvents.Count}  |  ESTABLISHED Connections: {_cachedConnections.Count}",
                        $"اكتمل الفحص  •  حسابات المسؤولين: {_cachedAdmins.Count}  |  أحداث الأمان (4625/4720/4732): {_cachedSecEvents.Count}  |  الاتصالات النشطة: {_cachedConnections.Count}");
                }
                RenderSecurityAuditView();
                Log(L($"Security Audit: {_cachedAdmins.Count} admins, {_cachedSecEvents.Count} events, {_cachedConnections.Count} connections.",
                      $"الفحص الأمني: {_cachedAdmins.Count} مسؤول، {_cachedSecEvents.Count} حدث أمان، {_cachedConnections.Count} اتصال نشط."));
            });
        }

        private void RenderSecurityAuditView()
        {
            if (_secTableHost == null) return;
            var sp = new StackPanel();

            if (_secAuditView == "admins")
            {
                var dg = new DataGrid { Style = (Style)FindResource("McDataGrid"), Height = 260, ItemsSource = _cachedAdmins };
                dg.Columns.Add(new DataGridTextColumn { Header = L("Account Name", "اسم الحساب"), Binding = new System.Windows.Data.Binding("Name"), Width = 280 });
                dg.Columns.Add(new DataGridTextColumn { Header = L("Type", "النوع"), Binding = new System.Windows.Data.Binding("ObjectClass"), Width = 110 });
                dg.Columns.Add(new DataGridTextColumn { Header = L("Source", "المصدر"), Binding = new System.Windows.Data.Binding("PrincipalSource"), Width = 140 });
                dg.Columns.Add(new DataGridTextColumn { Header = "SID", Binding = new System.Windows.Data.Binding("Sid"), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
                sp.Children.Add(dg);

                var tools = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
                tools.Children.Add(MakeBtn(L("👥 Local Users (lusrmgr)", "👥 إدارة المستخدمين (lusrmgr)"), "Opens lusrmgr.msc", "safe",
                    () => SystemEngine.RunTool("lusrmgr.msc"), false, 220));
                sp.Children.Add(tools);
            }
            else if (_secAuditView == "events")
            {
                if (_cachedSecEvents.Count == 0)
                {
                    sp.Children.Add(new TextBlock
                    {
                        Text = L("✔ No Security Audit events found for IDs 4625, 4720, or 4732.",
                                 "✔ لم يتم العثور على أحداث (4625 / 4720 / 4732) في سجل الأمان."),
                        Foreground = (Brush)FindResource("GoodBrush"),
                        FontSize = 12.5,
                        Margin = new Thickness(4, 8, 4, 8),
                        TextWrapping = TextWrapping.Wrap
                    });
                }

                var dg = new DataGrid { Style = (Style)FindResource("McDataGrid"), Height = 260, ItemsSource = _cachedSecEvents };
                dg.Columns.Add(new DataGridTextColumn { Header = L("Time", "الوقت"), Binding = new System.Windows.Data.Binding("Time"), Width = 155 });
                dg.Columns.Add(new DataGridTextColumn { Header = "ID", Binding = new System.Windows.Data.Binding("EventId"), Width = 68 });
                dg.Columns.Add(new DataGridTextColumn { Header = L("Event Type", "نوع الحدث"), Binding = new System.Windows.Data.Binding("EventLabel"), Width = 215 });
                dg.Columns.Add(new DataGridTextColumn { Header = L("Summary (Double-click for details)", "الملخص (انقر مرتين للتفاصيل)"), Binding = new System.Windows.Data.Binding("Summary"), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
                dg.MouseDoubleClick += (s, e) => { if (dg.SelectedItem is SecurityEventRow ev) ShowEventDetailDialog(ev); };
                sp.Children.Add(dg);

                var tools = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
                tools.Children.Add(MakeBtn(L("🔎 View Selected Details", "🔎 عرض تفاصيل الحدث"), L("Shows full Security Event message", "يعرض النص الكامل للحدث المحدد"), "safe", () =>
                {
                    if (dg.SelectedItem is SecurityEventRow ev) ShowEventDetailDialog(ev);
                    else MessageBox.Show(L("Select an event row first.", "اختر حدثاً من الجدول أولاً."), "MouAla Care");
                }, false, 210));
                sp.Children.Add(tools);
            }
            else
            {
                _secConnectionsGrid = new DataGrid { Style = (Style)FindResource("McDataGrid"), Height = 260, ItemsSource = _cachedConnections };
                _secConnectionsGrid.Columns.Add(new DataGridTextColumn { Header = L("Process", "البرنامج"), Binding = new System.Windows.Data.Binding("ProcessName"), Width = 175 });
                _secConnectionsGrid.Columns.Add(new DataGridTextColumn { Header = "PID", Binding = new System.Windows.Data.Binding("Pid"), Width = 75 });
                _secConnectionsGrid.Columns.Add(new DataGridTextColumn { Header = L("Proto", "البرتوكول"), Binding = new System.Windows.Data.Binding("Protocol"), Width = 68 });
                _secConnectionsGrid.Columns.Add(new DataGridTextColumn { Header = L("Local Address", "العنوان المحلي"), Binding = new System.Windows.Data.Binding("LocalAddress"), Width = 195 });
                _secConnectionsGrid.Columns.Add(new DataGridTextColumn { Header = L("Remote Address", "العنوان الخارجي"), Binding = new System.Windows.Data.Binding("RemoteAddress"), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
                _secConnectionsGrid.Columns.Add(new DataGridTextColumn { Header = L("State", "الحالة"), Binding = new System.Windows.Data.Binding("State"), Width = 115 });
                sp.Children.Add(_secConnectionsGrid);

                var tools = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
                tools.Children.Add(MakeBtnAsync(L("↻ Refresh Connections", "↻ تحديث الاتصالات"), L("Re-runs netstat -ano ESTABLISHED", "يعيد فحص الاتصالات النشطة الآن"), "safe", async () =>
                {
                    _cachedConnections = await Task.Run(() => SecurityAuditEngine.GetEstablishedConnections());
                    if (_secConnectionsGrid != null) _secConnectionsGrid.ItemsSource = _cachedConnections;
                    Log(L($"Active ESTABLISHED connections: {_cachedConnections.Count}", $"عدد الاتصالات النشطة: {_cachedConnections.Count}"));
                }, true, 185));

                tools.Children.Add(MakeBtn(L("📋 Copy Remote IP", "📋 نسخ العنوان الخارجي IP"), L("Copies selected remote IP to clipboard", "ينسخ عنوان IP الخارجي"), "safe", () =>
                {
                    if (_secConnectionsGrid?.SelectedItem is ActiveConnectionRow row && !string.IsNullOrEmpty(row.RemoteIpOnly))
                    {
                        Clipboard.SetText(row.RemoteIpOnly);
                        Log(L("Copied IP: ", "تم نسخ IP: ") + row.RemoteIpOnly);
                        ShowToast(L("Remote IP copied.", "تم نسخ عنوان IP الخارجي."));
                    }
                    else ShowToast(L("Select a connection row first.", "اختر اتصالاً من الجدول أولاً."), isError: true);
                }, false, 195));

                tools.Children.Add(MakeBtn(L("✖ Kill Selected Process", "✖ إنهاء العملية المحددة"), L("Terminates the process owning the selected connection (blocks critical system processes)", "يغلق البرنامج المرتبط بهذا الاتصال مع حماية عمليات النظام الأساسية"), "danger", () =>
                {
                    if (_secConnectionsGrid?.SelectedItem is ActiveConnectionRow row && row.Pid > 4)
                    {
                        if (SecurityAuditEngine.IsProtectedSystemProcessName(row.ProcessName))
                        {
                            ShowToast(L($"Cannot terminate protected system process '{row.ProcessName}'.", $"لا يمكن إنهاء عملية النظام المحمية '{row.ProcessName}'."), isError: true);
                            return;
                        }
                        if (Confirm(L($"Terminate '{row.ProcessName}' (PID {row.Pid}) connected to {row.RemoteAddress}?",
                                      $"إنهاء العملية '{row.ProcessName}' (PID {row.Pid}) المتصلة بـ {row.RemoteAddress}؟")))
                        {
                            var res = SecurityAuditEngine.TryTerminateConnectionProcess(row.Pid, row.ProcessName, _settings.IsArabic);
                            Log(res.Message);
                            ShowToast(res.Message, isError: !res.Success);
                            if (res.Success) _ = RefreshAllSecurityAuditAsync();
                        }
                    }
                    else MessageBox.Show(L("Select a non-system process row first.", "اختر عملية مستخدم من الجدول أولاً."), "MouAla Care");
                }, false, 200));

                sp.Children.Add(tools);
            }

            _secTableHost.Content = sp;
        }

        private void ShowEventDetailDialog(SecurityEventRow ev)
        {
            var win = new Window
            {
                Title = $"{ev.EventLabel} — {ev.Time}",
                Width = 720,
                Height = 500,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = this,
                FlowDirection = this.FlowDirection,
                Background = (Brush)FindResource("CardBrush"),
                Foreground = (Brush)FindResource("ForeBrush")
            };
            win.Content = new TextBox
            {
                Text = ev.FullMessage,
                IsReadOnly = true,
                TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Background = (Brush)FindResource("BgBrush"),
                Foreground = (Brush)FindResource("ForeBrush"),
                FontFamily = new FontFamily("Consolas"),
                FontSize = 12,
                Padding = new Thickness(12),
                Margin = new Thickness(12)
            };
            win.ShowDialog();
        }
        #endregion
    }
}
