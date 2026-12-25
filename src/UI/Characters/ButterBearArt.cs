using System;
using System.Windows;
using System.Windows.Media;

namespace PetNook.UI
{
    /// <summary>奶油皇冠熊。以脚底为变形中心，让融化、睡倒和起跳共用同一条地面线。</summary>
    public sealed class ButterBearArt : IPetCharacterRenderer
    {
        private static readonly Brush Ink = Theme.B(29, 21, 16);
        private static readonly Brush Cream = ArtHelper.MakeVerticalGradient(Color.FromRgb(254, 228, 171), Color.FromRgb(246, 206, 130), -160, -10);
        private static readonly Brush Ear = Theme.B(229, 172, 106);
        private static readonly Brush Orange = Theme.B(243, 163, 84);
        private static readonly Brush Peach = Theme.B(235, 159, 123);
        private static readonly Brush Red = Theme.B(215, 78, 63);
        private static readonly Brush Gold = Theme.B(255, 225, 110);
        private static readonly Pen Line = ArtHelper.MakePen(Ink, 5.2);
        private static readonly Pen Fine = ArtHelper.MakePen(Ink, 3.4);
        private static readonly Pen Plaid = ArtHelper.MakePen(Theme.Freeze(255, 250, 231, 125), 5);
        private static readonly Pen Fry = ArtHelper.MakePen(Gold, 6);
        private static readonly Pen Finger = ArtHelper.MakePen(Cream, 6);
        private static readonly Pen Crust = ArtHelper.MakePen(Ink, 11);
        private static readonly Geometry Body = ArtHelper.ParseGeom(
            "M-56,-129 C-69,-153 -39,-174 -23,-154 Q0,-158 23,-153 C40,-175 69,-151 56,-128 " +
            "C70,-116 67,-101 61,-90 C74,-70 81,-37 61,-23 C42,-8 -32,-9 -53,-17 " +
            "C-78,-26 -71,-67 -61,-90 C-71,-99 -68,-119 -56,-129 Z");
        private static readonly Geometry Crown = ArtHelper.ParseGeom("M-21,-152 Q-27,-178 -20,-175 L-10,-169 Q-1,-185 5,-176 L11,-170 Q27,-183 22,-166 L20,-152 Z");
        private static readonly Geometry Smile = ArtHelper.ParseGeom("M0,-114 L0,-108 Q-6,-102 -10,-107 M0,-108 Q6,-102 10,-108");
        private static readonly Geometry Grin = ArtHelper.ParseGeom("M-16,-109 Q0,-107 16,-110 C16,-86 -15,-85 -16,-109 Z");
        private static readonly Geometry Lid = ArtHelper.ParseGeom("M-8,0 Q0,7 8,0");
        private static readonly Geometry Shine = ArtHelper.ParseGeom("M-5,-9 C7,-14 14,3 4,8 Q5,-3 -5,-9 Z");
        private static readonly Geometry Scarf = ArtHelper.ParseGeom("M-48,-78 L-53,-49 Q-42,-43 -30,-46 L-26,-74 Z M-62,-93 Q-5,-77 62,-94 Q73,-83 59,-70 Q0,-51 -59,-71 Q-73,-81 -62,-93 Z");
        private static readonly Geometry Checks = ArtHelper.ParseGeom("M-65,-84 Q0,-62 65,-85 M-54,-59 L-28,-55 M-45,-90 L-38,-43 M-22,-88 L-19,-60 M1,-87 L1,-59 M24,-87 L20,-60 M48,-93 L43,-65");
        private static readonly Geometry Box = ArtHelper.ParseGeom("M9,-48 Q31,-42 53,-50 L48,-18 Q32,-14 15,-17 Z");

        private static Matrix BodyMatrix(PetPose p)
        {
            double melt = p.LongIdleBlend * (1 - p.SleepBlend);
            Matrix m = Matrix.Identity;
            // 转身时略收窄；保留非零宽度，以便抓取时逆变换鼠标坐标。
            double turn = (p.FacingSmooth < 0 ? -1 : 1) * (0.86 + 0.14 * Math.Abs(p.FacingSmooth));
            m.Scale(turn * p.SquashX * (1 + 0.28 * melt + 0.17 * p.SleepBlend),
                p.SquashY * (1 - 0.39 * melt - 0.34 * p.SleepBlend));
            m.Rotate(p.BodyTilt + p.ComboEnergy * 3 * Math.Sin(p.Time * 18));
            m.Translate(p.BodyX, p.BodyY - 7 * melt - 3 * p.SleepBlend);
            return m;
        }

        private static double CrownAngle(PetPose p)
        {
            return 4 + 22 * p.LongIdleBlend - 26 * p.SleepBlend + (2 + 15 * p.DragBlend) * Math.Sin(p.Time * 5);
        }

        public void GetHitBounds(PetPose pose, out double left, out double top, out double right, out double bottom)
        {
            Matrix body = BodyMatrix(pose);
            Matrix crown = Matrix.Identity;
            crown.RotateAt(CrownAngle(pose), 0, -154);
            crown.Append(body);
            Rect bounds = Rect.Transform(Body.GetRenderBounds(Line), body);
            bounds.Union(Rect.Transform(Crown.GetRenderBounds(Line), crown));
            bounds.Union(Rect.Transform(new Rect(-49, -29, 98, 30 + 15 * pose.DragBlend), body));
            // 融化时摊开的两只手也属于趴在桌面上的轮廓。
            double reach = 78 + 16 * pose.LongIdleBlend;
            bounds.Union(Rect.Transform(new Rect(-reach, -78, reach * 2, 56), body));
            left = bounds.Left;
            right = bounds.Right;
            top = bounds.Top;
            bottom = bounds.Bottom;
        }

        public void Draw(DrawingContext dc, PetPose pose)
        {
            PetPose p = pose;
            double joy = Math.Min(1, p.PetBlend + p.PlayBlend);
            double shy = Math.Max(p.ApproachBlend, p.HoverBlend) * (1 - joy) * (1 - p.EatBlend) * (1 - p.DragBlend);
            double step = Math.Sin(p.WalkPhase) * p.WalkBlend;
            double kick = Math.Sin(p.Time * (12 + 5 * p.ComboEnergy)) * (joy + p.DragBlend);
            Matrix body = BodyMatrix(p);
            ArtHelper.DrawGroundShadow(dc, pose.AirHeight, 1 + 0.32 * p.LongIdleBlend, 1.0 - pose.EdgeBlend * 0.85);
            dc.PushTransform(new MatrixTransform(body));

            // 两脚反相踢动，脚根藏在肚皮后面。
            for (int s = -1; s <= 1; s += 2)
            {
                double x = s * (29 + 12 * joy) + 10 * step + 8 * kick;
                double y = -8 - Math.Max(0, s * (6 * step + 7 * kick)) + 14 * p.DragBlend;
                ArtHelper.DrawCurvedLimb(dc, new Point(s * 27, -26), new Point(x, y - 3), new Point(x + s * 5, y), 10, Cream, Ink, 4.5);
            }
            dc.DrawGeometry(Cream, Line, Body);
            for (int s = -1; s <= 1; s += 2)
                dc.DrawEllipse(Ear, null, new Point(41 * s, -145), 10, 7);
            dc.PushTransform(new RotateTransform(CrownAngle(p), 0, -154));
            dc.DrawGeometry(Orange, Line, Crown);
            dc.Pop();

            body.Invert();
            Point target = body.Transform(new Point(p.GrabTargetX, p.GrabTargetY));
            double look = p.EyeLookX * (p.FacingSmooth < 0 ? -1 : 1);
            double gaze = ArtHelper.Lerp(look, ArtHelper.Clamp(target.X / 65, -1, 1), p.EdgeGrabBlend);
            double chew = Math.Sin(p.Time * 9);
            dc.PushTransform(new TranslateTransform(6 * gaze + 4 * p.WalkBlend, 4 * p.EyeLookY));
            DrawFace(dc, p, shy, gaze, chew);
            dc.Pop();
            if (p.EatBlend > 0.005) DrawSnack(dc, p, chew);

            for (int s = -1; s <= 1; s += 2)
            {
                // 害羞时两只小手向胸前靠拢；吃东西时左手把薯条送到嘴边。
                double grab = (target.X < 0 ? -1 : 1) == s ? p.EdgeGrabBlend : 0;
                double x = s * (66 + 15 * joy + 16 * p.LongIdleBlend + 15 * p.DragBlend) - 10 * step;
                double y = -53 - 53 * joy + 19 * p.LongIdleBlend - 34 * p.DragBlend + s * (13 * kick + 10 * step);
                x = ArtHelper.Lerp(x, s * (21 + 3 * Math.Sin(p.Time * 7)), shy);
                y = ArtHelper.Lerp(y, -65, shy);
                x = ArtHelper.Lerp(x, s < 0 ? -32 - 6 * chew : 50, p.EatBlend);
                y = ArtHelper.Lerp(y, s < 0 ? -82 + 5 * chew : -33, p.EatBlend);
                x = ArtHelper.Lerp(x, s * 23, p.SleepBlend);
                y = ArtHelper.Lerp(y, -82, p.SleepBlend);
                double swipe = Math.Sin(p.GrabSwipePhase);
                Point end = new Point(ArtHelper.Lerp(x, target.X - s * 5 * (1 - Math.Cos(p.GrabSwipePhase)), grab),
                    ArtHelper.Lerp(y, target.Y + 9 * swipe, grab));
                if (s < 0 && p.EatBlend > 0.005)
                {
                    dc.PushOpacity(p.EatBlend);
                    Point tip = new Point(end.X + 29 + 6 * gaze, end.Y - 21 + 4 * p.EyeLookY);
                    dc.DrawLine(Crust, end, tip);
                    dc.DrawLine(Fry, end, tip);
                    dc.Pop();
                }
                Point elbow = new Point((end.X + s * 64) / 2, (end.Y - 73) / 2 + 15 * (shy + grab + p.SleepBlend));
                ArtHelper.DrawCurvedLimb(dc, new Point(s * 55, -73), elbow, end, 15, Cream, Ink, 4.5);
                if (shy > 0.005)
                {
                    // 指尖比掌心略高，向内轻点时刚好相碰。
                    dc.PushOpacity(shy);
                    Point finger = new Point(end.X - 12 * s, end.Y - 4);
                    dc.DrawLine(Crust, end, finger);
                    dc.DrawLine(Finger, end, finger);
                    dc.Pop();
                }
                if (grab > 0.01)
                {
                    dc.PushOpacity(grab);
                    dc.DrawEllipse(Cream, Fine, end, 13, 12);
                    dc.DrawEllipse(Peach, null, new Point(end.X, end.Y + 3), 6, 4);
                    for (int i = -1; i <= 1; i++)
                        dc.DrawEllipse(Peach, null, new Point(end.X + i * 6, end.Y - 5 + i * i * 2), 2.4, 2.4);
                    dc.Pop();
                    ArtHelper.DrawGrabSwipeArcs(dc, end.X, end.Y, s < 0 ? 180 : 0, grab, p.GrabSwipePhase);
                }
            }
            dc.Pop();
            ArtHelper.DrawFloatingHearts(dc, p.Time, p.PetBlend, p.ComboEnergy > 0.2 ? 8 : 4, -159 + p.BodyY);
            ArtHelper.DrawSparkleStars(dc, p.Time, p.PlayBlend, -110 + p.BodyY);
            ArtHelper.DrawZzz(dc, p.Time, p.SleepBlend, 54, -108);
        }

        private static void DrawFace(DrawingContext dc, PetPose p, double shy, double gaze, double chew)
        {
            double big = Math.Max(shy, p.EdgeGrabBlend * 0.8);
            double closed = Math.Max(p.SleepBlend, p.Blink);
            for (int s = -1; s <= 1; s += 2)
            {
                dc.PushOpacity(0.7 + 0.3 * big);
                dc.DrawEllipse(Peach, null, new Point(43 * s, -109), 11 + big, 8 + big);
                dc.Pop();
                dc.PushTransform(new TranslateTransform(22 * s + 3 * gaze, -123 + p.EyeLookY * 2));
                dc.PushTransform(new ScaleTransform(1, 1 - 0.96 * closed));
                dc.DrawEllipse(Ink, null, new Point(), 4 + 11 * big, 4.4 + 10 * big);
                if (big > 0.01)
                {
                    dc.PushTransform(new ScaleTransform(big, big));
                    dc.DrawGeometry(Theme.White, null, Shine);
                    dc.DrawEllipse(Theme.White, null, new Point(-6, 5), 2, 2);
                    dc.Pop();
                }
                dc.Pop();
                dc.PushOpacity(closed);
                dc.DrawGeometry(null, Fine, Lid);
                dc.Pop();
                dc.Pop();
            }
            dc.DrawEllipse(Ink, null, new Point(0, -115), 6, 4);
            double round = Math.Max(p.EatBlend, p.DragBlend);
            double flat = p.LongIdleBlend;
            dc.PushOpacity((1 - round) * (1 - flat) * (1 - p.PetBlend));
            dc.DrawGeometry(null, Fine, Smile);
            dc.Pop();
            dc.PushOpacity(flat);
            dc.DrawLine(Fine, new Point(-17, -107), new Point(17, -107));
            dc.DrawLine(Fine, new Point(0, -115), new Point(0, -107));
            dc.Pop();
            dc.PushOpacity(p.PetBlend);
            dc.DrawGeometry(Theme.White, Fine, Grin);
            dc.Pop();
            dc.PushOpacity(round);
            dc.DrawEllipse(Theme.White, Fine, new Point(0, -104), 5 + 4 * p.DragBlend, 6 + 4 * p.DragBlend + 2 * chew);
            dc.Pop();
        }

        private static void DrawSnack(DrawingContext dc, PetPose p, double chew)
        {
            dc.PushOpacity(p.EatBlend);
            double scale = 0.65 + 0.35 * p.EatBlend;
            dc.PushTransform(new ScaleTransform(scale, scale, 0, -78));
            dc.DrawGeometry(Red, Line, Scarf);
            dc.PushClip(Scarf);
            dc.DrawGeometry(null, Plaid, Checks);
            dc.Pop();
            for (int i = -2; i <= 2; i++)
            {
                Point root = new Point(31 + 7 * i, -41);
                Point tip = new Point(31 + 11 * i, -73 + 3 * i * i + 2 * Math.Sin(i + chew));
                dc.DrawLine(Crust, root, tip);
                dc.DrawLine(Fry, root, tip);
            }
            dc.DrawGeometry(Red, Fine, Box);
            dc.DrawEllipse(Gold, null, new Point(31, -30), 8, 5);
            dc.Pop();
            ArtHelper.DrawSteamWisps(dc, p.Time, p.EatBlend, -34, -91);
            dc.Pop();
        }
    }
}
