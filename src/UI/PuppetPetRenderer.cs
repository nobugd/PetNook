using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PetNook.Core;

namespace PetNook.UI
{
    /// <summary>一个舞台持有一副骨架。身体、头、饰品逐级继承变换，手掌始终在舞台空间求解。</summary>
    internal sealed class PuppetPetRenderer : IPetCharacterRenderer
    {
        private static readonly Brush Ink = Theme.B(39, 26, 22);
        private static readonly Brush Cream = ArtHelper.MakeVerticalGradient(Color.FromRgb(255, 235, 175), Color.FromRgb(249, 206, 133), -178, 0);
        private static readonly Brush Fur = ArtHelper.MakeVerticalGradient(Color.FromRgb(226, 169, 111), Color.FromRgb(167, 99, 56), -167, -18);
        private static readonly Brush Mint = Theme.B(183, 219, 209);
        private static readonly Brush Teal = Theme.B(53, 120, 119);
        private static readonly Brush Toast = Theme.B(135, 83, 53);
        private static readonly Brush Peach = Theme.B(248, 163, 113);
        private static readonly Brush Orange = Theme.B(255, 154, 48);
        private static readonly Brush Navy = Theme.B(32, 77, 102);
        private static readonly Brush Lid = Theme.B(142, 193, 178);
        private static readonly Brush Ivory = Theme.B(255, 238, 182);
        private static readonly Brush Wine = Theme.B(143, 49, 43);
        private static readonly Brush Shirt = Theme.B(193, 130, 52);
        private static readonly Brush Leaf = Theme.B(108, 166, 61);
        private static readonly Brush Glint = Theme.Freeze(255, 245, 198, 165);
        private static readonly Pen Thick = ArtHelper.MakePen(Ink, 6);
        private static readonly Pen Rim = ArtHelper.MakePen(Ink, 3.5);
        private static readonly Pen Fine = ArtHelper.MakePen(Ink, 1.9);
        private static readonly Pen Blue = ArtHelper.MakePen(Navy, 1.6);
        private static readonly Pen Hair = ArtHelper.MakePen(Theme.Freeze(255, 222, 155, 105), 1.3);
        private static readonly Pen Shade = ArtHelper.MakePen(Theme.Freeze(98, 45, 20, 72), 1.1);
        private static readonly Pen[] Outline = { ArtHelper.MakePen(Ink, 32), ArtHelper.MakePen(Ink, 14), ArtHelper.MakePen(Ink, 23) };
        private static readonly Pen[] Skin = { ArtHelper.MakePen(Theme.B(253, 220, 150), 21), ArtHelper.MakePen(Mint, 10), ArtHelper.MakePen(Theme.B(199, 137, 83), 16) };

        private PetPack _pack;
        private Dictionary<string, BitmapSource> _sprites;
        private bool Bear { get { return _pack.CharacterKind == PetCharacterKind.ButterBear; } }
        private bool Squid { get { return _pack.CharacterKind == PetCharacterKind.Squidward; } }
        private static readonly Geometry Swipe = ArtHelper.ParseGeom("M16,-19 Q31,0 16,19 M26,-12 Q35,0 26,12");
        private static readonly Pen SwipeInk = ArtHelper.MakePen(Orange, 2.8);
        private readonly MatrixTransform _swipe = new MatrixTransform();
        private readonly MatrixTransform _body = new MatrixTransform();
        private readonly MatrixTransform _head = new MatrixTransform();
        private readonly RotateTransform _prop = new RotateTransform();
        private readonly RotateTransform _nose = new RotateTransform(0, 0, -128);
        private readonly TranslateTransform _muzzle = new TranslateTransform();
        private readonly RotateTransform _board = new RotateTransform(0, 0, -22);
        private readonly Point[] _hands = new Point[2];
        private readonly PathGeometry[] _arms = new PathGeometry[2];
        private readonly PathGeometry[] _legs = new PathGeometry[4];

        public PuppetPetRenderer()
        {
            // 每条曲线只创建一次，动画时只改控制点。两道圆端描边共用同一路径。
            for (int i = 0; i < 6; i++)
            {
                PathGeometry path = new PathGeometry();
                PathFigure figure = new PathFigure();
                figure.Segments.Add(new QuadraticBezierSegment());
                path.Figures.Add(figure);
                if (i < 2) _arms[i] = path;
                else _legs[i - 2] = path;
            }
        }

        public void Select(PetPack pack)
        {
            if (_pack == pack) return;
            _pack = pack;
            _sprites = SpritePetRenderer.GetSprites(pack.Id);
        }

        public void GetHitBounds(PetPose p, out double left, out double top, out double right, out double bottom)
        {
            left = Squid ? -52 : -83;
            right = -left;
            top = -207;
            bottom = 2;
        }

        public void Draw(DrawingContext dc, PetPose p)
        {
            double free = 1 - p.GripBlend;
            double joy = Math.Max(p.PetBlend, p.PlayBlend) * free * (1 - p.DragBlend);
            double shy = Math.Max(p.ApproachBlend, p.HoverBlend) * (1 - joy) * free * (1 - p.DragBlend);
            Matrix body = Matrix.Identity;
            body.ScaleAt(1 + (p.SquashX - 1) * free, 1 + (p.SquashY - 1) * free, 0, -20);
            body.RotateAt(p.BodyTilt * free, 0, -94);
            // 原画也继承点击弹簧、呼吸和起跳；以脚下为支点延续挥钞和欢跳的节奏。
            double beat = Math.Sin(p.Time * 10) * joy;
            body.RotateAt(beat * (Squid ? 4 : 3), 0, -95);
            body.ScaleAt(1 - beat * 0.018, 1 + beat * 0.024, 0, 0);
            // 滑板、身体和双手共享起跳变换，阴影留在地面。
            double lift = !Squid && !Bear ? p.Ollie * 22 * free : 0;
            if (!Squid && !Bear && p.TrickAngle < 360) body.RotateAt(p.TrickAngle, 0, -100);
            body.Translate(p.BodyX * free, p.BodyY * free - lift);
            _body.Matrix = body;
            ArtHelper.DrawGroundShadow(dc, p.AirHeight + lift, Squid ? 0.7 : 1, free);

            // 全身动作优先，靠近权重只占剩余空间。章鱼哥靠近时保留实时眼神和防御手势。
            double available = free * (1 - p.DragBlend) * (1 - p.WalkBlend);
            double pet = joy * (1 - p.WalkBlend);
            // 抑制阻尼尾段的重影，起落两端保持连续。
            pet = pet * pet * (3 - 2 * pet);
            double approach = Squid ? 0 : shy * (1 - p.WalkBlend)
                * (1 - p.SleepBlend) * (1 - p.EatBlend) * (1 - p.LongIdleBlend);
            approach = approach * approach * (3 - 2 * approach);
            dc.PushTransform(_body);
            double total = Emote(dc, p, "sleep", p.SleepBlend * available)
                + Emote(dc, p, "eat", p.EatBlend * available)
                + Emote(dc, p, "long_idle", p.LongIdleBlend * available)
                + Emote(dc, p, "approach", approach)
                + Emote(dc, p, "pet", pet);
            dc.Pop();

            // 粒子单独画在最上层，原画完全显现后仍会继续飘动。
            if (total < 0.999)
            {
                dc.PushOpacity(1 - total);
                DrawRig(dc, p, body, free, shy, joy);
                dc.Pop();
            }
            if (joy <= 0.005) return;
            if (Squid) SquidwardArt.DrawMoney(dc, p, joy);
            else
            {
                if (Bear) ArtHelper.DrawFloatingHearts(dc, p.ActionElapsed, joy, 4, -159);
                ArtHelper.DrawSparkleStars(dc, p.Time, Bear ? joy * p.ComboEnergy : joy, -139 - lift);
            }
        }

        private void DrawRig(DrawingContext dc, PetPose p, Matrix body, double free, double shy, double joy)
        {
            Matrix head = Matrix.Identity;
            // 全身时收窄头部并让出颈部，探头时再向前靠近，保持眼睛在裁剪线之上。
            if (Squid) head.ScaleAt(1 - 0.28 * free, 1 - 0.19 * free, 0, -175);
            // 滑板上身体侧向、重心靠后；扒边时平滑转正，让两只前爪对称落在边缘上。
            if (!Bear && !Squid)
            {
                head.ScaleAt(1 - 0.22 * free, 1 - 0.12 * free, 0, -149);
                head.RotateAt(-6 * free * p.FacingSmooth, 0, -136);
                head.Translate(22 * free * p.FacingSmooth, 8 * free);
            }
            head.RotateAt(p.HeadTilt, 0, -125);
            head.Translate(p.HeadOffsetX, p.HeadOffsetY);
            head.Append(body);
            _head.Matrix = head;
            _prop.CenterY = Squid ? -171 : -174;
            _prop.Angle = p.PropTilt;
            dc.PushTransform(_body);
            if (Squid) DrawShirt(dc, p);
            else if (Bear)
            {
                // 腿根藏入肚皮，拖动时两脚反相蹬动。
                for (int s = -1; s <= 1; s += 2)
                {
                    double kick = s * Math.Sin(p.Time * 10);
                    dc.DrawEllipse(Cream, Thick, new Point(s * (31 + 6 * p.DragBlend),
                        -14 + (14 + kick * 7) * p.DragBlend), 13, 12);
                }
                dc.DrawGeometry(Cream, Thick, Belly);
            }
            else DrawSkater(dc, p);
            dc.Pop();

            for (int i = 0; i < 2; i++) DrawArm(dc, p, i, shy, joy);
            dc.PushTransform(_head);
            if (Squid) DrawSquid(dc, p, shy, joy);
            else if (Bear) DrawBear(dc, p, shy, joy);
            else DrawCapy(dc, p, free * p.FacingSmooth, shy, joy);
            dc.Pop();
            for (int i = 0; i < 2; i++) DrawHand(dc, p, i, shy);
            if (Squid && joy > 0.005 && !_sprites.ContainsKey("pet"))
            {
                dc.PushTransform(new TranslateTransform(_hands[0].X, _hands[0].Y));
                SquidwardArt.DrawCashStack(dc, joy, Math.Sin(p.Time * 11), p.ComboEnergy);
                dc.Pop();
            }
        }

        private double Emote(DrawingContext dc, PetPose p, string key, double weight)
        {
            BitmapSource image;
            if (weight < 0.001 || !_sprites.TryGetValue(key, out image)) return 0;
            dc.PushOpacity(weight);
            double size = key == "pet" || key == "approach" ? (Bear ? 246 : 238) : 230;
            dc.DrawImage(image, new Rect(-size / 2, 10 - size, size, size));
            // 呼吸气泡、杯沿热气和音符在原画层上独立运动。
            if (key == "sleep")
            {
                ArtHelper.DrawZzz(dc, p.Time, 1, 49, -139);
                double r = 3 + 2 * p.Breath;
                dc.DrawEllipse(Glint, null, new Point(Squid ? -64 : Bear ? -53 : 56, Squid ? -64 : -56), r, r);
            }
            else if (key == "eat")
            {
                ArtHelper.DrawSteamWisps(dc, p.Time, 1, Squid ? -43 : 40, -119);
                dc.DrawEllipse(Glint, null, new Point(Squid ? -39 : 41, -86 + 2 * p.Breath), 3, 1.6);
            }
            else if (key == "long_idle")
            {
                if (Squid) SpritePetRenderer.DrawMusicalNotes(dc, p.Time, 1, -52, -122);
                else ArtHelper.DrawSparkleStars(dc, p.Time, 0.6, Bear ? -93 : -164);
            }
            dc.Pop();
            return weight;
        }

        private static void Curve(DrawingContext dc, PathGeometry path, Point a, Point bend, Point b, int kind)
        {
            PathFigure figure = path.Figures[0];
            QuadraticBezierSegment segment = (QuadraticBezierSegment)figure.Segments[0];
            figure.StartPoint = a;
            segment.Point1 = bend;
            segment.Point2 = b;
            dc.DrawGeometry(null, Outline[kind], path);
            dc.DrawGeometry(null, Skin[kind], path);
        }

        private void DrawArm(DrawingContext dc, PetPose p, int i, double shy, double joy)
        {
            int s = i * 2 - 1;
            double wave = Math.Sin(p.Time * 11 + i * 2);
            double x = Squid ? 29 : Bear ? 62 - shy * (44 + 2 * Math.Sin(p.Time * 7)) : 37;
            double y = Squid ? -65 : Bear ? -58 - shy * 17 : -66;
            Point shoulder = _body.Transform(new Point(s * (Squid ? 19 : 43), Squid ? -82 : -89));
            if (!Bear && !Squid)
            {
                x += s * p.FacingSmooth * 23;
                y -= s * p.FacingSmooth * 7;
                shoulder.X += p.FacingSmooth * 14;
            }
            if (Squid)
            {
                x += 14 * shy + (27 + 14 * wave) * p.DragBlend;
                y -= 39 * shy + (33 + 35 * wave) * p.DragBlend;
            }
            Point rest = _body.Transform(new Point(s * (x + joy * (29 + wave * 6)),
                y - joy * (55 + wave * 13) + s * p.WalkBlend * 10 * Math.Sin(p.WalkPhase)));
            Point grip = i == 0 ? new Point(p.LeftHandX, p.LeftHandY) : new Point(p.RightHandX, p.RightHandY);
            Point hand = rest + (grip - rest) * p.GripBlend;
            _hands[i] = hand;
            Point elbow = shoulder + (hand - shoulder) * 0.5;
            elbow.X += s * (12 + Math.Abs(hand.Y - shoulder.Y) * 0.36);
            elbow.Y += 10 + 8 * shy + 4 * wave * joy;
            Curve(dc, _arms[i], shoulder, elbow, hand, (int)_pack.CharacterKind);
        }

        private void DrawHand(DrawingContext dc, PetPose p, int i, double shy)
        {
            Point h = _hands[i];
            int s = i * 2 - 1;
            double reach = p.GripBlend - (i == 0 ? p.LeftHandPlant : p.RightHandPlant);
            // 伸手时把同一条曲线渐移至脸前，鼠标掠过眼睛时腕部仍与肩相连。
            if (reach > 0.001)
            {
                dc.PushOpacity(Math.Min(1, reach * 4));
                dc.DrawGeometry(null, Outline[(int)_pack.CharacterKind], _arms[i]);
                dc.DrawGeometry(null, Skin[(int)_pack.CharacterKind], _arms[i]);
                dc.Pop();
            }
            if (Bear)
            {
                dc.DrawEllipse(Cream, Thick, h, 15, 13);
                if (p.GripBlend > 0.01)
                {
                    dc.PushOpacity(p.GripBlend);
                    for (int j = -1; j <= 1; j += 2)
                        dc.DrawLine(Rim, new Point(h.X + j * 5, h.Y + 1), new Point(h.X + j * 6, h.Y + 8));
                    dc.Pop();
                }
                if (shy > 0.01)
                {
                    Point tip = new Point(h.X - s * 14 * shy, h.Y - 4);
                    dc.DrawEllipse(Cream, Rim, tip, 6 * shy, 5 * shy);
                    dc.DrawEllipse(Cream, null, new Point(h.X - s * 10 * shy, h.Y - 3), 7, 6);
                }
            }
            else if (Squid)
            {
                // 拇指向内弯，指尖随抬手转向，腕根始终覆盖触手末端。
                Matrix palm = Matrix.Identity;
                palm.Scale(s, 1);
                double plant = i == 0 ? p.LeftHandPlant : p.RightHandPlant;
                double relaxed = (1 - p.GripBlend) * (1 - shy) * (1 - p.DragBlend);
                palm.Rotate(s * (126 * plant + 112 * relaxed + 32 * reach - 18 * shy));
                palm.Translate(h.X, h.Y);
                _palms[i].Matrix = palm;
                dc.PushTransform(_palms[i]);
                dc.DrawGeometry(Mint, Fine, TentacleHand);
                dc.DrawGeometry(null, Fine, FingerFold);
                dc.Pop();
            }
            else
            {
                dc.DrawEllipse(Toast, Rim, h, 13, 10);
                for (int j = -1; j <= 1; j++)
                {
                    Point toe = new Point(h.X + j * 7, h.Y + 3 - j * j);
                    dc.DrawEllipse(Toast, Fine, toe, 3.8, 6);
                }
                dc.DrawEllipse(Toast, null, new Point(h.X, h.Y - 2), 11, 5);
            }
            if (reach > 0.05)
            {
                Matrix arc = Matrix.Identity;
                arc.Scale(s, 1);
                arc.Rotate(s * (-36 + 20 * Math.Sin(p.GrabSwipePhase)));
                arc.Translate(h.X, h.Y);
                _swipe.Matrix = arc;
                dc.PushTransform(_swipe);
                dc.PushOpacity(reach * (0.72 + 0.28 * Math.Cos(p.GrabSwipePhase)));
                dc.DrawGeometry(null, SwipeInk, Swipe);
                dc.Pop();
                dc.Pop();
            }
        }

        // 奶油熊的头和身体在颈部留出重叠区，转头时仍保持连续的软轮廓。
        private static readonly Geometry Belly = ArtHelper.ParseGeom("M-44,-120 C-68,-92 -75,-37 -46,-21 L-45,-7 Q-44,0 -19,-4 L-16,-16 Q0,-13 16,-16 L19,-4 Q44,0 45,-7 L46,-21 C75,-37 68,-92 44,-120 Z");
        private static readonly Geometry BearFace = ArtHelper.ParseGeom("M-53,-143 C-46,-188 46,-188 53,-143 C80,-92 42,-82 0,-84 C-42,-82 -80,-92 -53,-143 Z");
        private static readonly Geometry Crown = ArtHelper.ParseGeom("M-20,-174 L-21,-194 Q-21,-198 -11,-191 L-2,-201 Q0,-204 3,-201 L12,-191 Q23,-199 22,-192 L20,-174 Q0,-178 -20,-174Z");
        private static readonly Geometry Smile = ArtHelper.ParseGeom("M0,-126 V-119 Q-6,-113 -11,-119 M0,-119 Q6,-113 11,-119");
        private static readonly Geometry Grin = ArtHelper.ParseGeom("M-15,-119 Q0,-117 15,-119 C15,-97 -15,-97 -15,-119 Z");

        private static readonly Brush Rose = Theme.B(255, 117, 125);
        private static readonly Geometry HappyEyes = ArtHelper.ParseGeom("M-30,-132 Q-21,-148 -12,-132 M12,-132 Q21,-148 30,-132");
        private static readonly Geometry Crescent = ArtHelper.ParseGeom("M-9,-2 Q-8,-12 2,-10 Q-5,-8 -5,-2 Z");

        private void DrawBear(DrawingContext dc, PetPose p, double shy, double joy)
        {
            double grab = Math.Min(1, p.EdgeGrabBlend / 0.45);
            double sparkle = Math.Max(shy, 0.7 * grab);
            double surprise = p.DragBlend;
            dc.PushTransform(_prop);
            dc.DrawGeometry(Orange, Thick, Crown);
            dc.DrawEllipse(Glint, null, new Point(-13, -185), 2.5, 3);
            dc.Pop();
            for (int s = -1; s <= 1; s += 2)
            {
                double y = -158 + s * p.SecondaryLag * 0.34;
                dc.DrawEllipse(Cream, Thick, new Point(s * 44, y), 18, 18);
                dc.DrawEllipse(Peach, null, new Point(s * 43, y), 9, 9);
            }
            dc.DrawGeometry(Cream, Thick, BearFace);
            for (int i = 0; i < 19; i++)
                dc.DrawEllipse(Glint, null, new Point(i * 4 - 36, -151 - (i * 7 % 13)), 0.9, 0.7);
            for (int s = -1; s <= 1; s += 2)
            {
                double x = s * 21 + p.EyeLookX * 4;
                double y = -134 + p.EyeLookY * 4;
                double open = 1 - p.Blink * 0.91;
                dc.DrawEllipse(Peach, null, new Point(s * 39, -118 - joy * 3), 10 + shy * 2, 9);
                dc.PushOpacity(Math.Max(joy, shy) * 0.78);
                dc.DrawEllipse(Rose, null, new Point(s * 39, -118 - joy * 3), 11, 9);
                dc.Pop();
                dc.PushOpacity(1 - joy);
                dc.DrawEllipse(Ink, null, new Point(x, y), 4.4 + 8.7 * sparkle + 3 * surprise, (5 + 10 * sparkle + 5 * surprise) * open);
                dc.DrawEllipse(Brushes.White, null, new Point(x + 4, y + 5 * open), 3 * sparkle, 3 * sparkle * open);
                if (sparkle > 0.01)
                {
                    dc.PushTransform(new TranslateTransform(x, y));
                    dc.PushTransform(new ScaleTransform(sparkle, sparkle * open));
                    dc.DrawGeometry(Brushes.White, null, Crescent);
                    dc.Pop();
                    dc.Pop();
                }
                dc.Pop();
            }
            dc.DrawEllipse(Ink, null, new Point(0, -127), 6, 4);
            dc.PushOpacity((1 - joy) * (1 - surprise) * (1 - grab));
            dc.DrawGeometry(null, Rim, Smile);
            dc.Pop();
            dc.PushOpacity(joy);
            dc.DrawGeometry(null, Thick, HappyEyes);
            dc.DrawGeometry(Brushes.White, Rim, Grin);
            dc.Pop();
            dc.PushOpacity(Math.Max(surprise, grab));
            dc.DrawEllipse(Wine, Rim, new Point(0, -113), 6 + 3 * grab, 7 + 2 * surprise);
            dc.DrawEllipse(Rose, null, new Point(0, -110), 5 * grab, 2 * grab);
            dc.Pop();
        }

        // 沿用素材中的细颈、长腿与窄袖比例，四条触脚各自有步态相位。
        private static readonly Geometry Polo = ArtHelper.ParseGeom("M-6,-95 L-24,-87 L-25,-77 L-14,-77 L-19,-55 Q0,-49 19,-55 L14,-77 L25,-77 L24,-87 L6,-95Z");
        private static readonly Geometry Collar = ArtHelper.ParseGeom("M-10,-94 L-6,-83 L0,-89 L6,-83 L10,-94 L6,-97 L0,-90 L-6,-97 Z");
        private static readonly Geometry Skull = ArtHelper.ParseGeom("M-26,-123 C-76,-132 -47,-179 0,-174 C50,-178 72,-131 26,-123 C28,-113 32,-106 23,-99 C10,-89 -12,-89 -23,-99 Q-29,-104 -26,-123 Z");
        private static readonly Geometry Brow = ArtHelper.ParseGeom("M-22,-149 C-6,-141 3,-159 20,-147 M-14,-155 Q-6,-152 0,-157");
        private static readonly Geometry Nose = ArtHelper.ParseGeom("M-5,-126 C-10,-117 -19,-86 0,-86 C19,-86 10,-117 5,-126 Q0,-132 -5,-126Z");
        private static readonly Geometry Hat = ArtHelper.ParseGeom("M-16,-174 L-23,-196 C-27,-214 -5,-220 -1,-202 L6,-180Z");
        private static readonly Geometry Visor = ArtHelper.ParseGeom("M-17,-173 Q-15,-184 -3,-182 Q10,-200 18,-186 Q22,-181 14,-173 Q0,-176 -17,-173Z");
        private static readonly Geometry Anchor = ArtHelper.ParseGeom("M-13,-203 L-9,-190 M-16,-198 L-8,-200 M-15,-193 Q-8,-185 -5,-196");
        private static readonly Geometry TentacleHand = ArtHelper.ParseGeom("M-5,4 C-11,1 -13,-7 -9,-9 Q-6,-10 -4,-5 C-4,-12 -7,-16 -3,-17 Q1,-18 3,-10 Q4,-14 7,-13 C13,-10 12,3 5,6 Q0,9 -5,4 Z");
        private static readonly Geometry FingerFold = ArtHelper.ParseGeom("M-4,-5 Q1,-4 1,0 M3,-10 Q5,-8 5,-5");
        private static readonly Geometry EyeOval = ArtHelper.ParseGeom("M0,-18 A12,18 0 1 1 0,18 A12,18 0 1 1 0,-18 Z");
        private static readonly Geometry UpperLid = ArtHelper.ParseGeom("M-15,-42 H15 V2 Q0,-4 -15,2 Z");
        private static readonly Geometry Crease = ArtHelper.ParseGeom("M-11,4 Q-1,-7 11,4 M-9,7 Q0,0 9,7");
        private readonly MatrixTransform[] _palms = { new MatrixTransform(), new MatrixTransform() };
        private readonly TranslateTransform[] _eyes = { new TranslateTransform(-12, -124), new TranslateTransform(12, -124) };
        private readonly TranslateTransform _lid = new TranslateTransform();

        private void DrawShirt(DrawingContext dc, PetPose p)
        {
            for (int i = 0; i < 4; i++)
            {
                int s = i % 2 == 0 ? -1 : 1;
                double x = s * (i < 2 ? 24 : 10);
                double wave = Math.Sin(p.Time * 3 + i * 2) * 2 + p.DragBlend * 16 * Math.Sin(p.Time * 10 + i * 1.5) + Math.Sin(p.WalkPhase + i * 2) * 9 * p.WalkBlend;
                Point tip = new Point(x + wave, -8 - Math.Abs(wave));
                Curve(dc, _legs[i], new Point(s * 7, -53), new Point(s * 3 - wave, 0), tip, 1);
                dc.DrawEllipse(Lid, null, tip, 3, 2);
            }
            dc.DrawEllipse(Mint, Fine, new Point(0, -54), 14, 12);
            dc.DrawRoundedRectangle(Mint, Fine, new Rect(-4, -126, 8, 42), 4, 4);
            dc.DrawGeometry(Shirt, Fine, Polo);
            dc.DrawGeometry(Orange, Fine, Collar);
        }

        private static readonly Geometry Laugh = ArtHelper.ParseGeom("M-23,-109 Q0,-105 23,-112 C22,-74 -20,-72 -23,-109Z");
        private static readonly Geometry Teeth = ArtHelper.ParseGeom("M-21,-108 Q0,-104 21,-110 L19,-102 Q0,-96 -19,-101Z");
        private static readonly Geometry Scowl = ArtHelper.ParseGeom("M-24,-137 Q-14,-136 -2,-129 M2,-129 Q14,-136 24,-137 M-20,-99 Q-6,-108 18,-102");
        private static readonly Geometry Smirk = ArtHelper.ParseGeom("M-18,-102 Q9,-92 23,-109 M20,-110 L25,-107");

        private void DrawSquid(DrawingContext dc, PetPose p, double wary, double joy)
        {
            dc.PushTransform(_prop);
            dc.DrawGeometry(Brushes.White, Fine, Hat);
            dc.DrawGeometry(null, Blue, Anchor);
            dc.DrawEllipse(null, Blue, new Point(-13, -205), 2, 2);
            dc.DrawGeometry(Navy, Fine, Visor);
            dc.Pop();
            dc.DrawGeometry(Mint, Fine, Skull);
            for (int i = -3; i <= 3; i++)
                dc.DrawEllipse(Teal, null, new Point(i * 11, -168 + i * i * 1.5), 1.6, 1);
            double drag = p.DragBlend;
            double grab = Math.Min(1, p.EdgeGrabBlend / 0.45);
            double narrow = Math.Max(wary, grab);
            double closed = Math.Max(p.Blink, joy);
            dc.DrawGeometry(null, Fine, Brow);
            // 眼白、瞳孔和上下眼皮共用一条椭圆边界。闭眼时保留完整的青绿色眼睑和内侧笑纹。
            _lid.Y = ArtHelper.Lerp(-3 + 8 * narrow - 16 * drag, 21, closed);
            for (int i = 0; i < 2; i++)
            {
                dc.PushTransform(_eyes[i]);
                dc.PushClip(EyeOval);
                dc.DrawGeometry(Ivory, null, EyeOval);
                dc.DrawRoundedRectangle(Wine, null, new Rect(-3 + 5 * p.EyeLookX,
                    -3 + 4 * p.EyeLookY + 5 * narrow - 3 * drag, 6, 11), 1, 1);
                dc.PushTransform(_lid);
                dc.DrawGeometry(Lid, Fine, UpperLid);
                dc.Pop();
                dc.PushOpacity(closed);
                dc.DrawGeometry(null, Fine, Crease);
                dc.Pop();
                dc.Pop();
                dc.DrawGeometry(null, Fine, EyeOval);
                dc.Pop();
            }
            dc.PushOpacity(1 - joy);
            dc.PushOpacity((1 - narrow) * (1 - drag));
            dc.DrawLine(Fine, new Point(-19, -101), new Point(19, -101));
            dc.Pop();
            dc.PushOpacity(wary);
            dc.DrawGeometry(null, Rim, Scowl);
            dc.Pop();
            dc.PushOpacity(grab);
            dc.DrawGeometry(null, Rim, Smirk);
            dc.Pop();
            dc.PushOpacity(drag);
            dc.DrawEllipse(Wine, Rim, new Point(0, -99), 10, 13);
            dc.Pop();
            dc.Pop();
            dc.PushOpacity(joy);
            dc.DrawGeometry(Wine, Rim, Laugh);
            dc.DrawGeometry(Brushes.White, Fine, Teeth);
            dc.DrawEllipse(Rose, null, new Point(0, -90), 10, 4);
            dc.Pop();
            // 大笑和惊呼时鼻尖甩向侧面，避免遮住嘴型。
            _nose.Angle = -p.SecondaryLag * 1.4 + 4 * Math.Sin(p.Time * 2) + 58 * Math.Max(joy, drag) + 23 * narrow;
            dc.PushTransform(new TranslateTransform(0, 9 * Math.Max(joy, drag) + 5 * narrow));
            dc.PushTransform(_nose);
            dc.DrawGeometry(Mint, Fine, Nose);
            dc.Pop();
            dc.Pop();
        }

        private static readonly Geometry Haunch = ArtHelper.ParseGeom("M-17,-127 C-43,-111 -86,-84 -66,-44 Q-61,-28 -47,-30 L-48,-22 L-23,-22 L-28,-32 Q0,-27 27,-34 L24,-22 L48,-23 L43,-33 C75,-74 43,-106 24,-123 Q3,-140 -17,-127Z");
        private static readonly Geometry CapyFace = ArtHelper.ParseGeom("M-56,-132 Q-39,-178 -3,-175 Q42,-178 55,-134 Q72,-116 69,-111 L65,-113 Q77,-77 40,-77 L-41,-77 Q-76,-80 -65,-113 L-70,-110Z");
        private static readonly Geometry Snout = ArtHelper.ParseGeom("M-14,-105 L-9,-101 M14,-105 L9,-101 M0,-97 L0,-81 M-6,-81 L6,-81");
        private static readonly Geometry Sprout = ArtHelper.ParseGeom("M0,-196 Q3,-208 16,-207 Q13,-198 0,-196Z");

        private void DrawSkater(DrawingContext dc, PetPose p)
        {
            double speed = Math.Max(p.WalkBlend, p.PlayBlend);
            if (speed > 0.01) CapybaraArt.DrawSpeedLines(dc, p.Time, speed, p.FacingSmooth, 0);
            _board.Angle = -3 + 5 * speed * Math.Sin(p.Time * 5);
            // 拖动时滑板独立悬摆，起跳时板头先抬起再回正。
            _board.Angle += 15 * p.DragBlend * Math.Sin(p.Time * 5) - 8 * p.Ollie;
            dc.PushTransform(_board);
            CapybaraArt.DrawSkateboard(dc, p.WheelSpin);
            dc.Pop();
            // 滑行时脚跟随板面，拖动时身体保持直立。
            dc.PushTransform(new RotateTransform(_board.Angle * (1 - p.DragBlend), 0, -22));
            dc.DrawGeometry(Fur, Rim, Haunch);
            for (int i = 0; i < 65; i++)
            {
                double x = i * 31 % 105 - 52;
                double y = -88 + i * 13 % 45;
                dc.DrawLine(i % 2 == 0 ? Hair : Shade, new Point(x, y), new Point(x - p.FacingSmooth * 4, y + 6));
            }
            for (int s = -1; s <= 1; s += 2)
                dc.DrawEllipse(Toast, Rim, new Point(s * 37, -25), 14, 4);
            dc.Pop();
        }

        private void DrawCapy(DrawingContext dc, PetPose p, double side, double alert, double joy)
        {
            for (int s = -1; s <= 1; s += 2)
            {
                double twitch = Math.Pow(Math.Max(0, Math.Sin(p.Time * 3 + s)), 12);
                dc.DrawEllipse(Toast, Rim, new Point(s * (42 + 3 * twitch), -165 - 4 * twitch - 6 * alert), 10, 11);
            }
            dc.DrawGeometry(Fur, Rim, CapyFace);
            // 细毛沿两颊向外生长，位置固定在头部坐标内，避免逐帧随机噪点。
            for (int i = 0; i < 96; i++)
            {
                double x = (i * 37 % 103) - 51;
                double y = -165 + (i * 23 % 78) + x * x * 0.012;
                if (y < -91) dc.DrawLine(i % 3 == 0 ? Shade : Hair, new Point(x, y), new Point(x * 1.09, y + 5));
            }
            _muzzle.X = 22 * side;
            _muzzle.Y = -3 * Math.Abs(side);
            dc.PushTransform(_muzzle);
            dc.DrawEllipse(Toast, null, new Point(0, -98), 24, 21);
            dc.DrawGeometry(null, Rim, Snout);
            dc.PushOpacity(joy);
            dc.DrawLine(Rim, new Point(5, -81), new Point(11, -86));
            dc.DrawLine(Rim, new Point(-5, -81), new Point(-11, -86));
            dc.Pop();
            dc.Pop();
            for (int s = -1; s <= 1; s += 2)
            {
                dc.PushOpacity(Math.Max(0.48 * alert, 0.76 * joy));
                dc.DrawEllipse(Rose, null, new Point(s * 43 + side * 6, -116), 11, 6);
                dc.Pop();
                double open = 1 - 0.96 * p.Blink;
                double radius = 15 + 3 * p.DragBlend;
                double look = 9 + 2 * Math.Max(alert, p.EdgeGrabBlend);
                double x = s * 30 + side * 12, y = -140 + s;
                dc.DrawEllipse(Brushes.White, Rim, new Point(x, y), radius, radius * open);
                dc.DrawEllipse(Ink, null, new Point(x + p.EyeLookX * look - s, y + p.EyeLookY * look * open), 3.4, 3.4 * open);
            }
            dc.PushTransform(_prop);
            // 果实、蒂和叶片共用位移，空中不会分离。
            dc.PushTransform(new TranslateTransform(0, -22 * p.Ollie - 6 * joy * Math.Abs(Math.Sin(p.Time * 6))));
            double bounce = 1.4 * p.Breath - 5 * p.ClickPulse;
            dc.DrawEllipse(Orange, Rim, new Point(0, -184 + bounce), 16, 13);
            dc.DrawEllipse(Glint, null, new Point(-7, -189 + bounce), 3, 4);
            dc.DrawLine(Fine, new Point(0, -195 + bounce), new Point(-3, -203));
            dc.DrawGeometry(Leaf, Fine, Sprout);
            dc.Pop();
            dc.Pop();
        }
    }
}

