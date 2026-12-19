using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using WifiAnalyzer.Core;
using WifiAnalyzer.Desktop.ViewModels;

namespace WifiAnalyzer.Desktop.Controls
{
    /// <summary>
    /// Lightweight overlapping spectrum graph drawn directly with WPF.
    /// Mouse wheel zooms frequency, Ctrl+wheel zooms signal, drag pans,
    /// double click or Home resets, +/- and arrow keys work after clicking the chart.
    /// </summary>
    public sealed class SpectrumChart : FrameworkElement
    {
        private const double LeftMargin = 62;
        private const double RightMargin = 14;
        private const double TopMargin = 30;
        private const double BottomMargin = 64;
        private const double DefaultMinDbm = -100;
        private const double DefaultMaxDbm = -20;

        private static readonly Typeface Font = new("Segoe UI");
        private static readonly Brush TextBrush = Frozen(Color.FromRgb(0x33, 0x3A, 0x45));
        private static readonly Brush PlotBrush = Frozen(Color.FromRgb(0xFB, 0xFC, 0xFE));
        private static readonly Brush TipBrush = Frozen(Color.FromArgb(0xF0, 0xFF, 0xFF, 0xFF));
        private static readonly Pen GridPen = FrozenPen(Frozen(Color.FromRgb(0xE1, 0xE5, 0xEB)), 1);
        private static readonly Pen AxisPen = FrozenPen(Frozen(Color.FromRgb(0x8A, 0x93, 0xA0)), 1);

        public static readonly DependencyProperty RowsProperty = DependencyProperty.Register(
            nameof(Rows), typeof(IReadOnlyList<NetworkRowViewModel>), typeof(SpectrumChart),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty SelectedKeyProperty = DependencyProperty.Register(
            nameof(SelectedKey), typeof(string), typeof(SpectrumChart),
            new FrameworkPropertyMetadata(null,
                FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));

        public static readonly DependencyProperty BandProperty = DependencyProperty.Register(
            nameof(Band), typeof(WifiBand), typeof(SpectrumChart),
            new FrameworkPropertyMetadata(WifiBand.Band24GHz, FrameworkPropertyMetadataOptions.AffectsRender,
                (d, _) => ((SpectrumChart)d).ResetView()));

        private double _minMhz;
        private double _maxMhz;
        private double _minDbm = DefaultMinDbm;
        private double _maxDbm = DefaultMaxDbm;
        private Point? _dragStart;
        private Point _lastDrag;
        private Point? _hover;
        private bool _dragged;

        public SpectrumChart()
        {
            Focusable = true;
            ClipToBounds = true;
            ResetView();
        }

        public IReadOnlyList<NetworkRowViewModel>? Rows
        {
            get => (IReadOnlyList<NetworkRowViewModel>?)GetValue(RowsProperty);
            set => SetValue(RowsProperty, value);
        }

        public string? SelectedKey
        {
            get => (string?)GetValue(SelectedKeyProperty);
            set => SetValue(SelectedKeyProperty, value);
        }

        public WifiBand Band
        {
            get => (WifiBand)GetValue(BandProperty);
            set => SetValue(BandProperty, value);
        }

        private Rect Plot => new(
            LeftMargin, TopMargin,
            Math.Max(1, ActualWidth - LeftMargin - RightMargin),
            Math.Max(1, ActualHeight - TopMargin - BottomMargin));

        private (double Min, double Max) FullRange =>
            Band == WifiBand.Band5GHz ? (5150, 5895) : (2390, 2500);

        public void ResetView()
        {
            (_minMhz, _maxMhz) = FullRange;
            (_minDbm, _maxDbm) = (DefaultMinDbm, DefaultMaxDbm);
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            // A transparent background makes the whole control receive mouse input.
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
            Rect plot = Plot;
            dc.DrawRectangle(PlotBrush, AxisPen, plot);

            List<NetworkRowViewModel> rows = BandRows();
            DrawAxes(dc, plot);

            dc.PushClip(new RectangleGeometry(plot));
            // Weakest first so strong signals stay on top; the selection is drawn last.
            foreach (NetworkRowViewModel row in rows.OrderBy(r => r.Key == SelectedKey).ThenBy(r => r.RssiDbm))
                DrawNetwork(dc, plot, row);
            dc.Pop();

            DrawLabels(dc, plot, rows);

            string title = Band == WifiBand.Band5GHz ? "5 GHz band" : "2.4 GHz band";
            DrawText(dc, $"{title}  ({rows.Count} network(s))", new Point(plot.Left, 4), 13, TextBrush, FontWeights.SemiBold);

            if (rows.Count == 0)
                DrawCentered(dc, "No networks match in this band", plot.Left + (plot.Width / 2), plot.Top + (plot.Height / 2), 13);

            DrawHover(dc, plot, rows);
        }

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            base.OnMouseWheel(e);
            Point position = e.GetPosition(this);
            double factor = e.Delta > 0 ? 0.8 : 1.25;
            if ((Keyboard.Modifiers & ModifierKeys.Control) != 0) ZoomSignal(factor, position.Y);
            else ZoomFrequency(factor, position.X);
            e.Handled = true;
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            Focus();
            if (e.ClickCount == 2)
            {
                ResetView();
                return;
            }

            _dragStart = _lastDrag = e.GetPosition(this);
            _dragged = false;
            CaptureMouse();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Point position = e.GetPosition(this);
            _hover = position;

            if (_dragStart is Point start)
            {
                if ((position - start).Length > 3) _dragged = true;
                if (_dragged)
                {
                    Rect plot = Plot;
                    PanFrequency(-(position.X - _lastDrag.X) / plot.Width * (_maxMhz - _minMhz));
                    PanSignal((position.Y - _lastDrag.Y) / plot.Height * (_maxDbm - _minDbm));
                    _lastDrag = position;
                }
            }

            InvalidateVisual();
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            if (_dragStart != null && !_dragged)
            {
                NetworkRowViewModel? hit = HitTestNetwork(e.GetPosition(this));
                SetCurrentValue(SelectedKeyProperty, hit?.Key);
            }

            _dragStart = null;
            ReleaseMouseCapture();
        }

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            base.OnLostMouseCapture(e);
            _dragStart = null;
        }

        protected override void OnMouseLeave(MouseEventArgs e)
        {
            base.OnMouseLeave(e);
            _hover = null;
            InvalidateVisual();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            Rect plot = Plot;
            double centre = plot.Left + (plot.Width / 2);
            double step = (_maxMhz - _minMhz) * 0.1;
            switch (e.Key)
            {
                case Key.Add or Key.OemPlus: ZoomFrequency(0.8, centre); break;
                case Key.Subtract or Key.OemMinus: ZoomFrequency(1.25, centre); break;
                case Key.Left: PanFrequency(-step); InvalidateVisual(); break;
                case Key.Right: PanFrequency(step); InvalidateVisual(); break;
                case Key.Home: ResetView(); break;
                default: return;
            }

            e.Handled = true;
        }

        private void ZoomFrequency(double factor, double x)
        {
            Rect plot = Plot;
            var full = FullRange;
            double ratio = Math.Clamp((x - plot.Left) / plot.Width, 0, 1);
            double span = _maxMhz - _minMhz;
            double anchor = _minMhz + (ratio * span);
            double newSpan = Math.Clamp(span * factor, 20, full.Max - full.Min);
            _minMhz = Math.Clamp(anchor - (ratio * newSpan), full.Min, full.Max - newSpan);
            _maxMhz = _minMhz + newSpan;
            InvalidateVisual();
        }

        private void ZoomSignal(double factor, double y)
        {
            Rect plot = Plot;
            double ratio = Math.Clamp((plot.Bottom - y) / plot.Height, 0, 1);
            double span = _maxDbm - _minDbm;
            double anchor = _minDbm + (ratio * span);
            double newSpan = Math.Clamp(span * factor, 20, 100);
            _minDbm = Math.Clamp(anchor - (ratio * newSpan), -110, -10 - newSpan);
            _maxDbm = _minDbm + newSpan;
            InvalidateVisual();
        }

        private void PanFrequency(double deltaMhz)
        {
            var full = FullRange;
            double span = _maxMhz - _minMhz;
            _minMhz = Math.Clamp(_minMhz + deltaMhz, full.Min, Math.Max(full.Min, full.Max - span));
            _maxMhz = _minMhz + span;
        }

        private void PanSignal(double deltaDbm)
        {
            double span = _maxDbm - _minDbm;
            _minDbm = Math.Clamp(_minDbm + deltaDbm, -110, Math.Max(-110, -10 - span));
            _maxDbm = _minDbm + span;
        }

        private double X(Rect plot, double mhz) => plot.Left + ((mhz - _minMhz) / (_maxMhz - _minMhz) * plot.Width);

        private double Y(Rect plot, double dbm) => plot.Bottom - ((dbm - _minDbm) / (_maxDbm - _minDbm) * plot.Height);

        private List<NetworkRowViewModel> BandRows() =>
            Rows?.Where(r => r.Network.Band == Band).ToList() ?? new List<NetworkRowViewModel>();

        private void DrawAxes(DrawingContext dc, Rect plot)
        {
            // Signal strength (Y axis).
            for (int dbm = -110; dbm <= -10; dbm += 10)
            {
                if (dbm < _minDbm || dbm > _maxDbm) continue;
                double y = Y(plot, dbm);
                dc.DrawLine(GridPen, new Point(plot.Left, y), new Point(plot.Right, y));
                DrawRight(dc, dbm.ToString(CultureInfo.InvariantCulture), plot.Left - 6, y - 8, 11);
            }

            // Frequency (X axis): pick a tick step that keeps labels apart.
            double span = _maxMhz - _minMhz;
            int step = new[] { 5, 10, 20, 50, 100, 200 }.FirstOrDefault(s => plot.Width / (span / s) >= 48);
            if (step == 0) step = 200;
            for (double mhz = Math.Ceiling(_minMhz / step) * step; mhz <= _maxMhz; mhz += step)
            {
                double x = X(plot, mhz);
                dc.DrawLine(GridPen, new Point(x, plot.Top), new Point(x, plot.Bottom));
                DrawCentered(dc, mhz.ToString("0", CultureInfo.InvariantCulture), x, plot.Bottom + 10, 11);
            }

            // Channel numbers on the X axis, on a second row under the frequencies.
            double lastRight = double.MinValue;
            foreach (int channel in Channels())
            {
                double x = X(plot, ChannelMath.ChannelToFrequency(channel, Band));
                if (x < plot.Left || x > plot.Right || x - 9 < lastRight) continue;
                dc.DrawLine(AxisPen, new Point(x, plot.Bottom), new Point(x, plot.Bottom + 4));
                DrawCentered(dc, channel.ToString(CultureInfo.InvariantCulture), x, plot.Bottom + 29, 10);
                lastRight = x + 11;
            }

            DrawRight(dc, "MHz", plot.Left - 6, plot.Bottom + 3, 10);
            DrawRight(dc, "Channel", plot.Left - 6, plot.Bottom + 22, 10);
            DrawCentered(dc, "Frequency (MHz) and channel number", plot.Left + (plot.Width / 2), plot.Bottom + 51, 12);

            var origin = new Point(14, plot.Top + (plot.Height / 2));
            dc.PushTransform(new RotateTransform(-90, origin.X, origin.Y));
            DrawCentered(dc, "Signal strength (dBm)", origin.X, origin.Y, 12);
            dc.Pop();
        }

        private IEnumerable<int> Channels()
        {
            if (Band != WifiBand.Band5GHz) return Enumerable.Range(1, 14);

            return Enumerable.Range(0, 8).Select(i => 36 + (i * 4))
                .Concat(Enumerable.Range(0, 12).Select(i => 100 + (i * 4)))
                .Concat(Enumerable.Range(0, 8).Select(i => 149 + (i * 4)));
        }

        private void DrawNetwork(DrawingContext dc, Rect plot, NetworkRowViewModel row)
        {
            bool selected = row.Key == SelectedKey;
            byte alpha = selected ? (byte)0x70 : (byte)0x28;
            var fill = new SolidColorBrush(Color.FromArgb(alpha, row.Color.R, row.Color.G, row.Color.B));
            var pen = new Pen(row.Brush, selected ? 3.5 : row.IsConnected ? 2.5 : 1.4);
            var centrePen = new Pen(row.Brush, 1) { DashStyle = DashStyles.Dash };

            foreach (var (low, high, centre) in row.Network.Segments())
            {
                // Flat topped shape: the top is at the RSSI, the base spans the channel width.
                double slope = (high - low) * 0.12;
                var geometry = new StreamGeometry();
                using (StreamGeometryContext context = geometry.Open())
                {
                    context.BeginFigure(new Point(X(plot, low), plot.Bottom + 2), true, false);
                    context.LineTo(new Point(X(plot, low + slope), Y(plot, row.RssiDbm)), true, true);
                    context.LineTo(new Point(X(plot, high - slope), Y(plot, row.RssiDbm)), true, true);
                    context.LineTo(new Point(X(plot, high), plot.Bottom + 2), true, true);
                }

                geometry.Freeze();
                dc.DrawGeometry(fill, pen, geometry);

                // Central frequency marker.
                dc.DrawLine(centrePen, new Point(X(plot, centre), Y(plot, row.RssiDbm)), new Point(X(plot, centre), plot.Bottom));
            }
        }

        private void DrawLabels(DrawingContext dc, Rect plot, List<NetworkRowViewModel> rows)
        {
            var used = new List<Rect>();
            foreach (NetworkRowViewModel row in rows.OrderByDescending(r => r.Key == SelectedKey).ThenByDescending(r => r.RssiDbm))
            {
                double x = X(plot, row.CenterFrequencyMhz);
                double y = Y(plot, row.RssiDbm);
                if (x < plot.Left || x > plot.Right || y < plot.Top || y > plot.Bottom) continue;

                string label = row.Key == SelectedKey
                    ? $"{row.Ssid} | centre {row.CenterText} MHz | {row.ChannelWidthMhz} MHz | {row.RssiDbm} dBm"
                    : row.Ssid;
                FormattedText text = Format(label, 11, row.Brush, FontWeights.SemiBold);
                double left = Math.Clamp(x - (text.Width / 2), plot.Left, Math.Max(plot.Left, plot.Right - text.Width));
                var area = new Rect(left, Math.Max(plot.Top, y - 16), text.Width, text.Height);

                // Skip labels that would overlap; the legend and tooltip still identify the network.
                if (used.Any(r => r.IntersectsWith(area))) continue;
                used.Add(area);
                dc.DrawText(text, area.TopLeft);
            }
        }

        private void DrawHover(DrawingContext dc, Rect plot, List<NetworkRowViewModel> rows)
        {
            if (_hover is not Point point || _dragged && _dragStart != null || !plot.Contains(point)) return;

            double mhz = _minMhz + ((point.X - plot.Left) / plot.Width * (_maxMhz - _minMhz));
            dc.DrawLine(AxisPen, new Point(point.X, plot.Top), new Point(point.X, plot.Bottom));

            List<NetworkRowViewModel> covering = rows
                .Where(r => r.Network.Segments().Any(s => mhz >= s.Low && mhz <= s.High))
                .OrderByDescending(r => r.RssiDbm)
                .ToList();

            var lines = new List<string> { $"{mhz:0} MHz: {covering.Count} network(s)" };
            lines.AddRange(covering.Take(8).Select(r =>
                $"{r.Ssid}  ch {r.Channel}  centre {r.CenterText}  {r.ChannelWidthMhz} MHz  {r.RssiDbm} dBm"));
            if (covering.Count > 8) lines.Add($"+{covering.Count - 8} more");

            FormattedText text = Format(string.Join("\n", lines), 11, TextBrush, FontWeights.Normal);
            double left = point.X + 12;
            if (left + text.Width + 12 > plot.Right) left = Math.Max(plot.Left, point.X - text.Width - 24);
            double top = Math.Clamp(point.Y + 12, plot.Top, Math.Max(plot.Top, plot.Bottom - text.Height - 10));
            dc.DrawRoundedRectangle(TipBrush, AxisPen, new Rect(left, top, text.Width + 12, text.Height + 8), 4, 4);
            dc.DrawText(text, new Point(left + 6, top + 4));
        }

        /// <summary>The weakest network whose shape contains the pointer (the innermost one).</summary>
        private NetworkRowViewModel? HitTestNetwork(Point point)
        {
            Rect plot = Plot;
            if (!plot.Contains(point)) return null;
            double mhz = _minMhz + ((point.X - plot.Left) / plot.Width * (_maxMhz - _minMhz));
            double dbm = _minDbm + ((plot.Bottom - point.Y) / plot.Height * (_maxDbm - _minDbm));

            return BandRows()
                .Where(r => dbm <= r.RssiDbm + 2 && r.Network.Segments().Any(s => mhz >= s.Low && mhz <= s.High))
                .OrderBy(r => r.RssiDbm)
                .ThenBy(r => r.ChannelWidthMhz)
                .FirstOrDefault();
        }

        private FormattedText Format(string value, double size, Brush brush, FontWeight weight)
        {
            var text = new FormattedText(
                value, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Font, size, brush,
                VisualTreeHelper.GetDpi(this).PixelsPerDip);
            text.SetFontWeight(weight);
            return text;
        }

        private void DrawText(DrawingContext dc, string value, Point at, double size, Brush brush, FontWeight weight) =>
            dc.DrawText(Format(value, size, brush, weight), at);

        private void DrawCentered(DrawingContext dc, string value, double x, double y, double size)
        {
            FormattedText text = Format(value, size, TextBrush, FontWeights.Normal);
            dc.DrawText(text, new Point(x - (text.Width / 2), y - (text.Height / 2)));
        }

        private void DrawRight(DrawingContext dc, string value, double right, double y, double size)
        {
            FormattedText text = Format(value, size, TextBrush, FontWeights.Normal);
            dc.DrawText(text, new Point(right - text.Width, y));
        }

        private static Brush Frozen(Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }

        private static Pen FrozenPen(Brush brush, double thickness)
        {
            var pen = new Pen(brush, thickness);
            pen.Freeze();
            return pen;
        }
    }
}
