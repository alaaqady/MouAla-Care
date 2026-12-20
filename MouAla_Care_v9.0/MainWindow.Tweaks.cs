using System;
using System.Collections.Generic;
using System.Linq;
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
        private List<TweakItem> _tweaksCatalog = new List<TweakItem>();
        private string _activeTweakCat = "all";
        private DataGrid _tweaksGrid;
        private TextBlock _tweaksCountTxt;
        private TextBox _tweaksFilterBox;
        private WrapPanel _tweaksCatBar;
        private CheckBox _tweaksSelectAllChk;
        private bool _syncingTweaksSelectAll;

        #region SECTION 5D: CHRIS TITUS (WINUTIL) WINDOWS TWEAKS (OFFLINE & REVERSIBLE)
        private UIElement BuildTweaksPage()
        {
            var sp = new StackPanel();
            sp.Children.Add(MakeSectionHeader(L("Chris Titus (WinUtil) Windows Tweaks — Offline & Reversible", "تحسينات ويندوز (بأسلوب Chris Titus WinUtil) — آمنة وقابلة للتراجع")));

            var topCard = new Border { Style = (Style)FindResource("McCard"), Margin = new Thickness(0, 0, 0, 10) };
            var topStack = new StackPanel();
            topStack.Children.Add(new TextBlock
            {
                Text = L("Select a preset (Desktop / Laptop / Privacy & UI) or check individual tweaks below. Every tweak runs offline via native Windows APIs and can be reverted with 'Undo Selected'.",
                         "اختر باقة جاهزة (مكتبي / لابتوب / الخصوصية والواجهة) أو حدّد التحسينات التي تريدها يدوياً. جميع التحسينات تعمل بدون إنترنت ويمكن التراجع عنها بالكامل بزر 'التراجع عن المحدد'."),
                Foreground = (Brush)FindResource("MutedBrush"),
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 10)
            });

            // Presets Row (Chris Titus Style)
            var presetsRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
            presetsRow.Children.Add(MakeBtn(L("Desktop Preset", "باقة المكتبي (Desktop)"), L("Selects recommended tweaks for Desktop PCs (includes disabling Hibernation & Ultimate Power)", "يحدد التحسينات الموصى بها للأجهزة المكتبية"), "safe", () => SelectTweakPreset("desktop"), true, 185));
            presetsRow.Children.Add(MakeBtn(L("Laptop Preset", "باقة اللابتوب (Laptop)"), L("Selects battery-safe tweaks for Laptops (keeps Hibernation & Location intact)", "يحدد التحسينات الآمنة للبطارية في أجهزة اللابتوب"), "safe", () => SelectTweakPreset("laptop"), false, 185));
            presetsRow.Children.Add(MakeBtn(L("Privacy & UI Only", "الخصوصية والواجهة فقط"), L("Selects only Privacy, Telemetry, and Windows 11 UI tweaks", "يحدد تحسينات الخصوصية وواجهة ويندوز 11 فقط"), "safe", () => SelectTweakPreset("privui"), false, 195));
            presetsRow.Children.Add(MakeBtn(L("Clear Selection", "إلغاء التحديد"), L("Unchecks all tweaks", "يلغي تحديد جميع العناصر"), "safe", () => SelectTweakPreset("none"), false, 155));
            presetsRow.Children.Add(MakeBtn(L("Restore Point First", "إنشاء نقطة استعادة"), L("Recommended safety checkpoint before applying system tweaks", "يُنصح بإنشاء نقطة استعادة قبل تطبيق التعديلات"), "confirm", () => _ = CreateRestorePointInteractiveAsync(), false, 195));
            topStack.Children.Add(presetsRow);

            // Category Pills + Search Row
            var filterDock = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
            _tweaksFilterBox = new TextBox
            {
                Style = (Style)FindResource("McTextBox"),
                Width = 220,
                Height = 32,
                Margin = new Thickness(8, 0, 0, 0),
                ToolTip = L("Filter tweaks by name or description...", "ابحث في التحسينات...")
            };
            _tweaksFilterBox.TextChanged += (s, e) => ApplyTweaksFilter();
            DockPanel.SetDock(_tweaksFilterBox, Dock.Right);
            filterDock.Children.Add(_tweaksFilterBox);

            _tweaksCatBar = new WrapPanel();
            filterDock.Children.Add(_tweaksCatBar);
            topStack.Children.Add(filterDock);

            topCard.Child = topStack;
            sp.Children.Add(topCard);

            // Load catalog immediately without blocking UI thread; probe live states asynchronously
            bool ar = _settings.IsArabic;
            _tweaksCatalog = TweaksEngine.GetCatalog(ar, refreshStates: false);
            foreach (var t in _tweaksCatalog)
                t.PropertyChanged += (s, e) => { if (e.PropertyName == nameof(TweakItem.IsSelected)) UpdateTweaksCounter(); };

            // Tweaks DataGrid with Select-All Header CheckBox & Natural Emoji-Safe Sorting
            _tweaksSelectAllChk = new CheckBox
            {
                IsThreeState = false,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = L("Select / Deselect all visible tweaks", "تحديد أو إلغاء تحديد جميع التحسينات الظاهرة")
            };
            _tweaksSelectAllChk.Click += (s, e) =>
            {
                if (_syncingTweaksSelectAll) return;
                var visible = (_tweaksGrid?.ItemsSource as IEnumerable<TweakItem>)?.ToList() ?? _tweaksCatalog;
                bool allChecked = visible.Count > 0 && visible.All(t => t.IsSelected);
                bool target = !allChecked;
                _syncingTweaksSelectAll = true;
                try
                {
                    foreach (var t in visible) t.IsSelected = target;
                    _tweaksSelectAllChk.IsChecked = target;
                }
                finally { _syncingTweaksSelectAll = false; }
                UpdateTweaksCounter();
            };

            _tweaksGrid = new DataGrid
            {
                Style = (Style)FindResource("McDataGrid"),
                Height = 340,
                IsReadOnly = true,
                CanUserAddRows = false,
                Margin = new Thickness(0, 0, 0, 10)
            };
            _tweaksGrid.Columns.Add(DataGridSortHelper.CreateCheckBoxColumn("IsSelected", _tweaksSelectAllChk, 50));
            _tweaksGrid.Columns.Add(new DataGridTextColumn { Header = L("Tweak", "التحسين"), Binding = new System.Windows.Data.Binding("Name"), SortMemberPath = "Name", Width = 245, IsReadOnly = true });
            _tweaksGrid.Columns.Add(new DataGridTextColumn { Header = L("Status", "الحالة"), Binding = new System.Windows.Data.Binding("StatusText"), SortMemberPath = "StatusText", Width = 96, IsReadOnly = true });
            _tweaksGrid.Columns.Add(new DataGridTextColumn { Header = L("Category", "التصنيف"), Binding = new System.Windows.Data.Binding("Category"), SortMemberPath = "Category", Width = 175, IsReadOnly = true });
            _tweaksGrid.Columns.Add(new DataGridTextColumn { Header = L("Risk", "المستوى"), Binding = new System.Windows.Data.Binding("RiskLabel"), SortMemberPath = "RiskLabel", Width = 88, IsReadOnly = true });
            _tweaksGrid.Columns.Add(new DataGridTextColumn { Header = L("What it does", "التفاصيل"), Binding = new System.Windows.Data.Binding("Description"), SortMemberPath = "Description", Width = new DataGridLength(1, DataGridLengthUnitType.Star), IsReadOnly = true });
            DataGridSortHelper.Attach(_tweaksGrid);
            sp.Children.Add(_tweaksGrid);

            // Action Bar
            var actionDock = new DockPanel();
            _tweaksCountTxt = new TextBlock
            {
                Text = "",
                Foreground = (Brush)FindResource("AccentBrush"),
                FontSize = 12.5,
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(6, 0, 12, 0)
            };
            DockPanel.SetDock(_tweaksCountTxt, Dock.Right);
            actionDock.Children.Add(_tweaksCountTxt);

            var actionWp = new WrapPanel();
            actionWp.Children.Add(MakeBtn(L("Apply Selected Tweaks", "تطبيق التحسينات المحددة"), L("Applies all checked tweaks offline", "يطبق جميع التحسينات المحددة فوراً"), "confirm", () => _ = ExecuteSelectedTweaksAsync(undo: false), true, 225));
            actionWp.Children.Add(MakeBtn(L("↩ Undo Selected (Default)", "↩ التراجع عن المحدد (الافتراضي)"), L("Reverts checked tweaks back to Windows default settings", "يعيد التحسينات المحددة إلى إعدادات ويندوز الافتراضية"), "confirm", () => _ = ExecuteSelectedTweaksAsync(undo: true), false, 230));
            actionWp.Children.Add(MakeBtn(L("Apply UI Changes", "تفعيل تعديلات الواجهة"), L("Explains the safe way to refresh Explorer after UI tweaks", "يوضح الطريقة الآمنة لتحديث المستكشف بعد تعديلات الواجهة"), "safe", () =>
            {
                string msg = L(
                    "MouAla Care will not kill Explorer from an elevated process. Sign out and back in (or restart Windows) to apply UI/context-menu tweaks safely.",
                    "لن يقوم MouAla Care بقتل Explorer من عملية بصلاحيات المسؤول. سجّل الخروج ثم الدخول (أو أعد تشغيل ويندوز) لتفعيل تعديلات الواجهة والقوائم بأمان.");
                Log(msg);
                MessageBox.Show(msg, "MouAla Care", MessageBoxButton.OK, MessageBoxImage.Information);
            }, false, 185));
            actionWp.Children.Add(MakeBtnAsync(L("↻ Refresh Status", "↻ تحديث الحالة"), L("Re-reads current Registry & Service states", "يعيد فحص الحالة الحالية من النظام"), "safe", async () =>
            {
                bool isAr = _settings.IsArabic;
                await RunWithLoadingAsync(L("Refreshing tweak states...", "جاري فحص حالة التحسينات..."), () => Task.Run(() => TweaksEngine.RefreshStates(_tweaksCatalog, isAr)));
                _tweaksGrid?.Items.Refresh();
                ShowToast(L("Tweak states refreshed.", "تم تحديث حالة التحسينات."));
            }, false, 165));

            actionDock.Children.Add(actionWp);
            sp.Children.Add(actionDock);

            BuildTweakCategoryPills();
            ApplyTweaksFilter();
            UpdateTweaksCounter();
            _ = RefreshTweaksStatesSilentlyAsync(ar);
            return sp;
        }

        private async Task RefreshTweaksStatesSilentlyAsync(bool isAr)
        {
            var catalog = _tweaksCatalog;
            await Task.Run(() => TweaksEngine.RefreshStates(catalog, isAr));
            if (_currentPage == "tweaks" && ReferenceEquals(catalog, _tweaksCatalog))
            {
                _tweaksGrid?.Items.Refresh();
                UpdateTweaksCounter();
            }
        }

        private void BuildTweakCategoryPills()
        {
            if (_tweaksCatBar == null) return;
            _tweaksCatBar.Children.Clear();
            var cats = new (string Key, string En, string Ar)[]
            {
                ("all",     "All",            "الكل"),
                ("privacy", "Privacy",        "الخصوصية"),
                ("perf",    "Performance",    "الأداء"),
                ("ui",      "Win 11 UI",      "الواجهة"),
                ("system",  "System & Input", "النظام")
            };

            foreach (var c in cats)
            {
                string key = c.Key;
                int cnt = key == "all" ? _tweaksCatalog.Count : _tweaksCatalog.Count(x => x.CatKey == key);
                bool active = key == _activeTweakCat;
                var btn = new Button
                {
                    Content = $"{L(c.En, c.Ar)} ({cnt})",
                    Style = (Style)FindResource(active ? "McPrimaryButton" : "McButton"),
                    Height = 32,
                    Padding = new Thickness(10, 4, 10, 4),
                    Margin = new Thickness(0, 0, 6, 4),
                    FontSize = 12
                };
                btn.Click += (s, e) =>
                {
                    _activeTweakCat = key;
                    BuildTweakCategoryPills();
                    ApplyTweaksFilter();
                };
                _tweaksCatBar.Children.Add(btn);
            }
        }

        private void SelectTweakPreset(string preset)
        {
            foreach (var t in _tweaksCatalog)
            {
                t.IsSelected = preset switch
                {
                    "desktop" => t.IsDesktopPreset,
                    "laptop"  => t.IsLaptopPreset,
                    "privui"  => t.IsPrivacyUiPreset,
                    _         => false
                };
            }
            _tweaksGrid?.Items.Refresh();
            UpdateTweaksCounter();
        }

        private void ApplyTweaksFilter()
        {
            if (_tweaksGrid == null) return;
            string q = (_tweaksFilterBox?.Text ?? "").Trim().ToLowerInvariant();
            _tweaksGrid.ItemsSource = _tweaksCatalog.Where(t =>
                (_activeTweakCat == "all" || t.CatKey == _activeTweakCat) &&
                (string.IsNullOrEmpty(q) ||
                 t.Name.ToLowerInvariant().Contains(q) ||
                 t.Description.ToLowerInvariant().Contains(q) ||
                 t.Category.ToLowerInvariant().Contains(q))
            ).ToList();
            DataGridSortHelper.ReapplyActiveSort(_tweaksGrid);
            UpdateTweaksCounter();
        }

        private void UpdateTweaksCounter()
        {
            if (_tweaksCountTxt == null) return;
            int sel = _tweaksCatalog.Count(x => x.IsSelected);
            int applied = _tweaksCatalog.Count(x => x.IsApplied);
            _tweaksCountTxt.Text = L($"Selected: {sel}  |  Active: {applied}/{_tweaksCatalog.Count}",
                                     $"المحدد: {sel}  |  المفعّل حالياً: {applied}/{_tweaksCatalog.Count}");

            if (_tweaksSelectAllChk != null)
            {
                var visible = (_tweaksGrid?.ItemsSource as IEnumerable<TweakItem>)?.ToList() ?? _tweaksCatalog;
                _syncingTweaksSelectAll = true;
                try { DataGridSortHelper.SyncSelectAllState(_tweaksSelectAllChk, visible.Count(x => x.IsSelected), visible.Count); }
                finally { _syncingTweaksSelectAll = false; }
            }
        }

        private async Task ExecuteSelectedTweaksAsync(bool undo)
        {
            var selected = _tweaksCatalog.Where(x => x.IsSelected).ToList();
            if (selected.Count == 0)
            {
                ShowToast(L("Select at least one tweak first.", "اختر تحسيناً واحداً على الأقل أولاً."), isError: true);
                return;
            }

            string prompt = undo
                ? L($"Revert {selected.Count} selected tweak(s) back to Windows defaults?", $"التراجع عن {selected.Count} تحسين محدد وإعادتها لوضع ويندوز الافتراضي؟")
                : L($"Apply {selected.Count} selected WinUtil tweak(s) to this PC?", $"تطبيق {selected.Count} تحسين محدد على هذا الجهاز؟");

            if (!Confirm(prompt)) return;

            bool isAr = _settings.IsArabic;
            int okCount = 0;
            int failCount = 0;
            bool needsExplorer = false;

            await RunWithLoadingAsync(
                undo ? L("Reverting selected tweaks...", "جاري التراجع عن التحسينات المحددة...")
                     : L("Applying selected WinUtil tweaks...", "جاري تطبيق التحسينات المحددة..."),
                () => Task.Run(() =>
                {
                    foreach (var t in selected)
                    {
                        var res = undo ? TweaksEngine.UndoTweak(t.Id, isAr) : TweaksEngine.ApplyTweak(t.Id, isAr);
                        if (res.Success)
                        {
                            okCount++;
                            if (t.RequiresExplorerRestart) needsExplorer = true;
                            Log($"{(undo ? "Undo" : "Applied")} tweak: {t.Name}");
                        }
                        else
                        {
                            failCount++;
                            Log($"Tweak failed ({t.Name}): {res.Message}");
                        }
                    }
                    TweaksEngine.RefreshStates(_tweaksCatalog, isAr);
                }));

            _tweaksGrid?.Items.Refresh();
            UpdateTweaksCounter();

            string summary = undo
                ? L($"Reverted {okCount} tweak(s)" + (failCount > 0 ? $" ({failCount} failed)" : "."), $"تم التراجع عن {okCount} تحسين" + (failCount > 0 ? $" (فشل {failCount})" : " بنجاح."))
                : L($"Applied {okCount} tweak(s)" + (failCount > 0 ? $" ({failCount} failed)" : "."), $"تم تطبيق {okCount} تحسين" + (failCount > 0 ? $" (فشل {failCount})" : " بنجاح."));

            ShowToast(summary, isError: failCount > 0 && okCount == 0);

            if (needsExplorer && okCount > 0)
            {
                string msg = L(
                    "Some UI tweaks need a fresh Explorer session. Sign out and back in (or restart Windows) to apply them safely; MouAla Care no longer kills Explorer from an elevated process.",
                    "بعض تعديلات الواجهة تحتاج جلسة Explorer جديدة. سجّل الخروج ثم الدخول (أو أعد تشغيل ويندوز) لتفعيلها بأمان؛ لم يعد MouAla Care يقتل Explorer من عملية بصلاحيات المسؤول.");
                Log(msg);
                ShowToast(msg, durationMs: 6000);
            }
        }
        #endregion
    }
}
