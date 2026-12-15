using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using MouAlaCare.Models;
using MouAlaCare.Services;

namespace MouAlaCare
{
    public partial class MainWindow
    {
        private PublicIpInfo _lastPublicIp;
        private List<VpnGateServerRow> _vpnGateServers = new List<VpnGateServerRow>();
        private DateTime _lastVpnGateFetchUtc = DateTime.MinValue;
        private string _activeVpnCountryFilter = "ALL";

        #region SECTION 4C: TRUSTED VPN HUB (COUNTRY CHANGER + WIREGUARD FLAGS + WARP/PROTON/WIN VPN)
        private UIElement BuildVpnPage()
        {
            var sp = new StackPanel();

            // Forward-declared controls & state captured by refresh local functions
            DataGrid wgGrid = null;
            TextBlock warpStatusTxt = null;
            Button warpToggleBtn = null;
            bool warpInstalled = false;
            bool warpConnected = false;
            DataGrid winVpnGrid = null;

            // 1. Live Public IP & VPN Protection Status Card
            sp.Children.Add(MakeSectionHeader(L("🔐 VPN Hub — Live Location, Public IP & Status", "🔐 مركز الـ VPN — الموقع الحالي والـ IP العام وحالة الاتصال")));
            var ipCard = new Border { Style = (Style)FindResource("McCard"), Margin = new Thickness(0, 0, 0, 12) };
            var ipStack = new StackPanel();

            var vpnBadgeTxt = new TextBlock
            {
                Text = L("Public IP check is off until you click Refresh.", "فحص الـ IP العام متوقف حتى تضغط تحديث."),
                Foreground = (Brush)FindResource("AccentBrush"),
                FontSize = 13.5,
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center,
                TextWrapping = TextWrapping.Wrap
            };
            var ipSubTxt = new TextBlock
            {
                Text = L("Public IP: --   |   Location: --   |   ISP: --", "عنوان IP العام: --   |   الموقع: --   |   مزود الخدمة: --"),
                Foreground = (Brush)FindResource("MutedBrush"),
                FontSize = 12,
                Margin = new Thickness(0, 5, 0, 10),
                TextWrapping = TextWrapping.Wrap
            };
            ipStack.Children.Add(vpnBadgeTxt);
            ipStack.Children.Add(ipSubTxt);

            async Task RefreshIpAsync()
            {
                bool ar = _settings.IsArabic;
                vpnBadgeTxt.Foreground = (Brush)FindResource("AccentBrush");
                vpnBadgeTxt.Text = L("Checking public IP & active VPN adapters...", "جارٍ فحص الـ IP العام وكروت الـ VPN النشطة...");
                var info = await VpnEngine.GetPublicIpInfoAsync(ar);
                _lastPublicIp = info;

                bool hasVpn = !string.IsNullOrWhiteSpace(info.ActiveVpnAdapter);
                vpnBadgeTxt.Foreground = (Brush)FindResource(hasVpn ? "GoodBrush" : "WarnBrush");
                vpnBadgeTxt.Text = hasVpn
                    ? L($"🟢 VPN Active ({info.ActiveVpnAdapter})", $"🟢 اتصال VPN نشط ({info.ActiveVpnAdapter})")
                    : L("🟡 Direct Connection (No active VPN tunnel detected)", "🟡 اتصال مباشر (لا يوجد نفق VPN نشط حالياً)");

                if (info.Success)
                {
                    ipSubTxt.Text = L(
                        $"Public IP: {info.Ip}   |   Location: {info.City}, {info.Country}   |   ISP: {info.Isp}",
                        $"عنوان IP العام: {info.Ip}   |   الموقع: {info.City}، {info.Country}   |   مزود الخدمة: {info.Isp}");
                }
                else
                {
                    ipSubTxt.Text = string.IsNullOrWhiteSpace(info.Error)
                        ? L("Public IP lookup unavailable.", "تعذّر جلب الـ IP العام.")
                        : info.Error;
                }
            }

            var ipBtns = new WrapPanel();
            ipBtns.Children.Add(MakeBtnAsync(
                L("🛑 Disconnect ALL VPNs & Restore Net", "🛑 فصل كل الـ VPN والعودة لنت الشركة"),
                L("Disconnects WARP, WireGuard, VPN Gate & Windows VPNs, closes VPN apps, resets public DNS presets & flushes DNS (keeps corporate static DNS safe)",
                  "يفصل كل اتصالات VPN (WARP و WireGuard و VPN Gate و VPN ويندوز)، يغلق تطبيقات الـ VPN، يعيد DNS التلقائي ويفرّغ كاش DNS للعودة لنت الشركة فوراً"),
                "danger", async () =>
                {
                    await ExecuteKillAllVpnsAsync();
                    await RefreshWarpAsync();
                    await ReloadWgAsync();
                    await ReloadWinVpnAsync();
                    await RefreshIpAsync();
                }, false, 295));
            ipBtns.Children.Add(MakeBtnAsync(L("↻ Refresh IP & Location", "↻ تحديث الموقع والـ IP"), L("Contacts ipwho.is (fallback api.ipify.org) to check public IP, country, ISP & active VPN adapters", "يتصل بخدمة ipwho.is (واحتياطياً api.ipify.org) لفحص الـ IP العام والدولة ومزود الخدمة وكروت الـ VPN"), "safe", () => RefreshIpAsync(), true, 195));
            ipBtns.Children.Add(MakeBtn(L("📋 Copy Public IP", "📋 نسخ الـ IP العام"), L("Copies your current public IP to clipboard", "ينسخ عنوان IP العام للحافظة"), "safe", () =>
            {
                if (_lastPublicIp != null && _lastPublicIp.Success && !string.IsNullOrEmpty(_lastPublicIp.Ip))
                {
                    Clipboard.SetText(_lastPublicIp.Ip);
                    ShowToast(L("Public IP copied.", "تم نسخ عنوان IP العام."));
                }
                else ShowToast(L("Refresh IP first.", "حدّث بيانات الـ IP أولاً."), isError: true);
            }, false, 170));
            ipStack.Children.Add(ipBtns);
            ipCard.Child = ipStack;
            sp.Children.Add(ipCard);

            // 2. INSTANT FREE COUNTRY SERVERS (VPN GATE — NO ACCOUNT REQUIRED)
            sp.Children.Add(MakeSectionHeader(L("🌍 Instant Free Country Servers (VPN Gate — USA / UK / France / Canada / Germany / Japan...)", "🌍 تغيير الدولة فوراً بدون حساب (سيرفرات VPN Gate المجانية — أمريكا / فرنسا / كندا / بريطانيا / اليابان...)")));
            var vgCard = new Border { Style = (Style)FindResource("McCard"), Margin = new Thickness(0, 0, 0, 12) };
            var vgStack = new StackPanel();

            vgStack.Children.Add(new TextBlock
            {
                Text = L("⚠ Academic volunteer servers (University of Tsukuba) connected via Windows built-in L2TP/IPsec — great for changing country quickly without registration. Do NOT use volunteer servers for online banking or sensitive passwords.",
                         "⚠ سيرفرات تطوعية أكاديمية (جامعة تسوكوبا) تتصل عبر VPN ويندوز المدمج (L2TP) بدون تسجيل أو برامج إضافية — ممتازة لتغيير الدولة بسرعة. يُنصح بعدم استخدامها للتعاملات البنكية أو كلمات المرور الحساسة."),
                Foreground = (Brush)FindResource("WarnBrush"),
                FontSize = 11.5,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 8)
            });

            var vgStatusTxt = new TextBlock
            {
                Text = L("Click 'Fetch Live Servers' to load available countries from VPN Gate...", "اضغط 'جلب السيرفرات المتاحة' لتحميل أحدث قائمة دول من VPN Gate..."),
                Foreground = (Brush)FindResource("MutedBrush"),
                FontSize = 12,
                Margin = new Thickness(0, 0, 0, 6)
            };
            vgStack.Children.Add(vgStatusTxt);

            var countryPills = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            var vgGrid = new DataGrid { Style = (Style)FindResource("McDataGrid"), Height = 195, Margin = new Thickness(0, 0, 0, 8) };
            vgGrid.Columns.Add(new DataGridTextColumn { Header = L("Country", "الدولة"), Binding = new System.Windows.Data.Binding("CountryDisplay"), Width = 215 });
            vgGrid.Columns.Add(new DataGridTextColumn { Header = "IP", Binding = new System.Windows.Data.Binding("Ip"), Width = 140 });
            vgGrid.Columns.Add(new DataGridTextColumn { Header = L("Speed", "السرعة"), Binding = new System.Windows.Data.Binding("SpeedText"), Width = 105 });
            vgGrid.Columns.Add(new DataGridTextColumn { Header = "Ping", Binding = new System.Windows.Data.Binding("PingText"), Width = 80 });
            vgGrid.Columns.Add(new DataGridTextColumn { Header = L("Users", "المتصلون"), Binding = new System.Windows.Data.Binding("Sessions"), Width = 80 });
            vgGrid.Columns.Add(new DataGridTextColumn { Header = L("Host", "السيرفر"), Binding = new System.Windows.Data.Binding("HostName"), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });

            void ApplyVpnGateFilter()
            {
                var filtered = _activeVpnCountryFilter == "ALL"
                    ? _vpnGateServers
                    : _vpnGateServers.Where(s => string.Equals(s.CountryCode, _activeVpnCountryFilter, StringComparison.OrdinalIgnoreCase)).ToList();
                vgGrid.ItemsSource = filtered;
                if (_vpnGateServers.Count > 0)
                {
                    vgStatusTxt.Foreground = (Brush)FindResource(filtered.Count > 0 ? "GoodBrush" : "WarnBrush");
                    vgStatusTxt.Text = filtered.Count > 0
                        ? L($"Showing {filtered.Count} server(s) (Total live: {_vpnGateServers.Count}). Select a row and click 'Connect Country'.",
                            $"عرض {filtered.Count} سيرفر (الإجمالي المتاح الآن: {_vpnGateServers.Count}). اختر دولة من الجدول واضغط 'اتصال بالدولة المحددة'.")
                        : L("No volunteer server is online in this country right now. Try another country or refresh.",
                            "لا يوجد سيرفر متطوع متاح لهذه الدولة في هذه اللحظة — جرّب دولة أخرى أو استخدم WireGuard بالأسفل.");
                }
            }

            void BuildCountryPills()
            {
                countryPills.Children.Clear();
                var filters = new (string Code, string En, string Ar)[]
                {
                    ("ALL", "★ All",         "★ الكل"),
                    ("US",  "🇺🇸 USA",        "🇺🇸 أمريكا"),
                    ("FR",  "🇫🇷 France",     "🇫🇷 فرنسا"),
                    ("CA",  "🇨🇦 Canada",     "🇨🇦 كندا"),
                    ("GB",  "🇬🇧 UK",         "🇬🇧 بريطانيا"),
                    ("DE",  "🇩🇪 Germany",    "🇩🇪 ألمانيا"),
                    ("NL",  "🇳🇱 Netherlands","🇳🇱 هولندا"),
                    ("JP",  "🇯🇵 Japan",      "🇯🇵 اليابان"),
                    ("KR",  "🇰🇷 Korea",      "🇰🇷 كوريا")
                };

                foreach (var f in filters)
                {
                    string code = f.Code;
                    int cnt = code == "ALL"
                        ? _vpnGateServers.Count
                        : _vpnGateServers.Count(s => string.Equals(s.CountryCode, code, StringComparison.OrdinalIgnoreCase));
                    bool active = code == _activeVpnCountryFilter;
                    var pill = new Button
                    {
                        Content = $"{L(f.En, f.Ar)} ({cnt})",
                        Style = (Style)FindResource(active ? "McPrimaryButton" : "McButton"),
                        Height = 30,
                        Padding = new Thickness(9, 3, 9, 3),
                        Margin = new Thickness(0, 0, 5, 5),
                        FontSize = 11.5
                    };
                    pill.Click += (s, e) =>
                    {
                        _activeVpnCountryFilter = code;
                        BuildCountryPills();
                        ApplyVpnGateFilter();
                    };
                    countryPills.Children.Add(pill);
                }
            }

            async Task FetchServersAsync()
            {
                bool ar = _settings.IsArabic;
                vgStatusTxt.Foreground = (Brush)FindResource("AccentBrush");
                vgStatusTxt.Text = L("Fetching live country servers from VPN Gate (vpngate.net)...", "جارٍ جلب أحدث سيرفرات الدول من VPN Gate...");
                var res = await VpnEngine.FetchVpnGateServersAsync(ar);
                if (!string.IsNullOrEmpty(res.Error))
                {
                    vgStatusTxt.Foreground = (Brush)FindResource("BadBrush");
                    vgStatusTxt.Text = res.Error;
                    ShowToast(res.Error, isError: true);
                    return;
                }
                _vpnGateServers = res.Servers;
                _lastVpnGateFetchUtc = DateTime.UtcNow;
                BuildCountryPills();
                ApplyVpnGateFilter();
                Log(L($"Fetched {_vpnGateServers.Count} live VPN Gate servers.", $"تم جلب {_vpnGateServers.Count} سيرفر دولي من VPN Gate."));
            }

            BuildCountryPills();
            vgStack.Children.Add(countryPills);
            vgStack.Children.Add(vgGrid);

            var vgBar = new WrapPanel();
            vgBar.Children.Add(MakeBtnAsync(
                L("⚡ Auto-Connect Best (VPN Gate)", "⚡ اتصال تلقائي بأفضل سيرفر"),
                L("Automatically tries the fastest VPN Gate servers for the active country filter until one connects", "يجرّب تلقائياً أسرع سيرفرات VPN Gate حسب الدولة المختارة بالأعلى (أو الكل) حتى يتصل بأول سيرفر شغّال"),
                "confirm", async () =>
                {
                    if (!Confirm(L("VPN Gate uses volunteer servers with a public L2TP pre-shared key and optional encryption. Do not use it for banking, sensitive passwords, or as a privacy guarantee. Continue?",
                                   "يستخدم VPN Gate سيرفرات تطوعية مع مفتاح L2TP عام وتشفير اختياري. لا تستخدمه للبنوك أو كلمات المرور الحساسة ولا تعتبره ضماناً للخصوصية. هل تريد المتابعة؟")))
                        return;
                    bool ar = _settings.IsArabic;
                    if (_vpnGateServers.Count == 0)
                    {
                        await FetchServersAsync();
                        if (_vpnGateServers.Count == 0) return;
                    }
                    var snapshot = _vpnGateServers.ToList();
                    string filter = _activeVpnCountryFilter;
                    var res = await RunWithLoadingAsync(
                        L("Auto-connecting to best VPN Gate server...", "جاري البحث والاتصال التلقائي بأفضل سيرفر VPN Gate..."),
                        () => Task.Run(() => VpnEngine.AutoConnectBestVpnGate(
                            snapshot,
                            filter,
                            ar,
                            status => Dispatcher.BeginInvoke(new Action(() =>
                            {
                                if (LoadingText != null) LoadingText.Text = status;
                                vgStatusTxt.Foreground = (Brush)FindResource("AccentBrush");
                                vgStatusTxt.Text = status;
                            })),
                            maxAttempts: 6)));

                    Log(res.Message);
                    if (res.Success && res.ConnectedServer != null)
                    {
                        vgStatusTxt.Foreground = (Brush)FindResource("GoodBrush");
                        vgStatusTxt.Text = "✔ " + res.Message;
                        vgGrid.SelectedItem = res.ConnectedServer;
                        try { vgGrid.ScrollIntoView(res.ConnectedServer); } catch { }
                        ShowToast(res.Message, isError: false, durationMs: 5000);
                    }
                    else
                    {
                        vgStatusTxt.Foreground = (Brush)FindResource("WarnBrush");
                        vgStatusTxt.Text = res.Message;
                        ShowToast(res.Message, isError: true, durationMs: 6000);
                    }
                    await Task.Delay(1500);
                    await RefreshIpAsync();
                }, true, 240));

            vgBar.Children.Add(MakeBtnAsync(
                L("🌍 Connect Selected", "🌍 اتصال بالمحدد"),
                L("Connects directly to the selected server row via Windows built-in L2TP/IPsec", "يتصل مباشرة بالسيرفر المحدد من الجدول عبر VPN ويندوز المدمج"),
                "confirm", async () =>
                {
                    if (!(vgGrid.SelectedItem is VpnGateServerRow row))
                    {
                        ShowToast(L("Select a country server from the table first.", "اختر سيرفر دولة من الجدول أولاً."), isError: true);
                        return;
                    }
                    if (!Confirm(L("VPN Gate uses volunteer servers with a public L2TP pre-shared key and optional encryption. Do not use it for banking, sensitive passwords, or as a privacy guarantee. Continue?",
                                   "يستخدم VPN Gate سيرفرات تطوعية مع مفتاح L2TP عام وتشفير اختياري. لا تستخدمه للبنوك أو كلمات المرور الحساسة ولا تعتبره ضماناً للخصوصية. هل تريد المتابعة؟")))
                        return;
                    bool ar = _settings.IsArabic;
                    var res = await RunWithLoadingAsync(
                        L($"Connecting to {row.CountryDisplay} ({row.Ip})...", $"جاري الاتصال بسيرفر {row.CountryDisplay} ({row.Ip})..."),
                        () => Task.Run(() => VpnEngine.ConnectVpnGateL2tp(row.Ip, row.CountryDisplay, ar)));
                    Log(res.Message);
                    ShowToast(res.Message, isError: !res.Success, durationMs: 5000);
                    await Task.Delay(1500);
                    await RefreshIpAsync();
                }, false, 165));

            vgBar.Children.Add(MakeBtnAsync(
                L("⏹ Disconnect Country", "⏹ فصل اتصال الدولة"),
                L("Disconnects VPN Gate L2TP and removes temporary profile", "يفصل اتصال سيرفر الدولة ويعيد اتصالك الطبيعي"),
                "confirm", async () =>
                {
                    bool ar = _settings.IsArabic;
                    var res = await RunWithLoadingAsync(
                        L("Disconnecting Country VPN...", "جاري فصل اتصال الدولة..."),
                        () => Task.Run(() => VpnEngine.DisconnectVpnGate(ar)));
                    Log(res.Message);
                    ShowToast(res.Message);
                    await Task.Delay(1200);
                    await RefreshIpAsync();
                }, false, 185));

            vgBar.Children.Add(MakeBtnAsync(
                L("↻ Fetch Live Servers", "↻ جلب السيرفرات المتاحة"),
                L("Downloads the latest live country server list from University of Tsukuba VPN Gate", "يجلب أحدث قائمة سيرفرات دول متاحة حالياً"),
                "safe", () => FetchServersAsync(), false, 195));

            vgBar.Children.Add(MakeBtnAsync(
                L("💾 Export .ovpn (OpenVPN)", "💾 حفظ .ovpn لـ OpenVPN"),
                L("Saves a sanitized .ovpn file (script hooks blocked) for OpenVPN Connect if L2TP is busy", "يحفظ ملف .ovpn آمن ومفحوص لفتحه ببرنامج OpenVPN Connect إذا كان L2TP مشغولاً"),
                "safe", async () =>
                {
                    if (!(vgGrid.SelectedItem is VpnGateServerRow row))
                    {
                        ShowToast(L("Select a server row first.", "اختر سيرفراً من الجدول أولاً."), isError: true);
                        return;
                    }
                    bool ar = _settings.IsArabic;
                    var res = await Task.Run(() => VpnEngine.SaveVpnGateOvpn(row, ar));
                    Log(res.Message);
                    ShowToast(res.Message, isError: !res.Success, durationMs: 4500);
                    if (res.Success)
                        SystemEngine.RunTool("explorer.exe", System.IO.Path.GetDirectoryName(res.FilePath));
                }, false, 205));

            vgStack.Children.Add(vgBar);
            vgCard.Child = vgStack;
            sp.Children.Add(vgCard);

            // 3. HIGH-SPEED WIREGUARD TUNNELS WITH COUNTRY FLAGS (PROTON / WINDSCRIBE / CUSTOM)
            bool wgInstalled = VpnEngine.FindWireGuardExe() != null;
            sp.Children.Add(MakeSectionHeader(L(
                $"🔒 Private High-Speed WireGuard Tunnels ({(wgInstalled ? "WireGuard Ready" : "WireGuard Not Installed")}) — Country Flags (Proton / Windscribe)",
                $"🔒 أنفاق WireGuard السريعة والآمنة ({(wgInstalled ? "WireGuard جاهز" : "WireGuard غير مثبّت")}) — بأعلام الدول (Proton / Windscribe)")));

            var wgCard = new Border { Style = (Style)FindResource("McCard"), Margin = new Thickness(0, 0, 0, 12) };
            var wgStack = new StackPanel();
            wgGrid = new DataGrid { Style = (Style)FindResource("McDataGrid"), Height = 155, Margin = new Thickness(0, 0, 0, 8) };
            wgGrid.Columns.Add(new DataGridTextColumn { Header = L("Country", "الدولة"), Binding = new System.Windows.Data.Binding("CountryDisplay"), Width = 195 });
            wgGrid.Columns.Add(new DataGridTextColumn { Header = L("Tunnel", "اسم الملف"), Binding = new System.Windows.Data.Binding("Name"), Width = 175 });
            wgGrid.Columns.Add(new DataGridTextColumn { Header = L("Status", "الحالة"), Binding = new System.Windows.Data.Binding("StateText"), Width = 120 });
            wgGrid.Columns.Add(new DataGridTextColumn { Header = L("Endpoint", "السيرفر (Endpoint)"), Binding = new System.Windows.Data.Binding("Endpoint"), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
            wgStack.Children.Add(wgGrid);

            async Task ReloadWgAsync()
            {
                bool ar = _settings.IsArabic;
                var rows = await Task.Run(() => VpnEngine.GetWireGuardTunnels(ar));
                if (wgGrid != null) wgGrid.ItemsSource = rows;
            }

            var wgBar = new WrapPanel();
            wgBar.Children.Add(MakeBtnAsync(
                L("📥 Import .conf (Proton/WG)", "📥 استيراد ملف .conf"),
                L("Imports a WireGuard .conf file, auto-detects country flag, and blocks unsafe PreUp/PostUp script hooks", "يستورد ملف WireGuard، يتعرف تلقائياً على علم الدولة، ويمنع أي أوامر مخفية"),
                "safe", async () =>
                {
                    var dlg = new OpenFileDialog
                    {
                        Title = L("Select WireGuard Configuration File (.conf)", "اختر ملف إعداد WireGuard (.conf)"),
                        Filter = "WireGuard Config (*.conf)|*.conf|All Files (*.*)|*.*"
                    };
                    if (dlg.ShowDialog() != true) return;
                    bool ar = _settings.IsArabic;
                    var res = await Task.Run(() => VpnEngine.ImportWireGuardConfig(dlg.FileName, ar));
                    Log(res.Message);
                    ShowToast(res.Message, isError: !res.Success, durationMs: 4000);
                    await ReloadWgAsync();
                }, true, 210));

            wgBar.Children.Add(MakeBtnAsync(
                L("▶ Connect Tunnel", "▶ اتصال بالنفق"),
                L("Starts the selected WireGuard tunnel service", "يشغّل نفق WireGuard المحدد"),
                "confirm", async () =>
                {
                    if (!(wgGrid.SelectedItem is WireGuardTunnelRow row))
                    {
                        ShowToast(L("Select a WireGuard tunnel from the table first.", "اختر نفقاً من الجدول أولاً."), isError: true);
                        return;
                    }
                    bool ar = _settings.IsArabic;
                    var res = await RunWithLoadingAsync(
                        L($"Connecting {row.CountryDisplay}...", $"جاري الاتصال بـ {row.CountryDisplay}..."),
                        () => Task.Run(() => VpnEngine.ConnectWireGuardTunnel(row.ConfigPath, ar)));
                    Log(res.Message);
                    ShowToast(res.Message, isError: !res.Success);
                    await Task.Delay(1500);
                    await ReloadWgAsync();
                    await RefreshIpAsync();
                }, false, 160));

            wgBar.Children.Add(MakeBtnAsync(
                L("⏹ Disconnect", "⏹ فصل النفق"),
                L("Stops the selected WireGuard tunnel service", "يوقف نفق WireGuard المحدد"),
                "confirm", async () =>
                {
                    if (!(wgGrid.SelectedItem is WireGuardTunnelRow row))
                    {
                        ShowToast(L("Select a WireGuard tunnel first.", "اختر نفقاً من الجدول أولاً."), isError: true);
                        return;
                    }
                    bool ar = _settings.IsArabic;
                    var res = await RunWithLoadingAsync(
                        L($"Disconnecting {row.Name}...", $"جاري فصل {row.Name}..."),
                        () => Task.Run(() => VpnEngine.DisconnectWireGuardTunnel(row.Name, ar)));
                    Log(res.Message);
                    ShowToast(res.Message, isError: !res.Success);
                    await Task.Delay(1200);
                    await ReloadWgAsync();
                    await RefreshIpAsync();
                }, false, 140));

            wgBar.Children.Add(MakeBtnAsync(
                L("🗑 Remove", "🗑 حذف"),
                L("Disconnects and removes the selected .conf profile", "يفصل ويحذف ملف الإعداد المحدد"),
                "danger", async () =>
                {
                    if (!(wgGrid.SelectedItem is WireGuardTunnelRow row))
                    {
                        ShowToast(L("Select a tunnel to remove.", "اختر نفقاً لحذفه."), isError: true);
                        return;
                    }
                    if (!Confirm(L($"Remove WireGuard profile '{row.Name}'?", $"حذف ملف WireGuard '{row.Name}'؟"))) return;
                    bool ar = _settings.IsArabic;
                    var res = await Task.Run(() => VpnEngine.DeleteWireGuardTunnel(row.Name, row.ConfigPath, ar));
                    Log(res.Message);
                    ShowToast(res.Message, isError: !res.Success);
                    await ReloadWgAsync();
                }, false, 110));

            wgBar.Children.Add(MakeBtn(
                L("📖 Free US/FR/CA/UK Guide", "📖 دليل ملفات أمريكا/فرنسا/كندا/بريطانيا"),
                L("Shows how to get fast free WireGuard .conf files from Proton VPN & Windscribe", "يشرح طريقة تنزيل ملفات WireGuard مجانية سريعة لدول أمريكا وفرنسا وكندا وبريطانيا"),
                "safe", () =>
                {
                    var ans = MessageBox.Show(
                        L("Get fast, private WireGuard .conf files for major countries:\n\n• Proton VPN Free (account.protonvpn.com):\n  Downloads → WireGuard → choose Free servers (🇺🇸 US / 🇳🇱 NL / 🇯🇵 JP) → Download .conf\n\n• Windscribe Free (10 GB/month at windscribe.com):\n  Includes 🇺🇸 USA, 🇫🇷 France, 🇨🇦 Canada, 🇬🇧 UK, 🇩🇪 Germany, 🇳🇱 Netherlands, 🇨🇭 Switzerland\n\nThen click 'Import .conf' here — MouAla Care automatically detects the country flag!\n\nOpen account.protonvpn.com now?",
                          "للحصول على ملفات WireGuard مجانية وسريعة ومشفّرة بأعلى خصوصية:\n\n• Proton VPN المجاني (account.protonvpn.com):\n  اذهب إلى Downloads ← WireGuard ← اختر سيرفر مجاني (🇺🇸 أمريكا / 🇳🇱 هولندا / 🇯🇵 اليابان) وحمّل ملف .conf\n\n• Windscribe المجاني (10 جيجا شهرياً):\n  يوفّر دول 🇺🇸 أمريكا، 🇫🇷 فرنسا، 🇨🇦 كندا، 🇬🇧 بريطانيا، 🇩🇪 ألمانيا، 🇳🇱 هولندا، 🇨🇭 سويسرا\n\nبعد التنزيل اضغط 'استيراد ملف .conf' هنا وسيتعرف البرنامج تلقائياً على علم الدولة!\n\nهل تريد فتح account.protonvpn.com الآن؟"),
                        "MouAla Care — WireGuard Country Guide", MessageBoxButton.YesNo, MessageBoxImage.Information);
                    if (ans == MessageBoxResult.Yes)
                        SystemEngine.RunTool("https://account.protonvpn.com/");
                }, false, 265));

            if (!wgInstalled)
            {
                wgBar.Children.Add(MakeBtn(
                    L("⬇ Install WireGuard", "⬇ تثبيت WireGuard الرسمي"),
                    L("Installs official WireGuard client via Winget (WireGuard.WireGuard)", "يثبّت برنامج WireGuard الرسمي عبر Winget"),
                    "confirm", () =>
                    {
                        if (Confirm(L("Install official WireGuard via Winget (WireGuard.WireGuard)?", "تثبيت برنامج WireGuard الرسمي عبر Winget؟")))
                        {
                            SystemEngine.RunConsoleTool("winget.exe", new[] { "install", "--id", "WireGuard.WireGuard", "-e", "--accept-package-agreements", "--accept-source-agreements" }, "Install WireGuard");
                            Log("Started official Winget install: WireGuard.WireGuard");
                        }
                    }, false, 200));
            }

            wgStack.Children.Add(wgBar);
            wgCard.Child = wgStack;
            sp.Children.Add(wgCard);

            // 4. OFFICIAL APPS (WARP / PROTON) + WINDOWS BUILT-IN CORPORATE VPN
            sp.Children.Add(MakeSectionHeader(L("⚡ Official VPN Apps & Windows Built-in VPNs", "⚡ التطبيقات الرسمية واتصالات VPN ويندوز المدمجة")));
            var quickCard = new Border { Style = (Style)FindResource("McCard"), Margin = new Thickness(0, 0, 0, 12) };
            var quickStack = new StackPanel();
            warpStatusTxt = new TextBlock
            {
                Text = L("Checking Cloudflare WARP status...", "جارٍ فحص حالة Cloudflare WARP..."),
                Foreground = (Brush)FindResource("MutedBrush"),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 3)
            };
            quickStack.Children.Add(warpStatusTxt);
            quickStack.Children.Add(new TextBlock
            {
                Text = L("ℹ Note: Cloudflare WARP encrypts your traffic locally for speed & privacy without changing your country IP. Use Country Servers or WireGuard above to change country.",
                         "ℹ ملاحظة: Cloudflare WARP يشفّر اتصالك محلياً للسرعة والخصوصية مع بقاء دولتك كما هي. لتغيير الدولة استخدم سيرفرات الدول أو WireGuard بالأعلى."),
                Foreground = (Brush)FindResource("MutedBrush"),
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 8)
            });

            var quickWp = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };

            async Task RefreshWarpAsync()
            {
                bool ar = _settings.IsArabic;
                var st = await Task.Run(() => VpnEngine.GetWarpStatus(ar));
                warpInstalled = st.IsInstalled;
                warpConnected = st.IsConnected;
                if (warpStatusTxt != null)
                {
                    warpStatusTxt.Text = L("Cloudflare WARP: ", "حالة Cloudflare WARP: ") + st.StatusText;
                    warpStatusTxt.Foreground = (Brush)FindResource(st.IsConnected ? "GoodBrush" : "MutedBrush");
                }
                if (warpToggleBtn != null)
                {
                    warpToggleBtn.Content = !st.IsInstalled
                        ? L("⬇ Install Cloudflare WARP", "⬇ تثبيت Cloudflare WARP")
                        : st.IsConnected
                            ? L("⏹ Disconnect WARP", "⏹ فصل Cloudflare WARP")
                            : L("⚡ Connect WARP (Local Encrypt)", "⚡ اتصال WARP (تشفير محلي)");
                }
            }

            warpToggleBtn = MakeBtnAsync(
                L("⚡ Connect WARP (Local Encrypt)", "⚡ اتصال WARP (تشفير محلي)"),
                L("Connects/disconnects official Cloudflare WARP via warp-cli, or installs it via Winget", "يتصل أو يفصل Cloudflare WARP الرسمي عبر warp-cli، أو يثبّته عبر Winget"),
                "confirm", async () =>
                {
                    if (!warpInstalled)
                    {
                        if (Confirm(L("Install official Cloudflare WARP via Winget (Cloudflare.Warp)?", "تثبيت برنامج Cloudflare WARP الرسمي عبر Winget؟")))
                        {
                            SystemEngine.RunConsoleTool("winget.exe", new[] { "install", "--id", "Cloudflare.Warp", "-e", "--accept-package-agreements", "--accept-source-agreements" }, "Install Cloudflare WARP");
                            Log("Started official Winget install: Cloudflare.Warp");
                        }
                        return;
                    }

                    bool target = !warpConnected;
                    bool ar = _settings.IsArabic;
                    var res = await RunWithLoadingAsync(
                        target ? L("Connecting Cloudflare WARP...", "جاري الاتصال بـ Cloudflare WARP...") : L("Disconnecting Cloudflare WARP...", "جاري فصل Cloudflare WARP..."),
                        () => Task.Run(() => VpnEngine.SetWarpConnected(target, ar)));
                    Log(res.Message);
                    ShowToast(res.Message, isError: !res.Success);
                    await Task.Delay(1800);
                    await RefreshWarpAsync();
                    await RefreshIpAsync();
                }, false, 240);
            quickWp.Children.Add(warpToggleBtn);

            bool protonInstalled = VpnEngine.FindProtonVpnExe() != null;
            quickWp.Children.Add(MakeBtn(
                protonInstalled ? L("🛡 Open Proton VPN", "🛡 فتح Proton VPN") : L("⬇ Install Proton VPN (Official)", "⬇ تثبيت Proton VPN (الرسمي)"),
                L("Launches official Proton VPN app or installs it via Winget (Proton.ProtonVPN)", "يفتح تطبيق Proton VPN الرسمي أو يثبّته عبر Winget"),
                "confirm", () =>
                {
                    string exe = VpnEngine.FindProtonVpnExe();
                    if (!string.IsNullOrEmpty(exe))
                    {
                        SystemEngine.RunTool(exe);
                        Log("Launched Proton VPN.");
                    }
                    else if (Confirm(L("Install official Proton VPN via Winget (Proton.ProtonVPN)?", "تثبيت تطبيق Proton VPN الرسمي عبر Winget؟")))
                    {
                        SystemEngine.RunConsoleTool("winget.exe", new[] { "install", "--id", "Proton.ProtonVPN", "-e", "--accept-package-agreements", "--accept-source-agreements" }, "Install Proton VPN");
                        Log("Started official Winget install: Proton.ProtonVPN");
                    }
                }, false, 230));

            quickWp.Children.Add(MakeBtn(
                L("⚙ Windows VPN Settings", "⚙ إعدادات VPN ويندوز"),
                L("Opens ms-settings:network-vpn to add corporate IKEv2/L2TP/SSTP profiles", "يفتح إعدادات VPN في ويندوز لإضافة اتصالات العمل"),
                "safe", () => SystemEngine.RunTool("ms-settings:network-vpn"), false, 200));

            quickStack.Children.Add(quickWp);

            // Windows Built-in VPN Connections grid inside the same compact card
            winVpnGrid = new DataGrid { Style = (Style)FindResource("McDataGrid"), Height = 125, Margin = new Thickness(0, 0, 0, 8) };
            winVpnGrid.Columns.Add(new DataGridTextColumn { Header = L("Windows VPN Profile", "اتصال VPN ويندوز"), Binding = new System.Windows.Data.Binding("Name"), Width = 210 });
            winVpnGrid.Columns.Add(new DataGridTextColumn { Header = L("Server", "السيرفر"), Binding = new System.Windows.Data.Binding("ServerAddress"), Width = 210 });
            winVpnGrid.Columns.Add(new DataGridTextColumn { Header = L("Protocol", "البروتوكول"), Binding = new System.Windows.Data.Binding("TunnelType"), Width = 120 });
            winVpnGrid.Columns.Add(new DataGridTextColumn { Header = L("Status", "الحالة"), Binding = new System.Windows.Data.Binding("Status"), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
            quickStack.Children.Add(winVpnGrid);

            async Task ReloadWinVpnAsync()
            {
                var rows = await Task.Run(() => VpnEngine.GetWindowsVpnConnections());
                if (winVpnGrid != null) winVpnGrid.ItemsSource = rows;
            }

            var winBar = new WrapPanel();
            winBar.Children.Add(MakeBtnAsync(L("▶ Connect Profile", "▶ اتصال بالملف"), L("Connects selected Windows VPN profile via rasdial", "يتصل بملف VPN المحدد عبر rasdial"), "confirm", async () =>
            {
                if (!(winVpnGrid.SelectedItem is WindowsVpnRow row))
                {
                    ShowToast(L("Select a Windows VPN profile first.", "اختر اتصال VPN من الجدول أولاً."), isError: true);
                    return;
                }
                bool ar = _settings.IsArabic;
                var res = await RunWithLoadingAsync(
                    L($"Connecting to {row.Name}...", $"جاري الاتصال بـ {row.Name}..."),
                    () => Task.Run(() => VpnEngine.ConnectWindowsVpn(row.Name, ar)));
                Log(res.Message);
                ShowToast(res.Message, isError: !res.Success);
                await ReloadWinVpnAsync();
                await RefreshIpAsync();
            }, false, 160));

            winBar.Children.Add(MakeBtnAsync(L("⏹ Disconnect", "⏹ فصل"), L("Disconnects selected Windows VPN profile", "يفصل اتصال VPN المحدد"), "confirm", async () =>
            {
                if (!(winVpnGrid.SelectedItem is WindowsVpnRow row))
                {
                    ShowToast(L("Select a Windows VPN profile first.", "اختر اتصال VPN من الجدول أولاً."), isError: true);
                    return;
                }
                bool ar = _settings.IsArabic;
                var res = await Task.Run(() => VpnEngine.DisconnectWindowsVpn(row.Name, ar));
                Log(res.Message);
                ShowToast(res.Message, isError: !res.Success);
                await ReloadWinVpnAsync();
                await RefreshIpAsync();
            }, false, 125));

            winBar.Children.Add(MakeBtnAsync(L("↻ Refresh", "↻ تحديث"), L("Reloads Windows VPN list", "تحديث قائمة VPN"), "safe", () => ReloadWinVpnAsync(), false, 120));
            quickStack.Children.Add(winBar);
            quickCard.Child = quickStack;
            sp.Children.Add(quickCard);

            // Privacy: opening this page must not contact public-IP or VPN Gate services.
            // Reuse a recent cached server list; otherwise wait for an explicit Fetch click.
            if (_vpnGateServers.Count > 0 && (DateTime.UtcNow - _lastVpnGateFetchUtc).TotalSeconds < 90)
            {
                BuildCountryPills();
                ApplyVpnGateFilter();
            }
            else
            {
                vgStatusTxt.Text = L("Server list not loaded. Click 'Fetch Live Servers' to contact vpngate.net.",
                                     "لم يتم تحميل قائمة السيرفرات. اضغط 'جلب السيرفرات المتاحة' للاتصال بموقع vpngate.net.");
            }
            _ = RefreshWarpAsync();
            _ = ReloadWgAsync();
            _ = ReloadWinVpnAsync();

            return sp;
        }
        
        private async Task ExecuteKillAllVpnsAsync()
        {
            if (!Confirm(L(
                "Disconnect ALL active VPNs (WARP, WireGuard, VPN Gate, Windows VPN), close running VPN apps, reset public DNS presets, and restore direct/company internet now?",
                "فصل جميع اتصالات الـ VPN (WARP و WireGuard و VPN Gate و VPN ويندوز)، إغلاق برامج الـ VPN المفتوحة، وتنظيف DNS للعودة إلى نت الشركة المباشر الآن؟")))
                return;

            bool ar = _settings.IsArabic;
            var res = await RunWithLoadingAsync(
                L("Disconnecting all VPNs & restoring direct/company internet...", "جاري فصل كل الـ VPN وإغلاق البرامج واستعادة نت الشركة..."),
                () => Task.Run(() => VpnEngine.DisconnectAllVpnsAndRestoreDirectNet(ar)));

            Log(res.Summary.Replace("\n", " | "));
            ShowToast(res.Success
                ? L("All VPNs disconnected & direct network restored.", "تم فصل كل الـ VPN والعودة لنت الشركة بنجاح.")
                : L("VPN disconnect finished with warnings. Review the summary.", "انتهى فصل الـ VPN مع تحذيرات. راجع الملخص."),
                isError: !res.Success, durationMs: 4500);
            MessageBox.Show(res.Summary, "MouAla Care", MessageBoxButton.OK, MessageBoxImage.Information);
            await Task.Delay(1000);
        }

        
        private async Task ExecuteAutoConnectVpnGateAsync()
        {
            if (!Confirm(L("VPN Gate uses volunteer servers with a public L2TP pre-shared key and optional encryption. Do not use it for banking, sensitive passwords, or as a privacy guarantee. Continue?",
                           "يستخدم VPN Gate سيرفرات تطوعية مع مفتاح L2TP عام وتشفير اختياري. لا تستخدمه للبنوك أو كلمات المرور الحساسة ولا تعتبره ضماناً للخصوصية. هل تريد المتابعة؟")))
                return;
            bool ar = _settings.IsArabic;
            var res = await RunWithLoadingAsync(
                L("Fetching & auto-connecting to best VPN Gate server...", "جاري جلب السيرفرات والاتصال التلقائي بأفضل سيرفر VPN Gate..."),
                async () =>
                {
                    if (_vpnGateServers.Count == 0)
                    {
                        var fetched = await VpnEngine.FetchVpnGateServersAsync(ar);
                        if (!string.IsNullOrEmpty(fetched.Error) || fetched.Servers.Count == 0)
                            return (false, (VpnGateServerRow)null, string.IsNullOrEmpty(fetched.Error) ? L("No VPN Gate servers available.", "لا توجد سيرفرات متاحة.") : fetched.Error);
                        _vpnGateServers = fetched.Servers;
                    }
                    var snap = _vpnGateServers.ToList();
                    string filter = _activeVpnCountryFilter;
                    return await Task.Run(() => VpnEngine.AutoConnectBestVpnGate(
                        snap,
                        filter,
                        ar,
                        status => Dispatcher.BeginInvoke(new Action(() =>
                        {
                            if (LoadingText != null) LoadingText.Text = status;
                        })),
                        maxAttempts: 6));
                });

            Log(res.Item3);
            ShowToast(res.Item3, isError: !res.Item1, durationMs: 5500);
            if (_currentPage == "vpn") ShowPage("vpn");
        }

        #endregion
    }
}
