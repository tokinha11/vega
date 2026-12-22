using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Vega
{
    internal sealed class Orb : Viewbox
    {
        private static readonly Point ShellCenter = new Point(220, 179);
        private static readonly Artwork Art = new Artwork();

        private readonly ScaleTransform bodyScale = new ScaleTransform(1, 1, 220, 191);
        private readonly RotateTransform bodyRotation = new RotateTransform(0, 220, 191);
        private readonly TranslateTransform bodyLift = new TranslateTransform();
        private readonly ScaleTransform haloScale = new ScaleTransform(1, 1, 220, 179);
        private readonly DrawingLayer halo;
        private string state = "idle";

        public Orb()
        {
            IsHitTestVisible = false;
            Stretch = Stretch.Uniform;

            var body = new Grid();
            body.RenderTransform = new TransformGroup
            {
                Children = new TransformCollection { bodyScale, bodyRotation, bodyLift }
            };
            body.Children.Add(new DrawingLayer(Art.Volume));
            halo = new DrawingLayer(Art.Halo) { RenderTransform = haloScale };
            body.Children.Add(halo);
            body.Children.Add(new DrawingLayer(Art.Shell));

            var scene = new Grid { Width = 440, Height = 382 };
            scene.Children.Add(new DrawingLayer(Art.Ambience));
            scene.Children.Add(body);
            Child = scene;

            Loaded += OnLoaded;
            Unloaded += OnUnloaded;
            IsVisibleChanged += (sender, args) => ApplyState();
            ApplyState();
        }

        public void SetState(string state)
        {
            switch (state)
            {
                case "idle":
                case "listening":
                case "thinking":
                case "speaking":
                case "ready":
                    break;
                default:
                    state = "idle";
                    break;
            }
            if (this.state == state)
                return;

            this.state = state;
            ApplyState();
        }

        private void OnLoaded(object sender, RoutedEventArgs args)
        {
            SystemParameters.StaticPropertyChanged += OnSystemParameterChanged;
            ApplyState();
        }

        private void OnUnloaded(object sender, RoutedEventArgs args)
        {
            SystemParameters.StaticPropertyChanged -= OnSystemParameterChanged;
            ApplyState(false);
        }

        private void OnSystemParameterChanged(object sender, PropertyChangedEventArgs args)
        {
            if (string.IsNullOrEmpty(args.PropertyName) || args.PropertyName == "ClientAreaAnimation")
                ApplyState();
        }

        private void ApplyState(bool allowMotion = true)
        {
            bool motion = allowMotion && IsLoaded && IsVisible && SystemParameters.ClientAreaAnimation;
            bool thinking = state == "thinking";
            Reset(bodyLift, TranslateTransform.YProperty, 0);
            Reset(bodyRotation, RotateTransform.AngleProperty, 0);
            Reset(bodyScale, ScaleTransform.ScaleXProperty, 1);
            Reset(bodyScale, ScaleTransform.ScaleYProperty, 1);
            Reset(haloScale, ScaleTransform.ScaleXProperty, thinking ? .91 : 1);
            Reset(haloScale, ScaleTransform.ScaleYProperty, thinking ? .91 : 1);
            Reset(halo, OpacityProperty, thinking ? .95 : .58);

            if (!motion)
                return;

            switch (state)
            {
                case "idle":
                    Hover();
                    Pulse(5.2, true, EasingMode.EaseInOut, 0, 1, .58, .5, 1.055, .88, 1, 1, .58);
                    break;
                case "listening":
                    MoveBody(1.25, .45, 1.045, -4);
                    Pulse(1.25, false, EasingMode.EaseOut, 0, 1.14, .25, 1, .91, .95);
                    break;
                case "thinking":
                    MoveBody(.9, .55, .95, 9);
                    break;
                case "speaking":
                    Hover();
                    Pulse(1.1, true, EasingMode.EaseInOut,
                        0, 1, .58, .18, 1.095, 1, .42, .99, .65, .64, 1.055, .9, 1, 1, .58);
                    break;
            }
        }

        private static void Reset(IAnimatable target, DependencyProperty property, double value)
        {
            target.BeginAnimation(property, null);
            ((DependencyObject)target).SetValue(property, value);
        }

        private void Hover()
        {
            Animate(bodyLift, TranslateTransform.YProperty, Motion(4.6, .5, -7, 0));
            Animate(bodyRotation, RotateTransform.AngleProperty, Motion(4.6, .5, 3, 0));
        }

        private void MoveBody(double seconds, double peakAt, double scale, double angle)
        {
            var zoom = Motion(seconds, peakAt, scale, 1);
            Animate(bodyScale, ScaleTransform.ScaleXProperty, zoom);
            Animate(bodyScale, ScaleTransform.ScaleYProperty, zoom);
            Animate(bodyRotation, RotateTransform.AngleProperty, Motion(seconds, peakAt, angle, 0));
        }

        private static DoubleAnimationUsingKeyFrames Motion(double seconds, double peakAt, double peak, double rest)
        {
            var animation = Timeline(seconds, false);
            var easing = new SineEase { EasingMode = EasingMode.EaseInOut };
            AddFrame(animation, easing, 0, rest);
            AddFrame(animation, easing, peakAt, peak);
            AddFrame(animation, easing, 1, rest);
            return animation;
        }

        // Each pulse frame is a time fraction, scale, and opacity.
        private void Pulse(double seconds, bool repeat, EasingMode mode, params double[] frames)
        {
            var scale = Timeline(seconds, repeat);
            var opacity = Timeline(seconds, repeat);
            var easing = new SineEase { EasingMode = mode };
            for (int i = 0; i < frames.Length; i += 3)
            {
                AddFrame(scale, easing, frames[i], frames[i + 1]);
                AddFrame(opacity, easing, frames[i], frames[i + 2]);
            }
            Animate(haloScale, ScaleTransform.ScaleXProperty, scale);
            Animate(haloScale, ScaleTransform.ScaleYProperty, scale);
            Animate(halo, OpacityProperty, opacity);
        }

        private static DoubleAnimationUsingKeyFrames Timeline(double seconds, bool repeat)
        {
            return new DoubleAnimationUsingKeyFrames
            {
                Duration = new Duration(TimeSpan.FromSeconds(seconds)),
                RepeatBehavior = repeat ? RepeatBehavior.Forever : new RepeatBehavior(1),
                FillBehavior = FillBehavior.Stop
            };
        }

        private static void AddFrame(DoubleAnimationUsingKeyFrames animation, IEasingFunction easing, double at, double value)
        {
            animation.KeyFrames.Add(new EasingDoubleKeyFrame(value, KeyTime.FromPercent(at), easing));
        }

        private static void Animate(IAnimatable target, DependencyProperty property, AnimationTimeline animation)
        {
            target.BeginAnimation(property, animation, HandoffBehavior.SnapshotAndReplace);
        }

        private sealed class DrawingLayer : FrameworkElement
        {
            private readonly Drawing drawing;

            public DrawingLayer(Drawing drawing)
            {
                this.drawing = drawing;
            }

            protected override void OnRender(DrawingContext context)
            {
                context.DrawDrawing(drawing);
            }
        }

        private sealed class Artwork
        {
            public readonly DrawingGroup Ambience;
            public readonly DrawingGroup Volume;
            public readonly DrawingGroup Halo;
            public readonly DrawingGroup Shell;

            private uint seed = 49;

            public Artwork()
            {
                Ambience = new DrawingGroup();
                using (var context = Ambience.Open())
                {
                    var floor = new Point(220, 361);
                    context.DrawEllipse(Radial(floor, 165, 34,
                        Stop(0, 0x5cbaff, .23), Stop(.65, 0x5863d5, .10), Stop(1, 0x5863d5, 0)),
                        null, floor, 165, 34);
                    var aura = new Point(220, 184);
                    context.DrawEllipse(Radial(aura, 209, 181,
                        Stop(0, 0x6c89ff, .18), Stop(.48, 0x529bfe, .22), Stop(.73, 0x6067f9, .09), Stop(1, 0x6151ff, 0)),
                        null, aura, 209, 181);
                }
                Ambience.Freeze();

                Volume = new DrawingGroup();
                using (var context = Volume.Open())
                    context.DrawEllipse(Radial(new Point(184.38, 220.1), 200.02, 200.02,
                        Stop(0, 0x2e94bf, .33), Stop(.46, 0x111c45, .56), Stop(.77, 0x22245c, .26), Stop(1, 0xa162ff, .40)),
                        null, ShellCenter, 137, 137);
                Volume.Freeze();

                Halo = new DrawingGroup();
                using (var context = Halo.Open())
                    context.DrawEllipse(Radial(ShellCenter, 148, 148,
                        Stop(.87, 0x8eafff, 0), Stop(.97, 0x9bc0ff, .26), Stop(1, 0x9bc0ff, 0)),
                        null, ShellCenter, 148, 148);
                Halo.Freeze();

                Shell = new DrawingGroup();
                using (var context = Shell.Open())
                {
                    var blue = new Point(146, 222);
                    context.DrawEllipse(Radial(blue, 94, 88,
                        Stop(0, 0x88ffff, .8), Stop(.18, 0x55e8ff, .39), Stop(1, 0x3687ff, 0)),
                        null, blue, 94, 88);
                    var violet = new Point(308, 133);
                    context.DrawEllipse(Radial(violet, 79, 96,
                        Stop(0, 0xca9dff, .7), Stop(.28, 0xa86eff, .31), Stop(1, 0x8464ff, 0)),
                        null, violet, 79, 96);
                    DrawFilaments(context);
                    DrawDust(context);
                }
                Shell.Freeze();
            }

            private void DrawFilaments(DrawingContext context)
            {
                var gradient = new LinearGradientBrush
                {
                    MappingMode = BrushMappingMode.Absolute,
                    StartPoint = new Point(83, 284),
                    EndPoint = new Point(346, 90),
                    GradientStops = new GradientStopCollection
                    {
                        Stop(0, 0x65aaff, 1), Stop(.25, 0x91fbff, 1), Stop(.47, 0x77d2ff, 1),
                        Stop(.68, 0x8c91ff, 1), Stop(.88, 0xdab0ff, 1), Stop(1, 0x7d79ff, 1)
                    }
                };
                gradient.Freeze();
                Brush glowBrush = gradient.Clone();
                glowBrush.Opacity = .13;
                Pen glow = Stroke(glowBrush, 3.4);
                Pen sparkle = Stroke(new SolidColorBrush(Tint(0xc4f7ff, .56)), 1.2);
                // WPF expresses dash lengths in units of pen thickness.
                sparkle.DashStyle = new DashStyle(new[] { 1 / 1.2, 8 / 1.2, 12 / 1.2, 35 / 1.2 }, 0);
                var layers = new[] { new DrawingGroup(), new DrawingGroup(), new DrawingGroup() };
                var points = new List<Point>(75);
                for (int strand = 0; strand < 100; strand++)
                {
                    double angle = strand * 2.399963;
                    double radius = .72 + .35 * Math.Pow(Random(), .43);
                    double start = .12 + Random() * .85;
                    double end = 2.25 + Random() * .75;
                    int lastLayer = -1;
                    points.Clear();
                    for (int sample = 0; sample <= 74; sample++)
                    {
                        double t = start + (end - start) * sample / 74;
                        double phi = angle + 2.3 * t + .31 * Math.Sin(3 * t + angle) + .11 * Math.Sin(8 * t + angle * 2);
                        double r = radius * (1 + .044 * Math.Sin(7 * t + angle));
                        double ring = r * Math.Sin(t);
                        double depth;
                        Point point = Project(ring * Math.Cos(phi), r * Math.Cos(t), ring * Math.Sin(phi), out depth);
                        int layer = depth < -.19 ? 0 : depth < .24 ? 1 : 2;
                        if (lastLayer >= 0 && layer != lastLayer)
                        {
                            AddFilament(layers[lastLayer], points, strand, lastLayer, gradient, glow, sparkle);
                            Point previous = points[points.Count - 1];
                            points.Clear();
                            points.Add(previous);
                        }
                        points.Add(point);
                        lastLayer = layer;
                    }
                    AddFilament(layers[lastLayer], points, strand, lastLayer, gradient, glow, sparkle);
                }
                foreach (DrawingGroup layer in layers)
                    context.DrawDrawing(layer);
            }

            private void AddFilament(DrawingGroup group, List<Point> points, int strand, int layer,
                Brush gradient, Pen glow, Pen sparkle)
            {
                if (points.Count < 2)
                    return;

                var line = new StreamGeometry();
                using (StreamGeometryContext context = line.Open())
                {
                    context.BeginFigure(points[0], false, false);
                    for (int i = 1; i < points.Count; i++)
                        context.LineTo(points[i], true, true);
                }
                bool bright = strand % 9 == 0 && layer == 2;
                if (bright)
                    group.Children.Add(new GeometryDrawing(null, glow, line));

                double width = bright ? 1.05 : .38 + Random() * .4;
                Brush strandBrush = gradient.Clone();
                strandBrush.Opacity = (layer == 0 ? .15 : layer == 1 ? .31 : .62) * (.56 + .44 * Random());
                group.Children.Add(new GeometryDrawing(null, Stroke(strandBrush, width), line));
                if (bright)
                    group.Children.Add(new GeometryDrawing(null, sparkle, line));
            }

            private void DrawDust(DrawingContext context)
            {
                for (int particle = 0; particle < 246; particle++)
                {
                    double theta = Random() * Math.PI * 2;
                    double y = 2 * Random() - 1;
                    double spread = particle < 180 ? .77 + Random() * .32 : 1.08 + Random() * .56;
                    double ring = Math.Sqrt(1 - y * y) * spread;
                    double depth;
                    Point point = Project(ring * Math.Cos(theta), y * spread, ring * Math.Sin(theta), out depth);
                    if (point.Y < 10 || point.Y > 350 || point.X < 18 || point.X > 422)
                        continue;

                    bool spark = particle % 19 == 0;
                    int color = point.X < 218 ? 0xa5f8ff : 0xcbb5ff;
                    if (spark)
                        context.DrawEllipse(new SolidColorBrush(Tint(color, .12)), null, point, 4.1, 4.1);

                    double size = spark ? 1.35 : .35 + Random() * .73;
                    double opacity = spark ? .93 : (depth > 0 ? .8 : .45) * (.38 + Random() * .62);
                    context.DrawEllipse(new SolidColorBrush(Tint(color, opacity)), null, point, size, size);
                }
            }

            private static Point Project(double x, double y, double z, out double depth)
            {
                double tilt = y * .955 + z * .296;
                depth = z * .955 - y * .296;
                double scale = 136 / (1.12 - depth * .21);
                return new Point(ShellCenter.X + (x * .88 + tilt * .475) * scale,
                    ShellCenter.Y + (tilt * .88 - x * .475) * scale);
            }

            private double Random()
            {
                seed = unchecked(seed * 1664525u + 1013904223u);
                return seed / 4294967296.0;
            }

            private static Pen Stroke(Brush brush, double width)
            {
                return new Pen(brush, width)
                {
                    StartLineCap = PenLineCap.Round,
                    EndLineCap = PenLineCap.Round,
                    DashCap = PenLineCap.Round,
                    LineJoin = PenLineJoin.Round
                };
            }

            private static RadialGradientBrush Radial(Point center, double rx, double ry, params GradientStop[] stops)
            {
                return new RadialGradientBrush(new GradientStopCollection(stops))
                {
                    MappingMode = BrushMappingMode.Absolute,
                    Center = center,
                    GradientOrigin = center,
                    RadiusX = rx,
                    RadiusY = ry
                };
            }

            private static GradientStop Stop(double offset, int color, double opacity)
            {
                return new GradientStop(Tint(color, opacity), offset);
            }

            private static Color Tint(int rgb, double opacity)
            {
                return Color.FromArgb((byte)Math.Round(opacity * 255), (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
            }
        }
    }
}
