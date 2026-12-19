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
                var pen = new Pen(row.Brush, thickness) { LineJoin = PenLineJoin.Round };
                pen.Freeze();

                var geometry = new StreamGeometry();
                using (StreamGeometryContext g = geometry.Open())
                {
                    g.BeginFigure(new Point(XOf(points[0].Time), YOf(points[0].RssiDbm)), false, false);
                    for (int i = 1; i < points.Count; i++)
                        g.LineTo(new Point(XOf(points[i].Time), YOf(points[i].RssiDbm)), true, true);
                }

                geometry.Freeze();
                dc.PushOpacity(dim ? 0.25 : 1);
                dc.DrawGeometry(null, pen, geometry);
                dc.Pop();
            }

            dc.Pop();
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
