using System;
using System.Collections.Generic;

namespace WifiAnalyzer.Core
{
    /// <summary>A signal measurement at a spot on the floor plan (X and Y are 0..1 of the plan).</summary>
    public sealed record HeatPoint(double X, double Y, int RssiDbm);

    public static class HeatmapMath
    {
        /// <summary>
        /// Inverse distance weighted estimate at (x, y). Returns null when no measurement is within
        /// <paramref name="maxDistance"/> (in plan widths), so the map is not painted where nothing was measured.
        /// </summary>
        /// <param name="aspect">Plan width divided by height, so distances are equal in both directions.</param>
        public static double? Interpolate(
            IReadOnlyList<HeatPoint> points, double x, double y, double aspect, double maxDistance = 0.3)
        {
            double weightSum = 0, valueSum = 0;
            foreach (HeatPoint p in points)
            {
                double dx = x - p.X;
                double dy = (y - p.Y) / aspect;
                double distance = Math.Sqrt((dx * dx) + (dy * dy));
                if (distance < 1e-6) return p.RssiDbm;
                if (distance > maxDistance) continue;

                double weight = 1.0 / (distance * distance);
                weightSum += weight;
                valueSum += weight * p.RssiDbm;
            }

            return weightSum == 0 ? null : valueSum / weightSum;
        }
    }
}
