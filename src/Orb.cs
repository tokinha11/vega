using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Vega
{
    internal sealed class Orb : Viewbox
    {
        private const double RestingOpacity = .4;
        private const int RestAfterMs = 15000;
        private const double ProximityRadius = R * 1.75;
        private readonly Scene scene = new Scene();
        private readonly Func<Point?> cursorScreenPosition;
        private readonly Func<long> idleMilliseconds;
        private readonly DispatcherTimer proximityTimer = new DispatcherTimer(DispatcherPriority.Background)
            { Interval = TimeSpan.FromMilliseconds(50) };
        private bool animating, interacting;
        private long? idleSince;

        public Orb(Func<Point?> cursorScreenPosition, Func<long> idleMilliseconds)
        {
            this.cursorScreenPosition = cursorScreenPosition ?? ReadCursorScreenPosition;
            this.idleMilliseconds = idleMilliseconds;
            IsHitTestVisible = false;
            Stretch = Stretch.Uniform;
            Child = scene;
            proximityTimer.Tick += (sender, args) => RefreshOpacity();
            Loaded += (sender, args) =>
            {
                SystemParameters.StaticPropertyChanged += MotionChanged;
                RefreshMotion();
            };
            Unloaded += (sender, args) =>
            {
                SystemParameters.StaticPropertyChanged -= MotionChanged;
                RefreshMotion(false);
            };
            IsVisibleChanged += (sender, args) => RefreshMotion();
        }

        public void SetState(string state)
        {
            scene.SetMode(state == "listening" ? 1 : state == "thinking" ? 2 : state == "speaking" ? 3 : 0);
            RefreshOpacity();
        }

        public void SetInteracting(bool value)
        {
            interacting = value;
            RefreshOpacity();
        }

        public void NoteInteraction()
        {
            idleSince = null;
            RefreshOpacity();
        }

        private void RefreshOpacity()
        {
            if (!IsLoaded || !IsVisible) return;

            double target = 1;
            if (interacting || scene.IsActive || !IsCursorAway())
                idleSince = null;
            else
            {
                long now = idleMilliseconds();
                if (!idleSince.HasValue) idleSince = now;
                if (now - idleSince.Value >= RestAfterMs) target = RestingOpacity;
            }

            bool motion = SystemParameters.ClientAreaAnimation;
            if ((double)GetAnimationBaseValue(OpacityProperty) == target && (motion || Opacity == target)) return;

            double from = Opacity;
            Opacity = target;
            BeginAnimation(OpacityProperty, motion && from != target
                ? new DoubleAnimation(from, target, TimeSpan.FromMilliseconds(160)) { FillBehavior = FillBehavior.Stop }
                : null);
        }

        public Point? CursorScreenPosition { get { return cursorScreenPosition(); } }

        public bool ContainsSphere(Point cursor)
        {
            return IsWithinRadius(cursor, R);
        }

        private bool IsCursorAway()
        {
            Point? cursor = CursorScreenPosition;
            return cursor.HasValue && !IsWithinRadius(cursor.Value, ProximityRadius);
        }

        private bool IsWithinRadius(Point cursor, double radius)
        {
            if (PresentationSource.FromVisual(scene) == null) return false;
            Vector offset = scene.PointFromScreen(cursor) - Center;
            return offset.LengthSquared <= radius * radius;
        }

        private static Point? ReadCursorScreenPosition()
        {
            CursorPoint cursor;
            return GetCursorPos(out cursor) ? new Point(cursor.X, cursor.Y) : (Point?)null;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct CursorPoint { public int X, Y; }

        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out CursorPoint point);

        private void MotionChanged(object sender, PropertyChangedEventArgs args)
        {
            if (string.IsNullOrEmpty(args.PropertyName) || args.PropertyName == "ClientAreaAnimation")
                RefreshMotion();
        }

        private void RefreshMotion(bool loaded = true)
        {
            bool visible = loaded && IsLoaded && IsVisible;
            bool motion = visible && SystemParameters.ClientAreaAnimation;
            // Use the art's rendering callback normally, and sample only while visible in reduced-motion mode.
            proximityTimer.IsEnabled = visible && !motion;
            if (visible) RefreshOpacity();
            else
            {
                idleSince = null;
                BeginAnimation(OpacityProperty, null);
                Opacity = 1;
            }
            if (motion == animating)
            {
                if (!motion && loaded && IsVisible)
                    scene.InvalidateVisual();
                return;
            }

            animating = motion;
            if (motion)
                CompositionTarget.Rendering += RenderFrame;
            else
                CompositionTarget.Rendering -= RenderFrame;
            scene.SetMotion(motion);
        }

        private void RenderFrame(object sender, EventArgs args)
        {
            RefreshOpacity();
            scene.Advance(((RenderingEventArgs)args).RenderingTime);
        }

        private const int W = 848, H = 730, X = 426, Y = 366, R = 233;
        private const double Tau = Math.PI * 2;
        private const int Blue = 0x4c9eff, Cyan = 0x28e2ff, Ice = 0xaff7ff, Lilac = 0xa478ff, Pink = 0xed72ff;
        private static readonly Point Center = new Point(X, Y);
        private static readonly double[] Strength = { .93, 1.14, 1.05, 1.23 };
        private static readonly double[] Rate = { .48, .84, 1.35, 1.08 };
        private static readonly double[] Activity = { .12, .38, 1, .55 };
        private static readonly int[] ModeTint = { 0x1dc8ff, 0x2effe5, 0x7670ff, 0xe370ff };
        // Columns: radii, tilt in radians, tint, initial spark phase.
        private static readonly double[,] Rings =
        {
            { 300, 86, -27 * Math.PI / 180, 0x38fcf0, .12 },
            { 296, 97, 0, 0x81c1fc, 1.8 },
            { 305, 78, 40 * Math.PI / 180, 0x8f97ff, 4.4 }
        };
        private static readonly Point[] Nodes = { new Point(552, 260), new Point(300, 476), new Point(506, 514) };
        private static readonly Point[] RelayControls =
        {
            new Point(449, 206), new Point(295, 308), new Point(328, 554),
            new Point(433, 445), new Point(590, 446), new Point(541, 340)
        };
        private static readonly int[] NodeTint = { Lilac, Cyan, Lilac };
        private static readonly Lazy<Artwork> SharedArt = new Lazy<Artwork>(() => new Artwork());

        private sealed class Scene : FrameworkElement
        {
            private static readonly KeySpline ArrivalEase = Frozen(new KeySpline(.2, .8, .2, 1));
            private readonly DrawingVisual visual = new DrawingVisual();
            private readonly double[] weights = { 1, 0, 0, 0 };
            private readonly ScaleTransform arrivalScale = new ScaleTransform(1, 1, W / 2.0, H / 2.0);
            private readonly TranslateTransform arrivalLift = new TranslateTransform();
            private readonly RotateTransform innerTilt = new RotateTransform(0, X, Y);
            private readonly TranslateTransform innerDrift = new TranslateTransform();
            private readonly Geometry interiorClip = Frozen(new EllipseGeometry(Center, R - 2, R - 2));
            private TimeSpan? last;
            private int mode;
            private bool moving;
            private double time, phase, breath, relay, px, py, arrival = .32;

            public Scene()
            {
                Width = W;
                Height = H;
                ClipToBounds = true;
                visual.Transform = new TransformGroup { Children = { arrivalScale, arrivalLift } };
                AddVisualChild(visual);
            }

            protected override int VisualChildrenCount { get { return 1; } }
            protected override Visual GetVisualChild(int index)
            {
                if (index != 0)
                    throw new ArgumentOutOfRangeException("index");
                return visual;
            }

            protected override void OnRender(DrawingContext context)
            {
                base.OnRender(context);
                Draw();
            }

            public bool IsActive { get { return mode != 0; } }

            public void SetMode(int value)
            {
                if (mode == value)
                    return;
                mode = value;
                if (!moving && IsVisible && IsLoaded)
                    InvalidateVisual();
            }

            public void SetMotion(bool enabled)
            {
                moving = enabled;
                last = null;
                px = py = 0;
                for (int i = 0; i < weights.Length; i++)
                    weights[i] = i == mode ? 1 : 0;
                arrival = enabled ? 0 : .32;
                if (enabled)
                    Draw();
                else if (IsVisible && IsLoaded)
                    InvalidateVisual();
            }

            public void Advance(TimeSpan stamp)
            {
                if (!moving || last == stamp)
                    return;

                double elapsed = last.HasValue ? (stamp - last.Value).TotalSeconds : 0;
                double seconds = Math.Min(.05, elapsed);
                last = stamp;
                arrival = Math.Min(.32, arrival + elapsed);
                time += seconds;
                double blend = 1 - Math.Exp(-seconds * 10), speed = 0, activity = 0;
                for (int i = 0; i < weights.Length; i++)
                {
                    weights[i] += ((i == mode ? 1 : 0) - weights[i]) * blend;
                    speed += weights[i] * Rate[i];
                    activity += weights[i] * Activity[i];
                }
                phase += seconds * speed;
                breath += seconds * (2 + 2 * speed);
                relay = (relay + seconds * (.44 + .90 * activity)) % Nodes.Length;

                // Read the pointer without taking hits or capturing it from the wrapping button.
                Vector offset = Mouse.GetPosition(this) - Center;
                if (Mouse.LeftButton == MouseButtonState.Pressed || offset.LengthSquared > R * R)
                    offset = new Vector();
                double ease = 1 - Math.Exp(-seconds / .135);
                px += (offset.X * 10 / R - px) * ease;
                py += (offset.Y * 10 / R - py) * ease;
                Draw(activity);
            }

            private double Weight(int index) { return moving ? weights[index] : index == mode ? 1 : 0; }

            private void Draw(double activity = 0)
            {
                Artwork art = SharedArt.Value;
                double now = moving ? time : 0;
                double pulse = moving ? 1 + .075 * Math.Sin(breath) + Weight(3) * .07 * Math.Sin(now * 12) : 1;
                Point core = new Point(X + px, Y + py);
                double enter = ArrivalEase.GetSplineProgress(arrival / .32);
                visual.Opacity = enter;
                arrivalScale.ScaleX = arrivalScale.ScaleY = .5 + .5 * enter;
                arrivalLift.Y = (1 - enter) * 12 * W / 136;
                innerTilt.Angle = moving ? (.034 * Math.Sin(phase * 1.35) + px * .0035) * 180 / Math.PI : 0;
                innerDrift.X = .64 * px;
                innerDrift.Y = .64 * py;

                using (DrawingContext c = visual.RenderOpen())
                {
                    c.DrawDrawing(art.Back);
                    c.PushClip(interiorClip);
                    c.PushTransform(innerDrift);
                    c.PushTransform(innerTilt);
                    c.DrawDrawing(art.Inside);
                    for (int i = 1; i < weights.Length; i++)
                        Place(c, art.Trails[i], core, .72 * Weight(i), .95 + .05 * pulse);

                    double power = .20 + .75 * activity;
                    if (moving)
                    {
                        Impulse(c, art.Spark, relay - .62, .58 * activity * activity, .09 + .12 * activity, Lilac);
                        Impulse(c, art.Spark, relay, power, .12 + .16 * activity, Cyan);
                    }
                    double glint = moving ? .91 + .09 * Math.Sin(now * 2.1) : 1;
                    for (int i = 0; i < Nodes.Length; i++)
                    {
                        double distance = (relay - i) * Tau / Nodes.Length;
                        double gain = moving ? power * Gauss(AngleDistance(distance) / .16) : 0;
                        Place(c, art.Satellites[i], Nodes[i], glint, 1.18 + .12 * Math.Sin(now * 2 + i) + .17 * gain);
                    }
                    c.Pop();
                    c.Pop();
                    for (int i = 0; i < weights.Length; i++)
                        Place(c, art.Stars[i], core, Weight(i), pulse * Strength[i]);
                    c.Pop();
                    c.DrawDrawing(art.Face);
                    for (int i = 0; i < Rings.GetLength(0); i++)
                    {
                        double t = (Rings[i, 4] + (moving ? phase : 0) * (.44 - i * .12)) % Tau;
                        Point spark = Orbit(i, t);
                        bool behind = t > Math.PI && (spark - Center).LengthSquared < R * R;
                        Place(c, art.Spark, spark, behind ? .16 : .98, i == 0 ? 1.62 : 1.32);
                    }
                }
            }

            private static void Place(DrawingContext c, Drawing drawing, Point point, double opacity, double zoom)
            {
                if (opacity <= .003)
                    return;
                c.PushOpacity(Clamp(opacity));
                c.PushTransform(new MatrixTransform(zoom, 0, 0, zoom, point.X, point.Y));
                c.DrawDrawing(drawing);
                c.Pop();
                c.Pop();
            }

            private static void Impulse(DrawingContext c, Drawing spark, double head, double power, double length, int tint)
            {
                if (power < .02)
                    return;
                Point point = RelayPoint(head);
                for (int band = 0; band < 3; band++)
                {
                    double span = length * (1 - band * .31);
                    c.DrawGeometry(null, Stroke(band == 2 ? Ice : tint,
                        power * (.35 + band * .23) * (band == 2 ? .80 : .35), band == 0 ? 2 : band == 1 ? 4.8 : 1.15),
                        Trace(6, t => RelayPoint(head - span * t)));
                }
                Place(c, spark, point, power, .74 + power * .55);
            }
        }

        private sealed class Artwork
        {
            public readonly Drawing Back, Inside, Face, Spark;
            public readonly Drawing[] Trails = new Drawing[4], Stars = new Drawing[4], Satellites = new Drawing[3];
            private uint seed = 12091;

            public Artwork()
            {
                Back = Bake(PaintBack);
                Inside = Bake(PaintInside);
                Face = Bake(PaintFace);
                Spark = Flare(7, 6, Ice, 9);
                for (int i = 0; i < Satellites.Length; i++)
                    Satellites[i] = Flare(i == 0 ? 34 : 24, i == 0 ? 28 : 23, NodeTint[i], i == 0 ? 37 : 29);
                for (int i = 0; i < Stars.Length; i++)
                {
                    Stars[i] = Flare(105, 90, ModeTint[i], 86);
                    Trails[i] = Build(c =>
                    {
                        for (int j = 0; j < 3 + i; j++)
                        {
                            double radius = 62 + j * 8;
                            c.PushTransform(Frozen(new RotateTransform(Degrees(-.43 + j * .46))));
                            c.DrawGeometry(null, Stroke(ModeTint[i], .22 - j * .022, 1), Trace(40, t =>
                                new Point(radius * Math.Cos(.7 + j + 2.2 * t), radius * (.62 + j * .044) * Math.Sin(.7 + j + 2.2 * t))));
                            c.Pop();
                        }
                    });
                }
            }

            // Rasterize the expensive static layers once at 3x dock resolution. Animated sprites stay vector.
            private static Drawing Bake(Action<DrawingContext> paint)
            {
                const int width = 136 * 3, height = (width * H + W - 1) / W;
                var visual = new DrawingVisual();
                using (DrawingContext c = visual.RenderOpen())
                {
                    c.PushTransform(new ScaleTransform((double)width / W, (double)height / H));
                    c.DrawDrawing(Build(paint));
                    c.Pop();
                }
                var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(visual);
                return Frozen(new ImageDrawing(Frozen(bitmap), new Rect(0, 0, W, H)));
            }

            private void PaintBack(DrawingContext c)
            {
                Haze(c, 254, 211, 165, 104, 0x0f7bc2, .115, -.65);
                Haze(c, 580, 531, 150, 99, 0x5d34c8, .13, -.64);
                Haze(c, 310, 207, 258, 203, Cyan, .27, -.5);
                Haze(c, 546, 463, 226, 238, Lilac, .39);
                Haze(c, 424, 524, 260, 171, Blue, .32);
                Haze(c, 649, 238, 94, 98, Lilac, .35);
                Point[] lights = { new Point(595, 154), new Point(260, 578), new Point(659, 511), new Point(130, 370), new Point(194, 224) };
                for (int i = 0; i < lights.Length; i++)
                {
                    Point p = lights[i];
                    Haze(c, p.X, p.Y, 17, 17, i == 0 ? Pink : Cyan, .58);
                    Haze(c, p.X, p.Y, 6, 6, i == 0 ? Pink : Cyan, .95);
                    Haze(c, p.X, p.Y, 3, 3, Ice, 1);
                }
                PaintOrbits(c, false);
                c.PushClip(Frozen(new EllipseGeometry(Center, R, R)));
                c.DrawEllipse(Solid(0x0a1637, .62), null, Center, R, R);
                Haze(c, 348, 242, 228, 140, 0x0c589a, .24, -.35);
                Haze(c, 259, 351, 53, 177, 0x106ee5, .25, .18);
                Haze(c, 564, 423, 93, 174, 0x214bba, .23, .42);
                Haze(c, 480, 554, 182, 91, 0x4e40e2, .24, -.21);
                Haze(c, 385, 393, 135, 135, 0x0d3d85, .20);
                Haze(c, X, Y, 236, 230, 0x2367d4, .54);
                Haze(c, 321, 232, 187, 154, 0x62c7fb, .58, -.52);
                Haze(c, 562, 504, 147, 97, 0xc447ff, .52, -.65);
                var wall = new RadialGradientBrush { GradientStops = Stops(Stop(145.0 / R, 0x79a2ff, 0),
                    Stop(189.0 / R, 0x79a2ff, .04), Stop(219.0 / R, 0x79a2ff, .19), Stop(1, 0x79a2ff, .54)) };
                c.DrawEllipse(Frozen(wall), null, Center, R, R);
                c.Pop();
            }

            private void PaintOrbits(DrawingContext c, bool front)
            {
                double start = front ? 0 : Math.PI;
                for (int i = 0; i < Rings.GetLength(0); i++)
                {
                    int tint = (int)Rings[i, 3];
                    Geometry arc = Trace(160, t => Orbit(i, start + t * Math.PI));
                    if (i == 0)
                    {
                        double[] intensity = front ? new[] { .55, .96, 1, .98, .73 } : new[] { .48, .58, .25, .75, .68 };
                        double[] widths = { 37, 22, 13, 7, 3.6, 1.2 }, alpha = { .038, .061, .13, .21, .59, 1 };
                        for (int j = 0; j < widths.Length; j++)
                        {
                            var stops = new GradientStop[5];
                            for (int k = 0; k < stops.Length; k++)
                                stops[k] = Stop(k / 4.0, Mix(tint, Ice, k / 5.0), alpha[j] * intensity[k]);
                            c.DrawGeometry(null, Stroke(Linear(124, 503, 720, 229, stops), widths[j]), arc);
                        }
                        if (front)
                            c.DrawGeometry(null, Stroke(0xf2ffff, .64, .55), Trace(160, t => Orbit(0, .4 + 2.26 * t)));
                    }
                    else
                    {
                        var pen = new Pen(Solid(tint, front ? .86 : .74), .75) { DashCap = PenLineCap.Round,
                            DashStyle = new DashStyle(new[] { .7 / .75, 3.2 / .75 }, 0) };
                        c.DrawGeometry(null, Frozen(pen), arc);
                    }
                    for (int j = 0; j < (i == 0 ? 2200 : 380); j++)
                    {
                        double t = start + Random() * Math.PI, drift = (Random() + Random() + Random() - 1.5) * (i == 0 ? 25 : 7);
                        Point p = Orbit(i, t, drift);
                        double hot = Random(), size = .36 + Math.Pow(hot, 8) * (i == 0 ? .63 : .88);
                        double a = (.24 + .76 * Math.Pow(Random(), 2)) * (front ? 1 : .88) * Gauss(drift / 18);
                        c.DrawEllipse(Solid(hot > .86 ? Ice : tint, a), null, p, size * (hot > .92 ? 1.6 : 1), size);
                        if (hot > .985 && i == 0)
                            Haze(c, p.X, p.Y, 4.4, 3.4, Ice, a * .67);
                    }
                }
            }

            private void PaintInside(DrawingContext c)
            {
                c.PushClip(Frozen(new EllipseGeometry(Center, R - 3, R - 3)));
                double[] angles = { -1.23, -1.18, .66 }, ratios = { .53, .49, .53 }, salts = { .3, 3.4, 5.2 };
                for (int i = 0; i < Nodes.Length; i++)
                {
                    Point node = Nodes[i];
                    int tint = NodeTint[i];
                    double ca = Math.Cos(angles[i]), sa = Math.Sin(angles[i]), ratio = ratios[i], salt = salts[i];
                    Vector d = node - Center;
                    double major = d.X * ca + d.Y * sa, minor = (-d.X * sa + d.Y * ca) / ratio;
                    double radius = Math.Sqrt(major * major + minor * minor), phase = Math.Atan2(minor, major);
                    Func<double, double, Point> strand = (t, shift) =>
                    {
                        double twist = Math.Pow(Math.Sin(t / 2), 2);
                        double u = radius * Math.Cos(t + phase) + twist * (5 * Math.Sin(t * 3 + salt) + shift * .20);
                        double v = radius * ratio * Math.Sin(t + phase) + (5 + shift * .35) * (Math.Sin(t * 2 + salt) - Math.Sin(salt))
                            + shift * twist * .64 + shift * .38 * Math.Sin(4 * t + salt);
                        return new Point(X + u * ca - v * sa, Y + u * sa + v * ca);
                    };
                    Haze(c, X + d.X * .64, Y + d.Y * .64, 142, 41, tint, .13, angles[i]);
                    for (int j = -17; j <= 17; j++)
                        c.DrawGeometry(null, Stroke(tint, .085 + .14 * Gauss(j / 8.0), .35 + Random() * .24),
                            Trace(150, t => strand(t * Tau, j * 2.65)));
                    Geometry line = Trace(150, t => strand(t * Tau, 0));
                    double[] widths = { 14, 7, 3.4, 1.2, .42 }, alpha = { .038, .085, .15, .65, .84 };
                    for (int j = 0; j < widths.Length; j++)
                    {
                        double a = alpha[j];
                        c.DrawGeometry(null, Stroke(Linear(X - d.X, Y - d.Y, node.X, node.Y,
                            Stop(0, tint, .21 * a), Stop(.54, tint, .54 * a), Stop(.83, tint, a), Stop(1, Ice, a)), widths[j]), line);
                    }
                    for (int j = 0; j < 245; j++)
                    {
                        double t = Random() * Tau, shift = (Random() + Random() - 1) * 43, dust = Random();
                        double size = .21 + Math.Pow(dust, 6) * .68;
                        c.DrawEllipse(Solid(dust > .89 ? Ice : tint, (.08 + .48 * Math.Pow(dust, 4)) * (.55 + .45 * Math.Pow(Math.Cos(t / 2), 2))),
                            null, strand(t, shift), size, size);
                    }
                }
                for (int i = 0; i < 270; i++)
                {
                    double t = Random() * Tau, r = (R - 13) * Math.Sqrt(Random()), hot = Random();
                    c.DrawRectangle(Solid(i % 3 == 0 ? Lilac : Blue, .045 + Math.Pow(hot, 4) * .30), null,
                        new Rect(X + r * Math.Cos(t), Y + r * Math.Sin(t), .26 + Math.Pow(hot, 6), .28 + Math.Pow(hot, 4)));
                }
                for (int i = 0; i < 2; i++)
                    for (int j = -12; j <= 12; j++)
                    {
                        c.PushTransform(Frozen(new RotateTransform(Degrees((i == 0 ? -.31 : .69) + j * .005), X, Y)));
                        c.DrawEllipse(null, Stroke(i == 0 ? Lilac : Cyan, j == 0 ? .86 : .13, j == 0 ? 1.15 : .55), Center, 208 + j * .55, 103 + j * 1.1);
                        c.Pop();
                    }
                var relay = new StreamGeometry();
                using (StreamGeometryContext g = relay.Open())
                {
                    g.BeginFigure(Nodes[0], false, false);
                    for (int i = 0; i < Nodes.Length; i++)
                        g.BezierTo(RelayControls[i * 2], RelayControls[i * 2 + 1], Nodes[(i + 1) % Nodes.Length], true, true);
                }
                c.DrawGeometry(null, Stroke(Blue, .075, 3), Frozen(relay));
                c.DrawGeometry(null, Stroke(Ice, .12, .65), relay);
                c.Pop();
            }

            private void PaintFace(DrawingContext c)
            {
                const int size = 518;
                c.DrawImage(GlassRim(size), new Rect(X - size / 2, Y - size / 2, size, size));
                c.PushClip(Frozen(new EllipseGeometry(Center, R, R)));
                Reflect(c, "M213 376 C207 306 245 240 301 206 C357 171 415 173 471 193 C408 186 367 202 322 237 C267 278 240 314 213 376 Z",
                    Linear(228, 237, 351, 329, Stop(0, Ice, .07), Stop(.23, Ice, .42), Stop(.46, Cyan, .24), Stop(.68, Blue, .12), Stop(1, Blue, 0)));
                Reflect(c, "M216 360 C224 301 251 257 298 221 C334 193 391 172 460 190 C395 187 347 207 309 236 C258 273 232 315 216 360 Z",
                    Linear(250, 229, 342, 296, Stop(0, Cyan, .03), Stop(.24, Ice, .40), Stop(.53, Ice, .25), Stop(.8, Cyan, .04), Stop(1, Cyan, 0)));
                Reflect(c, "M223 349 C243 302 277 262 326 236 C385 203 444 196 489 211 C418 208 364 235 321 265 C278 295 255 322 231 372 C227 367 225 357 223 349 Z",
                    Linear(249, 217, 386, 336, Stop(0, Cyan, .06), Stop(.30, Ice, .45), Stop(.50, Blue, .15), Stop(.81, Blue, .035), Stop(1, Cyan, 0)));
                Reflect(c, "M218 355 C235 294 271 251 324 223 C371 198 411 192 451 199 C404 196 369 207 325 229 C270 258 238 301 218 355 Z",
                    Linear(221, 280, 433, 213, Stop(0, Ice, 0), Stop(.28, Ice, .34), Stop(.51, Ice, .36), Stop(.81, Cyan, .08), Stop(1, Ice, 0)));
                Reflect(c, "M233 359 C251 310 289 274 337 251 C364 239 399 229 427 229 C383 242 361 252 334 269 C283 298 256 329 233 359 Z",
                    Linear(236, 323, 394, 225, Stop(0, Blue, 0), Stop(.24, Ice, .24), Stop(.52, Cyan, .16), Stop(1, Blue, 0)));
                Reflect(c, "M291 550 C356 582 430 591 504 566 C560 548 601 520 629 478 C604 528 556 565 503 584 C434 608 350 593 291 550 Z",
                    Linear(382, 584, 621, 506, Stop(0, Blue, 0), Stop(.24, Lilac, .23), Stop(.55, Ice, .15), Stop(.83, Pink, .41), Stop(1, Pink, 0)));
                Reflect(c, "M544 559 C596 525 626 481 640 436 C652 399 650 371 651 355 C664 427 634 507 564 558 Z",
                    Linear(557, 547, 646, 403, Stop(0, Lilac, 0), Stop(.24, Pink, .35), Stop(.48, Pink, .38), Stop(.79, Lilac, .1), Stop(1, Blue, 0)));
                Reflect(c, "M207 395 C201 289 283 159 376 162 C436 162 481 217 493 281 C425 254 276 316 207 395Z",
                    Linear(276, 165, 406, 339, Stop(0, Ice, .13), Stop(.24, Ice, .5), Stop(.45, Ice, .22), Stop(1, Blue, 0)));
                Reflect(c, "M312 513 Q564 575 628 392 C616 520 520 634 312 513Z",
                    Linear(469, 459, 542, 575, Stop(0, Pink, 0), Stop(.56, Pink, .23), Stop(.92, Ice, .37), Stop(1, Lilac, .1)));
                Haze(c, 310, 222, 97, 65, Ice, .54, -.54);
                Haze(c, 310, 222, 42, 17, Ice, .55, -.60);
                Haze(c, 310, 222, 24, 7, 0xedffff, .82, -.58);
                Haze(c, 311, 221.5, 11, 2.8, 0xffffff, 1, -.58);
                Haze(c, 625, 488, 27, 8, Pink, .43, -.96);
                c.Pop();
                PaintOrbits(c, true);
            }

            private static BitmapSource GlassRim(int size)
            {
                var pixels = new byte[size * size * 4];
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        double dx = x + .5 - size / 2.0, dy = y + .5 - size / 2.0;
                        double d = R - Math.Sqrt(dx * dx + dy * dy);
                        if (d < -23 || d > 57)
                            continue;
                        double a = Math.Atan2(dy, dx), top = Gauss(AngleDistance(a + 2.35) / .81);
                        double bottom = Gauss(AngleDistance(a - 1.69) / .65), rose = Gauss(AngleDistance(a - .66) / .51);
                        double right = Gauss(AngleDistance(a + .03) / .58), wave = Math.Sin(17 * a + .8 * Math.Cos(7 * a));
                        double rim = Gauss((d - .7) / 1.58), inner = Gauss((d - 4.3 - wave * .6) / 3.6);
                        double echo = Gauss((d - 10.4 - 2 * Math.Sin(a * 6)) / 1.45), roll = d >= 0 ? Math.Exp(-d / 18) : 0;
                        double halo = Gauss((d + 2.5) / 10), power = .25 + top * .48 + bottom * .39 + rose * .46 + right * .15;
                        double energy = power * (rim * 1.4 + inner * .58 + halo * .23 + roll * .23 + echo * .29)
                            * (.79 + .11 * wave + .1 * Math.Cos(29 * a - 1.1));
                        double gleam = rim * (.24 + .21 * top + .14 * bottom + .12 * rose);
                        int index = (y * size + x) * 4;
                        pixels[index] = (byte)Math.Round(241 + 13 * gleam);
                        pixels[index + 1] = (byte)Math.Round(Math.Min(255, 101 + 143 * top + 32 * bottom + 24 * rose + 28 * right + 62 * gleam));
                        pixels[index + 2] = (byte)Math.Round(Math.Min(255, 51 + 12 * top + 43 * bottom + 152 * rose + 46 * right + 136 * gleam));
                        pixels[index + 3] = (byte)Math.Round(255 * Clamp(energy));
                    }
                return Frozen(BitmapSource.Create(size, size, 96, 96, PixelFormats.Bgra32, null, pixels, size * 4));
            }

            private static Drawing Flare(double xLen, double yLen, int tint, double corona)
            {
                return Build(c =>
                {
                    Haze(c, 0, 0, corona, corona, tint, .47);
                    Haze(c, 0, 0, corona * .48, corona * .48, tint, .72);
                    Haze(c, 0, 0, corona * .18, corona * .18, Ice, .88);
                    bool star = xLen > 40;
                    if (star)
                    {
                        Haze(c, 0, 0, 56, 56, Ice, .58);
                        Haze(c, 0, 0, 31, 31, Ice, 1);
                        Haze(c, 0, 0, 19, 19, 0xffffff, 1);
                        Haze(c, 0, 0, 105, 6, Ice, .69);
                        Haze(c, 0, 0, 5, 90, Ice, .69);
                        Haze(c, 0, 0, 66, 5, Ice, .58, -.785);
                        Haze(c, 0, 0, 66, 5, Ice, .58, .785);
                        Haze(c, 0, 0, xLen * .68, 3.7, tint, .42);
                        Haze(c, 0, 0, 3.4, yLen * .62, tint, .36);
                    }
                    for (int i = 0; i < 8; i++)
                    {
                        bool main = i % 2 == 0;
                        double len = main ? (i % 4 == 0 ? xLen : yLen) : xLen * .55;
                        double width = star ? (main ? 11 : 6) : (main ? 2 : 1), a = main ? .97 : .77;
                        var ray = new StreamGeometry();
                        using (StreamGeometryContext g = ray.Open())
                        {
                            g.BeginFigure(new Point(0, -width), true, true);
                            g.QuadraticBezierTo(new Point(len * .18, -.35), new Point(len, 0), true, true);
                            g.QuadraticBezierTo(new Point(len * .18, .35), new Point(0, width), true, true);
                        }
                        c.PushTransform(Frozen(new RotateTransform(i * 45)));
                        c.DrawGeometry(Linear(0, 0, len, 0, Stop(0, 0xffffff, a), Stop(.10, Ice, .86 * a),
                            Stop(.37, tint, .53 * a), Stop(.76, tint, .19 * a), Stop(1, tint, 0)), null, Frozen(ray));
                        c.Pop();
                    }
                    Haze(c, 0, 0, corona * .075, corona * .075, 0xffffff, 1);
                    Haze(c, 0, 0, 2.2, 2.2, 0xffffff, 1);
                });
            }

            private double Random()
            {
                seed = unchecked(seed * 1664525u + 1013904223u);
                return seed / 4294967296.0;
            }
        }

        private static Point Orbit(int ring, double t, double offset = 0)
        {
            double a = Rings[ring, 2], u = (Rings[ring, 0] + offset) * Math.Cos(t), v = (Rings[ring, 1] + offset) * Math.Sin(t);
            double x = u * Math.Cos(a) - v * Math.Sin(a), y = u * Math.Sin(a) + v * Math.Cos(a);
            return new Point(X + x, Y + y + (ring == 0 ? Math.Sign(v) * 4.45 * Gauss(x / 113) : 0));
        }

        private static Point RelayPoint(double position)
        {
            int leg = (int)Math.Floor(position), i = (leg + Nodes.Length) % Nodes.Length;
            double t = position - leg, u = 1 - t;
            Vector result = (Vector)Nodes[i] * (u * u * u) + (Vector)RelayControls[i * 2] * (3 * u * u * t)
                + (Vector)RelayControls[i * 2 + 1] * (3 * u * t * t) + (Vector)Nodes[(i + 1) % Nodes.Length] * (t * t * t);
            return (Point)result;
        }

        private static Geometry Trace(int steps, Func<double, Point> sample)
        {
            var path = new StreamGeometry();
            using (StreamGeometryContext g = path.Open())
            {
                g.BeginFigure(sample(0), false, false);
                for (int i = 1; i <= steps; i++)
                    g.LineTo(sample((double)i / steps), true, true);
            }
            return Frozen(path);
        }

        private static Drawing Build(Action<DrawingContext> draw)
        {
            var group = new DrawingGroup();
            using (DrawingContext c = group.Open())
                draw(c);
            return Frozen(group);
        }

        private static void Reflect(DrawingContext c, string outline, Brush brush)
        {
            c.DrawGeometry(brush, null, Frozen(Geometry.Parse(outline)));
        }

        private static void Haze(DrawingContext c, double x, double y, double rx, double ry, int rgb, double alpha, double angle = 0)
        {
            var brush = new RadialGradientBrush { GradientStops = Stops(Stop(0, rgb, alpha),
                Stop(.24, rgb, alpha * .72), Stop(.60, rgb, alpha * .23), Stop(1, rgb, 0)) };
            c.PushTransform(Frozen(new RotateTransform(Degrees(angle), x, y)));
            c.DrawEllipse(Frozen(brush), null, new Point(x, y), rx, ry);
            c.Pop();
        }

        private static Pen Stroke(int rgb, double alpha, double width) { return Stroke(Solid(rgb, alpha), width); }
        private static Pen Stroke(Brush brush, double width)
        {
            return Frozen(new Pen(brush, width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round });
        }

        private static Brush Linear(double x1, double y1, double x2, double y2, params GradientStop[] stops)
        {
            return Frozen(new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute, StartPoint = new Point(x1, y1),
                EndPoint = new Point(x2, y2), GradientStops = Stops(stops) });
        }

        private static GradientStopCollection Stops(params GradientStop[] stops) { return new GradientStopCollection(stops); }
        private static GradientStop Stop(double at, int rgb, double alpha) { return new GradientStop(Tint(rgb, alpha), at); }
        private static SolidColorBrush Solid(int rgb, double alpha) { return Frozen(new SolidColorBrush(Tint(rgb, alpha))); }
        private static Color Tint(int rgb, double alpha)
        {
            return Color.FromArgb((byte)Math.Round(255 * Clamp(alpha)), (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        }

        private static int Mix(int a, int b, double t)
        {
            return (MixChannel(a >> 16, b >> 16, t) << 16) | (MixChannel(a >> 8, b >> 8, t) << 8) | MixChannel(a, b, t);
        }

        private static int MixChannel(int a, int b, double t) { return (int)Math.Round((a & 255) * (1 - t) + (b & 255) * t); }
        private static double Degrees(double radians) { return radians * 180 / Math.PI; }
        private static double AngleDistance(double a) { return Math.Atan2(Math.Sin(a), Math.Cos(a)); }
        private static double Gauss(double x) { return Math.Exp(-x * x); }
        private static double Clamp(double x) { return Math.Min(1, Math.Max(0, x)); }
        private static T Frozen<T>(T value) where T : Freezable { value.Freeze(); return value; }
    }
}
