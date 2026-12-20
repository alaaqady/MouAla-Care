using System;
using System.Collections;
using System.Collections.Concurrent;
using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace MouAlaCare.Services
{
    /// <summary>
    /// Deterministic natural/numeric/culture-aware comparer for WPF DataGrid columns.
    /// Fixes string-formatted numeric sorting (e.g. "2.70 GB" vs "702.4 MB"), emoji-prefixed
    /// categories ("⚡ Performance", "🛠 الصيانة"), and Arabic alphabetical ordering.
    /// </summary>
    public sealed class NaturalPropertyComparer : IComparer
    {
        private static readonly ConcurrentDictionary<(Type Type, string Prop), PropertyInfo> PropCache =
            new ConcurrentDictionary<(Type, string), PropertyInfo>();

        private readonly string _propertyName;
        private readonly ListSortDirection _direction;

        public NaturalPropertyComparer(string propertyName, ListSortDirection direction)
        {
            _propertyName = propertyName ?? "";
            _direction = direction;
        }

        public static string NormalizeSortText(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return "";
            string s = input.Trim();
            int i = 0;
            while (i < s.Length)
            {
                if (char.IsSurrogatePair(s, i))
                {
                    i += 2;
                    continue;
                }
                char c = s[i];
                var cat = CharUnicodeInfo.GetUnicodeCategory(c);
                if (char.IsWhiteSpace(c)
                    || cat == UnicodeCategory.OtherSymbol
                    || cat == UnicodeCategory.MathSymbol
                    || cat == UnicodeCategory.ModifierSymbol
                    || cat == UnicodeCategory.CurrencySymbol
                    || cat == UnicodeCategory.Format
                    || cat == UnicodeCategory.NonSpacingMark
                    || c == '\uFE0F' || c == '\uFE0E' || c == '\u200D'
                    || c == '•' || c == '●' || c == '★' || c == '✔' || c == '✓')
                {
                    i++;
                    continue;
                }
                break;
            }
            return i > 0 ? s.Substring(i).Trim() : s;
        }

        public static int CompareNaturalStrings(string a, string b)
        {
            string na = NormalizeSortText(a);
            string nb = NormalizeSortText(b);
            if (string.Equals(na, nb, StringComparison.Ordinal)) return 0;
            if (na.Length == 0) return -1;
            if (nb.Length == 0) return 1;

            var compareInfo = CultureInfo.CurrentCulture.CompareInfo;
            const CompareOptions opts = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;

            int ia = 0, ib = 0;
            while (ia < na.Length && ib < nb.Length)
            {
                bool da = char.IsDigit(na[ia]);
                bool db = char.IsDigit(nb[ib]);

                if (da && db)
                {
                    int sa = ia;
                    while (ia < na.Length && char.IsDigit(na[ia])) ia++;
                    int sb = ib;
                    while (ib < nb.Length && char.IsDigit(nb[ib])) ib++;

                    string numA = na.Substring(sa, ia - sa).TrimStart('0');
                    string numB = nb.Substring(sb, ib - sb).TrimStart('0');
                    if (numA.Length != numB.Length)
                        return numA.Length.CompareTo(numB.Length);
                    int cmpNum = string.CompareOrdinal(numA, numB);
                    if (cmpNum != 0) return cmpNum;
                }
                else
                {
                    int sa = ia;
                    while (ia < na.Length && !char.IsDigit(na[ia])) ia++;
                    int sb = ib;
                    while (ib < nb.Length && !char.IsDigit(nb[ib])) ib++;

                    int cmpTxt = compareInfo.Compare(na, sa, ia - sa, nb, sb, ib - sb, opts);
                    if (cmpTxt != 0) return cmpTxt;
                }
            }

            return na.Length.CompareTo(nb.Length);
        }

        private static object GetPropertyValue(object item, string propName)
        {
            if (item == null || string.IsNullOrEmpty(propName)) return null;
            var pi = PropCache.GetOrAdd((item.GetType(), propName),
                k => k.Type.GetProperty(k.Prop, BindingFlags.Public | BindingFlags.Instance));
            return pi?.GetValue(item);
        }

        private static bool TryToDecimal(object value, out decimal number)
        {
            switch (value)
            {
                case byte v: number = v; return true;
                case sbyte v: number = v; return true;
                case short v: number = v; return true;
                case ushort v: number = v; return true;
                case int v: number = v; return true;
                case uint v: number = v; return true;
                case long v: number = v; return true;
                case ulong v: number = v; return true;
                case decimal v: number = v; return true;
                case float v when !float.IsNaN(v) && !float.IsInfinity(v): number = (decimal)v; return true;
                case double v when !double.IsNaN(v) && !double.IsInfinity(v):
                    if (v >= (double)decimal.MinValue && v <= (double)decimal.MaxValue)
                    {
                        number = (decimal)v;
                        return true;
                    }
                    number = 0;
                    return false;
                default:
                    number = 0;
                    return false;
            }
        }

        public int Compare(object x, object y)
        {
            if (ReferenceEquals(x, y)) return 0;
            if (x == null) return 1;
            if (y == null) return -1;

            object vx = GetPropertyValue(x, _propertyName);
            object vy = GetPropertyValue(y, _propertyName);

            // Always keep null / empty values at the bottom regardless of sort direction.
            bool xEmpty = vx == null || (vx is string sx0 && (string.IsNullOrWhiteSpace(sx0) || sx0.Trim() == "-" || sx0.Trim() == "--"));
            bool yEmpty = vy == null || (vy is string sy0 && (string.IsNullOrWhiteSpace(sy0) || sy0.Trim() == "-" || sy0.Trim() == "--"));
            if (xEmpty && yEmpty) return 0;
            if (xEmpty) return 1;
            if (yEmpty) return -1;

            int cmp;
            if (vx is double dx && vy is double dy)
            {
                cmp = dx.CompareTo(dy);
            }
            else if (TryToDecimal(vx, out decimal nx) && TryToDecimal(vy, out decimal ny))
            {
                cmp = nx.CompareTo(ny);
            }
            else if (vx is DateTime dtx && vy is DateTime dty)
            {
                cmp = DateTime.Compare(dtx, dty);
            }
            else if (vx is bool bx && vy is bool by)
            {
                cmp = bx.CompareTo(by);
            }
            else if (vx is string sx && vy is string sy)
            {
                cmp = CompareNaturalStrings(sx, sy);
            }
            else if (vx is IComparable cx && vx.GetType() == vy.GetType())
            {
                cmp = cx.CompareTo(vy);
            }
            else
            {
                cmp = CompareNaturalStrings(vx.ToString(), vy.ToString());
            }

            return _direction == ListSortDirection.Descending ? -cmp : cmp;
        }
    }

    public static class DataGridSortHelper
    {
        public static void Attach(DataGrid grid)
        {
            if (grid == null) return;
            grid.CanUserSortColumns = true;
            grid.Sorting -= OnGridSorting;
            grid.Sorting += OnGridSorting;
        }

        private static void OnGridSorting(object sender, DataGridSortingEventArgs e)
        {
            if (sender is not DataGrid grid || e.Column == null) return;
            string memberPath = ResolveSortMemberPath(e.Column);
            if (string.IsNullOrWhiteSpace(memberPath)) return;

            e.Handled = true;

            // Safely commit any pending edit so WPF ListCollectionView never rejects sorting.
            try
            {
                grid.CommitEdit(DataGridEditingUnit.Cell, true);
                grid.CommitEdit(DataGridEditingUnit.Row, true);
            }
            catch { }

            ListSortDirection direction = e.Column.SortDirection == ListSortDirection.Ascending
                ? ListSortDirection.Descending
                : ListSortDirection.Ascending;

            foreach (var col in grid.Columns)
            {
                if (!ReferenceEquals(col, e.Column))
                    col.SortDirection = null;
            }
            e.Column.SortDirection = direction;

            ApplyComparer(grid, memberPath, direction);
        }

        /// <summary>
        /// Re-applies the active column's sort after ItemsSource replacement or data refresh (e.g. Scan Sizes).
        /// </summary>
        public static void ReapplyActiveSort(DataGrid grid)
        {
            if (grid == null || grid.ItemsSource == null) return;
            foreach (var col in grid.Columns)
            {
                if (col.SortDirection.HasValue)
                {
                    string memberPath = ResolveSortMemberPath(col);
                    if (!string.IsNullOrWhiteSpace(memberPath))
                        ApplyComparer(grid, memberPath, col.SortDirection.Value);
                    return;
                }
            }
        }

        private static void ApplyComparer(DataGrid grid, string memberPath, ListSortDirection direction)
        {
            if (grid.ItemsSource == null) return;
            var view = CollectionViewSource.GetDefaultView(grid.ItemsSource);
            if (view is ListCollectionView lcv)
            {
                lcv.SortDescriptions.Clear();
                lcv.CustomSort = new NaturalPropertyComparer(memberPath, direction);
            }
            else if (view != null)
            {
                view.SortDescriptions.Clear();
                view.SortDescriptions.Add(new SortDescription(memberPath, direction));
            }
        }

        private static string ResolveSortMemberPath(DataGridColumn column)
        {
            if (!string.IsNullOrWhiteSpace(column.SortMemberPath))
                return column.SortMemberPath;
            if (column is DataGridBoundColumn bound && bound.Binding is Binding b && b.Path != null)
                return b.Path.Path;
            return null;
        }

        /// <summary>
        /// Builds a single-click CheckBox column with a Select-All CheckBox in the header.
        /// Never enters WPF DataGrid row edit mode, eliminating double-click friction and sorting conflicts.
        /// </summary>
        public static DataGridTemplateColumn CreateCheckBoxColumn(
            string bindingPath,
            CheckBox headerSelectAllCheckBox,
            double width = 50)
        {
            var factory = new FrameworkElementFactory(typeof(CheckBox));
            factory.SetBinding(CheckBox.IsCheckedProperty, new Binding(bindingPath)
            {
                Mode = BindingMode.TwoWay,
                UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged
            });
            factory.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            factory.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);

            var template = new DataTemplate { VisualTree = factory };

            return new DataGridTemplateColumn
            {
                Header = headerSelectAllCheckBox,
                Width = width,
                CanUserSort = false,
                CanUserResize = false,
                CellTemplate = template
            };
        }

        /// <summary>
        /// Updates a tri-state Select-All CheckBox to reflect current checked count vs total visible items.
        /// </summary>
        public static void SyncSelectAllState(CheckBox selectAllCheckBox, int checkedCount, int totalCount)
        {
            if (selectAllCheckBox == null) return;
            if (totalCount == 0 || checkedCount == 0)
                selectAllCheckBox.IsChecked = false;
            else if (checkedCount >= totalCount)
                selectAllCheckBox.IsChecked = true;
            else
                selectAllCheckBox.IsChecked = null; // Indeterminate dash
        }
    }
}
