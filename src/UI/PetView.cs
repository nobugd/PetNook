using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PetNook.Core;

namespace PetNook.UI
{
    /// <summary>
    /// 桌宠渲染舞台：通过 PetMotionController 驱动 3 只全新手绘级内置角色与外部素材包，
    /// 支持自适应帧率节流（互动 60fps / 静息降频）与精准角色碰撞区（周围留白完全鼠标穿透）。
    /// </summary>
    public sealed class PetView : FrameworkElement
    {
        /// <summary>宠物绘制的设计舞台边长：越大，窗口内宠物越精致且四周留出充足伸爪/特效空间。</summary>
        internal const double DesignStage = 340.0;

        private readonly PetSession _session;
        private readonly bool _isPreview;
        private PetMotionController _motion;
        private readonly PuppetPetRenderer _puppet;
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
            internal set { _motion = value; InvalidateVisual(); }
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
            // 锁定外部包的客宠只画素材帧，无需创建三套内置绘制器。
            if (!session.IsGuest || session.CurrentPack.IsBuiltin)
            {
                _puppet = new PuppetPetRenderer();
                _butterBearVector = new ButterBearArt();
                _squidwardVector = new SquidwardArt();
                _capybaraVector = new CapybaraArt();
                _butterBearSprite = new SpritePetRenderer(PetPack.ButterBearId, PetCharacterKind.ButterBear, _butterBearVector);
                _squidwardSprite = new SpritePetRenderer(PetPack.SquidwardId, PetCharacterKind.Squidward, _squidwardVector);
                _capybaraSprite = new SpritePetRenderer(PetPack.CapybaraId, PetCharacterKind.Capybara, _capybaraVector);
            }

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
            if (!IsVisible || _session.PauseGuestFrames)
            {
                return;
            }
            long now = Stopwatch.GetTimestamp();
            if (_lastRenderTicks != 0)
            {
                double ms = (now - _lastRenderTicks) * 1000.0 / Stopwatch.Frequency;
                double minIntervalMs = IsHighActivity() ? 15.0 : _session.ManyGuests ? 49.0 : 34.0;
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
            // 密集排列时光标附近会有很多邻居，只让实际悬停或抓取的伙伴全速刷新。
            if (_session.CursorHovering || _session.EdgeMode == DockMode.Grabbing) return true;
            if (_session.ManyGuests) return false;
            if (_session.CursorApproaching || _session.EdgeMode == DockMode.Peeking)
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
            double scale = Math.Min(w, h) / DesignStage * _session.DisplayScale;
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

}
