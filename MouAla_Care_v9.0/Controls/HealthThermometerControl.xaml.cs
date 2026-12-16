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

        private static readonly Brush FallbackTrack = Freeze(new SolidColorBrush(Color.FromRgb(42, 47, 59)));
        private static readonly Brush DotUnknown = Freeze(new SolidColorBrush(Color.FromRgb(156, 165, 184)));
        private static readonly Brush DotGood = Freeze(new SolidColorBrush(Color.FromRgb(61, 214, 140)));
        private static readonly Brush DotWarn = Freeze(new SolidColorBrush(Color.FromRgb(245, 183, 59)));
        private static readonly Brush DotBad = Freeze(new SolidColorBrush(Color.FromRgb(247, 108, 112)));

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
            HdrTxt.Text = arabic ? "مؤشر صحة الجهاز" : "PC HEALTH SCORE";
            RescanBtn.Content = arabic ? "↻ إعادة الفحص" : "↻ Re-scan";
            ScoreSubTxt.Text = arabic ? "من 100" : "of 100";

            int sc = Math.Max(0, Math.Min(100, score ?? 0));

            Brush activeBrush;
            if (!score.HasValue)
            {
                activeBrush = (TryFindResource("MutedBrush") as Brush) ?? DotUnknown;
            }
            else if (sc >= 85)
            {
                activeBrush = (TryFindResource("GoodBrush") as Brush) ?? DotGood;
            }
            else if (sc >= 65)
            {
                activeBrush = (TryFindResource("WarnBrush") as Brush) ?? DotWarn;
            }
            else
            {
                activeBrush = (TryFindResource("BadBrush") as Brush) ?? DotBad;
            }

            StatusDot.Fill = activeBrush;
            ScoreTxt.Text = score.HasValue ? $"{sc}%" : "--";
            ScoreTxt.Foreground = score.HasValue ? activeBrush : ((TryFindResource("ForeBrush") as Brush) ?? DotUnknown);

            StatusTxt.Text = !score.HasValue ? (arabic ? "جارٍ الفحص..." : "Scanning...")
                : sc >= 85 ? (arabic ? "حالة ممتازة" : "Optimal")
                : sc >= 65 ? (arabic ? "حالة جيدة" : "Normal")
                : (arabic ? "تحتاج صيانة" : "Attention");

            DrawCircularRing(score.HasValue ? sc : 0, activeBrush);
        }

        private void DrawCircularRing(int percent, Brush arcBrush)
        {
            RingCanvas.Children.Clear();

            const double size = 148.0;
            const double stroke = 11.0;
            double radius = (size - stroke) / 2.0 - 4.0;
            double cx = size / 2.0;
            double cy = size / 2.0;

            var trackBrush = (TryFindResource("Panel2Brush") as Brush) ?? FallbackTrack;

            // Background full track circle
            var track = new Ellipse
            {
                Width = radius * 2.0,
                Height = radius * 2.0,
                Stroke = trackBrush,
                StrokeThickness = stroke
            };
            Canvas.SetLeft(track, cx - radius);
            Canvas.SetTop(track, cy - radius);
            RingCanvas.Children.Add(track);

            if (percent <= 0) return;

            // Clamp 100% to 359.8 degrees to prevent degenerate 0-length ArcSegment
            double sweepDeg = percent >= 100 ? 359.8 : (percent / 100.0) * 360.0;
            double startRad = -Math.PI / 2.0;
            double endRad = startRad + (sweepDeg * Math.PI / 180.0);

            var startPt = new Point(cx + radius * Math.Cos(startRad), cy + radius * Math.Sin(startRad));
            var endPt = new Point(cx + radius * Math.Cos(endRad), cy + radius * Math.Sin(endRad));

            var figure = new PathFigure { StartPoint = startPt, IsClosed = false };
            figure.Segments.Add(new ArcSegment
            {
                Point = endPt,
                Size = new Size(radius, radius),
                IsLargeArc = sweepDeg > 180.0,
                SweepDirection = SweepDirection.Clockwise
            });

            var geo = new PathGeometry();
            geo.Figures.Add(figure);

            var arc = new Path
            {
                Data = geo,
                Stroke = arcBrush,
                StrokeThickness = stroke,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            };
            RingCanvas.Children.Add(arc);
        }
    }
}
