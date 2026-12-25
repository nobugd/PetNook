using System;
using System.Windows;
using System.Windows.Media;

namespace PetNook.UI
{
    /// <summary>内置角色渲染器契约：每个角色负责在 330×330 设计舞台（脚底中心为原点）上绘制自身。</summary>
    public interface IPetCharacterRenderer
    {
        void Draw(DrawingContext dc, PetPose pose);
        void GetHitBounds(PetPose pose, out double left, out double top, out double right, out double bottom);
    }

    /// <summary>角色共用的高频冻结画笔、特效粒子、弯曲手臂/触手与阴影绘制工具。</summary>
    public static class ArtHelper
    {
        private static readonly Brush ShadowOuter = Theme.Alpha(Color.FromRgb(0x26, 0x2E, 0x28), 16);
        private static readonly Brush ShadowInner = Theme.Alpha(Color.FromRgb(0x26, 0x2E, 0x28), 28);
        private static readonly Brush HeartBrush = Theme.B(0xF0, 0x7A, 0x72);
        private static readonly Brush HeartPinkBrush = Theme.B(0xF7, 0x9A, 0x93);
        private static readonly Brush HeartShine = Theme.Alpha(Color.FromRgb(0xFF, 0xFF, 0xFF), 155);
        private static readonly Pen ZPen = MakePen(Theme.B(0x4F, 0x7C, 0x82), 3.0);
        private static readonly Pen SwipePen = MakePen(Theme.Alpha(Color.FromRgb(0xFF, 0xA8, 0x5C), 210), 3.2);
        private static readonly Pen SwipePenSoft = MakePen(Theme.Alpha(Color.FromRgb(0xFF, 0xE6, 0xB8), 180), 2.0);
        private static readonly Brush StarBrush = Theme.B(0xFF, 0xD2, 0x5A);
        private static readonly Pen StarPen = MakePen(Theme.B(0x26, 0x1C, 0x16), 2.0);
        private static readonly Geometry HeartGeom = ParseGeom("M 12,20.2 C 10.5,19 3.8,14.6 3.8,9.3 C 3.8,6.4 6,4.4 8.7,4.4 C 10.4,4.4 11.4,5.3 12,6.4 C 12.6,5.3 13.6,4.4 15.3,4.4 C 18,4.4 20.2,6.4 20.2,9.3 C 20.2,14.6 13.5,19 12,20.2 Z");
        private static readonly Geometry ZGeom = ParseGeom("M 0,-11 L 11,-11 L 0,0 L 11,0");
        private static readonly Geometry StarGeom = ParseGeom("M 0,-10 L 2.8,-3 L 10,-2.5 L 4.5,2.2 L 6.2,9.5 L 0,5.5 L -6.2,9.5 L -4.5,2.2 L -10,-2.5 L -2.8,-3 Z");

        public static Pen MakePen(Brush brush, double thickness)
        {
            Pen pen = new Pen(brush, thickness);
            pen.LineJoin = PenLineJoin.Round;
            pen.StartLineCap = PenLineCap.Round;
            pen.EndLineCap = PenLineCap.Round;
            pen.Freeze();
            return pen;
        }

        public static LinearGradientBrush MakeVerticalGradient(Color top, Color bottom, double yTop, double yBottom)
        {
            LinearGradientBrush brush = new LinearGradientBrush();
            brush.MappingMode = BrushMappingMode.Absolute;
            brush.StartPoint = new Point(0, yTop);
            brush.EndPoint = new Point(0, yBottom);
            brush.GradientStops.Add(new GradientStop(top, 0.0));
            brush.GradientStops.Add(new GradientStop(bottom, 1.0));
            brush.Freeze();
            return brush;
        }

        public static Geometry ParseGeom(string data)
        {
            Geometry g = Geometry.Parse(data);
            if (g.CanFreeze)
            {
                g.Freeze();
            }
            return g;
        }

        public static double Lerp(double a, double b, double t)
        {
            return a + (b - a) * t;
        }

        public static double Clamp(double value, double min, double max)
        {
            return value < min ? min : (value > max ? max : value);
        }

        public static void DrawGroundShadow(DrawingContext dc, double air, double widthScale, double opacity)
        {
            if (opacity <= 0.02)
            {
                return;
            }
            double rx = (62.0 * widthScale) - air * 0.72;
            if (rx < 24.0) rx = 24.0;
            double ry = 10.0 - air * 0.10;
            if (ry < 4.5) ry = 4.5;
            if (opacity < 0.99)
            {
                dc.PushOpacity(opacity);
            }
            dc.DrawEllipse(ShadowOuter, null, new Point(0, 3), rx + 8, ry + 2);
            dc.DrawEllipse(ShadowInner, null, new Point(0, 3), rx, ry);
            if (opacity < 0.99)
            {
                dc.Pop();
            }
        }

        /// <summary>绘制双层描边弯曲肢体/触手（外层墨线 + 内层肤色，自动平滑过渡）。</summary>
        public static void DrawCurvedLimb(DrawingContext dc, Point start, Point control, Point end,
            double thickness, Brush fillBrush, Brush outlineBrush, double outlineExtra)
        {
            StreamGeometry geom = new StreamGeometry();
            using (StreamGeometryContext ctx = geom.Open())
            {
                ctx.BeginFigure(start, false, false);
                ctx.QuadraticBezierTo(control, end, true, false);
            }
            geom.Freeze();

            Pen outer = new Pen(outlineBrush, thickness + outlineExtra * 2.0);
            outer.StartLineCap = PenLineCap.Round;
            outer.EndLineCap = PenLineCap.Round;
            outer.LineJoin = PenLineJoin.Round;

            Pen inner = new Pen(fillBrush, thickness);
            inner.StartLineCap = PenLineCap.Round;
            inner.EndLineCap = PenLineCap.Round;
            inner.LineJoin = PenLineJoin.Round;

            dc.DrawGeometry(null, outer, geom);
            dc.DrawGeometry(null, inner, geom);
        }

        /// <summary>绘制抓鼠标/扒拉鼠标时的动态漫画爪风弧线。</summary>
        public static void DrawGrabSwipeArcs(DrawingContext dc, double x, double y, double angleDeg, double intensity, double phase)
        {
            if (intensity <= 0.08)
            {
                return;
            }
            double pulse = 0.5 + 0.5 * Math.Sin(phase * 1.4);
            double alpha = Clamp(intensity * (0.45 + 0.55 * pulse), 0.0, 1.0);
            if (alpha <= 0.04)
            {
                return;
            }

            dc.PushOpacity(alpha);
            dc.PushTransform(new TranslateTransform(x, y));
            dc.PushTransform(new RotateTransform(angleDeg));

            StreamGeometry arc1 = new StreamGeometry();
            using (StreamGeometryContext ctx = arc1.Open())
            {
                ctx.BeginFigure(new Point(6, -15), false, false);
                ctx.QuadraticBezierTo(new Point(18, 0), new Point(6, 15), true, false);
            }
            arc1.Freeze();

            StreamGeometry arc2 = new StreamGeometry();
            using (StreamGeometryContext ctx = arc2.Open())
            {
                ctx.BeginFigure(new Point(14, -10), false, false);
                ctx.QuadraticBezierTo(new Point(24, 0), new Point(14, 10), true, false);
            }
            arc2.Freeze();

            dc.DrawGeometry(null, SwipePen, arc1);
            dc.DrawGeometry(null, SwipePenSoft, arc2);

            dc.Pop();
            dc.Pop();
            dc.Pop();
        }

        public static void DrawFloatingHearts(DrawingContext dc, double elapsed, double intensity, int count, double baseY)
        {
            if (intensity <= 0.03)
            {
                return;
            }
            dc.PushOpacity(Clamp(intensity, 0, 1));
            for (int i = 0; i < count; i++)
            {
                double period = 1.25;
                double p = ((elapsed + i * 0.27) % period) / period;
                double alpha;
                if (p < 0.16) alpha = p / 0.16;
                else if (p > 0.65) alpha = (1.0 - p) / 0.35;
                else alpha = 1.0;

                if (alpha <= 0.02) continue;
                double spread = count > 1 ? ((double)i / (count - 1) - 0.5) * 96.0 : 0.0;
                double x = spread + Math.Sin(p * 5.2 + i * 1.7) * 9.0;
                double y = baseY - p * 74.0;
                double sc = (0.62 + 0.42 * Math.Sin(Math.Min(1.0, p * 2.0) * Math.PI * 0.5)) * (1.0 - 0.18 * p);

                dc.PushOpacity(alpha);
                dc.PushTransform(new TranslateTransform(x, y));
                dc.PushTransform(new ScaleTransform(sc, sc));
                dc.PushTransform(new TranslateTransform(-12, -12));
                dc.DrawGeometry((i % 2 == 0) ? HeartBrush : HeartPinkBrush, null, HeartGeom);
                dc.DrawEllipse(HeartShine, null, new Point(8.4, 7.4), 1.6, 1.1);
                dc.Pop();
                dc.Pop();
                dc.Pop();
                dc.Pop();
            }
            dc.Pop();
        }

        public static void DrawSparkleStars(DrawingContext dc, double time, double intensity, double centerY)
        {
            if (intensity <= 0.04)
            {
                return;
            }
            dc.PushOpacity(Clamp(intensity, 0, 1));
            for (int i = 0; i < 4; i++)
            {
                double angle = time * 1.8 + i * (Math.PI * 0.5);
                double r = 74.0 + Math.Sin(time * 3.0 + i) * 10.0;
                double x = Math.Cos(angle) * r;
                double y = centerY + Math.Sin(angle) * 44.0;
                double sc = 0.55 + 0.35 * Math.Abs(Math.Sin(time * 4.5 + i * 1.3));
                dc.PushTransform(new TranslateTransform(x, y));
                dc.PushTransform(new RotateTransform(time * 90.0 + i * 45.0));
                dc.PushTransform(new ScaleTransform(sc, sc));
                dc.DrawGeometry(StarBrush, StarPen, StarGeom);
                dc.Pop();
                dc.Pop();
                dc.Pop();
            }
            dc.Pop();
        }

        public static void DrawZzz(DrawingContext dc, double time, double intensity, double originX, double originY)
        {
            if (intensity <= 0.03)
            {
                return;
            }
            dc.PushOpacity(Clamp(intensity, 0, 1));
            for (int i = 0; i < 3; i++)
            {
                double p = (time * 0.42 + i * 0.33) % 1.0;
                double alpha = Math.Sin(Math.PI * p);
                if (alpha <= 0.03) continue;
                double x = originX + p * 28.0 + Math.Sin(p * 4.2 + i) * 4.0;
                double y = originY - p * 66.0;
                double sc = 0.58 + p * 0.58;

                dc.PushOpacity(alpha);
                dc.PushTransform(new TranslateTransform(x, y));
                dc.PushTransform(new ScaleTransform(sc, sc));
                dc.DrawGeometry(null, ZPen, ZGeom);
                dc.Pop();
                dc.Pop();
                dc.Pop();
            }
            dc.Pop();
        }

        public static void DrawSteamWisps(DrawingContext dc, double time, double intensity, double x, double y)
        {
            if (intensity <= 0.04)
            {
                return;
            }
            Pen pen = new Pen(Theme.Alpha(Color.FromRgb(0xFF, 0xFA, 0xF0), (byte)(180 * Clamp(intensity, 0, 1))), 3.0);
            pen.StartLineCap = PenLineCap.Round;
            pen.EndLineCap = PenLineCap.Round;

            for (int i = 0; i < 3; i++)
            {
                double p = (time * 0.65 + i * 0.33) % 1.0;
                double alpha = Math.Sin(p * Math.PI) * intensity;
                if (alpha <= 0.04) continue;

                double ox = x + (i - 1) * 11.0;
                double oy = y - p * 26.0;
                double wave = Math.Sin(time * 4.0 + i * 2.0) * 4.0;

                dc.PushOpacity(alpha);
                StreamGeometry wisp = new StreamGeometry();
                using (StreamGeometryContext ctx = wisp.Open())
                {
                    ctx.BeginFigure(new Point(ox, oy), false, false);
                    ctx.QuadraticBezierTo(new Point(ox + wave, oy - 10.0), new Point(ox - wave * 0.6, oy - 20.0), true, false);
                }
                wisp.Freeze();
                dc.DrawGeometry(null, pen, wisp);
                dc.Pop();
            }
        }
    }
}
