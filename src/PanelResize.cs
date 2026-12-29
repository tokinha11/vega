using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Vega
{
    internal sealed class PanelResize
    {
        private const double MinWidth = 240, MinHeight = 144;
        private readonly int horizontal, vertical;
        private readonly Point pointer;
        private readonly Rect limit;
        internal readonly Rect Start;
        internal Rect Bounds { get; private set; }

        internal PanelResize(Rect start, Point pointer, Rect work, Rect orb, int horizontal, int vertical, double inset, double gap)
        {
            Start = Bounds = start;
            this.pointer = pointer;
            this.horizontal = horizontal;
            this.vertical = vertical;
            limit = Inset(work, inset);
            foreach (Rect side in SidesWithGap(limit, orb, gap))
                if (side.Contains(start))
                {
                    limit = side;
                    break;
                }
        }

        internal void Move(Point position)
        {
            Vector delta = position - pointer;
            // Preserve the far edge, even if the screen cannot accommodate the usual minimum.
            double minWidth = Math.Min(MinWidth, Start.Width), minHeight = Math.Min(MinHeight, Start.Height);
            double left = Start.Left, right = Start.Right, top = Start.Top, bottom = Start.Bottom;
            if (delta.X != 0 && horizontal < 0) left = OrbPlacement.Clamp(left + delta.X, limit.Left, right - minWidth);
            if (delta.X != 0 && horizontal > 0) right = OrbPlacement.Clamp(right + delta.X, left + minWidth, limit.Right);
            if (delta.Y != 0 && vertical < 0) top = OrbPlacement.Clamp(top + delta.Y, limit.Top, bottom - minHeight);
            if (delta.Y != 0 && vertical > 0) bottom = OrbPlacement.Clamp(bottom + delta.Y, top + minHeight, limit.Bottom);
            Bounds = new Rect(left, top, left == Start.Left && right == Start.Right ? Start.Width : right - left,
                top == Start.Top && bottom == Start.Bottom ? Start.Height : bottom - top);
        }

        internal static Size NormalizePreference(Size preferred)
        {
            return new Size(Math.Max(MinWidth, preferred.Width), Math.Max(MinHeight, preferred.Height));
        }

        internal static Rect Place(Size preferred, Rect work, Rect orb, double inset, double gap = 0)
        {
            preferred = NormalizePreference(preferred);
            Rect available = Inset(work, inset);
            var sides = SidesWithGap(available, orb, gap);
            int best = -1;
            double bestFit = 0;
            bool bestMeetsMinimum = false;
            for (int i = 0; i < sides.Length; i++)
            {
                var side = sides[i];
                bool meetsMinimum = MeetsMinimum(side);
                // Keep the controls usable before maximizing the size retained from the preference.
                if (bestMeetsMinimum && !meetsMinimum) continue;
                double fit = Math.Min(1, side.Width / preferred.Width) * Math.Min(1, side.Height / preferred.Height);
                if (fit > bestFit || (meetsMinimum && !bestMeetsMinimum))
                {
                    bestFit = fit;
                    best = i;
                    bestMeetsMinimum = meetsMinimum;
                }
            }
            // On unusually small work areas the panel may need the whole work area.
            Rect chosen = best < 0 ? available : sides[best];
            double width = Math.Min(chosen.Width, preferred.Width);
            double height = Math.Min(chosen.Height, preferred.Height);
            double x = orb.Left + (orb.Width - width) / 2, y = orb.Top + (orb.Height - height) / 2;
            if (best == 0) x = chosen.Right - width;
            if (best == 1) x = chosen.Left;
            if (best == 2) y = chosen.Bottom - height;
            if (best == 3) y = chosen.Top;
            return new Rect(OrbPlacement.Clamp(x, chosen.Left, chosen.Right - width),
                OrbPlacement.Clamp(y, chosen.Top, chosen.Bottom - height), width, height);
        }

        private static Rect Inset(Rect work, double inset)
        {
            work.Inflate(-Math.Min(inset, Math.Max(0, (work.Width - 1) / 2)),
                -Math.Min(inset, Math.Max(0, (work.Height - 1) / 2)));
            return work;
        }

        private static bool MeetsMinimum(Rect slot)
        {
            return slot.Width >= MinWidth && slot.Height >= MinHeight;
        }

        private static Rect[] SidesWithGap(Rect area, Rect orb, double gap)
        {
            if (gap > 0)
            {
                var padded = orb;
                padded.Inflate(gap, gap);
                var sides = Sides(area, padded);
                if (Array.Exists(sides, MeetsMinimum)) return sides;
            }
            // Give up the halo clearance before sacrificing the legacy minimum-fit layout.
            return Sides(area, orb);
        }

        private static Rect[] Sides(Rect area, Rect orb)
        {
            double left = OrbPlacement.Clamp(orb.Left, area.Left, area.Right);
            double right = OrbPlacement.Clamp(orb.Right, area.Left, area.Right);
            double top = OrbPlacement.Clamp(orb.Top, area.Top, area.Bottom);
            double bottom = OrbPlacement.Clamp(orb.Bottom, area.Top, area.Bottom);
            return new[] { new Rect(area.Left, area.Top, left - area.Left, area.Height),
                new Rect(right, area.Top, area.Right - right, area.Height),
                new Rect(area.Left, area.Top, area.Width, top - area.Top),
                new Rect(area.Left, bottom, area.Width, area.Bottom - bottom) };
        }

        internal static void AddGrips(Grid frame, Action<Border, int, int> wire)
        {
            const double thickness = 6, corner = 12;
            for (int y = -1; y <= 1; y++)
                for (int x = -1; x <= 1; x++)
                {
                    if (x == 0 && y == 0) continue;
                    var grip = new Border
                    {
                        Name = "Resize" + (y < 0 ? "Top" : y > 0 ? "Bottom" : "") +
                            (x < 0 ? "Left" : x > 0 ? "Right" : ""),
                        Background = Brushes.Transparent,
                        HorizontalAlignment = x < 0 ? HorizontalAlignment.Left : x > 0 ? HorizontalAlignment.Right : HorizontalAlignment.Stretch,
                        VerticalAlignment = y < 0 ? VerticalAlignment.Top : y > 0 ? VerticalAlignment.Bottom : VerticalAlignment.Stretch,
                        Margin = x == 0 ? new Thickness(corner, 0, corner, 0) :
                            y == 0 ? new Thickness(0, corner, 0, corner) : new Thickness(0),
                        Cursor = x == 0 ? Cursors.SizeNS : y == 0 ? Cursors.SizeWE : x == y ? Cursors.SizeNWSE : Cursors.SizeNESW
                    };
                    if (x != 0) grip.Width = y == 0 ? thickness : corner;
                    if (y != 0) grip.Height = x == 0 ? thickness : corner;
                    frame.Children.Add(grip);
                    wire(grip, x, y);
                }
        }
    }
}
