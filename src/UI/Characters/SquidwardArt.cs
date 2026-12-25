using System;
using System.Windows;
using System.Windows.Media;

namespace PetNook.UI
{
    /// <summary>打工章鱼哥。额头、眼皮和长鼻分别运动，四条触脚错相落地。</summary>
    public sealed class SquidwardArt : IPetCharacterRenderer
    {
        private static readonly Brush Ink = Theme.B(27, 41, 36);
        private static readonly Brush Skin = ArtHelper.MakeVerticalGradient(Color.FromRgb(185, 222, 206), Color.FromRgb(155, 198, 179), -154, 0);
        private static readonly Brush Teal = Theme.B(113, 167, 149);
        private static readonly Brush Spot = Theme.B(61, 116, 99);
        private static readonly Brush Cup = Theme.B(210, 243, 222);
        private static readonly Brush Blue = Theme.B(75, 107, 124);
        private static readonly Brush Yellow = Theme.B(250, 242, 184);
        private static readonly Brush Brown = Theme.B(107, 43, 35);
        private static readonly Brush Polo = Theme.B(182, 131, 56);
        private static readonly Brush Cash = Theme.B(122, 212, 122);
        private static readonly Brush Silver = Theme.B(206, 219, 225);
        private static readonly Pen Line = ArtHelper.MakePen(Ink, 3.8);
        private static readonly Pen Fine = ArtHelper.MakePen(Ink, 2.2);
        private static readonly Pen AnchorPen = ArtHelper.MakePen(Blue, 1.7);
        private static readonly Pen Trim = ArtHelper.MakePen(Silver, 2.4);
        private static readonly Pen Print = ArtHelper.MakePen(Spot, 1.5);
        private static readonly Geometry Head = ArtHelper.ParseGeom(
            "M-24,-96 C-71,-98 -66,-158 -2,-157 C69,-157 71,-92 25,-96 L22,-89 " +
            "C45,-104 43,-77 15,-71 Q-3,-64 -28,-76 Q-41,-81 -25,-88 Z");
        private static readonly Geometry Nose = ArtHelper.ParseGeom("M3,-105 C-11,-111 -42,-102 -45,-85 C-48,-68 -24,-66 -20,-82 Q-16,-97 3,-96");
        private static readonly Geometry Shirt = ArtHelper.ParseGeom("M-16,-62 L-35,-57 L-31,-43 L-19,-46 L-24,-25 Q0,-19 24,-25 L19,-46 L31,-43 L35,-57 L16,-62 Z");
        private static readonly Geometry Collar = ArtHelper.ParseGeom("M-10,-65 L0,-57 L-11,-48 L-15,-61 Z M10,-65 L0,-57 L11,-48 L15,-61 Z");
        private static readonly Geometry Neck = ArtHelper.ParseGeom("M-9,-63 L0,-49 L9,-63");
        private static readonly Geometry Hat = ArtHelper.ParseGeom("M-13,-153 L-15,-174 C-16,-191 18,-192 16,-173 L13,-153 Z");
        private static readonly Geometry Visor = ArtHelper.ParseGeom("M-12,-155 Q-37,-159 -29,-167 Q-20,-174 -7,-159 Z");
        private static readonly Geometry Anchor = ArtHelper.ParseGeom("M0,-180 L0,-168 M-4,-177 L4,-177 M-6,-173 Q0,-163 6,-173");
        private static readonly Geometry Brow = ArtHelper.ParseGeom("M-31,-131 Q-22,-126 -7,-132 T24,-132 M-23,-137 Q-12,-134 -5,-138");
        private static readonly Geometry Eye = ArtHelper.ParseGeom("M0,-18 A14,18 0 1 1 0,18 A14,18 0 1 1 0,-18 Z");
        private static readonly Geometry Lid = ArtHelper.ParseGeom("M-16,-42 L16,-42 L16,0 Q0,-5 -16,0 Z");
        private static readonly Geometry LaughEye = ArtHelper.ParseGeom("M-12,3 Q0,-10 12,3 M-10,-2 Q0,-14 9,-4");
        private static readonly Geometry Grin = ArtHelper.ParseGeom("M-17,-84 Q7,-77 26,-88 M23,-91 L29,-86");
        private static readonly Geometry Laugh = ArtHelper.ParseGeom("M-17,-86 Q7,-79 27,-96 C30,-66 -1,-59 -15,-73 Z");
        private static readonly Geometry Teeth = ArtHelper.ParseGeom("M-18,-90 L28,-99 Q20,-73 -18,-80 Z");
        private static readonly Geometry Bill = ArtHelper.ParseGeom("M-23,-12 Q-6,-15 23,-11 L23,11 Q0,8 -23,12 Z");
        private static readonly Geometry Dollar = ArtHelper.ParseGeom("M4,-5 C-6,-10 -9,-1 0,0 C9,1 5,10 -5,5 M0,-9 L0,9");
        private static readonly Geometry Note = ArtHelper.ParseGeom("M0,0 L0,-13 L11,-16 L11,-3 M0,-10 L11,-13");
        private static readonly Geometry Pot = ArtHelper.ParseGeom("M-14,-7 Q-12,16 10,6 L14,-7 Z");
        private static readonly Geometry Bell = ArtHelper.ParseGeom("M-3,0 L-6,51 Q-7,58 -13,62 Q0,67 13,62 Q7,57 6,51 L3,0 Z");

        private static double Suspicion(PetPose p)
        {
            return Math.Max(p.ApproachBlend, p.HoverBlend) * (1 - p.PetBlend) * (1 - p.EatBlend) * (1 - p.PlayBlend) * (1 - p.DragBlend);
        }

        private static Matrix BodyMatrix(PetPose p)
        {
            Matrix m = Matrix.Identity;
            m.Scale(p.SquashX, p.SquashY * (1 - 0.09 * p.LongIdleBlend - 0.18 * p.SleepBlend));
            m.Rotate(p.BodyTilt - 10 * Suspicion(p) * p.EyeLookX + 0.9 * Math.Sin(p.Time * 1.6));
            m.Translate(p.BodyX, p.BodyY - 7 * p.LongIdleBlend - 3 * p.SleepBlend);
            return m;
        }

        private static Matrix HatMatrix(PetPose p)
        {
            Matrix m = Matrix.Identity;
            m.RotateAt(16 + 9 * p.DragBlend * Math.Sin(p.Time * 7) + 14 * p.SleepBlend, 0, -154);
            m.Translate(8 + 6 * p.SleepBlend, 3 * p.SleepBlend);
            return m;
        }

        public void GetHitBounds(PetPose pose, out double left, out double top, out double right, out double bottom)
        {
            Matrix body = BodyMatrix(pose);
            Matrix hat = HatMatrix(pose);
            hat.Append(body);
            Rect bounds = Rect.Transform(Head.GetRenderBounds(Line), body);
            bounds.Union(Rect.Transform(new Rect(-33, -190, 52, 41), hat));
            bounds.Union(Rect.Transform(new Rect(-45, -70, 90, 72 + 13 * pose.DragBlend), body));
            left = bounds.Left;
            top = bounds.Top;
            right = bounds.Right;
            bottom = bounds.Bottom;
        }

        public void Draw(DrawingContext dc, PetPose pose)
        {
            PetPose p = pose;
            double t = p.Time;
            double joy = Math.Max(p.PetBlend, p.PlayBlend);
            double wary = Suspicion(p);
            double jam = p.LongIdleBlend * (1 - wary) * (1 - joy) * (1 - p.EatBlend);
            Matrix body = BodyMatrix(p);
            ArtHelper.DrawGroundShadow(dc, pose.AirHeight, 0.78, 1.0 - pose.EdgeBlend * 0.85);
            dc.PushTransform(new MatrixTransform(body));

            // 后排先画。每条触脚以不同相位卷起脚尖，悬空时向下伸长。
            for (int i = 0; i < 4; i++)
            {
                int s = i % 2 == 0 ? -1 : 1;
                double wave = Math.Sin(p.WalkPhase + i * 2.4) * p.WalkBlend;
                double curl = Math.Sin(t * 8 + i * 1.7) * p.DragBlend;
                double x = s * (i < 2 ? 29 : 10);
                double y = (i < 2 ? -10 : -6) - 9 * Math.Max(0, wave) + 14 * p.DragBlend;
                Point foot = new Point(x + 10 * wave + 12 * curl, y);
                Point knee = new Point(x - s * 14 - 8 * curl, y + 4);
                ArtHelper.DrawCurvedLimb(dc, new Point(x * 0.54, -29), knee, foot, 8, Skin, Ink, 2.8);
                dc.DrawEllipse(Skin, null, foot, 5, 3.8);
            }
            dc.DrawRoundedRectangle(Skin, Line, new Rect(-7, -83, 14, 32), 6, 6);
            dc.DrawGeometry(Polo, Line, Shirt);
            dc.DrawGeometry(Skin, Fine, Neck);
            dc.DrawGeometry(Theme.Gold, Fine, Collar);
            dc.DrawGeometry(Skin, Line, Head);
            for (int i = 0; i < 6; i++)
            {
                double x = i * 12 - 30;
                dc.DrawEllipse(Spot, null, new Point(x, -151 + x * x / 110 + (i % 2) * 4), 1.9, 1.3);
            }
            DrawFace(dc, p, Math.Max(wary, Math.Max(p.EdgeGrabBlend, p.EdgePeekBlend)), joy, jam);
            dc.PushTransform(new MatrixTransform(HatMatrix(p)));
            dc.DrawGeometry(Theme.White, Line, Hat);
            dc.DrawRoundedRectangle(Ink, null, new Rect(-15, -163, 30, 9), 3, 3);
            dc.DrawGeometry(Blue, Fine, Visor);
            dc.DrawGeometry(null, AnchorPen, Anchor);
            dc.DrawEllipse(null, AnchorPen, new Point(0, -181), 1.8, 1.8);
            dc.Pop();

            // 乐器压在手臂前面，指尖再盖住银键，避免手肘遮掉管身。
            body.Invert();
            Point target = body.Transform(new Point(p.GrabTargetX, p.GrabTargetY));
            for (int s = -1; s <= 1; s += 2)
                DrawArm(dc, p, s, target, wary, joy, jam);
            if (jam > 0.005) DrawClarinet(dc, t, jam);
            dc.Pop();
            ArtHelper.DrawZzz(dc, t, p.SleepBlend, 42, -117);
            if (joy > 0.005) DrawMoney(dc, p, joy);
        }

        private static void DrawFace(DrawingContext dc, PetPose p, double wary, double joy, double jam)
        {
            double chew = Math.Sin(p.Time * 9);
            double shut = Math.Max(joy, Math.Max(p.Blink, p.SleepBlend));
            double lid = ArtHelper.Lerp(-3 + 7 * jam + 4 * wary, -19, p.DragBlend);
            dc.DrawGeometry(null, Fine, Brow);
            for (int s = -1; s <= 1; s += 2)
            {
                // 瞳孔与眼皮共用眼眶裁剪，眼皮内侧随警惕程度压低。
                dc.PushTransform(new TranslateTransform(s * 13 - 4, -112));
                dc.DrawGeometry(Yellow, null, Eye);
                dc.PushClip(Eye);
                double pupilY = Math.Max(-5 + 5 * p.EyeLookY, lid - 5);
                dc.DrawRoundedRectangle(Brown, null, new Rect(-4 + 7 * p.EyeLookX, pupilY, 6.5, 15), 1, 1);
                dc.PushTransform(new TranslateTransform(0, ArtHelper.Lerp(lid, 22, shut)));
                dc.PushTransform(new RotateTransform(-s * 23 * wary));
                dc.DrawGeometry(Teal, Fine, Lid);
                dc.Pop();
                dc.Pop();
                dc.Pop();
                dc.DrawGeometry(null, Fine, Eye);
                dc.PushOpacity(shut);
                dc.DrawGeometry(null, Fine, LaughEye);
                dc.Pop();
                dc.Pop();
            }
            double round = Math.Max(Math.Max(jam, p.EatBlend), Math.Max(p.SleepBlend, p.DragBlend));
            dc.PushOpacity((1 - joy) * (1 - round));
            dc.PushTransform(new RotateTransform(-9 * wary, 0, -84));
            dc.DrawGeometry(null, Fine, Grin);
            dc.Pop();
            dc.Pop();
            dc.PushOpacity(round);
            dc.DrawEllipse(Brown, Fine, new Point(7, -81), 4 + 7 * p.DragBlend, 4 + 6 * p.DragBlend + 2 * chew * p.EatBlend + p.Breath * p.SleepBlend);
            dc.Pop();
            if (joy > 0.005)
            {
                dc.PushOpacity(joy);
                dc.DrawGeometry(Brown, Line, Laugh);
                dc.PushClip(Laugh);
                dc.DrawGeometry(Theme.White, null, Teeth);
                dc.DrawEllipse(Theme.Coral, null, new Point(11, -69), 15, 7);
                dc.Pop();
                dc.Pop();
            }
            dc.PushTransform(new RotateTransform(3 * p.Breath + 11 * Math.Sin(p.WalkPhase) * p.WalkBlend + 8 * joy * Math.Sin(p.Time * 9), 0, -101));
            dc.DrawGeometry(Skin, Line, Nose);
            dc.Pop();
        }

        private static void DrawArm(DrawingContext dc, PetPose p, int s, Point target, double wary, double joy, double jam)
        {
            double wave = Math.Sin(p.Time * 10 + s);
            double combo = ArtHelper.Clamp((p.ComboEnergy - 0.25) * 4, 0, 1);
            double lift = s < 0 ? joy : Math.Max(p.PlayBlend, combo * joy);
            double x = s * 44 + 14 * p.WalkBlend * Math.Sin(p.WalkPhase);
            double y = -28 + s * 8 * p.WalkBlend * Math.Cos(p.WalkPhase);
            x = ArtHelper.Lerp(x, s * (68 + 5 * wave), wary);
            y = ArtHelper.Lerp(y, -89 + 6 * wave, wary);
            x = ArtHelper.Lerp(x, s * (82 + 9 * wave), lift);
            y = ArtHelper.Lerp(y, -107 + (12 + 10 * combo) * wave, lift);
            x = ArtHelper.Lerp(x, s * 85, p.DragBlend);
            y = ArtHelper.Lerp(y, -75 + 28 * wave, p.DragBlend);
            x = ArtHelper.Lerp(x, s < 0 ? 19 : 43, jam);
            y = ArtHelper.Lerp(y, s < 0 ? -62 : -52, jam);
            if (s > 0)
            {
                x = ArtHelper.Lerp(x, 36, p.EatBlend);
                y = ArtHelper.Lerp(y, -70 + 5 * Math.Sin(p.Time * 9), p.EatBlend);
            }

            // 在身体局部坐标内挥拍。吸盘使用与触手完全相同的二次贝塞尔参数。
            double grab = (target.X < 0 ? -1 : 1) == s ? p.EdgeGrabBlend : 0;
            double swipe = Math.Sin(p.GrabSwipePhase);
            Point start = new Point(s * 32, -50);
            Point end = new Point(ArtHelper.Lerp(x, target.X - s * 12 * swipe * swipe, grab),
                ArtHelper.Lerp(y, target.Y + 12 * swipe, grab));
            Point bend = new Point((start.X + end.X) / 2 + s * (9 + 18 * grab * swipe),
                ArtHelper.Lerp(-10 - 30 * p.DragBlend, end.Y / 2 + 12 + 25 * swipe, grab));
            ArtHelper.DrawCurvedLimb(dc, start, bend, end, 9, Skin, Ink, 3);
            if (grab > 0.01)
            {
                dc.PushOpacity(grab);
                for (int i = 1; i <= 7; i++)
                {
                    double u = i / 8.0;
                    double v = 1 - u;
                    Point dot = new Point(v * v * start.X + 2 * v * u * bend.X + u * u * end.X,
                        v * v * start.Y + 2 * v * u * bend.Y + u * u * end.Y);
                    dc.DrawEllipse(Cup, null, dot, 2.8, 2.3);
                }
                dc.Pop();
                ArtHelper.DrawGrabSwipeArcs(dc, end.X, end.Y, s < 0 ? 180 : 0, grab, p.GrabSwipePhase);
            }
            dc.PushTransform(new TranslateTransform(end.X, end.Y));
            if (wary > 0.005)
            {
                dc.PushOpacity(wary);
                dc.PushTransform(new RotateTransform(s * (14 + 16 * wave)));
                for (int i = -1; i <= 1; i++)
                    ArtHelper.DrawCurvedLimb(dc, new Point(i * 4, 0), new Point(i * 9, -8), new Point(i * 10, -20 + i * i * 5), 5, Skin, Ink, 2);
                dc.Pop();
                dc.Pop();
            }
            if (s < 0 && joy > 0.005)
            {
                DrawCashStack(dc, joy, wave, combo);
            }
            if (s > 0 && p.EatBlend > 0.005)
            {
                dc.PushOpacity(p.EatBlend);
                ArtHelper.DrawCurvedLimb(dc, new Point(), new Point(15, 1), new Point(16, -14), 4, Skin, Ink, 2);
                dc.PushTransform(new TranslateTransform(-15, -4));
                dc.DrawEllipse(null, Line, new Point(14, 0), 6, 5);
                dc.DrawGeometry(Theme.White, Fine, Pot);
                dc.DrawEllipse(Brown, Fine, new Point(0, -7), 14, 3);
                dc.DrawLine(AnchorPen, new Point(-9, 2), new Point(9, 2));
                dc.Pop();
                dc.Pop();
            }
            dc.DrawEllipse(Skin, Fine, new Point(), 8, 7);
            dc.Pop();
        }

        private static void DrawClarinet(DrawingContext dc, double t, double jam)
        {
            dc.PushOpacity(jam);
            dc.PushTransform(new TranslateTransform(7, -81));
            dc.PushTransform(new RotateTransform(-43 + 3 * Math.Sin(t * 3)));
            dc.DrawGeometry(Ink, Fine, Bell);
            for (int i = 0; i < 6; i++)
            {
                double y = 10 + i * 8;
                dc.DrawLine(Trim, new Point(-4, y), new Point(4, y));
                dc.DrawEllipse(Silver, null, new Point(i % 2 == 0 ? 5 : -5, y), 2.6, 2.6);
            }
            dc.DrawLine(Trim, new Point(-10, 62), new Point(10, 62));
            dc.DrawEllipse(Skin, Fine, new Point(-5, 22), 6, 5);
            dc.DrawEllipse(Skin, Fine, new Point(5, 46), 6, 5);
            dc.Pop();
            dc.Pop();
            for (int i = 0; i < 3; i++)
            {
                double u = (t * 0.5 + i / 3.0) % 1;
                dc.PushOpacity(Math.Sin(Math.PI * u));
                dc.PushTransform(new TranslateTransform(55 + 13 * Math.Sin(u * 5), -58 - u * 104));
                dc.DrawGeometry(null, Fine, Note);
                dc.DrawEllipse(Ink, null, new Point(-3, 0), 4, 3);
                dc.DrawEllipse(Ink, null, new Point(8, -3), 4, 3);
                dc.Pop();
                dc.Pop();
            }
            dc.Pop();
        }

        internal static void DrawCashStack(DrawingContext dc, double joy, double wave, double combo)
        {
            dc.PushOpacity(joy);
            dc.PushTransform(new RotateTransform(18 + wave * (17 + 12 * combo)));
            dc.PushTransform(new TranslateTransform(0, -12));
            for (int i = 3; i >= 0; i--)
            {
                dc.PushTransform(new TranslateTransform(i, 3 * i));
                dc.DrawGeometry(Cash, Fine, Bill);
                dc.Pop();
            }
            dc.DrawRectangle(null, Print, new Rect(-19, -9, 38, 16));
            dc.DrawRectangle(Theme.Gold, Fine, new Rect(-8, -13, 16, 33));
            dc.DrawGeometry(null, Fine, Dollar);
            dc.Pop();
            dc.Pop();
            dc.Pop();
        }

        internal static void DrawMoney(DrawingContext dc, PetPose p, double joy)
        {
            bool combo = p.ComboEnergy > 0.25;
            int count = combo || p.PlayBlend > 0.2 ? 8 : 4;
            for (int i = 0; i < count; i++)
            {
                double u = (p.Time * 0.86 + i / (double)count) % 1;
                double x = (i % 2 == 0 ? -1 : 1) * (72 + 33 * u) + 13 * Math.Sin(i + u * 6);
                dc.PushOpacity(joy * Math.Sin(Math.PI * u));
                dc.PushTransform(new TranslateTransform(x, p.BodyY - 80 - 128 * u));
                dc.PushTransform(new RotateTransform(220 * u + 47 * i));
                double scale = combo ? 0.58 : 0.41;
                dc.PushTransform(new ScaleTransform(scale, scale));
                dc.DrawGeometry(Cash, Line, Bill);
                dc.DrawGeometry(null, Fine, Dollar);
                dc.DrawLine(Trim, new Point(26, -14), new Point(26, -28));
                dc.DrawLine(Trim, new Point(19, -21), new Point(33, -21));
                dc.Pop();
                dc.Pop();
                dc.Pop();
                dc.Pop();
            }
            if (combo) ArtHelper.DrawSteamWisps(dc, p.Time, p.ComboEnergy * joy, 45, -147 + p.BodyY);
        }
    }
}
