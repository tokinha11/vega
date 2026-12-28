using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;

namespace Vega
{
    internal static class OrbPlacement
    {
        // Both pointer positions and monitor rectangles use the overlay HWND's system-DPI transform.
        internal static Rect[] WorkAreas(Matrix fromDevice)
        {
            var areas = new List<Rect>();
            MonitorCallback collect = delegate(IntPtr monitor, IntPtr dc, IntPtr bounds, IntPtr data)
            {
                var info = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
                if (GetMonitorInfo(monitor, ref info) && info.Work.Right > info.Work.Left && info.Work.Bottom > info.Work.Top)
                {
                    var area = new Rect(fromDevice.Transform(new Point(info.Work.Left, info.Work.Top)),
                        fromDevice.Transform(new Point(info.Work.Right, info.Work.Bottom)));
                    if ((info.Flags & 1) != 0) areas.Insert(0, area); // Primary is the default and wins ties.
                    else areas.Add(area);
                }
                return true;
            };
            if (!EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, collect, IntPtr.Zero) || areas.Count == 0)
                return new[] { SystemParameters.WorkArea };
            return areas.ToArray();
        }

        internal static Point Fit(Point desired, Rect[] areas, Size dock, out Rect work)
        {
            var center = desired + new Vector(dock.Width / 2, dock.Height / 2);
            work = areas[0];
            double closest = double.PositiveInfinity;
            foreach (Rect area in areas)
            {
                double distance = DistanceSquared(center, area);
                if (distance < closest)
                {
                    work = area;
                    closest = distance;
                }
            }
            return Fit(desired, work, dock);
        }

        internal static Point Step(Point current, Vector delta, Rect work, Rect[] areas, Size dock)
        {
            var desired = current + delta;
            var fitted = Fit(desired, work, dock);
            // Once at an edge, step onto a display in that direction instead of getting pinned
            // by the dock width, a taskbar or a gap. Prefer the nearest work area in that direction.
            if (fitted != current || desired == fitted) return fitted;
            var center = current + new Vector(dock.Width / 2, dock.Height / 2);
            bool horizontal = delta.X != 0;
            bool forward = horizontal ? delta.X > 0 : delta.Y > 0;
            Rect target = work;
            double closest = double.PositiveInfinity;
            foreach (Rect area in areas)
            {
                bool ahead = horizontal
                    ? (forward ? area.Left >= work.Right : area.Right <= work.Left)
                    : (forward ? area.Top >= work.Bottom : area.Bottom <= work.Top);
                // Work areas on vertically stacked monitors can overlap on X (and vice versa).
                // Only cross an edge when the other screen is wholly beyond it on this axis.
                if (!ahead) continue;
                double distance = DistanceSquared(center, area);
                if (distance < closest)
                {
                    target = area;
                    closest = distance;
                }
            }
            if (target == work) return fitted;
            if (horizontal) desired.X = forward ? target.Left : target.Right - dock.Width;
            else desired.Y = forward ? target.Top : target.Bottom - dock.Height;
            return Fit(desired, target, dock);
        }

        private static Point Fit(Point desired, Rect area, Size dock)
        {
            return new Point(Clamp(desired.X, area.Left, area.Right - dock.Width),
                Clamp(desired.Y, area.Top, area.Bottom - dock.Height));
        }

        private static double DistanceSquared(Point point, Rect area)
        {
            return (point - new Point(Clamp(point.X, area.Left, area.Right),
                Clamp(point.Y, area.Top, area.Bottom))).LengthSquared;
        }

        internal static double Clamp(double value, double min, double max)
        {
            return Math.Max(min, Math.Min(value, max));
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        private struct MonitorInfo { public int Size; public NativeRect Bounds, Work; public int Flags; }

        private delegate bool MonitorCallback(IntPtr monitor, IntPtr dc, IntPtr bounds, IntPtr data);

        [DllImport("user32.dll")]
        private static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorCallback callback, IntPtr data);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    }
}
