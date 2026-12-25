using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using PetNook.Core;

namespace PetNook.UI
{
    /// <summary>
    /// 桌面上的透明置顶桌宠窗口：
    /// - 正常状态：全局轻量感知鼠标靠近互动（害羞/盯梢/凝视）、点击连击互动、长时间待机自动变身、空闲散步/滑板巡航
    /// - 贴边状态（左/右/上/下四边）：躲藏仅露一小截 → 过一会儿自动探头张望 → 鼠标不拖拽但靠近时伸爪/伸触手抓鼠标 → 离开后丝滑缩回
    /// </summary>
    public sealed class PetWindow : Window
    {
        private const int WmMouseActivate = 0x0021;
        private const int MaNoActivate = 3;
        private static readonly IntPtr HwndTopMost = new IntPtr(-1);
        private static readonly IntPtr HwndNoTopMost = new IntPtr(-2);
        private const uint SwpNoSize = 0x0001;
        private const uint SwpNoMove = 0x0002;
        private const uint SwpNoActivate = 0x0010;
        private const uint SwpShowWindow = 0x0040;

        // 贴边躲藏与「探头」参数（DIP；统一以脚底/小爪基线对齐工作区边缘与任务栏顶边）
        private const double EdgeSnapDistance = 46.0;
        internal const double EdgeHideSink = 165.0;     // 隐藏时只露耳朵/皇冠/帽尖一点点
        private const double EdgePeekSink = 101.0;      // 「探头」时两只小爪正好扒在任务栏/屏幕边缘上
        internal const double EdgeGrabSink = 67.0;     // 抓鼠标时只多探出上半身和伸出的爪子，脚不露出来
        private const double EdgeGap = 8.0;
        private const double EdgePeekDuration = 3.8;
        private const double EdgeRetreatGrace = 0.85;

        // 鼠标感知半径（DIP）
        private const double NormalApproachRadius = 158.0;
        private const double EdgeDetectRadius = 195.0;
        private const double EdgeGrabRadius = 145.0;

        private struct MONITORINFO
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public uint dwFlags;
        }

        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

        private readonly PetSession _session;
        private readonly Grid _root;
        private readonly PetView _petView;
        private readonly SpeechBubble _bubble;
        private readonly Popup _menuPopup;
        private readonly StackPanel _menuList;
        private readonly Random _random;

        // 拖动与点击
        private bool _isPointerDown;
        private bool _isDragging;
        private bool _suppressClick;
        private Point _pressCursor;
        private double _dragStartLeft;
        private double _dragStartTop;

        // 空闲散步 / 滑行
        private bool _walking;
        private double _walkTargetLeft;
        private double _nextWanderAt;
        private long _lastFrameTicks;
        private bool _frameHooked;

        // 贴边躲藏 / 探头 / 抓鼠标
        private DockSide _edge = DockSide.None;
        private DockMode _edgeMode = DockMode.None;
        private Rect _edgeMonitor = Rect.Empty;
        private double _edgeTargetLeft;
        private double _edgeTargetTop;
        private double _edgeNextPeekAt;
        private double _edgePeekUntil;
        private double _edgeNearUnlockAt;
        private double _edgeLastActiveAt;
        private double _edgeActionEndAt;
        private double _lastSeenScale;
        private string _pendingBubbleText;
        private double _pendingBubbleSeconds;

        public event EventHandler OpenDashboardRequested;
        public event EventHandler HideRequested;
        public event EventHandler ExitRequested;

        internal PetSession Session { get { return _session; } }

        public PetWindow(PetSession session)
        {
            _session = session;
            _random = new Random();
            _lastSeenScale = _session.DisplayScale;

            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = _session.Settings.AlwaysOnTop;
            Width = 276;
            Height = 284;
            Title = "栖宠 PetNook";
            WindowStartupLocation = WindowStartupLocation.Manual;
            SnapsToDevicePixels = true;

            _root = new Grid();
            _root.Background = null; // 留白区域原生鼠标穿透，只有宠物碰撞区响应鼠标
            _root.Cursor = Cursors.Hand;
            Content = _root;

            _petView = new PetView(_session, false);
            _root.Children.Add(_petView);

            _bubble = new SpeechBubble();
            _bubble.HorizontalAlignment = HorizontalAlignment.Center;
            _bubble.VerticalAlignment = VerticalAlignment.Top;
            _bubble.Margin = new Thickness(6, 4, 6, 0);
            _bubble.IsHitTestVisible = false;
            Panel.SetZIndex(_bubble, 5);
            _root.Children.Add(_bubble);

            _menuList = new StackPanel();
            Border cardShadow = new Border();
            cardShadow.Background = Theme.Surface;
            cardShadow.CornerRadius = new CornerRadius(14);
            cardShadow.Effect = Theme.Shadow(22, 7, 0.2);
            cardShadow.IsHitTestVisible = false;

            Border card = new Border();
            card.Background = Theme.Surface;
            card.BorderBrush = Theme.Line;
            card.BorderThickness = new Thickness(1);
            card.CornerRadius = new CornerRadius(14);
            card.Padding = new Thickness(6);
            card.MinWidth = 204;
            card.SnapsToDevicePixels = true;
            card.UseLayoutRounding = true;
            RenderOptions.SetClearTypeHint(card, ClearTypeHint.Enabled);
            TextOptions.SetTextFormattingMode(card, TextFormattingMode.Display);
            TextOptions.SetTextRenderingMode(card, TextRenderingMode.ClearType);
            card.Child = _menuList;

            Grid cardWrap = new Grid();
            cardWrap.Children.Add(cardShadow);
            cardWrap.Children.Add(card);

            Border host = new Border();
            host.Background = Brushes.Transparent;
            host.Padding = new Thickness(10, 8, 10, 14);
            host.Child = cardWrap;

            _menuPopup = new Popup();
            _menuPopup.AllowsTransparency = true;
            _menuPopup.StaysOpen = false;
            _menuPopup.PlacementTarget = _root;
            _menuPopup.Placement = PlacementMode.MousePoint;
            _menuPopup.PopupAnimation = PopupAnimation.Fade;
            _menuPopup.HorizontalOffset = -10;
            _menuPopup.VerticalOffset = -8;
            _menuPopup.Child = host;

            PositionOnFirstShow();
            _nextWanderAt = _session.Now + NextWanderDelay(12.0, 20.0);

            Loaded += OnLoaded;
            Closed += OnClosed;
            _session.Changed += OnSessionChanged;
            _session.Bubble += OnBubble;
        }

        public void SavePosition(bool save = true)
        {
            if (double.IsNaN(Left) || double.IsNaN(Top))
            {
                return;
            }
            if (_edge != DockSide.None && !_edgeMonitor.IsEmpty)
            {
                double anchorLeft;
                double anchorTop;
                ComputeEdgeTarget(_edge, DockMode.Exposed, _edgeMonitor, out anchorLeft, out anchorTop);
                _session.RememberPosition(anchorLeft, anchorTop, EdgeName(_edge), save);
            }
            else
            {
                _session.RememberPosition(Left, Top, null, save);
            }
        }

        public void HideBubble()
        {
            _bubble.HideImmediately();
            _pendingBubbleText = null;
        }

        public void PersistCurrentState()
        {
            SavePosition();
        }

        // ------------------------------------------------------------------
        // 窗口生命周期
        // ------------------------------------------------------------------

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            HwndSource source = PresentationSource.FromVisual(this) as HwndSource;
            if (source != null)
            {
                source.AddHook(WndProc);
            }
        }

        private static IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WmMouseActivate)
            {
                handled = true;
                return new IntPtr(MaNoActivate);
            }
            return IntPtr.Zero;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (!_frameHooked)
            {
                _lastFrameTicks = Stopwatch.GetTimestamp();
                CompositionTarget.Rendering += OnFrame;
                _frameHooked = true;
            }
            ApplyTopmostZOrder();
            if (!_inShift) TryRestoreDockFromSettings();
        }

        private void ApplyTopmostZOrder()
        {
            Topmost = _session.Settings.AlwaysOnTop;
            try
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd != IntPtr.Zero && IsVisible)
                {
                    IntPtr insertAfter = _session.Settings.AlwaysOnTop ? HwndTopMost : HwndNoTopMost;
                    SetWindowPos(hwnd, insertAfter, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate | SwpShowWindow);
                }
            }
            catch
            {
            }
        }

        private void OnClosed(object sender, EventArgs e)
        {
            if (_frameHooked)
            {
                CompositionTarget.Rendering -= OnFrame;
                _frameHooked = false;
            }
            _session.Changed -= OnSessionChanged;
            _session.Bubble -= OnBubble;
            HideBubble();
            _menuPopup.IsOpen = false;
        }

        internal void SyncSharedSettings(object sender, EventArgs e)
        {
            _session.SyncFromSharedSettings();
        }

        private void OnSessionChanged(object sender, EventArgs e)
        {
            if (Topmost != _session.Settings.AlwaysOnTop)
            {
                ApplyTopmostZOrder();
            }
            if (_walking && (_session.Action != PetAction.Walk || !_session.Settings.WanderEnabled))
            {
                _walking = false;
                _session.FinishWalk();
            }

            if (_edge != DockSide.None)
            {
                if (Math.Abs(_session.DisplayScale - _lastSeenScale) > 0.0001)
                {
                    _lastSeenScale = _session.DisplayScale;
                    if (_edgeMode != DockMode.None)
                    {
                        ComputeEdgeTarget(_edge, _edgeMode, _edgeMonitor, out _edgeTargetLeft, out _edgeTargetTop);
                    }
                }

                // 从托盘/小窝触发吃东西、玩耍、睡觉时，丝滑探出来展示完整动作
                bool wantsFullOut = _session.Action == PetAction.Eat
                    || _session.Action == PetAction.Play
                    || _session.Action == PetAction.Sleep;
                if (wantsFullOut && _edgeMode != DockMode.Exposed && !_isPointerDown)
                {
                    SetEdgeMode(DockMode.Exposed, 0.0);
                }
            }
            else if (!_walking && _session.Action != PetAction.Idle && _session.Action != PetAction.LongIdle && _session.Action != PetAction.Walk && _session.Action != PetAction.Drag)
            {
                _nextWanderAt = _session.Now + NextWanderDelay(16.0, 28.0);
            }
        }

        private void OnBubble(object sender, BubbleEventArgs e)
        {
            if (!IsVisible)
            {
                return;
            }
            if (_edge == DockSide.Top)
            {
                return;
            }
            if (_edge != DockSide.None && _edgeMode == DockMode.Hidden)
            {
                _pendingBubbleText = e.Text;
                _pendingBubbleSeconds = e.Seconds;
                return;
            }
            _bubble.Show(e.Text, e.Seconds);
        }

        // ------------------------------------------------------------------
        // 位置与范围
        // ------------------------------------------------------------------

        private bool _inShift;
        private DockSide _shiftEdge;

        // 演出期间由同一条时间线驱动两扇窗口，暂停散步、光标反应和自动贴边。
        internal void BeginShift()
        {
            _inShift = true;
            _walking = false;
            IsHitTestVisible = false;
            _shiftEdge = _edge;
            HideBubble();
            ClearEdgeState();
            _session.UpdateCursorContext(false, 0, 0, 9999, false, false);
        }

        internal void ShiftLine(string text, double seconds)
        {
            _bubble.Show(text, seconds);
        }

        internal void EndShift(PetWindow incoming)
        {
            // 接续客宠的弹簧、步态和朝向，避免主窗口恢复时闪回上一只的姿势。
            if (incoming != null) _petView.Motion = incoming._petView.Motion;
            _inShift = false;
            IsHitTestVisible = true;
            Opacity = 1;
            HideBubble();
            _session.PerformShift(PetAction.Idle, _session.Facing);
            _nextWanderAt = _session.Now + NextWanderDelay(16, 28);
            if (_shiftEdge != DockSide.None) EnterEdge(_shiftEdge, true);
            else SavePosition();
        }

        internal void RestorePlacement()
        {
            _walking = false;
            HideBubble();
            ClearEdgeState();
            PositionOnFirstShow();
            if (IsLoaded) TryRestoreDockFromSettings();
        }

        private void PositionOnFirstShow()
        {
            Rect work = SystemParameters.WorkArea;
            double defaultLeft = work.Right - Width - 22;
            double defaultTop = work.Bottom - Height - 2;
            SavedPetPlacement pos = _session.Placement;
            double left = pos == null ? defaultLeft : pos.Left;
            double top = pos == null ? defaultTop : pos.Top;
            Left = ClampLeft(left);
            Top = ClampTop(top);
        }

        private static Rect VirtualBounds()
        {
            return new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
                SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        }

        private double ClampLeft(double left)
        {
            Rect vs = VirtualBounds();
            double min = vs.Left - Width + 96;
            double max = vs.Right - 96;
            if (max < min) return left;
            return left < min ? min : (left > max ? max : left);
        }

        private double ClampTop(double top)
        {
            Rect vs = VirtualBounds();
            double min = vs.Top - Height + 96;
            double max = vs.Bottom - 96;
            if (max < min) return top;
            return top < min ? min : (top > max ? max : top);
        }

        private double NextWanderDelay(double minSeconds, double maxSeconds)
        {
            return minSeconds + _random.NextDouble() * (maxSeconds - minSeconds);
        }

        // ------------------------------------------------------------------
        // 每帧：轻量光标感知、丝滑贴边躲藏/探头/抓鼠标、空闲散步
        // ------------------------------------------------------------------

        private void OnFrame(object sender, EventArgs e)
        {
            if (_session.PauseGuestFrames) return;
            long ticks = Stopwatch.GetTimestamp();
            double dt = (ticks - _lastFrameTicks) / (double)Stopwatch.Frequency;
            if (_session.ManyGuests && !_isPointerDown && !IsMouseOver && !_walking && _edge == DockSide.None
                && dt < 0.049) return;
            _lastFrameTicks = ticks;
            if (dt <= 0 || dt > 0.2)
            {
                return;
            }
            if (!IsVisible || _inShift) return;

            double now = _session.Now;

            // 1. 轻量读取光标位置（零全局钩子），换算到宠物局部舞台坐标
            double cursorDistDip;
            double cursorStageX;
            double cursorStageY;
            bool cursorInside = IsMouseOver;
            bool cursorValid = SampleCursorInStage(out cursorStageX, out cursorStageY, out cursorDistDip);

            bool normalApproaching = _edge == DockSide.None && !_isDragging && cursorValid && cursorDistDip <= NormalApproachRadius;
            _session.UpdateCursorContext(cursorValid, cursorStageX, cursorStageY, cursorDistDip, normalApproaching, cursorInside && !_isDragging);

            if (_isPointerDown)
            {
                return;
            }

            // 2. 贴边模式（平滑阻尼滑动，避免硬切换）
            if (_edge != DockSide.None)
            {
                UpdateEdgeFrame(now, dt, cursorValid, cursorDistDip, cursorInside);
                return;
            }

            // 3. 正常模式散步 / 滑板巡航
            if (_walking)
            {
                if (_session.Action != PetAction.Walk)
                {
                    _walking = false;
                    return;
                }
                double baseSpeed = _session.CurrentKind == PetCharacterKind.Capybara ? 72.0 : 44.0;
                double speed = baseSpeed * _session.DisplayScale;
                double diff = _walkTargetLeft - Left;
                double step = speed * dt;
                if (Math.Abs(diff) <= step)
                {
                    Left = _walkTargetLeft;
                    _walking = false;
                    _session.FinishWalk();
                    _session.RememberPosition(Left, Top, null, !_session.ManyGuests);
                    _nextWanderAt = _session.Now + NextWanderDelay(18.0, 34.0);
                }
                else
                {
                    Left = Left + Math.Sign(diff) * step;
                }
                return;
            }

            if (_session.Settings.WanderEnabled && _session.CanStartWalk && now >= _nextWanderAt)
            {
                TryStartWander();
            }
        }

        private bool SampleCursorInStage(out double stageX, out double stageY, out double distDip)
        {
            stageX = 0.0;
            stageY = -100.0;
            distDip = 9999.0;
            if (!IsLoaded)
            {
                return false;
            }
            try
            {
                Point cursorDip = GetCursorDip();
                double localX = cursorDip.X - Left;
                double localY = cursorDip.Y - Top;

                double groundY = Height - Math.Max(26.0, Height * 0.11);
                double scale = Math.Min(Width, Height) / PetView.DesignStage * _session.DisplayScale;
                if (scale < 0.05)
                {
                    return false;
                }

                // 将窗口坐标通过贴边旋转的逆变换映射到宠物自身舞台坐标，确保四条边都能精准看鼠标/抓鼠标
                double cx = localX - Width * 0.5;
                double cy = localY - Height * 0.5;
                double rx = cx;
                double ry = cy;
                DockSide orient = _petView.EdgeOrientation;
                if (orient == DockSide.Top)
                {
                    rx = -cx;
                    ry = -cy;
                }
                else if (orient == DockSide.Left)
                {
                    rx = cy;
                    ry = -cx;
                }
                else if (orient == DockSide.Right)
                {
                    rx = -cy;
                    ry = cx;
                }

                double localPetCenterY = groundY - Height * 0.5 - 88.0 * scale;
                double ddx = rx;
                double ddy = ry - localPetCenterY;
                distDip = Math.Sqrt(ddx * ddx + ddy * ddy);

                stageX = rx / scale;
                stageY = (ry + Height * 0.5 - groundY) / scale;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private void TryStartWander()
        {
            Rect vs = VirtualBounds();
            double min = vs.Left - Width * 0.18;
            double max = vs.Right - Width * 0.82;
            double minDist = _session.CurrentKind == PetCharacterKind.Capybara ? 110.0 : 75.0;
            double distance = minDist + _random.NextDouble() * 115.0;
            int direction = _random.NextDouble() < 0.5 ? -1 : 1;

            double target = Left + direction * distance;
            if (target < min || target > max)
            {
                direction = -direction;
                target = Left + direction * distance;
            }
            target = Math.Max(min, Math.Min(max, target));
            if (Math.Abs(target - Left) < 22)
            {
                direction = -direction;
                target = Math.Max(min, Math.Min(max, Left + direction * distance));
            }
            if (Math.Abs(target - Left) < 22)
            {
                _nextWanderAt = _session.Now + NextWanderDelay(10.0, 18.0);
                return;
            }

            _walkTargetLeft = target;
            _walking = true;
            _session.StartWalk(direction, Math.Abs(target - Left));
            if (_session.Action != PetAction.Walk)
            {
                _walking = false;
                _nextWanderAt = _session.Now + NextWanderDelay(8.0, 14.0);
            }
        }

        // ------------------------------------------------------------------
        // 贴边躲藏 → 定时冒头 → 靠近不拖拽时抓鼠标 → 丝滑缩回
        // ------------------------------------------------------------------

        private void TryRestoreDockFromSettings()
        {
            if (_edge != DockSide.None)
            {
                return;
            }
            SavedPetPlacement pos = _session.Placement;
            DockSide side = pos == null ? DockSide.None : ParseEdge(pos.DockEdge);
            if (side == DockSide.None) return;
            EnterEdge(side, false);
            double now = _session.Now;
            _edgeNextPeekAt = now + 1.4 + _random.NextDouble() * 0.6;
            _edgeNearUnlockAt = now + 1.1;
        }

        /// <summary>获取当前显示器工作区边界（DIP，底边正好落在 Windows 任务栏顶边，实现扒在任务栏上）。</summary>
        internal Rect GetCurrentMonitorBoundsDip()
        {
            try
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd != IntPtr.Zero)
                {
                    IntPtr monitor = MonitorFromWindow(hwnd, 2);
                    if (monitor != IntPtr.Zero)
                    {
                        MONITORINFO info = new MONITORINFO();
                        info.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
                        if (GetMonitorInfo(monitor, ref info))
                        {
                            PresentationSource source = PresentationSource.FromVisual(this);
                            if (source != null && source.CompositionTarget != null)
                            {
                                Matrix transform = source.CompositionTarget.TransformFromDevice;
                                // 使用 rcWork（排除任务栏），这样底边贴边会精准扒在任务栏顶边上
                                Point topLeft = transform.Transform(new Point(info.rcWork.Left, info.rcWork.Top));
                                Point bottomRight = transform.Transform(new Point(info.rcWork.Right, info.rcWork.Bottom));
                                double width = bottomRight.X - topLeft.X;
                                double height = bottomRight.Y - topLeft.Y;
                                if (width > 200 && height > 200)
                                {
                                    return new Rect(topLeft, bottomRight);
                                }
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                AppLog.Write("读取显示器工作区边界失败，已退回系统工作区。", ex);
            }
            return SystemParameters.WorkArea;
        }

        private void GetPetExtents(out double scale, out double petLeft, out double petRight, out double petTop, out double petBottom)
        {
            scale = Math.Min(Width, Height) / PetView.DesignStage * _session.DisplayScale;
            double centerX = Width / 2.0;
            double groundY = Height - Math.Max(26.0, Height * 0.11);
            petLeft = centerX - 88.0 * scale;
            petRight = centerX + 94.0 * scale;
            petTop = groundY - 196.0 * scale;
            petBottom = groundY + 12.0 * scale;
        }

        private DockSide DetectNearestEdge(Rect monitor)
        {
            if (monitor.IsEmpty)
            {
                return DockSide.None;
            }
            double scale, petLeft, petRight, petTop, petBottom;
            GetPetExtents(out scale, out petLeft, out petRight, out petTop, out petBottom);

            double leftDistance = Left + petLeft - monitor.Left;
            double rightDistance = monitor.Right - (Left + petRight);
            double topDistance = Top + petTop - monitor.Top;
            double bottomDistance = monitor.Bottom - (Top + petBottom);

            DockSide best = DockSide.None;
            double bestDistance = EdgeSnapDistance;
            if (leftDistance <= bestDistance) { bestDistance = leftDistance; best = DockSide.Left; }
            if (rightDistance < bestDistance) { bestDistance = rightDistance; best = DockSide.Right; }
            if (topDistance < bestDistance) { bestDistance = topDistance; best = DockSide.Top; }
            if (bottomDistance < bestDistance) { bestDistance = bottomDistance; best = DockSide.Bottom; }
            return best;
        }

        private void ComputeEdgeTarget(DockSide side, DockMode mode, Rect monitor, out double targetLeft, out double targetTop)
        {
            targetLeft = Left;
            targetTop = Top;
            if (monitor.IsEmpty || side == DockSide.None)
            {
                return;
            }

            double scale, petLeft, petRight, petTop, petBottom;
            GetPetExtents(out scale, out petLeft, out petRight, out petTop, out petBottom);

            double groundY = Height - Math.Max(26.0, Height * 0.11);
            double d = groundY - Height * 0.5; // 窗口中心到宠物小爪/脚底基线的距离

            double sink;
            if (mode == DockMode.Hidden) sink = EdgeHideSink * scale;
            else if (mode == DockMode.Peeking) sink = EdgePeekSink * scale;
            else if (mode == DockMode.Grabbing) sink = EdgeGrabSink * scale;
            else sink = -EdgeGap;

            double centerX = monitor.Left + monitor.Width / 2.0 - Width / 2.0;
            double centerY = monitor.Top + monitor.Height / 2.0 - Height / 2.0;

            double minLeft = monitor.Left - petLeft + EdgeGap;
            double maxLeft = monitor.Right - petRight - EdgeGap;
            double minTop = monitor.Top - petTop + EdgeGap;
            double maxTop = monitor.Bottom - petBottom - EdgeGap;

            switch (side)
            {
                case DockSide.Bottom:
                    // 扒在任务栏顶边（monitor.Bottom = rcWork.Bottom）：小爪基线对齐任务栏边缘
                    targetLeft = ClampRange(Left, minLeft, maxLeft, centerX);
                    targetTop = monitor.Bottom - groundY + sink;
                    break;

                case DockSide.Top:
                    // 倒挂扒在屏幕顶边：翻转后的基线位于 Height - groundY
                    targetLeft = ClampRange(Left, minLeft, maxLeft, centerX);
                    targetTop = monitor.Top - (Height - groundY) - sink;
                    break;

                case DockSide.Left:
                    // 顺时针 90° 趴在左边缘：基线位于 Width/2 - d，脑袋朝右探出
                    targetTop = ClampRange(Top, minTop, maxTop, centerY);
                    targetLeft = monitor.Left - (Width * 0.5 - d) - sink;
                    break;

                case DockSide.Right:
                    // 逆时针 90° 趴在右边缘：基线位于 Width/2 + d，脑袋朝左探出
                    targetTop = ClampRange(Top, minTop, maxTop, centerY);
                    targetLeft = monitor.Right - (Width * 0.5 + d) + sink;
                    break;
            }
        }

        private static double ClampRange(double value, double min, double max, double fallback)
        {
            if (max < min) return fallback;
            return value < min ? min : (value > max ? max : value);
        }

        private void EnterEdge(DockSide side, bool animateInitial)
        {
            _edge = side;
            _edgeMonitor = GetCurrentMonitorBoundsDip();
            _edgeMode = DockMode.None;
            _walking = false;
            _pendingBubbleText = null;
            _petView.EdgeOrientation = side;

            SetEdgeMode(DockMode.Hidden, 0.0);
            if (!animateInitial)
            {
                Left = _edgeTargetLeft;
                Top = _edgeTargetTop;
            }
            UpdateEdgeClip();

            double now = _session.Now;
            // 刚贴边躲好，约 2 秒后先探一次头打个招呼，随后按 5~8.5 秒自然周期冒头
            _edgeNextPeekAt = now + 2.0 + _random.NextDouble() * 0.7;
            _edgeNearUnlockAt = now + 1.15;

            double anchorLeft, anchorTop;
            ComputeEdgeTarget(side, DockMode.Exposed, _edgeMonitor, out anchorLeft, out anchorTop);
            _session.RememberPosition(anchorLeft, anchorTop, EdgeName(side));
        }

        private void ClearEdgeState()
        {
            _edge = DockSide.None;
            _edgeMode = DockMode.None;
            _edgeMonitor = Rect.Empty;
            _pendingBubbleText = null;
            _edgeActionEndAt = 0;
            if (_petView != null)
            {
                _petView.EdgeOrientation = DockSide.None;
                _petView.EdgeClipRect = null;
            }
            _session.UpdateEdgeContext(DockSide.None, DockMode.None, 0.0);
        }

        private void UpdateEdgeClip()
        {
            if (_petView == null)
            {
                return;
            }
            if (_edge == DockSide.None || _edgeMonitor.IsEmpty)
            {
                _petView.EdgeClipRect = null;
                return;
            }
            // 将工作区边界（尤其是底边任务栏顶边）换算为窗口局部裁剪框，让身体自然藏在任务栏/屏幕边缘后方
            double x0 = Math.Max(0.0, _edgeMonitor.Left - Left);
            double y0 = Math.Max(0.0, _edgeMonitor.Top - Top);
            double x1 = Math.Min(Width, _edgeMonitor.Right - Left);
            double y1 = Math.Min(Height, _edgeMonitor.Bottom - Top);
            // 窗口仍在滑动时，以实际裁剪线反算舞台坐标，手指不会跟着头部漂移。
            double scale = Math.Min(Width, Height) / PetView.DesignStage * _session.DisplayScale;
            double normal = _edge == DockSide.Bottom ? y1 - Height / 2 :
                _edge == DockSide.Top ? Height / 2 - y0 :
                _edge == DockSide.Left ? Width / 2 - x0 : x1 - Width / 2;
            double line = (normal - Height / 2 + Math.Max(26, Height * 0.11)) / scale;
            _petView.Motion.SetEdgeLine(line, _session.CurrentKind);

            if (x1 > x0 && y1 > y0)
            {
                _petView.EdgeClipRect = new Rect(x0, y0, x1 - x0, y1 - y0);
            }
            else
            {
                _petView.EdgeClipRect = new Rect(0, 0, 0, 0);
            }
        }

        private void SetEdgeMode(DockMode mode, double grabIntensity)
        {
            double now = _session.Now;
            _edgeMode = mode;

            if (mode == DockMode.Hidden)
            {
                _bubble.HideImmediately();
                _edgeNearUnlockAt = now + 0.50;
                _edgeNextPeekAt = now + 4.8 + _random.NextDouble() * 3.8;
                _edgeActionEndAt = 0;
            }
            else if (mode == DockMode.Peeking)
            {
                _edgePeekUntil = now + EdgePeekDuration;
                _edgeActionEndAt = 0;
                if (_edge != DockSide.Top) FlushPendingBubble();
            }
            else if (mode == DockMode.Grabbing)
            {
                _edgeLastActiveAt = now;
                if (_edge != DockSide.Top) FlushPendingBubble();
            }
            else if (mode == DockMode.Exposed)
            {
                _edgeLastActiveAt = now;
                _edgeActionEndAt = 0;
                if (_edge != DockSide.Top) FlushPendingBubble();
            }

            ComputeEdgeTarget(_edge, mode, _edgeMonitor, out _edgeTargetLeft, out _edgeTargetTop);
            _session.UpdateEdgeContext(_edge, mode, grabIntensity);
        }

        private void FlushPendingBubble()
        {
            if (!string.IsNullOrEmpty(_pendingBubbleText))
            {
                string text = _pendingBubbleText;
                double seconds = _pendingBubbleSeconds;
                _pendingBubbleText = null;
                _bubble.Show(text, seconds);
            }
        }

        private void UpdateEdgeFrame(double now, double dt, bool cursorValid, double cursorDistDip, bool cursorInside)
        {
            // 用帧率无关的阻尼平滑移动窗口，任何状态切换绝不卡顿或跳帧
            double smoothSpeed = _edgeMode == DockMode.Grabbing ? 11.5 : (_edgeMode == DockMode.Hidden ? 8.0 : 9.5);
            double factor = 1.0 - Math.Exp(-smoothSpeed * dt);
            if (Math.Abs(_edgeTargetLeft - Left) > 0.25)
            {
                Left = Left + (_edgeTargetLeft - Left) * factor;
            }
            else
            {
                Left = _edgeTargetLeft;
            }
            if (Math.Abs(_edgeTargetTop - Top) > 0.25)
            {
                Top = Top + (_edgeTargetTop - Top) * factor;
            }
            else
            {
                Top = _edgeTargetTop;
            }
            UpdateEdgeClip();

            if (_menuPopup.IsOpen)
            {
                if (_edgeMode == DockMode.Exposed)
                {
                    _edgeLastActiveAt = now;
                }
                return;
            }

            bool inGrabZone = cursorValid && (cursorInside || cursorDistDip <= EdgeGrabRadius);
            bool inDetectZone = cursorValid && (cursorInside || cursorDistDip <= EdgeDetectRadius);

            // 1. 完全探出模式（喂食/玩耍/睡觉或右键菜单）
            if (_edgeMode == DockMode.Exposed)
            {
                if (cursorInside)
                {
                    _edgeLastActiveAt = now;
                }
                if (_session.Action == PetAction.Eat || _session.Action == PetAction.Play)
                {
                    double remaining = Math.Max(0.0, _session.ActionDuration - _session.ActionElapsed);
                    double endsAt = now + remaining;
                    if (endsAt > _edgeActionEndAt) _edgeActionEndAt = endsAt;
                }
                else if (_session.Action == PetAction.Sleep)
                {
                    _edgeLastActiveAt = now;
                }

                if (!cursorInside && _session.Action != PetAction.Sleep && now >= Math.Max(_edgeLastActiveAt, _edgeActionEndAt) + 1.1)
                {
                    SetEdgeMode(DockMode.Hidden, 0.0);
                }
                return;
            }

            // 2. 贴边抓鼠标互动模式（不拖拽它出来，靠近时伸爪/伸触手抓鼠标！）
            if (inGrabZone && now >= _edgeNearUnlockAt)
            {
                double intensity = cursorInside
                    ? 1.0
                    : PetMotionController.Clamp(1.0 - (cursorDistDip - 48.0) / (EdgeGrabRadius - 48.0), 0.45, 1.0);

                if (_edgeMode != DockMode.Grabbing)
                {
                    SetEdgeMode(DockMode.Grabbing, intensity);
                }
                else
                {
                    _edgeLastActiveAt = now;
                    _session.UpdateEdgeContext(_edge, DockMode.Grabbing, intensity);
                }
                return;
            }

            if (_edgeMode == DockMode.Grabbing)
            {
                if (inDetectZone)
                {
                    // 鼠标退到稍远一点的观察圈：爪子柔和收回，稍顿后过渡回探头注视
                    _session.UpdateEdgeContext(_edge, DockMode.Grabbing, 0.25);
                    if (now - _edgeLastActiveAt > 0.38)
                    {
                        SetEdgeMode(DockMode.Peeking, 0.0);
                        _edgePeekUntil = now + 1.6;
                    }
                    return;
                }
                if (now >= _edgeLastActiveAt + EdgeRetreatGrace)
                {
                    SetEdgeMode(DockMode.Peeking, 0.0);
                    _edgePeekUntil = now + 1.2;
                }
                else
                {
                    _session.UpdateEdgeContext(_edge, DockMode.Grabbing, 0.12);
                }
                return;
            }

            // 3. 稍微靠近时先警觉冒头看着鼠标
            if (inDetectZone && now >= _edgeNearUnlockAt)
            {
                if (_edgeMode == DockMode.Hidden)
                {
                    SetEdgeMode(DockMode.Peeking, 0.0);
                }
                _edgePeekUntil = Math.Max(_edgePeekUntil, now + 1.2);
                return;
            }

            // 4. 无鼠标打扰：隐藏露出一点点 ↔ 过一会儿自动冒出来看看
            if (_edgeMode == DockMode.Hidden)
            {
                if (now >= _edgeNextPeekAt && now >= _edgeNearUnlockAt)
                {
                    SetEdgeMode(DockMode.Peeking, 0.0);
                }
            }
            else if (_edgeMode == DockMode.Peeking)
            {
                if (now >= _edgePeekUntil)
                {
                    SetEdgeMode(DockMode.Hidden, 0.0);
                }
            }
        }

        private void TryDockOrSaveAfterDrag()
        {
            Rect monitor = GetCurrentMonitorBoundsDip();
            DockSide side = DetectNearestEdge(monitor);
            if (side != DockSide.None)
            {
                EnterEdge(side, true);
                return;
            }
            ClearEdgeState();
            _session.RememberPosition(Left, Top, null);
            _nextWanderAt = _session.Now + NextWanderDelay(14.0, 24.0);
        }

        private static string EdgeName(DockSide side)
        {
            switch (side)
            {
                case DockSide.Left: return "left";
                case DockSide.Right: return "right";
                case DockSide.Top: return "top";
                case DockSide.Bottom: return "bottom";
                default: return null;
            }
        }

        private static DockSide ParseEdge(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return DockSide.None;
            switch (value.Trim().ToLowerInvariant())
            {
                case "left": return DockSide.Left;
                case "right": return DockSide.Right;
                case "top": return DockSide.Top;
                case "bottom": return DockSide.Bottom;
                default: return DockSide.None;
            }
        }

        private Point GetCursorDip()
        {
            System.Drawing.Point p = System.Windows.Forms.Cursor.Position;
            Point device = new Point(p.X, p.Y);
            PresentationSource source = PresentationSource.FromVisual(this);
            if (source != null && source.CompositionTarget != null)
            {
                return source.CompositionTarget.TransformFromDevice.Transform(device);
            }
            return device;
        }

        // ------------------------------------------------------------------
        // 鼠标操作：单击互动 / 拖动离开或贴边 / 双击开小窝 / 右键快捷换宠
        // ------------------------------------------------------------------

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            if (_menuPopup.IsOpen)
            {
                _menuPopup.IsOpen = false;
            }

            if (e.ClickCount == 2)
            {
                _isPointerDown = false;
                _isDragging = false;
                _suppressClick = true;
                if (IsMouseCaptured) ReleaseMouseCapture();
                e.Handled = true;
                RaiseOpenDashboard();
                return;
            }

            // 无论正常态还是贴边态，按下都允许：轻轻一点 = 互动；拖动 >5px = 拉出来/自由拖动
            _isPointerDown = true;
            _isDragging = false;
            _suppressClick = false;
            _pressCursor = GetCursorDip();
            _dragStartLeft = Left;
            _dragStartTop = Top;
            CaptureMouse();
            e.Handled = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!_isPointerDown || e.LeftButton != MouseButtonState.Pressed)
            {
                return;
            }
            Point current = GetCursorDip();
            Vector delta = current - _pressCursor;
            if (!_isDragging && delta.Length > 5.0)
            {
                _isDragging = true;
                _walking = false;
                _bubble.HideImmediately();
                if (_edge != DockSide.None)
                {
                    ClearEdgeState();
                }
                _session.BeginDrag();
            }
            if (_isDragging)
            {
                Left = ClampLeft(_dragStartLeft + delta.X);
                Top = ClampTop(_dragStartTop + delta.Y);
            }
            e.Handled = true;
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            if (_suppressClick)
            {
                _suppressClick = false;
                e.Handled = true;
                return;
            }
            if (!_isPointerDown)
            {
                return;
            }

            _isPointerDown = false;
            bool wasDragging = _isDragging;
            _isDragging = false;
            if (IsMouseCaptured) ReleaseMouseCapture();
            e.Handled = true;

            if (wasDragging)
            {
                _session.EndDrag();
                TryDockOrSaveAfterDrag();
            }
            else
            {
                // 贴边时轻点不强行拉出，保持贴边可爱互动！正常桌面单击触发连击互动
                if (_edge != DockSide.None)
                {
                    _edgeLastActiveAt = _session.Now;
                    if (_edgeMode == DockMode.Hidden)
                    {
                        SetEdgeMode(DockMode.Grabbing, 0.9);
                    }
                }
                _session.Trigger(PetAction.Pet);
                _nextWanderAt = _session.Now + NextWanderDelay(15.0, 26.0);
            }
        }

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            base.OnLostMouseCapture(e);
            if (_isDragging)
            {
                _isDragging = false;
                _isPointerDown = false;
                _session.EndDrag();
                TryDockOrSaveAfterDrag();
            }
            else
            {
                _isPointerDown = false;
            }
        }

        protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseRightButtonUp(e);
            if (_isDragging)
            {
                return;
            }
            e.Handled = true;
            if (_menuPopup.IsOpen)
            {
                _menuPopup.IsOpen = false;
                return;
            }
            if (_edge != DockSide.None && _edgeMode != DockMode.Exposed)
            {
                SetEdgeMode(DockMode.Exposed, 0.0);
            }
            _isPointerDown = false;
            BuildMenu();
            _menuPopup.IsOpen = true;
        }

        private void BuildMenu()
        {
            _menuList.Children.Clear();

            StackPanel header = new StackPanel();
            TextBlock title = Theme.Text(_session.PetName + " · " + (_session.HasFixedStyle ? PetSession.StyleName(_session.ActiveRenderStyle) : _session.CurrentPack.Name), 13.0, Theme.Ink, FontWeights.SemiBold);
            TextBlock sub = Theme.Text("亲密 Lv." + _session.BondLevel + " · " + _session.StatusLine, 10.4, Theme.Muted);
            sub.Margin = new Thickness(0, 2, 0, 0);
            header.Children.Add(title);
            header.Children.Add(sub);
            Border headerHost = new Border();
            headerHost.Padding = new Thickness(10, 8, 10, 6);
            headerHost.Child = header;
            _menuList.Children.Add(headerHost);
            _menuList.Children.Add(Divider());

            // 客宠锁定自身形象，切换主宠由小窝或主窗口负责。
            if (!_session.IsGuest) AddPartnerRows();
            bool party = _session.Settings.PartyMode;
            _menuList.Children.Add(MenuRow(party ? "结束派对" : "一起开派对", IconKind.Sparkle, Theme.AccentDeep,
                delegate { _session.SetPartyMode(!party); }, !_session.IsGuest));
            bool super = _session.Settings.SuperPartyMode;
            _menuList.Children.Add(MenuRow(super ? "结束超级派对" : "超级派对", super ? IconKind.Check : IconKind.Sparkle, Theme.Gold,
                delegate { _session.SetSuperPartyMode(!super); }, !_session.IsGuest));
            bool shift = _session.Settings.ShiftScheduleEnabled;
            _menuList.Children.Add(MenuRow("按时间轮班", shift ? IconKind.Check : IconKind.Sun, Theme.Forest,
                delegate { _session.SetShiftScheduleEnabled(!shift); }, true));
            _menuList.Children.Add(MenuRow("演示交班", IconKind.Sparkle, Theme.Sky, _session.RequestDemoHandover));
            AddActionRows();
        }

        private void AddPartnerRows()
        {
            TextBlock switchTitle = Theme.Text("切换伙伴", 10.2, Theme.Muted, FontWeights.SemiBold);
            switchTitle.Margin = new Thickness(10, 2, 10, 4);
            _menuList.Children.Add(switchTitle);

            string[] quickIds = new string[] { PetPack.ButterBearId, PetPack.SquidwardId, PetPack.CapybaraId };
            for (int i = 0; i < quickIds.Length; i++)
            {
                PetPack p = _session.Packs.Find(quickIds[i]);
                bool active = string.Equals(_session.ActivePackId, p.Id, StringComparison.OrdinalIgnoreCase);
                string idCopy = p.Id;
                _menuList.Children.Add(MenuRow(
                    p.Name + (active ? "  ✓" : ""),
                    active ? IconKind.Check : IconKind.Sparkle,
                    active ? Theme.Forest : Theme.AccentDeep,
                    delegate { _session.SelectPack(idCopy); }, true));
            }
        }

        private void AddActionRows()
        {
            if (!_session.HasFixedStyle)
            {
                string nextStyle = _session.NextStyle;
                string styleRowText = "画风模式 · 切换到" + PetSession.StyleName(nextStyle);
                _menuList.Children.Add(MenuRow(styleRowText, IconKind.Refresh, Theme.ForestMid, delegate
                {
                    _session.SetRenderStyle(nextStyle);
                }, true));
            }

            _menuList.Children.Add(Divider());

            _menuList.Children.Add(MenuRow("互动摸摸", IconKind.Heart, Theme.Coral, delegate
            {
                _session.Trigger(PetAction.Pet);
            }));
            _menuList.Children.Add(MenuRow("喂点好吃的", IconKind.Cookie, Theme.AccentDeep, delegate
            {
                _session.Trigger(PetAction.Eat);
            }));
            _menuList.Children.Add(MenuRow("一起玩耍", IconKind.Ball, Theme.Sky, delegate
            {
                _session.Trigger(PetAction.Play);
            }));
            if (_session.IsAsleep)
            {
                _menuList.Children.Add(MenuRow("叫醒它", IconKind.Sun, Theme.Gold, delegate
                {
                    _session.Trigger(PetAction.Sleep);
                }));
            }
            else
            {
                _menuList.Children.Add(MenuRow("哄它睡觉", IconKind.Moon, Theme.ForestMid, delegate
                {
                    _session.Trigger(PetAction.Sleep);
                }));
            }

            _menuList.Children.Add(Divider());

            _menuList.Children.Add(MenuRow("打开小窝", IconKind.Home, Theme.ForestMid, delegate
            {
                RaiseOpenDashboard();
            }));
            _menuList.Children.Add(MenuRow("先躲起来", IconKind.Minimize, Theme.InkSoft, delegate
            {
                EventHandler handler = HideRequested;
                if (handler != null) handler(this, EventArgs.Empty);
            }));
            _menuList.Children.Add(MenuRow("退出栖宠", IconKind.Exit, Theme.InkSoft, delegate
            {
                EventHandler handler = ExitRequested;
                if (handler != null) handler(this, EventArgs.Empty);
            }));
        }

        internal static Border Divider()
        {
            Border divider = new Border();
            divider.Height = 1;
            divider.Background = Theme.LineSoft;
            divider.Margin = new Thickness(6, 5, 6, 5);
            return divider;
        }

        private ClickCard MenuRow(string text, IconKind icon, Brush iconBrush, Action onClick, bool keepOpen = false)
        {
            ClickCard row = CreateMenuRow(text, icon, iconBrush, false);
            row.Click += delegate
            {
                if (!keepOpen) _menuPopup.IsOpen = false;
                onClick();
                // 保留弹窗锚点，只刷新伙伴勾选、标题和下一档画风。
                if (keepOpen && _menuPopup.IsOpen) BuildMenu();
            };
            return row;
        }

        internal static ClickCard CreateMenuRow(string text, IconKind icon, Brush iconBrush, bool primary)
        {
            ClickCard row = new ClickCard();
            row.EnablePressFeedback();
            row.CornerRadius = new CornerRadius(10);
            row.Padding = new Thickness(9, 6, 10, 6);
            row.Margin = new Thickness(0, 0, 0, 1);
            row.SetPalette(Theme.Transparent, Theme.CanvasDeep, Theme.LineSoft);

            Grid grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(26) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            IconView iconView = new IconView(icon, iconBrush, 15);
            iconView.HorizontalAlignment = HorizontalAlignment.Left;
            iconView.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(iconView, 0);
            grid.Children.Add(iconView);
            TextBlock label = Theme.Text(text, 12.2, Theme.Ink, primary ? FontWeights.Bold : FontWeights.Normal);
            label.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(label, 1);
            grid.Children.Add(label);
            row.Child = grid;
            return row;
        }

        internal static void UpdateMenuRow(ClickCard row, string label, IconKind kind, Brush color)
        {
            Grid content = (Grid)row.Child;
            IconView icon = (IconView)content.Children[0];
            icon.Kind = kind;
            icon.Foreground = color;
            ((TextBlock)content.Children[1]).Text = label;
        }

        private void RaiseOpenDashboard()
        {
            _menuPopup.IsOpen = false;
            EventHandler handler = OpenDashboardRequested;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }
    }
}
