using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace MouAlaCare.Controls
{
    public partial class HealthThermometerControl : UserControl
    {
        public event Action RescanRequested;

        private static readonly Brush MajorTickBrush = Freeze(new SolidColorBrush(Color.FromRgb(136, 149, 175)));
        private static readonly Brush MinorTickBrush = Freeze(new SolidColorBrush(Color.FromRgb(70, 84, 112)));
        private static readonly Brush FillGradient = Freeze(new LinearGradientBrush(Color.FromRgb(34, 211, 153), Color.FromRgb(249, 115, 22), 90));
        private static readonly Brush FallbackTrack = Freeze(new SolidColorBrush(Color.FromRgb(27, 34, 52)));
        private static readonly Brush FallbackFore = Freeze(new SolidColorBrush(Color.FromRgb(240, 244, 252)));
        private static readonly Brush DotUnknown = Freeze(new SolidColorBrush(Color.FromRgb(136, 149, 175)));
        private static readonly Brush DotGood = Freeze(new SolidColorBrush(Color.FromRgb(52, 211, 153)));
        private static readonly Brush DotWarn = Freeze(new SolidColorBrush(Color.FromRgb(251, 191, 36)));
        private static readonly Brush DotBad = Freeze(new SolidColorBrush(Color.FromRgb(248, 113, 113)));

        private static T Freeze<T>(T brush) where T : Freezable
        {
            if (brush.CanFreeze) brush.Freeze();
            return brush;
        }

        public HealthThermometerControl()
        {
            InitializeComponent();
            SetScore(null, false);
        }

        private void RescanBtn_Click(object sender, RoutedEventArgs e)
        {
            RescanRequested?.Invoke();
        }

        public void SetScore(int? score, bool arabic)
        {
            HdrTxt.Text = arabic ? "♡  صحة الجهاز" : "♡  PC Health";
            RescanBtn.Content = arabic ? "↻ إعادة فحص" : "↻ Re-scan";

            int sc = Math.Max(0, Math.Min(100, score ?? 0));
            StatusDot.Fill = !score.HasValue ? DotUnknown
                : sc >= 85 ? DotGood
                : sc >= 65 ? DotWarn
                : DotBad;

            StatusTxt.Text = !score.HasValue ? (arabic ? "يفحص..." : "Scanning")
                : sc >= 85 ? (arabic ? "ممتازة" : "Optimal")
                : sc >= 65 ? (arabic ? "طبيعية" : "Normal")
                : (arabic ? "تحتاج صيانة" : "Attention");

            ThermCanvas.Children.Clear();
            double barX = 28, barY = 6, barW = 20, barH = 200;

            var trackBrush = (TryFindResource("Panel2Brush") as Brush) ?? FallbackTrack;
            var foreBrush = (TryFindResource("ForeBrush") as Brush) ?? FallbackFore;

            var track = new Rectangle
            {
                Width = barW,
                Height = barH,
                RadiusX = 10,
                RadiusY = 10,
                Fill = trackBrush
            };
            Canvas.SetLeft(track, barX);
            Canvas.SetTop(track, barY);
            ThermCanvas.Children.Add(track);

            double fillH = barH * (sc / 100.0);
            if (fillH > 10)
            {
                var fill = new Rectangle
                {
                    Width = barW,
                    Height = fillH,
                    RadiusX = 10,
                    RadiusY = 10,
                    Fill = FillGradient
                };
                Canvas.SetLeft(fill, barX);
                Canvas.SetTop(fill, barY + (barH - fillH));
                ThermCanvas.Children.Add(fill);
            }

            double tickX = barX + barW + 10;
            const int ticks = 25;
            for (int i = 0; i <= ticks; i++)
            {
                double ty = barY + (barH * i / ticks);
                bool major = (i % 5) == 0;
                ThermCanvas.Children.Add(new Line
                {
                    X1 = tickX,
                    Y1 = ty,
                    X2 = tickX + (major ? 12 : 6),
                    Y2 = ty,
                    Stroke = major ? MajorTickBrush : MinorTickBrush,
                    StrokeThickness = 1
                });
            }

            var pctLbl = new TextBlock
            {
                Text = score.HasValue ? (sc + "%") : "--",
                Foreground = foreBrush,
                FontSize = 13.5,
                FontWeight = FontWeights.Bold
            };
            Canvas.SetLeft(pctLbl, tickX + 16);
            Canvas.SetTop(pctLbl, barY + (barH - Math.Max(20, fillH)) - 8);
            ThermCanvas.Children.Add(pctLbl);
        }
    }
}
