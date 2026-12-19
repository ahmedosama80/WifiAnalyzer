using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using WifiAnalyzer.Core;

namespace WifiAnalyzer.Desktop.Controls
{
    /// <summary>
    /// Floor plan with measured signal points and an interpolated coverage overlay.
    /// Left click measures at that spot, right click removes the nearest point.
    /// </summary>
    public sealed class HeatmapView : FrameworkElement
    {
        private const double CellSize = 8;
        private static readonly Typeface Font = new("Segoe UI");
        private static readonly Dictionary<int, Brush> ColorCache = new();

        public static readonly DependencyProperty PlanProperty = Register<ImageSource?>(nameof(Plan));
        public static readonly DependencyProperty PointsProperty = Register<IReadOnlyList<HeatPoint>?>(nameof(Points));
        public static readonly DependencyProperty AddCommandProperty = Register<ICommand?>(nameof(AddCommand));
        public static readonly DependencyProperty RemoveCommandProperty = Register<ICommand?>(nameof(RemoveCommand));

        public ImageSource? Plan { get => (ImageSource?)GetValue(PlanProperty); set => SetValue(PlanProperty, value); }
        public IReadOnlyList<HeatPoint>? Points { get => (IReadOnlyList<HeatPoint>?)GetValue(PointsProperty); set => SetValue(PointsProperty, value); }
        public ICommand? AddCommand { get => (ICommand?)GetValue(AddCommandProperty); set => SetValue(AddCommandProperty, value); }
        public ICommand? RemoveCommand { get => (ICommand?)GetValue(RemoveCommandProperty); set => SetValue(RemoveCommandProperty, value); }

        private Rect PlanRect()
        {
            double aspect = Plan is { Height: > 0 } p ? p.Width / p.Height : 4.0 / 3.0;
            double width = ActualWidth - 8, height = ActualHeight - 8;
            if (width <= 0 || height <= 0) return Rect.Empty;
            double w = Math.Min(width, height * aspect);
            double h = w / aspect;
            return new Rect((ActualWidth - w) / 2, (ActualHeight - h) / 2, w, h);
        }

        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));
            Rect rect = PlanRect();
            if (rect.IsEmpty) return;

            dc.DrawRectangle(Brushes.White, null, rect);
            if (Plan != null) dc.DrawImage(Plan, rect);

            IReadOnlyList<HeatPoint>? points = Points;
            if (points == null || points.Count == 0)
            {
                Text(dc, "Load a floor plan (optional), pick a network, then click where you stand to measure.",
                    new Point(rect.Left + 8, rect.Top + 6), Brushes.DimGray, 12);
                dc.DrawRectangle(null, new Pen(Brushes.Gray, 1), rect);
                return;
            }

            double aspect = rect.Width / rect.Height;
            dc.PushOpacity(0.55);
            for (double y = 0; y < rect.Height; y += CellSize)
            {
                for (double x = 0; x < rect.Width; x += CellSize)
                {
                    double? rssi = HeatmapMath.Interpolate(
                        points, (x + (CellSize / 2)) / rect.Width, (y + (CellSize / 2)) / rect.Height, aspect);
                    if (rssi == null) continue;
                    dc.DrawRectangle(ColorFor(rssi.Value), null,
                        new Rect(rect.Left + x, rect.Top + y, Math.Min(CellSize, rect.Width - x), Math.Min(CellSize, rect.Height - y)));
                }
            }

            dc.Pop();
            dc.DrawRectangle(null, new Pen(Brushes.Gray, 1), rect);

            foreach (HeatPoint p in points)
            {
                var centre = new Point(rect.Left + (p.X * rect.Width), rect.Top + (p.Y * rect.Height));
                dc.DrawEllipse(Brushes.White, new Pen(Brushes.Black, 1.5), centre, 5, 5);
                Text(dc, p.RssiDbm.ToString(CultureInfo.InvariantCulture), new Point(centre.X + 7, centre.Y - 8), Brushes.Black, 11);
            }

            // Legend
            for (int i = 0; i < 5; i++)
            {
                int dbm = -90 + (i * 10);
                dc.DrawRectangle(ColorFor(dbm), null, new Rect(rect.Left + 6 + (i * 34), rect.Bottom - 22, 34, 12));
                Text(dc, dbm.ToString(CultureInfo.InvariantCulture), new Point(rect.Left + 10 + (i * 34), rect.Bottom - 22), Brushes.Black, 9);
            }
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            if (Normalize(e.GetPosition(this)) is Point p) AddCommand?.Execute(p);
        }

        protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseRightButtonUp(e);
            if (Normalize(e.GetPosition(this)) is Point p) RemoveCommand?.Execute(p);
        }

        private Point? Normalize(Point position)
        {
            Rect rect = PlanRect();
            if (rect.IsEmpty || !rect.Contains(position)) return null;
            return new Point((position.X - rect.Left) / rect.Width, (position.Y - rect.Top) / rect.Height);
        }

        /// <summary>-90 dBm red through yellow to -50 dBm green.</summary>
        private static Brush ColorFor(double rssi)
        {
            int level = (int)Math.Round(Math.Clamp((rssi + 90) / 40.0, 0, 1) * 40);
            if (ColorCache.TryGetValue(level, out Brush? cached)) return cached;

            double hue = level / 40.0 * 120; // 0 = red, 120 = green
            double x = 1 - Math.Abs(((hue / 60) % 2) - 1);
            (double r, double g) = hue < 60 ? (1.0, x) : (x, 1.0);
            var brush = new SolidColorBrush(Color.FromRgb((byte)(r * 255), (byte)(g * 255), 0));
            brush.Freeze();
            ColorCache[level] = brush;
            return brush;
        }

        private void Text(DrawingContext dc, string text, Point at, Brush brush, double size) =>
            dc.DrawText(new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Font, size,
                brush, VisualTreeHelper.GetDpi(this).PixelsPerDip), at);

        private static DependencyProperty Register<T>(string name) =>
            DependencyProperty.Register(name, typeof(T), typeof(HeatmapView),
                new FrameworkPropertyMetadata(default(T), FrameworkPropertyMetadataOptions.AffectsRender));
    }
}
