using System;
using System.Windows;
using System.Windows.Media;
using PetNook.Core;

namespace PetNook.UI
{
    /// <summary>
    /// 宠物3：滑板卡皮巴拉「豚豚」—— 忠实还原素材\宠物3\1.jpg：
    /// 温暖焦糖棕毛发与粗手绘墨线、小小圆耳朵、超大淡定白眼眶（小黑豆瞳孔实时追踪鼠标）、
    /// 标志性深棕鼻子与 T 形嘴、脚踩黄轮双翘黑面滑板，支持头顶橘子佛系入定、滑板豚跳、
    /// 丝滑滑行巡航以及贴边伸爪淡定扒拉鼠标。
    /// </summary>
    public sealed class CapybaraArt : IPetCharacterRenderer
    {
        private static readonly Brush InkBrush = Theme.B(0x1C, 0x15, 0x11);
        private static readonly Pen InkPen = ArtHelper.MakePen(InkBrush, 4.8);
        private static readonly Pen ThinInkPen = ArtHelper.MakePen(InkBrush, 3.4);
        private static readonly Pen SnoutLinePen = ArtHelper.MakePen(InkBrush, 3.6);
        private static readonly Pen EyeRimPen = ArtHelper.MakePen(InkBrush, 3.8);
        private static readonly Pen SpeedLinePen = ArtHelper.MakePen(Theme.Alpha(Color.FromRgb(0x1C, 0x15, 0x11), 210), 3.4);
        private static readonly Pen BoardTruckPen = ArtHelper.MakePen(Theme.B(0x3B, 0x35, 0x32), 4.2);
        private static readonly Pen SpokePen = ArtHelper.MakePen(InkBrush, 2.2);
        private static readonly Pen GripPen = ArtHelper.MakePen(Theme.B(0x2F, 0x2B, 0x29), 5.6);
        private static readonly Pen LidPen = ArtHelper.MakePen(InkBrush, 3.2);

        private static readonly Brush FurBodyBrush = ArtHelper.MakeVerticalGradient(
            Color.FromRgb(0xDA, 0xA5, 0x6F),
            Color.FromRgb(0xB4, 0x7A, 0x43),
            -178.0,
            -26.0);
        private static readonly Brush FurHighlightBrush = Theme.Alpha(Color.FromRgb(0xF2, 0xCC, 0x9C), 145);
        private static readonly Brush FurShadowBrush = Theme.Alpha(Color.FromRgb(0x8B, 0x59, 0x2F), 105);
        private static readonly Brush SnoutShadeBrush = Theme.Alpha(Color.FromRgb(0x9A, 0x64, 0x38), 115);
        private static readonly Brush EarOuterBrush = Theme.B(0x5B, 0x38, 0x20);
        private static readonly Brush EarInnerBrush = Theme.B(0xA6, 0x71, 0x47);
        private static readonly Brush PawBrush = Theme.B(0x80, 0x52, 0x2E);
        private static readonly Brush NoseBrush = Theme.B(0x2A, 0x1D, 0x16);
        private static readonly Brush CheekBlushBrush = Theme.Alpha(Color.FromRgb(0xEC, 0x8D, 0x79), 155);

        // 滑板配色（还原 1.jpg：黑面板 + 暖木底边 + 亮黄车轮）
        private static readonly Brush DeckWoodBrush = Theme.B(0xDF, 0x9F, 0x56);
        private static readonly Brush WheelYellowBrush = Theme.B(0xF6, 0xC6, 0x45);
        private static readonly Brush WheelHubBrush = Theme.B(0x36, 0x2E, 0x28);

        // 头顶小橘子（长待机禅定 & 吃橘子）
        private static readonly Brush OrangeBrush = ArtHelper.MakeVerticalGradient(
            Color.FromRgb(0xFF, 0xAA, 0x3D),
            Color.FromRgb(0xEB, 0x76, 0x1D),
            -16.0,
            14.0);
        private static readonly Brush OrangeShineBrush = Theme.Alpha(Color.FromRgb(0xFF, 0xF0, 0xC8), 175);
        private static readonly Brush LeafBrush = Theme.B(0x5E, 0xA4, 0x5B);
        private static readonly Brush ZenGlowBrush = Theme.Alpha(Color.FromRgb(0xFF, 0xDF, 0x8E), 92);

        // 忠实还原素材3：略向前倾的卡皮巴拉滑板剪影（圆润大脑袋 + 饱满颊部 + 敦实屁股）
        private static readonly Geometry BodyGeom = ArtHelper.ParseGeom(
            "M -12,-170 C 20,-174 52,-160 64,-134 C 74,-114 66,-90 40,-84 " +
            "C 50,-66 52,-42 36,-27 C 16,-19 -28,-18 -50,-25 " +
            "C -78,-35 -88,-66 -78,-102 C -68,-134 -44,-154 -22,-166 C -18,-168 -15,-170 -12,-170 Z");

        private static readonly Geometry SnoutShadeGeom = ArtHelper.ParseGeom(
            "M 6,-132 C 18,-138 44,-136 58,-122 C 66,-110 58,-92 36,-88 " +
            "C 16,-86 0,-94 0,-112 C 0,-122 2,-129 6,-132 Z");

        private static readonly Geometry NoseGeom = ArtHelper.ParseGeom(
            "M 22,-124 C 26,-128 38,-128 42,-123 C 44,-119 38,-112 32,-112 C 26,-112 20,-119 22,-124 Z");

        private static readonly Geometry LeafGeom = ArtHelper.ParseGeom(
            "M 0,-14 C 6,-24 16,-24 20,-16 C 14,-10 6,-10 0,-14 Z");

        private static readonly Geometry DeckWoodGeom = ArtHelper.ParseGeom(
            "M -82,-29 Q -62,-20 -36,-20 L 38,-20 Q 64,-20 82,-30 Q 84,-23 66,-14 L -60,-14 Q -82,-15 -84,-23 Z");

        private static readonly Geometry GripTopGeom = ArtHelper.ParseGeom(
            "M -79,-29 Q -60,-22 -34,-22 L 38,-22 Q 62,-22 79,-30");

        public void GetHitBounds(PetPose pose, out double left, out double top, out double right, out double bottom)
        {
            left = -94.0;
            right = 92.0;
            top = -196.0;
            bottom = 8.0;
        }

        public void Draw(DrawingContext dc, PetPose pose)
        {
            double t = pose.Time;
            double li = pose.LongIdleBlend;
            double ap = pose.ApproachBlend;
            double pet = pose.PetBlend;
            double eat = pose.EatBlend;
            double play = pose.PlayBlend;
            double sleep = pose.SleepBlend;
            double walk = pose.WalkBlend;
            double drag = pose.DragBlend;
            double grab = pose.EdgeGrabBlend;
            double edge = pose.EdgeBlend;

            // 地面阴影（贴边时淡出）
            ArtHelper.DrawGroundShadow(dc, pose.AirHeight, 1.20, 1.0 - edge * 0.85);

            // 点击/玩耍时的滑板豚跳（Ollie）与高连击旋转
            double ollieHop = 0.0;
            double boardPitch = 0.0;
            double kickflipSpin = 0.0;
            if (pet > 0.01)
            {
                double e = pose.ActionElapsed;
                double arc = Math.Sin(Math.Min(1.0, e / 0.58) * Math.PI);
                if (arc < 0) arc = 0;
                ollieHop = arc * (24.0 + pose.ComboEnergy * 16.0) * pet;
                boardPitch = -Math.Sin(Math.Min(1.0, e / 0.58) * Math.PI * 2.0) * 14.0 * pet;
                if (pose.ComboEnergy > 0.25 && e < 0.72)
                {
                    kickflipSpin = (e / 0.72) * 360.0 * pose.ComboEnergy;
                }
            }
            if (play > 0.01)
            {
                double pArc = Math.Abs(Math.Sin(pose.ActionElapsed * 4.4));
                ollieHop = Math.Max(ollieHop, pArc * 28.0 * play);
                boardPitch += Math.Sin(pose.ActionElapsed * 4.4) * 15.0 * play;
            }
            if (walk > 0.01)
            {
                boardPitch += Math.Sin(pose.WalkPhase * 0.8) * 3.5 * walk;
            }
            if (drag > 0.01)
            {
                boardPitch += Math.Sin(t * 5.6) * 10.0 * drag;
            }

            // 朝向平滑镜像
            double facing = pose.FacingSmooth;
            double visualFlip = facing < 0 ? -1.0 : 1.0;
            double faceScale = Math.Abs(facing) < 0.85 ? visualFlip * 0.85 : facing;

            double loafDrop = li * 9.0 + sleep * 15.0;
            double loafSx = 1.0 + li * 0.07 + sleep * 0.14;
            double loafSy = 1.0 - li * 0.08 - sleep * 0.18;

            double bodyX = pose.BodyX;
            double bodyY = pose.BodyY - ollieHop;
            double totalTilt = pose.BodyTilt + boardPitch * 0.42 + kickflipSpin;

            // 速度线（滑行或玩耍时在滑板后方淡入）
            double speedAlpha = Math.Max(walk * 0.92, play * 0.75);
            if (speedAlpha > 0.04 && edge < 0.5)
            {
                DrawSpeedLines(dc, t, speedAlpha, visualFlip, bodyY);
            }

            dc.PushTransform(new TranslateTransform(bodyX, bodyY));
            dc.PushTransform(new RotateTransform(totalTilt, 0, -82));
            dc.PushTransform(new ScaleTransform(pose.SquashX, pose.SquashY, 0, -10));

            // 1. 滑板
            double boardDrop = drag * 12.0;
            dc.PushTransform(new TranslateTransform(0, boardDrop));
            dc.PushTransform(new RotateTransform(boardPitch, 0, -14));
            if (visualFlip < 0)
            {
                dc.PushTransform(new ScaleTransform(-1, 1));
            }
            DrawSkateboard(dc, pose.WheelSpin);
            if (visualFlip < 0)
            {
                dc.Pop();
            }
            dc.Pop();
            dc.Pop();

            // 2. 卡皮巴拉主体
            dc.PushTransform(new TranslateTransform(0, loafDrop));
            dc.PushTransform(new ScaleTransform(loafSx * faceScale, loafSy, 0, -24));

            // 踩板双脚（滑行时后脚略微蹬板）
            double kickBack = walk * Math.Sin(pose.WalkPhase) * 9.0;
            DrawFoot(dc, -48 + kickBack, -24 - Math.Max(0, kickBack * 0.45), 17.5);
            DrawFoot(dc, 18, -24, 18.0);

            // 两只小小深棕圆耳朵
            double earTwitch = Math.Sin(t * 2.4) * 2.2 + ap * 5.0 * Math.Sin(t * 9.0);
            DrawEar(dc, 30, -163, 18 + earTwitch * 0.6, 0.88);
            DrawEar(dc, -18, -167, -18 - earTwitch, 1.0);

            // 胖胖主体 + 暖色高光/阴影
            dc.DrawGeometry(FurBodyBrush, null, BodyGeom);
            dc.PushClip(BodyGeom);
            dc.DrawEllipse(FurHighlightBrush, null, new Point(-24, -120), 42, 34);
            dc.DrawEllipse(FurShadowBrush, null, new Point(-18, -24), 78, 25);
            dc.DrawGeometry(SnoutShadeBrush, null, SnoutShadeGeom);
            dc.Pop();
            dc.DrawGeometry(null, InkPen, BodyGeom);

            // 前小爪（正常保持平衡；贴边抓鼠标时隐藏朝鼠标那只爪改为伸长抓爪）
            if (grab < 0.85)
            {
                dc.PushOpacity(1.0 - grab * 0.85);
                double armLift = play * -14.0 + eat * -18.0 + Math.Sin(t * 2.2) * 2.0;
                double armAngle = -10.0 + play * -26.0 + walk * 14.0 + eat * -30.0;
                DrawFrontPaw(dc, 42, -78 + armLift * 0.4, armAngle);
                DrawFrontPaw(dc, -6, -74 + armLift * 0.2, 16.0 + walk * -10.0);
                dc.Pop();
            }

            // 鼻子与标志性 T 形嘴
            DrawSnoutAndMouth(dc, t, eat, pet, sleep);

            // 腮红（点击开心或靠近时淡淡浮现）
            double blushAlpha = ArtHelper.Clamp(pet * 0.78 + ap * 0.35 + play * 0.45, 0, 0.85);
            if (blushAlpha > 0.04)
            {
                dc.PushOpacity(blushAlpha);
                dc.DrawEllipse(CheekBlushBrush, null, new Point(-4, -112), 10.5, 6.2);
                dc.DrawEllipse(CheekBlushBrush, null, new Point(56, -116), 8.5, 5.2);
                dc.Pop();
            }

            // 超大淡定白眼眶 + 实时追踪鼠标的呆萌小瞳孔
            double lookXLocal = pose.EyeLookX * visualFlip;
            double lookYLocal = pose.EyeLookY;
            DrawGooglyEyes(dc, lookXLocal, lookYLocal, pose.Blink, sleep, li, ap);

            // 吃东西时的橘子片
            if (eat > 0.05)
            {
                DrawOrangeSnack(dc, pose.ActionElapsed, eat);
            }

            // 头顶小橘子（长待机禅定、睡觉、或豚跳时弹起）
            double orangePresence = Math.Max(li, Math.Max(sleep * 0.92, pet * 0.78 + play * 0.58));
            if (orangePresence > 0.03)
            {
                double orangeBounce = pet * Math.Abs(Math.Sin(pose.ActionElapsed * 6.0)) * 22.0
                    + play * Math.Abs(Math.Sin(pose.ActionElapsed * 4.4)) * 18.0;
                DrawHeadTangerine(dc, orangePresence, orangeBounce, t, li);
            }

            dc.Pop(); // ScaleTransform (loafSx * faceScale, loafSy)
            dc.Pop(); // TranslateTransform (0, loafDrop)

            // 3. 贴边抓鼠标 / 淡定伸爪扒拉（世界朝向不受镜像干扰，精准抓向鼠标）
            if (grab > 0.04)
            {
                DrawEdgeGrabPaw(dc, pose, grab);
            }

            dc.Pop(); // Squash
            dc.Pop(); // Rotate
            dc.Pop(); // Translate

            // 4. 顶层前景特效
            if (pet > 0.05 && pose.ComboEnergy > 0.2)
            {
                ArtHelper.DrawSparkleStars(dc, t, pose.ComboEnergy, -115.0);
            }
            if (play > 0.05)
            {
                ArtHelper.DrawSparkleStars(dc, t * 1.2, play * 0.85, -125.0);
            }
            if (sleep > 0.05)
            {
                ArtHelper.DrawZzz(dc, t, sleep, 46.0, -150.0);
            }
        }

        internal static void DrawSkateboard(DrawingContext dc, double wheelSpin)
        {
            DrawWheel(dc, -48, -10.5, wheelSpin);
            DrawWheel(dc, 38, -10.5, wheelSpin);

            dc.DrawLine(BoardTruckPen, new Point(-48, -19), new Point(-48, -10.5));
            dc.DrawLine(BoardTruckPen, new Point(38, -19), new Point(38, -10.5));

            dc.DrawGeometry(DeckWoodBrush, ThinInkPen, DeckWoodGeom);
            dc.DrawGeometry(null, GripPen, GripTopGeom);
        }

        private static void DrawWheel(DrawingContext dc, double cx, double cy, double spinRad)
        {
            dc.DrawEllipse(WheelYellowBrush, ThinInkPen, new Point(cx, cy), 11.0, 11.0);
            double dx = Math.Cos(spinRad) * 6.8;
            double dy = Math.Sin(spinRad) * 6.8;
            dc.DrawLine(SpokePen, new Point(cx - dx, cy - dy), new Point(cx + dx, cy + dy));
            dc.DrawLine(SpokePen, new Point(cx + dy, cy - dx), new Point(cx - dy, cy + dx));
            dc.DrawEllipse(WheelHubBrush, null, new Point(cx, cy), 3.6, 3.6);
        }

        internal static void DrawSpeedLines(DrawingContext dc, double t, double alpha, double flip, double bodyY)
        {
            dc.PushOpacity(alpha);
            double dir = -flip;
            for (int i = 0; i < 3; i++)
            {
                double shift = (t * 48.0 + i * 19.0) % 24.0;
                double x0 = dir * (82.0 + i * 8.0 + shift);
                double len = 26.0 - i * 4.5;
                double y = bodyY - 26.0 - i * 16.0;
                dc.DrawLine(SpeedLinePen, new Point(x0, y), new Point(x0 + dir * len, y));
            }
            dc.Pop();
        }

        private static void DrawEar(DrawingContext dc, double cx, double cy, double angle, double scale)
        {
            dc.PushTransform(new TranslateTransform(cx, cy));
            dc.PushTransform(new RotateTransform(angle));
            dc.PushTransform(new ScaleTransform(scale, scale));
            dc.DrawEllipse(EarOuterBrush, ThinInkPen, new Point(0, 0), 11.5, 9.5);
            dc.DrawEllipse(EarInnerBrush, null, new Point(1.5, 1.5), 5.4, 4.2);
            dc.Pop();
            dc.Pop();
            dc.Pop();
        }

        private static void DrawFoot(DrawingContext dc, double cx, double cy, double rx)
        {
            dc.DrawEllipse(PawBrush, ThinInkPen, new Point(cx, cy), rx, 8.5);
            dc.DrawLine(ThinInkPen, new Point(cx + 7, cy + 1), new Point(cx + 13, cy + 4));
            dc.DrawLine(ThinInkPen, new Point(cx + 1, cy + 3), new Point(cx + 7, cy + 6));
        }

        private static void DrawFrontPaw(DrawingContext dc, double cx, double cy, double angle)
        {
            dc.PushTransform(new TranslateTransform(cx, cy));
            dc.PushTransform(new RotateTransform(angle));
            dc.DrawEllipse(PawBrush, ThinInkPen, new Point(0, 0), 13.5, 8.6);
            dc.DrawLine(ThinInkPen, new Point(6, -1), new Point(11, 2));
            dc.DrawLine(ThinInkPen, new Point(3, 3), new Point(8, 5.5));
            dc.Pop();
            dc.Pop();
        }

        private static void DrawSnoutAndMouth(DrawingContext dc, double t, double eat, double pet, double sleep)
        {
            dc.DrawGeometry(NoseBrush, null, NoseGeom);

            if (eat > 0.1)
            {
                double chew = 0.5 + 0.5 * Math.Sin(t * 12.0);
                dc.DrawLine(SnoutLinePen, new Point(32, -112), new Point(32, -98));
                dc.DrawEllipse(NoseBrush, null, new Point(32, -94), 6.5, 3.0 + chew * 4.5);
                return;
            }

            // 标志性呆萌垂直 T 形嘴
            dc.DrawLine(SnoutLinePen, new Point(32, -113), new Point(32, -94));
            double smileLift = pet * 2.5 - sleep * 1.5;
            dc.DrawLine(SnoutLinePen, new Point(24, -94 - smileLift), new Point(40, -94 - smileLift));
        }

        private static void DrawGooglyEyes(DrawingContext dc, double lookX, double lookY, double blink,
            double sleep, double longIdle, double approach)
        {
            Point leftEye = new Point(0, -146);
            Point rightEye = new Point(40, -150);
            double lr = 17.0 + approach * 1.8;
            double rr = 15.5 + approach * 1.6;

            if (sleep > 0.65)
            {
                dc.DrawLine(EyeRimPen, new Point(leftEye.X - 11, leftEye.Y + 2), new Point(leftEye.X + 11, leftEye.Y + 2));
                dc.DrawLine(EyeRimPen, new Point(rightEye.X - 10, rightEye.Y + 2), new Point(rightEye.X + 10, rightEye.Y + 2));
                return;
            }

            double openY = Math.Max(0.14, 1.0 - blink * 0.88 - sleep * 0.72);
            double lry = lr * openY;
            double rry = rr * openY;

            dc.DrawEllipse(Theme.White, EyeRimPen, leftEye, lr, lry);
            dc.DrawEllipse(Theme.White, EyeRimPen, rightEye, rr, rry);

            if (openY > 0.25)
            {
                double maxOffsetL = lr * 0.48;
                double maxOffsetR = rr * 0.48;
                double pxL = leftEye.X + lookX * maxOffsetL;
                double pyL = leftEye.Y + lookY * (lry * 0.45);
                double pxR = rightEye.X + lookX * maxOffsetR;
                double pyR = rightEye.Y + lookY * (rry * 0.45);

                double pupilR = 4.0 + approach * 0.5;
                dc.DrawEllipse(InkBrush, null, new Point(pxL, pyL), pupilR, pupilR);
                dc.DrawEllipse(InkBrush, null, new Point(pxR, pyR), pupilR * 0.95, pupilR * 0.95);
            }

            if (longIdle > 0.08)
            {
                double lidDrop = longIdle * 0.36;
                double lyL = leftEye.Y - lry + lry * 2.0 * lidDrop;
                double lyR = rightEye.Y - rry + rry * 2.0 * lidDrop;
                dc.DrawLine(LidPen, new Point(leftEye.X - lr * 0.88, lyL), new Point(leftEye.X + lr * 0.88, lyL));
                dc.DrawLine(LidPen, new Point(rightEye.X - rr * 0.88, lyR), new Point(rightEye.X + rr * 0.88, lyR));
            }
        }

        private static void DrawHeadTangerine(DrawingContext dc, double alpha, double bounceY, double t, double zen)
        {
            double scale = 0.55 + 0.45 * alpha;
            double cx = 8.0;
            double cy = -182.0 - bounceY + Math.Sin(t * 1.8) * 1.4;

            dc.PushOpacity(ArtHelper.Clamp(alpha, 0, 1));
            if (zen > 0.15)
            {
                dc.DrawEllipse(ZenGlowBrush, null, new Point(cx, cy), 25.0 * zen, 20.0 * zen);
            }
            dc.PushTransform(new TranslateTransform(cx, cy));
            dc.PushTransform(new ScaleTransform(scale, scale));
            dc.PushTransform(new RotateTransform(Math.Sin(t * 1.4) * 4.0));
            dc.DrawEllipse(OrangeBrush, ThinInkPen, new Point(0, 0), 16.5, 13.5);
            dc.DrawEllipse(OrangeShineBrush, null, new Point(-5.5, -4.5), 4.5, 2.8);
            dc.DrawGeometry(LeafBrush, ThinInkPen, LeafGeom);
            dc.Pop();
            dc.Pop();
            dc.Pop();
            dc.Pop();
        }

        private static void DrawOrangeSnack(DrawingContext dc, double elapsed, double eatBlend)
        {
            double chew = Math.Sin(elapsed * 10.0) * 3.5;
            dc.PushOpacity(ArtHelper.Clamp(eatBlend, 0, 1));
            dc.PushTransform(new TranslateTransform(50, -90 + chew));
            dc.DrawEllipse(OrangeBrush, ThinInkPen, new Point(0, 0), 11.0, 9.5);
            dc.DrawGeometry(LeafBrush, ThinInkPen, LeafGeom);
            dc.Pop();
            dc.Pop();
        }

        private static void DrawEdgeGrabPaw(DrawingContext dc, PetPose pose, double grab)
        {
            double side = pose.GrabTargetX >= 0 ? 1.0 : -1.0;
            Point shoulder = new Point(side * 28.0, -76.0);

            double dx = pose.GrabTargetX - shoulder.X;
            double dy = pose.GrabTargetY - shoulder.Y;
            double dist = Math.Sqrt(dx * dx + dy * dy);
            double maxReach = 104.0;
            if (dist > maxReach && dist > 1.0)
            {
                dx = dx / dist * maxReach;
                dy = dy / dist * maxReach;
            }

            double swipe = Math.Sin(pose.GrabSwipePhase);
            double reachRatio = grab * (0.76 + 0.24 * Math.Abs(swipe));
            double perpX = dist > 1.0 ? (-dy / dist) : 0.0;
            double perpY = dist > 1.0 ? (dx / dist) : -1.0;

            Point tip = new Point(
                shoulder.X + dx * reachRatio + perpX * swipe * 12.0 * grab,
                shoulder.Y + dy * reachRatio + perpY * swipe * 12.0 * grab);

            Point ctrl = new Point(
                (shoulder.X + tip.X) * 0.5 + perpX * 12.0 * side,
                (shoulder.Y + tip.Y) * 0.5 - 10.0);

            ArtHelper.DrawCurvedLimb(dc, shoulder, ctrl, tip, 13.5, FurBodyBrush, InkBrush, 4.0);

            double angleDeg = Math.Atan2(tip.Y - shoulder.Y, tip.X - shoulder.X) * 180.0 / Math.PI;
            dc.PushTransform(new TranslateTransform(tip.X, tip.Y));
            dc.PushTransform(new RotateTransform(angleDeg));
            dc.DrawEllipse(PawBrush, ThinInkPen, new Point(2, 0), 12.0, 9.5);
            dc.DrawLine(ThinInkPen, new Point(7, -4), new Point(12, -5));
            dc.DrawLine(ThinInkPen, new Point(8, 0), new Point(13, 0));
            dc.DrawLine(ThinInkPen, new Point(7, 4), new Point(12, 5));
            dc.Pop();
            dc.Pop();

            ArtHelper.DrawGrabSwipeArcs(dc, tip.X, tip.Y, angleDeg, pose.GrabSwipeIntensity, pose.GrabSwipePhase);
        }
    }
}
