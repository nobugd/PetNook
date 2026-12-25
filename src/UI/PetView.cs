using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PetNook.Core;

namespace PetNook.UI
{
    /// <summary>
    /// 桌宠渲染舞台：通过 PetMotionController 驱动 3 只全新手绘级内置角色、经典团子与外部素材包，
    /// 支持自适应帧率节流（互动 60fps / 静息降频）与精准角色碰撞区（周围留白完全鼠标穿透）。
    /// </summary>
    public sealed class PetView : FrameworkElement
    {
        /// <summary>宠物绘制的设计舞台边长：越大，窗口内宠物越精致且四周留出充足伸爪/特效空间。</summary>
        internal const double DesignStage = 340.0;

        private readonly PetSession _session;
        private readonly bool _isPreview;
        private readonly PetMotionController _motion;
        private readonly PuppetPetRenderer _puppet = new PuppetPetRenderer();
        private readonly IPetCharacterRenderer _butterBearSprite;
        private readonly IPetCharacterRenderer _squidwardSprite;
        private readonly IPetCharacterRenderer _capybaraSprite;
        private readonly IPetCharacterRenderer _butterBearVector;
        private readonly IPetCharacterRenderer _squidwardVector;
        private readonly IPetCharacterRenderer _capybaraVector;

        private bool _hooked;
        private DockSide _edgeOrientation;
        private DockSide _lastOrientation;
        private readonly MatrixTransform _stage = new MatrixTransform();
        private readonly RectangleGeometry _clip = new RectangleGeometry();
        private Rect? _edgeClipRect;
        private long _lastRenderTicks;

        /// <summary>贴在任意一条边时的朝向（Bottom 正立、Top 倒挂、Left 顺时针 90° 趴左边、Right 逆时针 90° 趴右边）。</summary>
        public DockSide EdgeOrientation
        {
            get { return _edgeOrientation; }
            set
            {
                if (_edgeOrientation != value)
                {
                    _edgeOrientation = value;
                    if (value != DockSide.None) _lastOrientation = value;
                    InvalidateVisual();
                }
            }
        }

        /// <summary>贴边或扒任务栏时的边缘裁剪框（窗口局部 DIP 坐标），确保躲藏部分真正藏在任务栏/屏幕边后方。</summary>
        public Rect? EdgeClipRect
        {
            get { return _edgeClipRect; }
            set
            {
                if (_edgeClipRect != value)
                {
                    _edgeClipRect = value;
                    InvalidateVisual();
                }
            }
        }

        /// <summary>兼容旧属性：贴在上边缘时上下翻转绘制。</summary>
        public bool FlipVertical
        {
            get { return _edgeOrientation == DockSide.Top; }
            set
            {
                EdgeOrientation = value ? DockSide.Top : DockSide.None;
            }
        }

        public PetMotionController Motion
        {
            get { return _motion; }
        }

        public PetView(PetSession session)
            : this(session, false)
        {
        }

        public PetView(PetSession session, bool isPreview)
        {
            _session = session;
            _isPreview = isPreview;
            _motion = new PetMotionController();
            _butterBearVector = new ButterBearArt();
            _squidwardVector = new SquidwardArt();
            _capybaraVector = new CapybaraArt();
            _butterBearSprite = new SpritePetRenderer(PetPack.ButterBearId, PetCharacterKind.ButterBear, _butterBearVector);
            _squidwardSprite = new SpritePetRenderer(PetPack.SquidwardId, PetCharacterKind.Squidward, _squidwardVector);
            _capybaraSprite = new SpritePetRenderer(PetPack.CapybaraId, PetCharacterKind.Capybara, _capybaraVector);

            IsHitTestVisible = !isPreview;
            Focusable = false;
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
            Hook();
        }

        private void Hook()
        {
            if (_hooked)
            {
                return;
            }
            Loaded += OnLoaded;
            Unloaded += OnUnloaded;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (!_hooked)
            {
                _lastRenderTicks = Stopwatch.GetTimestamp();
                CompositionTarget.Rendering += OnRendering;
                _hooked = true;
            }
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            if (_hooked)
            {
                CompositionTarget.Rendering -= OnRendering;
                _hooked = false;
            }
        }

        private void OnRendering(object sender, EventArgs e)
        {
            if (!IsVisible)
            {
                return;
            }
            long now = Stopwatch.GetTimestamp();
            if (_lastRenderTicks != 0)
            {
                double ms = (now - _lastRenderTicks) * 1000.0 / Stopwatch.Frequency;
                double minIntervalMs = IsHighActivity() ? 15.0 : 34.0;
                if (ms < minIntervalMs)
                {
                    return;
                }
            }
            double dt = _lastRenderTicks == 0 ? 0.016 : (now - _lastRenderTicks) / (double)Stopwatch.Frequency;
            _lastRenderTicks = now;

            _motion.Step(_session, dt, _isPreview);
            InvalidateVisual();
        }

        private bool IsHighActivity()
        {
            if (_session == null)
            {
                return false;
            }
            if (_isPreview)
            {
                return _session.Action != PetAction.Idle && _session.Action != PetAction.Sleep;
            }
            if (_session.Action != PetAction.Idle && _session.Action != PetAction.LongIdle && _session.Action != PetAction.Sleep)
            {
                return true;
            }
            if (_session.CursorApproaching || _session.EdgeMode == DockMode.Grabbing || _session.EdgeMode == DockMode.Peeking)
            {
                return true;
            }
            if (_session.CursorTracked && _session.CursorDistance < 260.0)
            {
                return true;
            }
            return false;
        }

        /// <summary>供渲染测试与截图工具调用：按当前或预热好的姿态直接绘制。</summary>
        public void RenderWithCurrentPose(DrawingContext dc, double width, double height)
        {
            RenderStage(dc, width, height, _motion.Pose);
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth;
            double h = ActualHeight;
            if (w < 8 || h < 8 || _session == null)
            {
                return;
            }
            RenderStage(dc, w, h, _motion.Pose);
        }

        private void RenderStage(DrawingContext dc, double w, double h, PetPose pose)
        {
            double groundY = h - Math.Max(26.0, h * 0.11);
            double scale = Math.Min(w, h) / DesignStage * _session.Settings.PetScale;
            PetPack pack = _session.CurrentPack;

            bool hasClip = _edgeClipRect.HasValue && _edgeClipRect.Value.Width > 0 && _edgeClipRect.Value.Height > 0;
            if (_edgeClipRect.HasValue && !hasClip) return;
            if (hasClip)
            {
                _clip.Rect = _edgeClipRect.Value;
                dc.PushClip(_clip);
            }

            // 入边与拖离时沿同一角度平滑旋转，避免顶边直接翻面。顶边的鼠标逆变换也同时反转 X。
            double angle = _lastOrientation == DockSide.Top ? 180 : _lastOrientation == DockSide.Left ? 90 :
                _lastOrientation == DockSide.Right ? -90 : 0;
            Matrix stage = Matrix.Identity;
            stage.Scale(scale, scale);
            stage.Translate(w / 2, groundY);
            stage.RotateAt(angle * pose.EdgeBlend, w / 2, h / 2);
            _stage.Matrix = stage;
            dc.PushTransform(_stage);

            IPetCharacterRenderer renderer = ResolveRenderer(pack);
            if (renderer != null)
            {
                if (!_isPreview)
                {
                    double hl, ht, hr, hb;
                    renderer.GetHitBounds(pose, out hl, out ht, out hr, out hb);
                    double pad = pose.EdgeBlend > 0.3 ? 18.0 : 10.0;
                    dc.DrawRoundedRectangle(
                        Brushes.Transparent,
                        null,
                        new Rect(hl - pad, ht - pad, (hr - hl) + pad * 2.0, (hb - ht) + pad * 2.0),
                        28.0,
                        28.0);
                }
                renderer.Draw(dc, pose);
            }
            else if (pack.CharacterKind == PetCharacterKind.BuiltinTuanzi)
            {
                if (!_isPreview)
                {
                    dc.DrawRoundedRectangle(Brushes.Transparent, null, new Rect(-96, -206, 206, 224), 28, 28);
                }
                PetArt.DrawBuiltin(dc, _session, pose);
            }
            else
            {
                if (!_isPreview)
                {
                    dc.DrawRoundedRectangle(Brushes.Transparent, null, new Rect(-115, -220, 230, 232), 24, 24);
                }
                DrawPack(dc, _session, pack, pose);
            }

            dc.Pop();
            if (hasClip)
            {
                dc.Pop();
            }
        }

        private IPetCharacterRenderer ResolveRenderer(PetPack pack)
        {
            bool useVector = _session != null && _session.IsVectorStyle;
            if (pack == null)
            {
                return useVector ? _butterBearVector : _butterBearSprite;
            }
            if (_session.IsPuppetStyle && (pack.CharacterKind == PetCharacterKind.ButterBear ||
                pack.CharacterKind == PetCharacterKind.Squidward || pack.CharacterKind == PetCharacterKind.Capybara))
            {
                _puppet.Select(pack);
                return _puppet;
            }
            switch (pack.CharacterKind)
            {
                case PetCharacterKind.ButterBear: return useVector ? _butterBearVector : _butterBearSprite;
                case PetCharacterKind.Squidward: return useVector ? _squidwardVector : _squidwardSprite;
                case PetCharacterKind.Capybara: return useVector ? _capybaraVector : _capybaraSprite;
                default: return null;
            }
        }

        private static void DrawPack(DrawingContext dc, PetSession session, PetPack pack, PetPose pose)
        {
            PetAction action = session.Action;
            PetAnimation resolved = pack.Resolve(action);
            if (resolved == null)
            {
                ArtHelper.DrawGroundShadow(dc, pose.AirHeight, 1.0, 1.0 - pose.EdgeBlend * 0.85);
                return;
            }

            string key = PetActionInfo.Key(action);
            bool ownsAnimation = pack.Animations.ContainsKey(key);
            double elapsed = (ownsAnimation && (action == PetAction.Pet || action == PetAction.Eat || action == PetAction.Play))
                ? session.ActionElapsed
                : session.Now;

            double frameMs = resolved.FrameDurationMs < 40 ? 40 : resolved.FrameDurationMs;
            int index = (int)(elapsed * 1000.0 / frameMs);
            if (resolved.Loop)
            {
                index = index % resolved.Frames.Count;
            }
            else if (index >= resolved.Frames.Count)
            {
                index = resolved.Frames.Count - 1;
            }
            if (index < 0)
            {
                index = 0;
            }
            BitmapSource frame = resolved.Frames[index];

            ArtHelper.DrawGroundShadow(dc, pose.AirHeight, 1.0, 1.0 - pose.EdgeBlend * 0.85);

            double pw = frame.PixelWidth;
            double ph = frame.PixelHeight;
            if (pw < 1 || ph < 1)
            {
                return;
            }
            double fit = Math.Min(222.0 / pw, 212.0 / ph) * pack.DisplayScale;
            double dw = pw * fit;
            double dh = ph * fit;
            double x = -dw / 2.0 + pack.OffsetX;
            double y = -dh + pack.OffsetY;

            dc.PushTransform(new TranslateTransform(pose.BodyX, pose.BodyY));
            dc.PushTransform(new RotateTransform(pose.BodyTilt, 0, -76));
            dc.PushTransform(new ScaleTransform(pose.SquashX, pose.SquashY, 0, 0));
            if (pose.WalkBlend > 0.3 && pose.FacingSmooth < 0)
            {
                dc.PushTransform(new ScaleTransform(-1, 1));
            }
            dc.DrawImage(frame, new Rect(x, y, dw, dh));
            if (pose.WalkBlend > 0.3 && pose.FacingSmooth < 0)
            {
                dc.Pop();
            }
            dc.Pop();
            dc.Pop();
            dc.Pop();

            if (pose.EdgeGrabBlend > 0.08)
            {
                ArtHelper.DrawGrabSwipeArcs(dc, pose.GrabTargetX * 0.65, pose.GrabTargetY * 0.65 - 35.0,
                    pose.GrabTargetX >= 0 ? 0 : 180, pose.GrabSwipeIntensity, pose.GrabSwipePhase);
            }
        }
    }

    /// <summary>经典初代宠物「团子」的矢量绘制（接入连续 PetPose，过渡同样丝滑）。</summary>
    internal static class PetArt
    {
        private static readonly Brush InkBrush = Theme.B(0x35, 0x42, 0x3B);
        private static readonly Pen InkPen = MakePen(InkBrush, 3.0);
        private static readonly Pen FeaturePen = MakePen(InkBrush, 2.8);
        private static readonly Pen BrowPen = MakePen(InkBrush, 2.3);
        private static readonly Pen LeafPen = MakePen(InkBrush, 2.6);
        private static readonly Pen StemPen = MakePen(Theme.B(0x84, 0x6B, 0x4B), 4.2);
        private static readonly Pen LeafVeinPen = MakePen(Theme.Alpha(Color.FromRgb(0x2F, 0x54, 0x41), 120), 2.0);
        private static readonly Pen CookiePen = MakePen(InkBrush, 2.6);
        private static readonly Pen BallPen = MakePen(InkBrush, 2.8);

        private static readonly Brush BodyBrush = MakeBodyBrush();
        private static readonly Brush ArmBrush = Theme.B(0xFF, 0xF4, 0xE1);
        private static readonly Brush FootBrush = Theme.B(0xFF, 0xF7, 0xE8);
        private static readonly Brush TailBrush = Theme.B(0xFF, 0xF1, 0xDC);
        private static readonly Brush EarInnerBrush = Theme.B(0xF3, 0xB4, 0x9D);
        private static readonly Brush BellyBrush = Theme.B(0xFF, 0xFB, 0xF2);
        private static readonly Brush ShineBrush = Theme.Alpha(Color.FromRgb(0xFF, 0xFF, 0xFF), 95);
        private static readonly Brush LeafBackBrush = Theme.B(0x6F, 0x9F, 0x7E);
        private static readonly Brush LeafFrontBrush = Theme.B(0x8F, 0xBA, 0x8F);
        private static readonly Brush CheekBrush = Theme.Alpha(Color.FromRgb(0xF0, 0x99, 0x85), 118);
        private static readonly Brush CheekHappyBrush = Theme.Alpha(Color.FromRgb(0xF0, 0x93, 0x80), 165);
        private static readonly Brush CheekLowBrush = Theme.Alpha(Color.FromRgb(0xDD, 0xA0, 0x8F), 65);
        private static readonly Brush EyeBrush = Theme.B(0x2E, 0x39, 0x33);
        private static readonly Brush MouthBrush = Theme.B(0x5B, 0x3B, 0x36);
        private static readonly Brush TongueBrush = Theme.B(0xEE, 0x91, 0x84);
        private static readonly Brush CookieBrush = Theme.B(0xDB, 0xA4, 0x63);
        private static readonly Brush ChipBrush = Theme.B(0x8B, 0x5E, 0x3C);
        private static readonly Brush BallBrush = Theme.B(0xEE, 0x84, 0x68);
        private static readonly Brush BallStripeBrush = Theme.B(0xFF, 0xF5, 0xE3);
        private static readonly Brush BallShineBrush = Theme.Alpha(Color.FromRgb(0xFF, 0xFF, 0xFF), 130);

        private static readonly Geometry BodyGeom = G("M 0,-164 C 46,-164 80,-132 82,-82 C 84,-36 50,-12 0,-12 C -50,-12 -84,-36 -82,-82 C -80,-132 -46,-164 0,-164 Z");
        private static readonly Geometry TailGeom = G("M 54,-40 C 60,-56 76,-68 86,-58 C 102,-62 112,-46 104,-34 C 106,-22 92,-14 80,-22 C 68,-16 56,-24 54,-40 Z");
        private static readonly Geometry EarLGeom = G("M -66,-134 C -82,-156 -74,-181 -54,-184 C -34,-186 -17,-168 -14,-142 Z");
        private static readonly Geometry EarRGeom = G("M 66,-134 C 82,-156 74,-181 54,-184 C 34,-186 17,-168 14,-142 Z");
        private static readonly Geometry EarInnerLGeom = G("M -59,-150 C -69,-162 -64,-174 -53,-176 C -41,-177 -31,-165 -29,-151 C -40,-156 -50,-155 -59,-150 Z");
        private static readonly Geometry EarInnerRGeom = G("M 59,-150 C 69,-162 64,-174 53,-176 C 41,-177 31,-165 29,-151 C 40,-156 50,-155 59,-150 Z");
        private static readonly Geometry StemGeom = G("M 2,-158 C 1,-168 2,-174 3,-181");
        private static readonly Geometry LeafLGeom = G("M 2,-176 C -12,-190 -30,-189 -39,-176 C -28,-164 -10,-162 2,-172 Z");
        private static readonly Geometry LeafRGeom = G("M 2,-176 C 9,-195 30,-198 43,-185 C 33,-170 15,-166 2,-172 Z");
        private static readonly Geometry LeafVeinGeom = G("M 11,-180 C 20,-187 28,-189 36,-186");
        private static readonly Geometry HappyEyeL = G("M -37,-110 C -33,-119 -23,-119 -19,-110");
        private static readonly Geometry HappyEyeR = G("M 19,-110 C 23,-119 33,-119 37,-110");
        private static readonly Geometry SleepEyeL = G("M -37,-112 C -33,-105 -23,-105 -19,-112");
        private static readonly Geometry SleepEyeR = G("M 19,-112 C 23,-105 33,-105 37,-112");
        private static readonly Geometry OmegaMouth = G("M -9,-93 C -8,-99 -1,-99 0,-93 C 1,-99 8,-99 9,-93");
        private static readonly Geometry FrownMouth = G("M -5,-90 C -2,-93.5 2,-93.5 5,-90");
        private static readonly Geometry BrowL = G("M -40,-125 C -34,-127 -28,-128 -22,-130");
        private static readonly Geometry BrowR = G("M 40,-125 C 34,-127 28,-128 22,-130");

        private static Brush MakeBodyBrush()
        {
            LinearGradientBrush brush = new LinearGradientBrush();
            brush.MappingMode = BrushMappingMode.Absolute;
            brush.StartPoint = new Point(0, -165);
            brush.EndPoint = new Point(0, -8);
            brush.GradientStops.Add(new GradientStop(Color.FromRgb(0xFF, 0xFA, 0xEF), 0.0));
            brush.GradientStops.Add(new GradientStop(Color.FromRgb(0xFC, 0xEC, 0xD5), 0.62));
            brush.GradientStops.Add(new GradientStop(Color.FromRgb(0xF5, 0xDF, 0xC1), 1.0));
            brush.Freeze();
            return brush;
        }

        private static Geometry G(string data)
        {
            Geometry geometry = Geometry.Parse(data);
            if (geometry.CanFreeze) geometry.Freeze();
            return geometry;
        }

        private static Pen MakePen(Brush brush, double thickness)
        {
            Pen pen = new Pen(brush, thickness);
            pen.LineJoin = PenLineJoin.Round;
            pen.StartLineCap = PenLineCap.Round;
            pen.EndLineCap = PenLineCap.Round;
            pen.Freeze();
            return pen;
        }

        public static void DrawBuiltin(DrawingContext dc, PetSession session, PetPose pose)
        {
            double t = pose.Time;
            PetAction action = pose.Action;
            double e = pose.ActionElapsed;
            bool low = pose.LowMood;

            double earDroop = pose.SleepBlend * 12.0 + pose.LongIdleBlend * 9.0 + (low ? 7.0 : 0.0) - pose.PetBlend * 3.0;
            double sproutOffset = -pose.SleepBlend * 22.0 + pose.DragBlend * Math.Sin(t * 8.0) * 13.0;
            double tailSpeed = 2.2 + pose.PetBlend * 8.0 + pose.PlayBlend * 9.0 + pose.DragBlend * 5.0;

            ArtHelper.DrawGroundShadow(dc, pose.AirHeight, 1.0, 1.0 - pose.EdgeBlend * 0.85);

            dc.PushTransform(new TranslateTransform(pose.BodyX, pose.BodyY));
            dc.PushTransform(new RotateTransform(pose.BodyTilt, 0, -56));
            dc.PushTransform(new ScaleTransform(pose.SquashX, pose.SquashY, 0, 0));

            bool flip = pose.WalkBlend > 0.3 && pose.FacingSmooth < 0;
            if (flip)
            {
                dc.PushTransform(new ScaleTransform(-1, 1));
            }

            // 尾巴
            double tailAngle = Math.Sin(t * tailSpeed) * (8.0 + pose.DragBlend * 4.0);
            dc.PushTransform(new RotateTransform(tailAngle, 56, -40));
            dc.DrawGeometry(TailBrush, InkPen, TailGeom);
            dc.Pop();

            // 耳朵
            double earWiggle = Math.Sin(t * 2.1) * 1.8 + Math.Sin(t * 0.47) * 1.2;
            dc.PushTransform(new RotateTransform(-earDroop + earWiggle, -40, -144));
            dc.DrawGeometry(TailBrush, InkPen, EarLGeom);
            dc.DrawGeometry(EarInnerBrush, null, EarInnerLGeom);
            dc.Pop();
            dc.PushTransform(new RotateTransform(earDroop + earWiggle, 40, -144));
            dc.DrawGeometry(TailBrush, InkPen, EarRGeom);
            dc.DrawGeometry(EarInnerBrush, null, EarInnerRGeom);
            dc.Pop();

            // 头顶小芽
            double sproutAngle = Math.Sin(t * 1.65) * 6.0 + sproutOffset;
            dc.PushTransform(new RotateTransform(sproutAngle, 2, -160));
            dc.DrawGeometry(null, StemPen, StemGeom);
            dc.DrawGeometry(LeafBackBrush, LeafPen, LeafLGeom);
            dc.DrawGeometry(LeafFrontBrush, LeafPen, LeafRGeom);
            dc.DrawGeometry(null, LeafVeinPen, LeafVeinGeom);
            dc.Pop();

            // 身体
            dc.DrawGeometry(BodyBrush, InkPen, BodyGeom);
            dc.DrawEllipse(BellyBrush, null, new Point(0, -61), 43, 29);
            dc.PushTransform(new RotateTransform(-28, -46, -132));
            dc.DrawEllipse(ShineBrush, null, new Point(-46, -132), 17, 7.5);
            dc.Pop();

            // 脚
            double footLiftL = -Math.Max(0, Math.Sin(pose.WalkPhase)) * 6.0 * pose.WalkBlend + (-2 + Math.Sin(t * 8.0) * 2.2) * pose.DragBlend;
            double footLiftR = -Math.Max(0, -Math.Sin(pose.WalkPhase)) * 6.0 * pose.WalkBlend + (-2 - Math.Sin(t * 8.0) * 2.2) * pose.DragBlend;
            dc.PushTransform(new TranslateTransform(0, footLiftL));
            dc.DrawEllipse(FootBrush, InkPen, new Point(-32, -5.5), 25.5, 10.5);
            dc.Pop();
            dc.PushTransform(new TranslateTransform(0, footLiftR));
            dc.DrawEllipse(FootBrush, InkPen, new Point(30, -5.5), 25.5, 10.5);
            dc.Pop();

            // 手臂
            double armX = 78 + pose.DragBlend * 8 + pose.PetBlend * 6;
            double armY = -78 - pose.PlayBlend * 22 - pose.DragBlend * 18 + pose.SleepBlend * 11;
            double armAngle = 18 + pose.PetBlend * 20 + pose.PlayBlend * 34 + pose.DragBlend * 28 - pose.SleepBlend * 10;
            DrawArm(dc, -armX, armY, armAngle);
            DrawArm(dc, armX, armY, -armAngle);

            DrawFace(dc, pose, action, t, e, low);

            if (flip)
            {
                dc.Pop();
            }

            // 贴边抓鼠标小爪
            if (pose.EdgeGrabBlend > 0.05)
            {
                double side = pose.GrabTargetX >= 0 ? 1.0 : -1.0;
                Point sh = new Point(side * 66, -88);
                double swipe = Math.Sin(pose.GrabSwipePhase);
                Point tip = new Point(
                    ArtHelper.Lerp(sh.X, pose.GrabTargetX, pose.EdgeGrabBlend * 0.85),
                    ArtHelper.Lerp(sh.Y, pose.GrabTargetY, pose.EdgeGrabBlend * 0.85) + swipe * 10.0 * pose.EdgeGrabBlend);
                Point ctrl = new Point((sh.X + tip.X) * 0.5, (sh.Y + tip.Y) * 0.5 - 12.0);
                ArtHelper.DrawCurvedLimb(dc, sh, ctrl, tip, 18.0, ArmBrush, InkBrush, 3.0);
                double deg = Math.Atan2(tip.Y - sh.Y, tip.X - sh.X) * 180.0 / Math.PI;
                ArtHelper.DrawGrabSwipeArcs(dc, tip.X, tip.Y, deg, pose.GrabSwipeIntensity, pose.GrabSwipePhase);
            }

            dc.Pop();
            dc.Pop();
            dc.Pop();

            if (pose.PetBlend > 0.05)
            {
                ArtHelper.DrawFloatingHearts(dc, e, pose.PetBlend, 4, -155);
            }
            if (pose.EatBlend > 0.05)
            {
                DrawCookie(dc, e, pose.EatBlend);
            }
            if (pose.PlayBlend > 0.05)
            {
                DrawBall(dc, e, pose.PlayBlend);
            }
            if (pose.SleepBlend > 0.05)
            {
                ArtHelper.DrawZzz(dc, t, pose.SleepBlend, 36, -158);
            }
        }

        private static void DrawArm(DrawingContext dc, double cx, double cy, double angle)
        {
            dc.PushTransform(new RotateTransform(angle, cx, cy));
            dc.DrawEllipse(ArmBrush, InkPen, new Point(cx, cy), 14.5, 25.0);
            dc.Pop();
        }

        private static void DrawFace(DrawingContext dc, PetPose pose, PetAction action, double t, double e, bool low)
        {
            bool happy = pose.PetBlend > 0.35 || pose.EatBlend > 0.35 || pose.PlayBlend > 0.35;
            Brush cheek = happy ? CheekHappyBrush : (low ? CheekLowBrush : CheekBrush);
            dc.DrawEllipse(cheek, null, new Point(-48, -94), happy ? 11.5 : 10.5, happy ? 6.6 : 6.2);
            dc.DrawEllipse(cheek, null, new Point(48, -94), happy ? 11.5 : 10.5, happy ? 6.6 : 6.2);

            if (happy)
            {
                dc.DrawGeometry(null, FeaturePen, HappyEyeL);
                dc.DrawGeometry(null, FeaturePen, HappyEyeR);
            }
            else if (pose.SleepBlend > 0.5)
            {
                dc.DrawGeometry(null, FeaturePen, SleepEyeL);
                dc.DrawGeometry(null, FeaturePen, SleepEyeR);
            }
            else
            {
                double rx = 7.0 + pose.DragBlend * 1.2;
                double ry = (9.0 + pose.DragBlend * 2.2) * (low ? 0.62 : 1.0) * (1.0 - pose.Blink * 0.88);
                double ox = pose.EyeLookX * 4.5;
                double oy = pose.EyeLookY * 3.0;
                dc.DrawEllipse(EyeBrush, null, new Point(-28 + ox, -112 + oy), rx, Math.Max(1.2, ry));
                dc.DrawEllipse(EyeBrush, null, new Point(28 + ox, -112 + oy), rx, Math.Max(1.2, ry));
                if (pose.Blink < 0.55)
                {
                    dc.DrawEllipse(Theme.White, null, new Point(-28 + ox + 2.2, -112 + oy - ry * 0.32), 2.4, 2.7);
                    dc.DrawEllipse(Theme.White, null, new Point(28 + ox + 2.2, -112 + oy - ry * 0.32), 2.4, 2.7);
                }
                if (low)
                {
                    dc.DrawGeometry(null, BrowPen, BrowL);
                    dc.DrawGeometry(null, BrowPen, BrowR);
                }
            }

            if (pose.SleepBlend > 0.5)
            {
                dc.DrawEllipse(MouthBrush, null, new Point(0, -92), 4.2, 3.8);
            }
            else if (pose.DragBlend > 0.4)
            {
                dc.DrawEllipse(MouthBrush, null, new Point(0, -91), 6.5, 8.0);
                dc.DrawEllipse(TongueBrush, null, new Point(0, -86.5), 4.2, 2.8);
            }
            else if (pose.EatBlend > 0.35)
            {
                double chew = 0.5 + 0.5 * Math.Sin(e * 13.5);
                double mry = 3.2 + 5.0 * chew;
                dc.DrawEllipse(MouthBrush, null, new Point(0, -91), 8.0, mry);
                dc.DrawEllipse(TongueBrush, null, new Point(0, -91 + mry * 0.42), 4.4, 2.2);
            }
            else if (pose.PlayBlend > 0.35)
            {
                dc.DrawEllipse(MouthBrush, null, new Point(0, -92), 7.5, 7.0);
                dc.DrawEllipse(TongueBrush, null, new Point(0, -88.6), 4.4, 2.7);
            }
            else if (low)
            {
                dc.DrawGeometry(null, FeaturePen, FrownMouth);
            }
            else
            {
                dc.DrawGeometry(null, FeaturePen, OmegaMouth);
            }
        }

        private static void DrawCookie(DrawingContext dc, double e, double alphaMul)
        {
            if (e > 1.2) return;
            double u = Math.Min(1.0, e / 0.95);
            double x = 92 + (12 - 92) * u;
            double y = -38 + (-86 + 38) * u - Math.Sin(u * Math.PI) * 24;
            double sc = 1.0 - 0.45 * u;
            double alpha = (e < 0.9 ? 1.0 : Math.Max(0.0, 1.0 - (e - 0.9) / 0.3)) * alphaMul;
            if (alpha <= 0.02) return;

            dc.PushOpacity(alpha);
            dc.PushTransform(new TranslateTransform(x, y));
            dc.PushTransform(new ScaleTransform(sc, sc));
            dc.PushTransform(new RotateTransform(-20 + u * 35));
            dc.DrawEllipse(CookieBrush, CookiePen, new Point(0, 0), 13, 13);
            dc.DrawEllipse(ChipBrush, null, new Point(-4.5, -4.0), 2.2, 2.0);
            dc.DrawEllipse(ChipBrush, null, new Point(4.2, -5.2), 1.9, 1.8);
            dc.DrawEllipse(ChipBrush, null, new Point(-1.0, 3.6), 2.3, 2.0);
            dc.Pop();
            dc.Pop();
            dc.Pop();
            dc.Pop();
        }

        private static void DrawBall(DrawingContext dc, double e, double alphaMul)
        {
            double bx = 74 + Math.Sin(e * 2.2) * 7;
            double by = -12 - Math.Abs(Math.Sin(e * 4.6 + 0.75)) * 82;
            dc.PushOpacity(ArtHelper.Clamp(alphaMul, 0, 1));
            dc.PushTransform(new TranslateTransform(bx, by));
            dc.PushTransform(new RotateTransform(e * 280.0));
            EllipseGeometry clip = new EllipseGeometry(new Point(0, 0), 15.6, 15.6);
            dc.PushClip(clip);
            dc.DrawEllipse(BallBrush, null, new Point(0, 0), 16, 16);
            dc.PushTransform(new RotateTransform(-24));
            dc.DrawRoundedRectangle(BallStripeBrush, null, new Rect(-18, -3.4, 36, 6.8), 3.4, 3.4);
            dc.Pop();
            dc.DrawEllipse(BallShineBrush, null, new Point(-6.0, -7.2), 3.4, 2.1);
            dc.Pop();
            dc.DrawEllipse(null, BallPen, new Point(0, 0), 16, 16);
            dc.Pop();
            dc.Pop();
            dc.Pop();
        }
    }
}
