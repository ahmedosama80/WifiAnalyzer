using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using WifiAnalyzer.Core;
using WifiAnalyzer.Desktop.ViewModels;

namespace WifiAnalyzer.Desktop.Controls
{
    /// <summary>Line graph of signal strength over time for the visible networks.</summary>
    public sealed class HistoryChart : FrameworkElement
    {
        private const double Left = 56, Right = 12, Top = 12, Bottom = 30;
        private const double MinDbm = -100, MaxDbm = -20;

        private static readonly Typeface Font = new("Segoe UI");
        private static readonly Brush TextBrush = Frozen(Color.FromRgb(0x33, 0x3A, 0x45));
        private static readonly Pen GridPen = FrozenPen(Color.FromRgb(0xE1, 0xE5, 0xEB), 1);
        private static readonly Pen AxisPen = FrozenPen(Color.FromRgb(0x8A, 0x93, 0xA0), 1);

        public static readonly DependencyProperty HistoryProperty = Register<SignalHistory?>(nameof(History));
        public static readonly DependencyProperty RowsProperty = Register<IReadOnlyList<NetworkRowViewModel>?>(nameof(Rows));
        public static readonly DependencyProperty SelectedKeyProperty = Register<string?>(nameof(SelectedKey));
        public static readonly DependencyProperty VersionProperty = Register<int>(nameof(Version));

        public SignalHistory? History { get => (SignalHistory?)GetValue(HistoryProperty); set => SetValue(HistoryProperty, value); }
        public IReadOnlyList<NetworkRowViewModel>? Rows { get => (IReadOnlyList<NetworkRowViewModel>?)GetValue(RowsProperty); set => SetValue(RowsProperty, value); }
        public string? SelectedKey { get => (string?)GetValue(SelectedKeyProperty); set => SetValue(SelectedKeyProperty, value); }
        public int Version { get => (int)GetValue(VersionProperty); set => SetValue(VersionProperty, value); }

        protected override void OnRender(DrawingContext dc)
        {
            double width = ActualWidth, height = ActualHeight;
            if (width < Left + Right + 40 || height < Top + Bottom + 40) return;

            var plot = new Rect(Left, Top, width - Left - Right, height - Top - Bottom);
            dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, width, height));

            double YOf(double dbm) => plot.Bottom - ((dbm - MinDbm) / (MaxDbm - MinDbm) * plot.Height);

            for (int dbm = -100; dbm <= -20; dbm += 10)
            {
                double y = YOf(dbm);
                dc.DrawLine(GridPen, new Point(plot.Left, y), new Point(plot.Right, y));
                DrawText(dc, dbm.ToString(CultureInfo.InvariantCulture), new Point(plot.Left - 6, y), right: true, middle: true);
            }

            dc.DrawRectangle(null, AxisPen, plot);
            DrawText(dc, "dBm", new Point(4, 0), false, false);

            SignalHistory? history = History;
            IReadOnlyList<NetworkRowViewModel>? rows = Rows;
            var series = new List<(NetworkRowViewModel Row, IReadOnlyList<SignalPoint> Points)>();
            if (history != null && rows != null)
            {
                foreach (NetworkRowViewModel row in rows)
                {
                    IReadOnlyList<SignalPoint> points = history.Get(row.Key);
                    if (points.Count > 0) series.Add((row, points));
                }
            }

            if (series.Count == 0)
            {
                DrawText(dc, "Collecting data... readings appear after each scan.", new Point(plot.Left + 10, plot.Top + 8), false, false);
                return;
            }

            DateTime start = series.Min(s => s.Points[0].Time);
            DateTime end = series.Max(s => s.Points[^1].Time);
            double span = Math.Max(1, (end - start).TotalSeconds);
            double XOf(DateTime t) => plot.Left + ((t - start).TotalSeconds / span * plot.Width);

            for (int i = 0; i <= 4; i++)
            {
                double fraction = i / 4.0;
                double x = plot.Left + (fraction * plot.Width);
                dc.DrawLine(GridPen, new Point(x, plot.Top), new Point(x, plot.Bottom));
                double secondsAgo = span * (1 - fraction);
                DrawText(dc, i == 4 ? "now" : "-" + FormatSpan(secondsAgo), new Point(x, plot.Bottom + 6), i == 4, false);
            }

            string? selected = SelectedKey;
            dc.PushClip(new RectangleGeometry(plot));
            foreach (var (row, points) in series.OrderBy(s => s.Row.Key == selected))
            {
                bool dim = selected != null && row.Key != selected;
                double thickness = row.Key == selected ? 3 : row.IsConnected ? 2.2 : 1.4;
                var pen = new Pen(row.Brush, thickness)
                {
                    LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round
                };
                pen.Freeze();

                var screen = new Point[points.Count];
                for (int i = 0; i < screen.Length; i++) screen[i] = new Point(XOf(points[i].Time), YOf(points[i].RssiDbm));

                StreamGeometry geometry = Smooth(screen, closeTo: null);
                dc.PushOpacity(dim ? 0.25 : 1);
                if (row.Key == selected && screen.Length > 1)
                {
                    // Soft area under the highlighted curve.
                    StreamGeometry area = Smooth(screen, closeTo: plot.Bottom);
                    var fill = new SolidColorBrush(row.Color) { Opacity = 0.14 };
                    fill.Freeze();
                    dc.DrawGeometry(fill, null, area);
                }

                dc.DrawGeometry(null, pen, geometry);
                dc.Pop();
            }

            dc.Pop();
        }

        /// <summary>
        /// Smooth curve through the points: Catmull-Rom converted to cubic Béziers. Control points are
        /// kept between neighbouring values so the curve never overshoots (no fake peaks below or above the data).
        /// </summary>
        private static StreamGeometry Smooth(Point[] p, double? closeTo)
        {
            var geometry = new StreamGeometry();
            using (StreamGeometryContext g = geometry.Open())
            {
                g.BeginFigure(p[0], closeTo != null, closeTo != null);

                for (int i = 0; i < p.Length - 1; i++)
                {
                    Point p0 = p[Math.Max(i - 1, 0)], p1 = p[i], p2 = p[i + 1], p3 = p[Math.Min(i + 2, p.Length - 1)];
                    double low = Math.Min(p1.Y, p2.Y), high = Math.Max(p1.Y, p2.Y);

                    var c1 = new Point(p1.X + ((p2.X - p0.X) / 6), Math.Clamp(p1.Y + ((p2.Y - p0.Y) / 6), low, high));
                    var c2 = new Point(p2.X - ((p3.X - p1.X) / 6), Math.Clamp(p2.Y - ((p3.Y - p1.Y) / 6), low, high));
                    g.BezierTo(c1, c2, p2, true, true);
                }

                if (closeTo is double bottom)
                {
                    g.LineTo(new Point(p[^1].X, bottom), false, false);
                    g.LineTo(new Point(p[0].X, bottom), false, false);
                }
            }

            geometry.Freeze();
            return geometry;
        }

        private void DrawText(DrawingContext dc, string text, Point at, bool right, bool middle)
        {
            var formatted = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Font, 11,
                TextBrush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            double x = right ? at.X - formatted.Width : at.X;
            double y = middle ? at.Y - (formatted.Height / 2) : at.Y;
            dc.DrawText(formatted, new Point(x, y));
        }

        private static string FormatSpan(double seconds) =>
            seconds >= 90 ? $"{seconds / 60:0.#} min" : $"{seconds:0} s";

        private static DependencyProperty Register<T>(string name) =>
            DependencyProperty.Register(name, typeof(T), typeof(HistoryChart),
                new FrameworkPropertyMetadata(default(T), FrameworkPropertyMetadataOptions.AffectsRender));

        private static Brush Frozen(Color color) { var b = new SolidColorBrush(color); b.Freeze(); return b; }

        private static Pen FrozenPen(Color color, double thickness) { var p = new Pen(Frozen(color), thickness); p.Freeze(); return p; }
    }
}
