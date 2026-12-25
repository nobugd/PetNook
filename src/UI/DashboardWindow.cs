using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using PetNook.Core;

namespace PetNook.UI
{
    public enum DashboardPage
    {
        Home,
        Appearance,
        PartyAndShift
    }

    /// <summary>「小窝」面板：状态、互动、外观设置与实时预览。</summary>
    public sealed class DashboardWindow : Window
    {
        private const double DesignWidth = 1000;
        private const double DesignHeight = 728;

        private static readonly double[] ScaleOptions = new double[] { 0.85, 1.0, 1.18 };
        private static readonly string[] ScaleLabels = new string[] { "小巧", "标准", "大只" };
        private static readonly string[] StyleKeys = PetSession.Styles;

        private static readonly Brush NavHoverBrush = Theme.B(228, 228, 222);
        private static readonly Brush NavPressedBrush = Theme.Divider;
        private static readonly Brush SegmentHoverBrush = Theme.Canvas;
        private readonly Dictionary<string, ClickCard> _portraits = new Dictionary<string, ClickCard>();
        private readonly Dictionary<PetAction, ClickCard> _poses = new Dictionary<PetAction, ClickCard>();
        private readonly System.Windows.Threading.DispatcherTimer _poseTimer = new System.Windows.Threading.DispatcherTimer();
        private NookScene _scene;
        private Border _viewer;
        private PetView _livePet;
        private Border _avatar;
        private PetPack _shownPack;
        private double _shownScale;
        private TextBlock _online;

        private sealed class NavRef
        {
            public DashboardPage Page;
            public ClickCard Card;
            public IconView Icon;
            public TextBlock Label;
            public Ellipse Dot;
        }

        private sealed class StatRef
        {
            public TextBlock ValueText;
            public ScaleTransform Scale;
            public double Current;
        }

        private readonly PetSession _session;
        private readonly double _uiScale;
        private readonly List<NavRef> _navItems = new List<NavRef>();

        private DashboardPage _currentPage;
        private bool _ready;
        private bool _allowClose;
        private bool _updatingUi;
        private bool _hiddenTipShown;
        private bool _fadeInitialized;

        private TextBlock _pageTitle;
        private TextBlock _pageSubtitle;
        private Grid _homePage;
        private Grid _appearancePage, _partyPage;

        // 小窝页
        private TextBlock _identityName;
        private TextBlock _identityStatus;
        private TextBlock _identityBond;
        private ClickCard _sleepTile;
        private IconView _sleepIcon;
        private Border _sleepIconHost;
        private TextBlock _sleepTitle;
        private TextBlock _sleepCaption;
        private StatRef _moodStat;
        private StatRef _fullnessStat;
        private StatRef _energyStat;
        private StatRef _bondStat;

        // 外观页
        private Dropdown _packDropdown;
        private TextBlock _packCount;
        private TextBox _nameBox;
        private ClickCard[] _sizeCards;
        private TextBlock[] _sizeTexts;
        private ClickCard[] _styleCards;
        private TextBlock[] _styleTexts;
        private ToggleSwitch _topToggle;
        private ToggleSwitch _startupToggle;
        private ToggleSwitch _wanderToggle;
        private ToggleSwitch _shiftToggle;
        private TextBlock _shiftSummary;
        private readonly TextBlock[] _shiftTimes = new TextBlock[3];
        private readonly ClickCard[] _earlier = new ClickCard[3], _later = new ClickCard[3];
        private TextBlock _partyLabel, _superLabel, _partyCount, _styleHint, _shiftStatus;
        private readonly ClickCard[] _modes = new ClickCard[3];
        private readonly TextBlock[] _shiftNames = new TextBlock[3];
        private readonly TextBlock[] _ranges = new TextBlock[3];
        private string _editingPack;
        private SpeechBubble _previewBubble;
        private TextBlock _previewName;
        private TextBlock _previewMeta;

        public event EventHandler ExitRequested;
        public event EventHandler HiddenToTray;

        public DashboardWindow(PetSession session)
        {
            _session = session;
            _currentPage = DashboardPage.Home;

            Rect work = SystemParameters.WorkArea;
            bool needsScale = (work.Width < DesignWidth + 12) || (work.Height < DesignHeight + 12);
            double scale = needsScale
                ? Math.Min(1.0, Math.Min((work.Width - 16) / DesignWidth, (work.Height - 16) / DesignHeight))
                : 1.0;
            if (scale < 0.72)
            {
                scale = 0.72;
            }
            _uiScale = scale;

            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = true;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Title = "栖宠 PetNook · 小窝";
            Width = Math.Round(DesignWidth * _uiScale);
            Height = Math.Round(DesignHeight * _uiScale);
            SnapsToDevicePixels = true;
            UseLayoutRounding = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            TextOptions.SetTextRenderingMode(this, TextRenderingMode.ClearType);
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);

            try
            {
                string ico = DataPaths.IconPath;
                if (File.Exists(ico))
                {
                    var decoder = new System.Windows.Media.Imaging.IconBitmapDecoder(new Uri(ico, UriKind.Absolute),
                        System.Windows.Media.Imaging.BitmapCreateOptions.None, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
                    // WPF 可能先返回托盘小图，侧栏使用最大尺寸避免高分屏放大模糊。
                    foreach (var iconFrame in decoder.Frames)
                    {
                        if (Icon == null || iconFrame.Width > Icon.Width) Icon = iconFrame;
                    }
                }
            }
            catch
            {
                // 没读到图标不影响主界面。
            }

            Grid designRoot = new Grid();
            designRoot.Width = DesignWidth;
            designRoot.Height = DesignHeight;

            Grid frameContent = new Grid();
            frameContent.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(200) });
            frameContent.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            frameContent.Children.Add(BuildSidebar());
            frameContent.Children.Add(BuildMain());

            Border frameShadow = new Border();
            frameShadow.Margin = new Thickness(20);
            frameShadow.CornerRadius = new CornerRadius(24);
            frameShadow.Background = Theme.Canvas;
            frameShadow.Effect = Theme.Shadow(32, 10, 0.16);
            designRoot.Children.Add(frameShadow);

            Border frame = new Border();
            frame.Margin = new Thickness(20);
            frame.CornerRadius = new CornerRadius(24);
            frame.Background = Theme.Canvas;
            frame.BorderBrush = Theme.B(228, 228, 220);
            frame.BorderThickness = new Thickness(1);
            frame.SnapsToDevicePixels = true;
            frame.UseLayoutRounding = true;
            RenderOptions.SetClearTypeHint(frame, ClearTypeHint.Enabled);
            TextOptions.SetTextFormattingMode(frame, TextFormattingMode.Display);
            TextOptions.SetTextRenderingMode(frame, TextRenderingMode.ClearType);
            RenderOptions.SetBitmapScalingMode(frame, BitmapScalingMode.HighQuality);
            frame.MouseLeftButtonDown += OnFrameMouseLeftButtonDown;
            frame.Child = frameContent;
            designRoot.Children.Add(frame);

            // 常规工作区原生排版，小屏按可用空间缩放布局，不使用整窗位图拉伸。
            if (_uiScale < 1) designRoot.LayoutTransform = new ScaleTransform(_uiScale, _uiScale);
            Content = designRoot;

            _session.Changed += OnSessionChanged;
            _session.PacksChanged += OnPacksChanged;
            _session.Bubble += OnSessionBubble;
            IsVisibleChanged += OnDashboardIsVisibleChanged;

            _ready = true;
            RefreshPacksUi();
            ShowPage(DashboardPage.Home);
            RefreshAll();
        }

        // ------------------------------------------------------------------
        // 对外操作
        // ------------------------------------------------------------------

        public void ShowPage(DashboardPage page)
        {
            _currentPage = page;
            bool home = page == DashboardPage.Home;
            _homePage.Visibility = home ? Visibility.Visible : Visibility.Collapsed;
            _appearancePage.Visibility = page == DashboardPage.Appearance ? Visibility.Visible : Visibility.Collapsed;
            _partyPage.Visibility = page == DashboardPage.PartyAndShift ? Visibility.Visible : Visibility.Collapsed;

            foreach (NavRef nav in _navItems)
            {
                bool selected = nav.Page == page;
                nav.Card.SetPalette(
                    selected ? Theme.White : Theme.Transparent,
                    selected ? Theme.White : NavHoverBrush,
                    NavPressedBrush);
                nav.Card.BorderThickness = new Thickness(selected ? 1 : 0);
                nav.Card.BorderBrush = selected ? Theme.Line : Brushes.Transparent;
                Brush fg = selected ? Theme.Ink : Theme.InkSoft;
                nav.Icon.Foreground = fg;
                nav.Label.Foreground = fg;
                nav.Label.FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal;
                nav.Dot.Visibility = selected ? Visibility.Visible : Visibility.Collapsed;
            }
            UpdateHeaderText();
        }

        public DashboardPage CurrentPage
        {
            get { return _currentPage; }
        }

        public void AllowClose()
        {
            _allowClose = true;
        }

        public void PrepareForExit()
        {
            _allowClose = true;
        }

        public void HideToTray()
        {
            EndPreview();
            _previewBubble.HideImmediately();
            Hide();
            if (!_hiddenTipShown)
            {
                _hiddenTipShown = true;
                EventHandler handler = HiddenToTray;
                if (handler != null)
                {
                    handler(this, EventArgs.Empty);
                }
            }
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            if (!_allowClose)
            {
                e.Cancel = true;
                HideToTray();
                return;
            }
            base.OnClosing(e);
        }

        protected override void OnClosed(EventArgs e)
        {
            _poseTimer.Stop();
            _session.Changed -= OnSessionChanged;
            _session.PacksChanged -= OnPacksChanged;
            _session.Bubble -= OnSessionBubble;
            IsVisibleChanged -= OnDashboardIsVisibleChanged;
            base.OnClosed(e);
        }

        private void OnDashboardIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if ((bool)e.NewValue)
            {
                if (!_fadeInitialized)
                {
                    _fadeInitialized = true;
                }
                DoubleAnimation fade = new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(160));
                fade.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };
                BeginAnimation(OpacityProperty, fade);
                RefreshAll();
            }
        }

        // ------------------------------------------------------------------
        // 侧栏
        // ------------------------------------------------------------------

        private FrameworkElement BuildSidebar()
        {
            Border sidebar = new Border();
            sidebar.Background = Theme.CanvasDeep;
            sidebar.CornerRadius = new CornerRadius(23, 0, 0, 23);
            sidebar.BorderBrush = Theme.Divider;
            sidebar.BorderThickness = new Thickness(0, 0, 1, 0);
            sidebar.Padding = new Thickness(0);
            Grid.SetColumn(sidebar, 0);

            Grid layout = new Grid();
            layout.Margin = new Thickness(14, 23, 14, 16);
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            sidebar.Child = layout;

            // 品牌
            Grid brand = new Grid();
            brand.Margin = new Thickness(4, 0, 4, 0);
            brand.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            brand.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            FrameworkElement mark = Icon == null ? (FrameworkElement)new BrandMark()
                : new Image { Source = Icon, Width = 42, Height = 42, IsHitTestVisible = false };
            mark.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(mark, 0);
            brand.Children.Add(mark);

            StackPanel brandText = new StackPanel { Margin = new Thickness(10, 0, 0, 0) };
            brandText.Children.Add(Theme.Text("栖宠", 18, Theme.Ink, FontWeights.Bold));
            brandText.Children.Add(Theme.Text("PetNook", 12, Theme.InkSoft, FontWeights.SemiBold));
            Grid.SetColumn(brandText, 1);
            brand.Children.Add(brandText);
            Border version = Capsule(Theme.Text("v2.0", 10, Theme.InkSoft), Theme.SurfaceAlt);
            version.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumn(version, 1);
            brand.Children.Add(version);
            Grid.SetRow(brand, 0);
            layout.Children.Add(brand);

            // 导航
            StackPanel nav = new StackPanel();
            nav.Margin = new Thickness(0, 34, 0, 0);
            nav.Children.Add(BuildNavItem(DashboardPage.Home, IconKind.Home, "小窝总览"));
            nav.Children.Add(BuildNavItem(DashboardPage.Appearance, IconKind.Sparkle, "形象与画风"));
            nav.Children.Add(BuildNavItem(DashboardPage.PartyAndShift, IconKind.Sun, "派对与轮班"));
            Grid.SetRow(nav, 1);
            layout.Children.Add(nav);

            // 底部：状态卡
            Border statusCard = new Border();
            statusCard.Background = Theme.Alpha(Colors.White, 148);
            statusCard.CornerRadius = new CornerRadius(16);
            statusCard.Padding = new Thickness(10, 14, 10, 10);
            StackPanel statusStack = new StackPanel();
            StackPanel onlineRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            Grid signal = new Grid { Width = 15, Height = 15, Margin = new Thickness(0, 0, 5, 0) };
            Ellipse glow = new Ellipse { Fill = Theme.GreenDot };
            glow.BeginAnimation(OpacityProperty, new DoubleAnimation(0.08, 0.27, TimeSpan.FromSeconds(1.6))
                { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever });
            signal.Children.Add(glow);
            signal.Children.Add(new Ellipse { Width = 7, Height = 7, Fill = Theme.GreenDot });
            onlineRow.Children.Add(signal);
            _online = Theme.Text("", 11.5, Theme.InkSoft, FontWeights.SemiBold);
            onlineRow.Children.Add(_online);
            statusStack.Children.Add(onlineRow);

            ClickCard backToDesktop = BuildFlatButton("收起小窝", IconKind.ArrowRight,
                Theme.White, Theme.Ink, Theme.ForestHover, Theme.ForestDeep,
                12, FontWeights.SemiBold, true, HideToTray);
            backToDesktop.Height = 38;
            backToDesktop.Margin = new Thickness(0, 13, 0, 0);
            statusStack.Children.Add(backToDesktop);
            statusCard.Child = statusStack;
            Grid.SetRow(statusCard, 3);
            layout.Children.Add(statusCard);

            // 退出
            ClickCard exit = BuildFlatButton("退出栖宠", IconKind.Exit,
                Theme.InkSoft, Theme.Transparent, NavHoverBrush, NavPressedBrush,
                11.5, FontWeights.Normal, true, RaiseExit);
            exit.Margin = new Thickness(0, 8, 0, 0);
            Grid.SetRow(exit, 4);
            layout.Children.Add(exit);

            return sidebar;
        }

        private ClickCard BuildNavItem(DashboardPage page, IconKind icon, string label)
        {
            ClickCard card = new ClickCard();
            card.Height = 44;
            card.CornerRadius = new CornerRadius(11);
            card.Padding = new Thickness(11, 0, 10, 0);
            card.Margin = new Thickness(0, 0, 0, 5);
            card.SetPalette(Theme.Transparent, NavHoverBrush, NavPressedBrush);

            Grid content = new Grid();
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(26) });
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            IconView iconView = new IconView(icon, Theme.InkSoft, 18);
            iconView.VerticalAlignment = VerticalAlignment.Center;
            iconView.HorizontalAlignment = HorizontalAlignment.Left;
            Grid.SetColumn(iconView, 0);
            content.Children.Add(iconView);

            TextBlock text = Theme.Text(label, 13.2, Theme.InkSoft);
            text.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(text, 1);
            content.Children.Add(text);

            Ellipse dot = new Ellipse();
            dot.Width = 6;
            dot.Height = 6;
            dot.Fill = Theme.Ink;
            dot.VerticalAlignment = VerticalAlignment.Center;
            dot.Visibility = Visibility.Collapsed;
            Grid.SetColumn(dot, 2);
            content.Children.Add(dot);

            card.Child = content;
            card.Click += delegate { ShowPage(page); };

            NavRef reference = new NavRef();
            reference.Page = page;
            reference.Card = card;
            reference.Icon = iconView;
            reference.Label = text;
            reference.Dot = dot;
            _navItems.Add(reference);
            return card;
        }

        private ClickCard BuildFlatButton(string text, IconKind? icon, Brush foreground, Brush normal, Brush hover, Brush pressed,
            double fontSize, FontWeight weight, bool centered, Action onClick)
        {
            ClickCard button = new ClickCard();
            button.CornerRadius = new CornerRadius(10);
            button.Padding = new Thickness(8, 7, 8, 7);
            button.SetPalette(normal, hover, pressed);

            StackPanel row = new StackPanel();
            row.Orientation = Orientation.Horizontal;
            row.HorizontalAlignment = centered ? HorizontalAlignment.Center : HorizontalAlignment.Left;
            if (icon.HasValue)
            {
                IconView view = new IconView(icon.Value, foreground, 14);
                view.VerticalAlignment = VerticalAlignment.Center;
                view.Margin = new Thickness(0, 0, 6, 0);
                row.Children.Add(view);
            }
            TextBlock label = Theme.Text(text, fontSize, foreground, weight);
            label.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(label);
            button.Child = row;
            button.Tag = label;
            button.Click += delegate { onClick(); };
            return button;
        }

        // ------------------------------------------------------------------
        // 顶部与页面容器
        // ------------------------------------------------------------------

        private FrameworkElement BuildMain()
        {
            Grid main = new Grid();
            Grid.SetColumn(main, 1);
            main.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            main.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            main.Children.Add(BuildHeader());

            Grid host = new Grid();
            host.Margin = new Thickness(22, 0, 22, 20);
            host.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            Grid.SetRow(host, 1);
            main.Children.Add(host);

            // 三页共享一个舞台，切换设置时保持宠物的位置和动画进度。
            host.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(294) });
            host.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
            host.ColumnDefinitions.Add(new ColumnDefinition());
            host.Children.Add(BuildPreviewCard());
            _homePage = (Grid)BuildHomePage();
            _appearancePage = (Grid)BuildAppearancePage();
            _appearancePage.Visibility = Visibility.Collapsed;
            Grid.SetColumn(_homePage, 2);
            Grid.SetColumn(_appearancePage, 2);
            host.Children.Add(_homePage);
            host.Children.Add(_appearancePage);
            _partyPage = BuildPartyPage();
            Grid.SetColumn(_partyPage, 2);
            host.Children.Add(_partyPage);
            return main;
        }

        private FrameworkElement BuildHeader()
        {
            Grid header = new Grid();
            header.Margin = new Thickness(22, 17, 22, 15);

            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Border dragArea = new Border();
            dragArea.Background = Brushes.Transparent;
            dragArea.HorizontalAlignment = HorizontalAlignment.Stretch;
            dragArea.VerticalAlignment = VerticalAlignment.Stretch;
            StackPanel titles = new StackPanel();
            _pageTitle = Theme.Text("小窝总览", 23, Theme.Ink, FontWeights.Bold);
            _pageTitle.LineHeight = 30;
            _pageSubtitle = Theme.Text("", 12.3, Theme.Muted);
            _pageSubtitle.Margin = new Thickness(0, 3, 0, 0);
            titles.Children.Add(_pageTitle);
            titles.Children.Add(_pageSubtitle);
            dragArea.Child = titles;
            Grid.SetColumn(dragArea, 0);
            header.Children.Add(dragArea);

            StackPanel right = new StackPanel();
            right.Orientation = Orientation.Horizontal;
            right.VerticalAlignment = VerticalAlignment.Top;
            right.HorizontalAlignment = HorizontalAlignment.Right;

            ClickCard minimize = BuildWindowButton(IconKind.Minimize, "收起小窝（桌宠继续陪伴）", HideToTray);
            minimize.Margin = new Thickness(0, 0, 6, 0);
            right.Children.Add(minimize);

            ClickCard close = BuildWindowButton(IconKind.Close, "收起小窝（退出请用侧栏或托盘菜单）", HideToTray);
            right.Children.Add(close);


            Grid.SetColumn(right, 1);
            header.Children.Add(right);
            return header;
        }

        private void OnFrameMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton != MouseButtonState.Pressed || e.ClickCount != 1)
            {
                return;
            }
            // 自动避开所有交互控件（按钮、输入框、开关、下拉、舞台），窗口顶部与侧栏等所有空白处皆可流畅拖动
            DependencyObject current = e.OriginalSource as DependencyObject;
            while (current != null && current != this)
            {
                if (current is ClickCard || current is TextBox || current is ToggleSwitch
                    || current is Dropdown || current is ButtonBase || current == _viewer)
                {
                    return;
                }
                current = VisualTreeHelper.GetParent(current);
            }
            e.Handled = true;
            try
            {
                DragMove();
            }
            catch (InvalidOperationException)
            {
            }
        }

        private ClickCard BuildWindowButton(IconKind kind, string tip, Action onClick)
        {
            ClickCard button = new ClickCard();
            button.Width = 32;
            button.Height = 32;
            button.CornerRadius = new CornerRadius(16);
            button.BorderBrush = Theme.Line;
            button.BorderThickness = new Thickness(1);
            button.SetPalette(Theme.Surface, Theme.CanvasDeep, Theme.LineSoft);
            IconView icon = new IconView(kind, Theme.InkSoft, 15);
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            icon.VerticalAlignment = VerticalAlignment.Center;
            button.Child = icon;
            ToolTipService.SetToolTip(button, tip);
            button.Click += delegate { onClick(); };
            return button;
        }

        private void UpdateHeaderText()
        {
            string name = _session.PetName;
            if (_currentPage == DashboardPage.Home)
            {
                _pageTitle.Text = "小窝总览";
                _pageSubtitle.Text = "今天也和" + name + "好好待在一起。";
            }
            else if (_currentPage == DashboardPage.PartyAndShift)
            {
                _pageTitle.Text = "派对与轮班";
                _pageSubtitle.Text = "邀请伙伴同框，或让它们按时接班。";
            }
            else
            {
                _pageTitle.Text = "形象与画风";
                _pageSubtitle.Text = "把" + name + "和它的小窝，调成你喜欢的样子。";
            }
        }

        // ------------------------------------------------------------------
        // 小窝页
        // ------------------------------------------------------------------

        private static Border Capsule(UIElement child, Brush background)
        {
            return new Border { Background = background, CornerRadius = new CornerRadius(14),
                Padding = new Thickness(8, 3, 8, 3), VerticalAlignment = VerticalAlignment.Center, Child = child };
        }

        private static Border Card()
        {
            // 不直接在文字容器上挂 DropShadowEffect（否则 WPF 会将其栅格化为 96DPI 位图并关闭 ClearType 导致文字发虚）。
            Border b = new Border { Background = Theme.Surface, BorderBrush = Theme.Line, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(18), SnapsToDevicePixels = true, UseLayoutRounding = true };
            RenderOptions.SetClearTypeHint(b, ClearTypeHint.Enabled);
            return b;
        }

        private FrameworkElement BuildHomePage()
        {
            Grid right = new Grid();
            right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            right.RowDefinitions.Add(new RowDefinition());

            Border identity = Card();
            identity.Padding = new Thickness(14, 16, 14, 16);
            right.Children.Add(identity);
            DockPanel profile = new DockPanel();
            identity.Child = profile;
            _avatar = new Border { Height = 50, Width = 50, CornerRadius = new CornerRadius(25), Margin = new Thickness(0, 0, 10, 0) };
            profile.Children.Add(_avatar);
            _identityBond = Theme.Text("", 11, Theme.ForestMid, FontWeights.SemiBold);
            Border bond = Capsule(_identityBond, Theme.SageSoft);
            DockPanel.SetDock(bond, Dock.Right);
            profile.Children.Add(bond);
            StackPanel info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            _identityName = Theme.Text("", 17, Theme.Ink, FontWeights.Bold);
            _identityName.TextTrimming = TextTrimming.CharacterEllipsis;
            info.Children.Add(_identityName);
            _identityStatus = Theme.Text("", 11, Theme.InkSoft);
            Border status = Capsule(_identityStatus, Theme.Canvas);
            status.HorizontalAlignment = HorizontalAlignment.Left;
            status.Margin = new Thickness(0, 4, 0, 0);
            info.Children.Add(status);
            profile.Children.Add(info);

            // 互动按钮
            Grid actions = new Grid();
            actions.Margin = new Thickness(0, 12, 0, 0);
            actions.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            actions.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            actions.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            actions.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetRow(actions, 1);
            right.Children.Add(actions);

            IconView tempIcon;
            Border tempHost;
            TextBlock tempTitle;
            TextBlock tempCaption;

            ClickCard petTile = BuildActionTile(IconKind.Heart, Theme.Coral, Theme.CoralSoft, "摸摸", "心情 +6",
                delegate { _session.Trigger(PetAction.Pet); },
                out tempIcon, out tempHost, out tempTitle, out tempCaption);
            petTile.Margin = new Thickness(0, 0, 5, 5);
            Grid.SetRow(petTile, 0);
            Grid.SetColumn(petTile, 0);
            actions.Children.Add(petTile);

            ClickCard eatTile = BuildActionTile(IconKind.Cookie, Theme.AccentDeep, Theme.AccentSoft, "喂食", "饱腹 +26",
                delegate { _session.Trigger(PetAction.Eat); },
                out tempIcon, out tempHost, out tempTitle, out tempCaption);
            eatTile.Margin = new Thickness(5, 0, 0, 5);
            Grid.SetRow(eatTile, 0);
            Grid.SetColumn(eatTile, 1);
            actions.Children.Add(eatTile);

            ClickCard playTile = BuildActionTile(IconKind.Ball, Theme.Sky, Theme.SkySoft, "玩耍", "心情 +16",
                delegate { _session.Trigger(PetAction.Play); },
                out tempIcon, out tempHost, out tempTitle, out tempCaption);
            playTile.Margin = new Thickness(0, 5, 5, 0);
            Grid.SetRow(playTile, 1);
            Grid.SetColumn(playTile, 0);
            actions.Children.Add(playTile);

            _sleepTile = BuildActionTile(IconKind.Moon, Theme.ForestMid, Theme.ForestSoft, "哄睡", "恢复精力",
                delegate { _session.Trigger(PetAction.Sleep); },
                out _sleepIcon, out _sleepIconHost, out _sleepTitle, out _sleepCaption);
            _sleepTile.Margin = new Thickness(5, 5, 0, 0);
            Grid.SetRow(_sleepTile, 1);
            Grid.SetColumn(_sleepTile, 1);
            actions.Children.Add(_sleepTile);

            // 状态卡
            Border statsCard = Card();
            statsCard.Padding = new Thickness(18, 13, 18, 13);
            statsCard.Margin = new Thickness(0, 12, 0, 0);
            Grid.SetRow(statsCard, 2);
            right.Children.Add(statsCard);

            Grid statsLayout = new Grid();
            statsLayout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            statsLayout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            statsLayout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            Grid statsHeader = new Grid();
            statsHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            statsHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            TextBlock statsTitle = Theme.Text("状态", 14, Theme.Ink, FontWeights.SemiBold);
            Grid.SetColumn(statsTitle, 0);
            statsHeader.Children.Add(statsTitle);
            TextBlock statsSub = Theme.Text("和小窝实时同步", 10.4, Theme.Muted);
            statsSub.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(statsSub, 1);
            statsHeader.Children.Add(statsSub);
            Grid.SetRow(statsHeader, 0);
            statsLayout.Children.Add(statsHeader);

            Grid matrix = new Grid();
            matrix.VerticalAlignment = VerticalAlignment.Center;
            matrix.Margin = new Thickness(0, 8, 0, 8);
            matrix.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            matrix.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            matrix.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            matrix.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            FrameworkElement moodCell = BuildStat("心情", Theme.Coral, out _moodStat);
            moodCell.Margin = new Thickness(0, 0, 10, 12);
            Grid.SetRow(moodCell, 0);
            Grid.SetColumn(moodCell, 0);
            matrix.Children.Add(moodCell);

            FrameworkElement fullnessCell = BuildStat("饱腹", Theme.Gold, out _fullnessStat);
            fullnessCell.Margin = new Thickness(10, 0, 0, 12);
            Grid.SetRow(fullnessCell, 0);
            Grid.SetColumn(fullnessCell, 1);
            matrix.Children.Add(fullnessCell);

            FrameworkElement energyCell = BuildStat("精力", Theme.Sky, out _energyStat);
            energyCell.Margin = new Thickness(0, 0, 10, 0);
            Grid.SetRow(energyCell, 1);
            Grid.SetColumn(energyCell, 0);
            matrix.Children.Add(energyCell);

            FrameworkElement bondCell = BuildStat("亲密", Theme.Sage, out _bondStat);
            bondCell.Margin = new Thickness(10, 0, 0, 0);
            Grid.SetRow(bondCell, 1);
            Grid.SetColumn(bondCell, 1);
            matrix.Children.Add(bondCell);

            Grid.SetRow(matrix, 1);
            statsLayout.Children.Add(matrix);

            UniformGrid quick = new UniformGrid { Rows = 1, Margin = new Thickness(-3, 13, -3, 0) };
            ClickCard party = BuildFlatButton("开派对", IconKind.Sparkle, Theme.Forest, Theme.SageSoft, Theme.CanvasDeep, Theme.Line,
                12, FontWeights.SemiBold, true, delegate { _session.SetPartyMode(!_session.Settings.PartyMode); });
            ClickCard super = BuildFlatButton("超级派对", IconKind.Sparkle, Theme.Ink, Theme.AccentSoft, Theme.CanvasDeep, Theme.Line,
                12, FontWeights.SemiBold, true, delegate { _session.SetSuperPartyMode(!_session.Settings.SuperPartyMode); });
            _partyLabel = (TextBlock)party.Tag;
            _superLabel = (TextBlock)super.Tag;
            quick.Children.Add(party);
            quick.Children.Add(super);
            quick.Children.Add(BuildFlatButton("演示交班", IconKind.Refresh, Theme.InkSoft, Theme.Canvas, Theme.CanvasDeep,
                Theme.Line, 12, FontWeights.SemiBold, true, _session.RequestDemoHandover));
            foreach (ClickCard button in quick.Children) button.Margin = new Thickness(3, 0, 3, 0);
            Border footer = new Border { BorderBrush = Theme.LineSoft, BorderThickness = new Thickness(0, 1, 0, 0), Child = quick };
            Grid.SetRow(footer, 2);
            statsLayout.Children.Add(footer);
            statsCard.Child = statsLayout;
            return right;
        }

        private ClickCard BuildActionTile(IconKind icon, SolidColorBrush iconBrush, Brush iconBg, string title, string caption, Action onClick,
            out IconView iconView, out Border iconHost, out TextBlock titleBlock, out TextBlock captionBlock)
        {
            ClickCard tile = new ClickCard();
            tile.Height = 88;
            tile.CornerRadius = new CornerRadius(17);
            tile.BorderThickness = new Thickness(1);
            tile.Padding = new Thickness(14, 0, 10, 0);
            RenderOptions.SetClearTypeHint(tile, ClearTypeHint.Enabled);
            tile.SetPalette(Theme.White, Theme.SurfaceAlt, Theme.CanvasDeep);
            // 动画只作用于本卡的画笔，避免修改主题中已冻结的共享颜色。
            SolidColorBrush outline = Theme.CardLine.Clone();
            tile.BorderBrush = outline;
            tile.MouseEnter += delegate { outline.BeginAnimation(SolidColorBrush.ColorProperty,
                new ColorAnimation(Theme.Lerp(iconBrush.Color,
                    Colors.White, 0.42), TimeSpan.FromMilliseconds(140))); };
            tile.MouseLeave += delegate { outline.BeginAnimation(SolidColorBrush.ColorProperty,
                new ColorAnimation(Theme.CardLine.Color, TimeSpan.FromMilliseconds(160))); };
            StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            iconView = new IconView(icon, iconBrush, 21);
            iconView.HorizontalAlignment = HorizontalAlignment.Center;
            iconView.VerticalAlignment = VerticalAlignment.Center;
            iconHost = new Border { Background = iconBg, CornerRadius = new CornerRadius(15),
                Width = 42, Height = 42, Child = iconView, Margin = new Thickness(0, 0, 12, 0) };
            row.Children.Add(iconHost);
            StackPanel copy = new StackPanel();
            titleBlock = Theme.Text(title, 14, Theme.Ink, FontWeights.SemiBold);
            captionBlock = Theme.Text(caption, 11.5, Theme.InkSoft);
            captionBlock.Margin = new Thickness(0, 4, 0, 0);
            copy.Children.Add(titleBlock);
            copy.Children.Add(captionBlock);
            row.Children.Add(copy);
            tile.Child = row;
            tile.Click += delegate { onClick(); };
            return tile;
        }

        private FrameworkElement BuildStat(string label, Brush fill, out StatRef view)
        {
            StackPanel root = new StackPanel();

            Grid top = new Grid();
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            TextBlock labelBlock = Theme.Text(label, 12, Theme.InkSoft);
            Grid.SetColumn(labelBlock, 0);
            top.Children.Add(labelBlock);

            TextBlock valueBlock = Theme.Text("0", 14, Theme.Ink, FontWeights.SemiBold);
            valueBlock.FontFamily = new FontFamily("Segoe UI Semibold");
            System.Windows.Documents.Typography.SetNumeralAlignment(valueBlock, FontNumeralAlignment.Tabular);
            valueBlock.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumn(valueBlock, 1);
            top.Children.Add(valueBlock);
            root.Children.Add(top);

            Border track = new Border();
            track.Height = 6;
            track.CornerRadius = new CornerRadius(4);
            track.Background = Theme.CanvasDeep;
            track.Margin = new Thickness(0, 6, 0, 0);

            ScaleTransform scale = new ScaleTransform(0, 1);
            Border fillBorder = new Border();
            fillBorder.Background = fill;
            fillBorder.CornerRadius = new CornerRadius(4);
            fillBorder.HorizontalAlignment = HorizontalAlignment.Stretch;
            fillBorder.RenderTransformOrigin = new Point(0, 0.5);
            fillBorder.RenderTransform = scale;
            track.Child = fillBorder;
            root.Children.Add(track);

            view = new StatRef();
            view.ValueText = valueBlock;
            view.Scale = scale;
            view.Current = 0;
            return root;
        }

        // ------------------------------------------------------------------
        // 外观页
        // ------------------------------------------------------------------

        private FrameworkElement BuildAppearancePage()
        {
            Grid page = new Grid();
            page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            page.RowDefinitions.Add(new RowDefinition());
            page.Children.Add(BuildPackCard());
            FrameworkElement details = BuildNameSizeCard();
            Grid.SetRow(details, 1);
            page.Children.Add(details);
            FrameworkElement companion = BuildCompanionCard();
            Grid.SetRow(companion, 2);
            page.Children.Add(companion);
            return page;
        }

        internal static FrameworkElement Portrait(PetPack pack)
        {
            // 外部包没有内置肖像时使用名字首字，不把外部 ID 拼入内置资源路径。
            var bitmap = pack.IsBuiltin ? SpritePetRenderer.LoadPortrait(pack.Id) : null;
            if (bitmap == null)
            {
                TextBlock initial = Theme.Text(string.IsNullOrEmpty(pack.Name) ? "宠" : pack.Name.Substring(0, 1),
                    18, Theme.InkSoft, FontWeights.Bold);
                initial.HorizontalAlignment = HorizontalAlignment.Center;
                initial.VerticalAlignment = VerticalAlignment.Center;
                return initial;
            }
            Image image = new Image { Source = bitmap, Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            return image;
        }

        private ClickCard BuildPortrait(PetPack pack, string vibe)
        {
            ClickCard choice = new ClickCard { Height = 114, CornerRadius = new CornerRadius(15),
                Margin = new Thickness(3, 0, 3, 0), UseLayoutRounding = false };
            choice.SetPalette(Theme.White, Theme.SurfaceAlt, Theme.Canvas);
            Grid grid = new Grid();
            StackPanel content = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            content.Children.Add(new Border { Width = 62, Height = 62, CornerRadius = new CornerRadius(31),
                Background = Theme.Alpha(NookScene.Tint(pack.CharacterKind), 80), Child = Portrait(pack) });
            TextBlock name = Theme.Text(pack.Name, 12, Theme.Ink, FontWeights.SemiBold);
            name.HorizontalAlignment = HorizontalAlignment.Center;
            name.Margin = new Thickness(0, 4, 0, 2);
            content.Children.Add(name);
            TextBlock tag = Theme.Text(vibe, 10.5, Theme.InkSoft);
            tag.HorizontalAlignment = HorizontalAlignment.Center;
            content.Children.Add(tag);
            grid.Children.Add(content);
            Border check = new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(9),
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
                Background = Theme.Ink, Margin = new Thickness(5), Child = new IconView(IconKind.Check, Theme.White, 12) };
            grid.Children.Add(check);
            choice.Child = grid;
            choice.Tag = check;
            choice.Click += delegate { _session.SelectPack(pack.Id); };
            _portraits.Add(pack.Id, choice);
            return choice;
        }

        private FrameworkElement BuildPackCard()
        {
            Border card = Card();
            card.Padding = new Thickness(12);
            StackPanel stack = new StackPanel();
            Grid header = new Grid();
            header.Children.Add(Theme.Text("选择伙伴", 14, Theme.Ink, FontWeights.SemiBold));
            _packCount = Theme.Text("", 11, Theme.InkSoft);
            _packCount.HorizontalAlignment = HorizontalAlignment.Right;
            _packCount.VerticalAlignment = VerticalAlignment.Center;
            header.Children.Add(_packCount);
            stack.Children.Add(header);

            UniformGrid gallery = new UniformGrid { Rows = 1, Columns = 3, Margin = new Thickness(-3, 5, -3, 5) };
            gallery.Children.Add(BuildPortrait(_session.Packs.Find(PetPack.ButterBearId), "融化·戳手指"));
            gallery.Children.Add(BuildPortrait(_session.Packs.Find(PetPack.SquidwardId), "钞能力·长触手"));
            gallery.Children.Add(BuildPortrait(_session.Packs.Find(PetPack.CapybaraId), "滑板·头顶橘子"));
            stack.Children.Add(gallery);

            DockPanel selector = new DockPanel();
            ClickCard rescan = BuildWindowButton(IconKind.Refresh, "重新扫描素材包", OnRescanClick);
            ClickCard folder = BuildWindowButton(IconKind.Folder, "打开素材文件夹 Assets/Pets", OpenPetsFolder);
            foreach (ClickCard button in new ClickCard[] { rescan, folder })
            {
                DockPanel.SetDock(button, Dock.Right);
                button.Margin = new Thickness(7, 0, 0, 0);
                selector.Children.Add(button);
            }
            _packDropdown = new Dropdown { UiScale = _uiScale, Height = 34, Placeholder = "外部素材包" };
            _packDropdown.SelectionChanged += OnPackSelectionChanged;
            selector.Children.Add(_packDropdown);
            stack.Children.Add(selector);
            card.Child = stack;
            return card;
        }

        private FrameworkElement BuildNameSizeCard()
        {
            Border card = Card();
            card.Padding = new Thickness(15, 10, 15, 10);
            card.Margin = new Thickness(0, 6, 0, 6);
            StackPanel stack = new StackPanel();
            Grid title = new Grid { Margin = new Thickness(0, 2, 0, 10) };
            title.Children.Add(Theme.Text("专属定制", 14, Theme.Ink, FontWeights.SemiBold));
            TextBlock hint = Theme.Text("每只伙伴独立保存名字", 11, Theme.Muted);
            hint.HorizontalAlignment = HorizontalAlignment.Right;
            title.Children.Add(hint);
            stack.Children.Add(title);
            Grid nameRow = new Grid();
            nameRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(70) });
            nameRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            TextBlock nameLabel = Theme.Text("名字", 12, Theme.InkSoft);
            nameLabel.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(nameLabel, 0);
            nameRow.Children.Add(nameLabel);

            _nameBox = UiFactory.RoundedTextBox();
            _nameBox.Height = 32;
            _nameBox.Text = _session.PetName;
            _nameBox.MaxLength = 8;
            _nameBox.ToolTip = "每个伙伴各自保存独立名字，最多 8 个字。";
            _nameBox.GotKeyboardFocus += delegate { _nameBox.SelectAll(); };
            _nameBox.TextChanged += OnNameBoxTextChanged;
            _nameBox.LostKeyboardFocus += OnNameBoxLostFocus;
            _nameBox.KeyDown += OnNameBoxKeyDown;
            Grid.SetColumn(_nameBox, 1);
            nameRow.Children.Add(_nameBox);
            stack.Children.Add(nameRow);

            Grid sizeRow = new Grid();
            sizeRow.Margin = new Thickness(0, 7, 0, 0);
            sizeRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(70) });
            sizeRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            TextBlock sizeLabel = Theme.Text("桌宠尺寸", 12, Theme.InkSoft);
            sizeLabel.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(sizeLabel, 0);
            sizeRow.Children.Add(sizeLabel);

            Border segment = new Border();
            segment.Background = Theme.CanvasDeep;
            segment.CornerRadius = new CornerRadius(11);
            segment.Padding = new Thickness(3);
            Grid segGrid = new Grid();
            segGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            segGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            segGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _sizeCards = new ClickCard[3];
            _sizeTexts = new TextBlock[3];
            for (int i = 0; i < 3; i++)
            {
                ClickCard chip = new ClickCard();
                chip.Height = 27;
                chip.CornerRadius = new CornerRadius(8);
                chip.BorderThickness = new Thickness(1);
                chip.BorderBrush = Brushes.Transparent;
                chip.Padding = new Thickness(2);
                TextBlock label = Theme.Text(ScaleLabels[i], 11.3, Theme.InkSoft);
                label.HorizontalAlignment = HorizontalAlignment.Center;
                label.VerticalAlignment = VerticalAlignment.Center;
                chip.Child = label;
                int index = i;
                chip.Click += delegate { OnSizeChosen(index); };
                Grid.SetColumn(chip, i);
                segGrid.Children.Add(chip);
                _sizeCards[i] = chip;
                _sizeTexts[i] = label;
            }
            segment.Child = segGrid;
            Grid.SetColumn(segment, 1);
            sizeRow.Children.Add(segment);
            stack.Children.Add(sizeRow);

            Grid styleRow = new Grid();
            styleRow.Margin = new Thickness(0, 7, 0, 0);
            styleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(70) });
            styleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            TextBlock styleLabel = Theme.Text("画风模式", 12, Theme.InkSoft);
            styleLabel.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(styleLabel, 0);
            styleRow.Children.Add(styleLabel);

            Border styleSegment = new Border();
            styleSegment.Background = Theme.CanvasDeep;
            styleSegment.CornerRadius = new CornerRadius(11);
            styleSegment.Padding = new Thickness(3);
            Grid styleGrid = new Grid();
            _styleCards = new ClickCard[StyleKeys.Length];
            _styleTexts = new TextBlock[StyleKeys.Length];
            for (int i = 0; i < StyleKeys.Length; i++)
            {
                styleGrid.ColumnDefinitions.Add(new ColumnDefinition());
                ClickCard chip = new ClickCard();
                chip.Height = 27;
                chip.CornerRadius = new CornerRadius(8);
                chip.BorderThickness = new Thickness(1);
                chip.BorderBrush = Brushes.Transparent;
                chip.Padding = new Thickness(2);
                TextBlock label = Theme.Text(PetSession.StyleName(StyleKeys[i]), 11.3, Theme.InkSoft);
                label.HorizontalAlignment = HorizontalAlignment.Center;
                label.VerticalAlignment = VerticalAlignment.Center;
                chip.Child = label;
                string styleKey = StyleKeys[i];
                chip.ToolTip = i == 0 ? "表情与肢体独立联动，互动最丰富" : i == 1 ? "手绘原画质感，造型柔和精致" : "轻快简笔风格，线条利落";
                chip.Click += delegate { _session.SetRenderStyle(styleKey); };
                Grid.SetColumn(chip, i);
                styleGrid.Children.Add(chip);
                _styleCards[i] = chip;
                _styleTexts[i] = label;
            }
            styleSegment.Child = styleGrid;
            Grid.SetColumn(styleSegment, 1);
            styleRow.Children.Add(styleSegment);
            stack.Children.Add(styleRow);
            _styleHint = Theme.Text("", 11, Theme.Muted);
            _styleHint.Margin = new Thickness(70, 6, 0, 2);
            stack.Children.Add(_styleHint);

            card.Child = stack;
            return card;
        }

        private FrameworkElement BuildCompanionCard()
        {
            Border card = Card();
            card.Padding = new Thickness(16, 8, 16, 8);
            StackPanel stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            Grid heading = new Grid();
            heading.Children.Add(Theme.Text("桌面行为", 14, Theme.Ink, FontWeights.SemiBold));
            ClickCard reset = BuildFlatButton("重置状态", null, Theme.InkSoft, Theme.Transparent,
                Theme.Canvas, Theme.Line, 11, FontWeights.Normal, true, _session.ResetStats);
            reset.HorizontalAlignment = HorizontalAlignment.Right;
            reset.Padding = new Thickness(6, 2, 6, 2);
            heading.Children.Add(reset);
            stack.Children.Add(heading);

            _topToggle = new ToggleSwitch();
            _topToggle.CheckedChanged += delegate
            {
                if (!_updatingUi)
                {
                    _session.SetAlwaysOnTop(_topToggle.IsChecked);
                }
            };
            _startupToggle = new ToggleSwitch();
            _startupToggle.CheckedChanged += delegate
            {
                if (!_updatingUi)
                {
                    bool ok = _session.SetLaunchAtStartup(_startupToggle.IsChecked);
                    if (!ok)
                    {
                        RefreshAll();
                    }
                }
            };
            _wanderToggle = new ToggleSwitch();
            _wanderToggle.CheckedChanged += delegate
            {
                if (!_updatingUi)
                {
                    _session.SetWanderEnabled(_wanderToggle.IsChecked);
                }
            };

            stack.Children.Add(BuildToggleRow("始终置顶", "让桌宠一直显示在其它窗口前面", _topToggle, new Thickness(0, 10, 0, 0)));
            stack.Children.Add(BuildToggleRow("开机自动启动", "登录 Windows 后自动启动桌宠", _startupToggle, new Thickness(0, 10, 0, 0)));
            stack.Children.Add(BuildToggleRow("空闲时散步", "没事时在桌面上慢慢溜达", _wanderToggle, new Thickness(0, 10, 0, 0)));

            card.Child = stack;
            return card;
        }

        private Grid BuildPartyPage()
        {
            Grid page = new Grid();
            page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            page.RowDefinitions.Add(new RowDefinition());
            Border party = Card();
            party.Padding = new Thickness(19, 18, 19, 18);
            StackPanel modes = new StackPanel();
            party.Child = modes;
            page.Children.Add(party);
            Grid heading = new Grid();
            heading.Children.Add(Theme.Text("派对模式", 15, Theme.Ink, FontWeights.SemiBold));
            _partyCount = Theme.Text("", 11, Theme.ForestMid, FontWeights.SemiBold);
            Border count = Capsule(_partyCount, Theme.SageSoft);
            count.HorizontalAlignment = HorizontalAlignment.Right;
            heading.Children.Add(count);
            modes.Children.Add(heading);
            UniformGrid selector = new UniformGrid { Rows = 1 };
            string[] names = { "单宠陪伴", "普通派对", "超级派对" };
            for (int i = 0; i < names.Length; i++)
            {
                int index = i;
                _modes[i] = BuildFlatButton(names[i], null, Theme.Ink, Theme.Transparent, Theme.White,
                    Theme.Line, 12, FontWeights.SemiBold, true, delegate { _session.SetPartyModes(index == 1, index == 2); });
                selector.Children.Add(_modes[i]);
            }
            modes.Children.Add(new Border { Background = Theme.CanvasDeep, CornerRadius = new CornerRadius(13),
                Padding = new Thickness(3), Margin = new Thickness(0, 15, 0, 13), Child = selector });
            modes.Children.Add(Theme.Text("普通派对   每种形象出场一位，大家共用当前画风。", 12, Theme.InkSoft));
            TextBlock caption = Theme.Text("超级派对   内置伙伴三种画风同框，外部伙伴各一位。", 12, Theme.InkSoft);
            caption.Margin = new Thickness(0, 7, 0, 0);
            modes.Children.Add(caption);

            Border shifts = Card();
            shifts.Margin = new Thickness(0, 14, 0, 0);
            shifts.Padding = new Thickness(19, 18, 19, 18);
            Grid.SetRow(shifts, 1);
            page.Children.Add(shifts);
            DockPanel content = new DockPanel();
            shifts.Child = content;
            StackPanel top = new StackPanel();
            DockPanel.SetDock(top, Dock.Top);
            content.Children.Add(top);
            Grid title = new Grid();
            title.Children.Add(Theme.Text("分时段轮班", 15, Theme.Ink, FontWeights.SemiBold));
            ClickCard demo = BuildFlatButton("演示交班", IconKind.Refresh, Theme.White, Theme.Ink, Theme.ForestMid,
                Theme.Forest, 12, FontWeights.SemiBold, true, _session.RequestDemoHandover);
            demo.HorizontalAlignment = HorizontalAlignment.Right;
            demo.CornerRadius = new CornerRadius(16);
            demo.Padding = new Thickness(13, 6, 13, 6);
            title.Children.Add(demo);
            top.Children.Add(title);
            _shiftToggle = new ToggleSwitch();
            _shiftToggle.CheckedChanged += delegate
            {
                if (!_updatingUi) _session.SetShiftScheduleEnabled(_shiftToggle.IsChecked);
            };
            Grid toggle = new Grid { Margin = new Thickness(0, 16, 0, 12) };
            _shiftToggle.HorizontalAlignment = HorizontalAlignment.Right;
            toggle.Children.Add(_shiftToggle);
            StackPanel text = new StackPanel();
            text.Children.Add(Theme.Text("按时间轮班", 13, Theme.Ink, FontWeights.SemiBold));
            _shiftSummary = Theme.Text("", 11, Theme.InkSoft);
            _shiftSummary.TextWrapping = TextWrapping.Wrap;
            _shiftSummary.MaxWidth = 295;
            _shiftSummary.HorizontalAlignment = HorizontalAlignment.Left;
            _shiftSummary.Margin = new Thickness(0, 4, 0, 0);
            text.Children.Add(_shiftSummary);
            toggle.Children.Add(text);
            top.Children.Add(toggle);
            _shiftStatus = Theme.Text("", 11.5, Theme.Muted);
            DockPanel.SetDock(_shiftStatus, Dock.Bottom);
            content.Children.Add(_shiftStatus);
            UniformGrid bar = new UniformGrid { Columns = 1 };
            content.Children.Add(bar);
            string[] ids = { PetPack.CapybaraId, PetPack.SquidwardId, PetPack.ButterBearId };
            for (int i = 0; i < ids.Length; i++)
            {
                DockPanel slot = new DockPanel { VerticalAlignment = VerticalAlignment.Center };
                PetPack pack = _session.Packs.Find(ids[i]);
                slot.Children.Add(new Border { Width = 44, Height = 44, CornerRadius = new CornerRadius(22),
                    Margin = new Thickness(0, 0, 12, 0), Background = Theme.Alpha(NookScene.Tint(pack.CharacterKind), 80), Child = Portrait(pack) });
                StackPanel details = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                _shiftNames[i] = Theme.Text("", 13, Theme.Ink, FontWeights.SemiBold);
                details.Children.Add(_shiftNames[i]);
                _ranges[i] = Theme.Text("", 11.5, Theme.InkSoft);
                _ranges[i].Margin = new Thickness(0, 4, 0, 0);
                details.Children.Add(_ranges[i]);
                DockPanel pill = new DockPanel();
                _earlier[i] = BuildShiftButton(i, -PetShiftSchedule.StepMinutes);
                _later[i] = BuildShiftButton(i, PetShiftSchedule.StepMinutes);
                DockPanel.SetDock(_later[i], Dock.Right);
                pill.Children.Add(_earlier[i]);
                pill.Children.Add(_later[i]);
                _shiftTimes[i] = Theme.Text("", 12, Theme.Ink, FontWeights.SemiBold);
                _shiftTimes[i].HorizontalAlignment = HorizontalAlignment.Center;
                _shiftTimes[i].VerticalAlignment = VerticalAlignment.Center;
                pill.Children.Add(_shiftTimes[i]);
                Border stepper = new Border { Background = Theme.Canvas, BorderBrush = Theme.Line, Width = 126,
                    BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(17), Child = pill, VerticalAlignment = VerticalAlignment.Center };
                DockPanel.SetDock(stepper, Dock.Right);
                slot.Children.Add(stepper);
                slot.Children.Add(details);
                bar.Children.Add(new Border { BorderThickness = new Thickness(0, 1, 0, 0), BorderBrush = Theme.LineSoft, Child = slot });
            }
            return page;
        }

        private ClickCard BuildShiftButton(int index, int delta)
        {
            ClickCard button = BuildFlatButton(delta < 0 ? "−" : "+", null, Theme.Forest, Theme.Transparent,
                Theme.CanvasDeep, Theme.Line, 14, FontWeights.SemiBold, true, delegate
                {
                    AppSettings s = _session.Settings;
                    int[] starts = { s.MorningShiftStartMinutes, s.NoonShiftStartMinutes, s.AfternoonShiftStartMinutes };
                    starts[index] += delta;
                    _session.SetShiftStartMinutes(starts[0], starts[1], starts[2]);
                });
            button.Padding = new Thickness(0);
            button.Width = button.Height = 32;
            return button;
        }

        private void RefreshShiftBar()
        {
            AppSettings s = _session.Settings;
            _shiftNames[0].Text = "早班 · " + s.GetPetName(PetPack.CapybaraId, "豚豚");
            _shiftNames[1].Text = "午班 · " + s.GetPetName(PetPack.SquidwardId, "章鱼哥");
            _shiftNames[2].Text = "下午 · " + s.GetPetName(PetPack.ButterBearId, "布丁");
            string summary = PetShiftSchedule.GetShiftSummary(s);
            if (_shiftSummary.Text == summary) return;
            _shiftSummary.Text = summary;
            int[] starts = { s.MorningShiftStartMinutes, s.NoonShiftStartMinutes, s.AfternoonShiftStartMinutes };
            string[] pets = { "滑板卡皮巴拉", "打工章鱼哥", "奶油皇冠熊" };
            for (int i = 0; i < starts.Length; i++)
            {
                // 在触及相邻班次前禁用按钮，调整一个时间不会连带移动其他班次。
                const int step = PetShiftSchedule.StepMinutes;
                _earlier[i].IsEnabled = starts[i] - step >= (i == 0 ? 0 : starts[i - 1] + step);
                _later[i].IsEnabled = starts[i] + step <= (i == 2 ? PetShiftSchedule.LatestStart : starts[i + 1] - step);
                _shiftTimes[i].Text = PetShiftSchedule.FormatTime(starts[i]);
                string end = i == 2 ? "次日 " + PetShiftSchedule.FormatTime(starts[0]) : PetShiftSchedule.FormatTime(starts[i + 1]);
                _ranges[i].Text = _shiftTimes[i].Text + " – " + end;
                ((DockPanel)_shiftTimes[i].Parent).ToolTip = _ranges[i].Text
                    + " 由" + pets[i] + "值班，每次点击 ±30 分钟";
            }
        }

        private FrameworkElement BuildToggleRow(string title, string description, ToggleSwitch toggle, Thickness margin)
        {
            Grid row = new Grid();
            row.Margin = margin;
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel text = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            TextBlock titleBlock = Theme.Text(title, 12.5, Theme.Ink, FontWeights.SemiBold);
            titleBlock.Width = 105;
            TextBlock descBlock = Theme.Text(description, 11.5, Theme.InkSoft);
            descBlock.Margin = new Thickness(0, 2, 0, 0);
            descBlock.TextTrimming = TextTrimming.CharacterEllipsis;
            text.Children.Add(titleBlock);
            text.Children.Add(descBlock);
            Grid.SetColumn(text, 0);
            row.Children.Add(text);

            toggle.VerticalAlignment = VerticalAlignment.Center;
            toggle.Margin = new Thickness(12, 0, 0, 0);
            Grid.SetColumn(toggle, 1);
            row.Children.Add(toggle);
            return row;
        }

        private FrameworkElement BuildPreviewCard()
        {
            Border frame = Card();
            Grid stage = new Grid { ClipToBounds = true };
            frame.Child = stage;
            _scene = new NookScene();
            stage.Children.Add(_scene);
            _livePet = new PetView(_session, true);
            _viewer = new Border { Background = Brushes.Transparent, Cursor = Cursors.Hand,
                Margin = new Thickness(0, 0, 0, NookScene.FootSpace), Child = _livePet };
            _viewer.MouseLeftButtonUp += delegate { EndPreview(); _session.Trigger(PetAction.Pet); };
            stage.Children.Add(_viewer);

            StackPanel caption = new StackPanel { IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(20, 22, 20, 0) };
            _previewName = Theme.Text("", 17, Theme.Ink, FontWeights.SemiBold);
            _previewMeta = Theme.Text("", 11.5, Theme.InkSoft);
            _previewMeta.TextTrimming = TextTrimming.CharacterEllipsis;
            _previewMeta.Margin = new Thickness(0, 4, 0, 0);
            caption.Children.Add(_previewName);
            caption.Children.Add(_previewMeta);
            stage.Children.Add(caption);
            _previewBubble = new SpeechBubble { Margin = new Thickness(8, 78, 8, 0) };
            stage.Children.Add(_previewBubble);

            TextBlock hint = Theme.Text("动作预览", 11, Theme.InkSoft, FontWeights.SemiBold);
            hint.HorizontalAlignment = HorizontalAlignment.Center;
            hint.VerticalAlignment = VerticalAlignment.Bottom;
            hint.Margin = new Thickness(0, 0, 0, 75);
            stage.Children.Add(hint);
            UniformGrid poses = new UniformGrid { Rows = 1, Columns = 5 };
            string[] labels = { "待机", "发呆", "互动", "干饭", "睡觉" };
            PetAction[] actions = { PetAction.Idle, PetAction.LongIdle, PetAction.Pet, PetAction.Eat, PetAction.Sleep };
            for (int i = 0; i < labels.Length; i++)
            {
                PetAction pose = actions[i];
                ClickCard button = BuildFlatButton(labels[i], null, Theme.InkSoft, Theme.Transparent, Theme.Canvas,
                    Theme.Line, 12, FontWeights.SemiBold, true, delegate { PreviewPose(pose); });
                button.CornerRadius = new CornerRadius(16);
                button.ToolTip = "预览" + labels[i] + "动作，不改变桌宠状态";
                _poses.Add(pose, button);
                poses.Children.Add(button);
            }
            Border bar = Card();
            bar.VerticalAlignment = VerticalAlignment.Bottom;
            bar.Margin = new Thickness(14, 0, 14, 20);
            bar.Padding = new Thickness(4);
            bar.CornerRadius = new CornerRadius(22);
            bar.Child = poses;
            stage.Children.Add(bar);
            _poseTimer.Tick += delegate { EndPreview(); };
            return frame;
        }

        private void PreviewPose(PetAction action)
        {
            // 单独的会话只借用素材目录，不启动状态时钟，不保存数据。即使桌宠已吃饱也能预览干饭。
            AppSettings settings = new AppSettings { AssetPackId = _session.Settings.AssetPackId, PetScale = _session.Settings.PetScale, RenderStyle = _session.Settings.RenderStyle };
            PetSession sample = new PetSession(_session.Packs, settings, new PetStateData(), false);
            sample.Trigger(action);
            _viewer.Child = new PetView(sample, true);
            _previewBubble.HideImmediately();
            HighlightPose(action);
            _poseTimer.Stop();
            _poseTimer.Interval = TimeSpan.FromSeconds(sample.ActionDuration > 0 ? sample.ActionDuration : 5);
            _poseTimer.Start();
        }

        private void EndPreview()
        {
            _poseTimer.Stop();
            _viewer.Child = _livePet;
            HighlightPose(_session.Action);
        }

        private void HighlightPose(PetAction action)
        {
            foreach (KeyValuePair<PetAction, ClickCard> pair in _poses)
            {
                bool selected = pair.Key == action;
                pair.Value.SetPalette(selected ? Theme.Ink : Theme.Transparent,
                    selected ? Theme.ForestHover : Theme.Canvas, Theme.Line);
                ((TextBlock)pair.Value.Tag).Foreground = selected ? Theme.White : Theme.InkSoft;
            }
        }

        private void SyncPortraits(PetPack pack)
        {
            // 会话也会因数值变化频繁刷新，只有切换素材时才重新创建头像。
            bool changed = _shownPack != pack;
            if (changed)
            {
                _shownPack = pack;
                _scene.Kind = pack.CharacterKind;
                _avatar.Background = Theme.Alpha(NookScene.Tint(pack.CharacterKind), 80);
                _avatar.Child = Portrait(pack);
                // 内置精灵自带透明留白，围绕脚底放大，不改变外部素材的可视范围。
                _viewer.RenderTransformOrigin = new Point(0.5, 0.89);
                _viewer.RenderTransform = _portraits.ContainsKey(pack.Id) ? new ScaleTransform(1.2, 1.2) : null;
                _packDropdown.Select(pack.Id, false);
                foreach (KeyValuePair<string, ClickCard> pair in _portraits)
                {
                    bool selected = pair.Key == pack.Id;
                    ClickCard card = pair.Value;
                    card.BorderThickness = new Thickness(selected ? 1.8 : 1);
                    card.BorderBrush = selected ? Theme.Ink : Theme.CardLine;
                    ((Border)card.Tag).Visibility = selected ? Visibility.Visible : Visibility.Collapsed;
                }
            }
            if (changed || _shownScale != _session.Settings.PetScale)
            {
                _shownScale = _session.Settings.PetScale;
                EndPreview();
            }
            else if (!_poseTimer.IsEnabled) HighlightPose(_session.Action);
        }

        private void OnSessionChanged(object sender, EventArgs e)
        {
            if (_ready)
            {
                RefreshAll();
            }
        }

        private void OnPacksChanged(object sender, EventArgs e)
        {
            if (_ready)
            {
                RefreshPacksUi();
            }
        }

        private void OnSessionBubble(object sender, BubbleEventArgs e)
        {
            if (!IsVisible)
            {
                return;
            }
            EndPreview();
            _previewBubble.Show(e.Text, e.Seconds);
        }

        private void OnPackSelectionChanged(object sender, EventArgs e)
        {
            if (_updatingUi)
            {
                return;
            }
            DropdownItem item = _packDropdown.SelectedItem;
            if (item == null)
            {
                return;
            }
            _session.SelectPack(item.Id);
        }

        private void OnRescanClick()
        {
            _session.RescanPacks();
            int extras = _session.Packs.ExternalCount;
            int warnings = _session.Packs.Warnings.Count;
            string message;
            if (warnings > 0)
            {
                message = "扫描完成，有 " + warnings + " 个外部素材包没加载成功。";
            }
            else if (extras > 0)
            {
                message = "发现 " + extras + " 个外部素材包，连同内置形象都可以选用啦。";
            }
            else
            {
                message = "当前有 " + _session.Packs.BuiltinCount + " 个内置形象随时可切换。";
            }
            _previewBubble.Show(message, 2.8);
        }

        private void OpenPetsFolder()
        {
            try
            {
                string dir = DataPaths.PetsDirectory;
                if (!Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }
                Process.Start(new ProcessStartInfo("explorer.exe", "\"" + dir + "\"") { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                AppLog.Write("打开素材文件夹失败。", ex);
                _previewBubble.Show("打不开素材文件夹，请手动前往 Assets/Pets。", 2.8);
            }
        }

        private void OnNameBoxTextChanged(object sender, TextChangedEventArgs e)
        {
            if (_updatingUi)
            {
                return;
            }
            string value = _nameBox.Text;
            if (!string.IsNullOrWhiteSpace(value))
            {
                _session.SetPetName(value);
            }
        }

        private void OnNameBoxLostFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            if (_updatingUi)
            {
                return;
            }
            string normalized = AppSettings.SanitizeName(string.IsNullOrWhiteSpace(_nameBox.Text) ? _session.CurrentPack.DefaultPetName : _nameBox.Text);
            _updatingUi = true;
            _nameBox.Text = normalized;
            _updatingUi = false;
            _session.SetPetName(normalized);
        }

        private void OnNameBoxKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                _session.SetPetName(_nameBox.Text);
                Keyboard.ClearFocus();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                _updatingUi = true;
                _nameBox.Text = _session.PetName;
                _updatingUi = false;
                Keyboard.ClearFocus();
                e.Handled = true;
            }
        }

        private void OnSizeChosen(int index)
        {
            _session.SetScale(ScaleOptions[index]);
        }

        private void RaiseExit()
        {
            EventHandler handler = ExitRequested;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        // ------------------------------------------------------------------
        // 刷新界面
        // ------------------------------------------------------------------

        private void RefreshPacksUi()
        {
            _updatingUi = true;
            try
            {
                List<DropdownItem> items = new List<DropdownItem>();
                foreach (PetPack pack in _session.Packs.Packs)
                {
                    if (_portraits.ContainsKey(pack.Id)) continue;
                    string caption;
                    if (!string.IsNullOrWhiteSpace(pack.Description))
                    {
                        caption = pack.Description;
                    }
                    else
                    {
                        caption = "外部素材包 · " + pack.Animations.Count + " 段动画";
                    }
                    items.Add(new DropdownItem(pack.Id, pack.Name, caption));
                }
                _packDropdown.IsEnabled = items.Count > 0;
                _packDropdown.Placeholder = items.Count == 0 ? "外部素材包（暂无）" : "外部素材包";
                _packDropdown.SetItems(items, _session.Settings.AssetPackId);

                int builtins = _session.Packs.BuiltinCount;
                int extras = _session.Packs.ExternalCount;
                int warnings = _session.Packs.Warnings.Count;
                _packCount.Text = extras <= 0 ? (builtins + " 款内置形象") : (builtins + " 内置 · " + extras + " 外部");
                if (warnings > 0)
                {
                    _packCount.Text += " · " + warnings + " 个未加载";
                    _packCount.ToolTip = string.Join(Environment.NewLine, _session.Packs.Warnings.ToArray());
                    ToolTipService.SetShowDuration(_packCount, 20000);
                }
                else
                {
                    _packCount.ToolTip = null;
                }
            }
            finally
            {
                _updatingUi = false;
            }
        }

        private void RefreshAll()
        {
            if (!_ready)
            {
                return;
            }
            _updatingUi = true;
            try
            {
                string name = _session.PetName;
                PetPack pack = _session.CurrentPack;
                if (pack == null)
                {
                    pack = _session.Packs.Packs[0];
                }

                UpdateHeaderText();

                if (_identityName.Text != name)
                {
                    _identityName.Text = name;
                }
                _identityStatus.Text = "现在 · " + _session.StatusLine;
                _identityBond.Text = "亲密 Lv." + _session.BondLevel + " · " + _session.BondTitle;
                _online.Text = _session.Settings.AlwaysOnTop ? "桌宠在线 · 置顶陪伴" : "桌宠在线 · 自在陪伴";
                SyncPortraits(pack);

                if (_session.IsAsleep)
                {
                    _sleepIcon.Kind = IconKind.Sun;
                    _sleepIcon.Foreground = Theme.Gold;
                    _sleepIconHost.Background = Theme.GoldSoft;
                    _sleepTitle.Text = "叫醒它";
                    _sleepCaption.Text = "继续玩耍";
                }
                else
                {
                    _sleepIcon.Kind = IconKind.Moon;
                    _sleepIcon.Foreground = Theme.ForestMid;
                    _sleepIconHost.Background = Theme.ForestSoft;
                    _sleepTitle.Text = "哄睡";
                    _sleepCaption.Text = "恢复精力";
                }

                SetStat(_moodStat, _session.Mood);
                SetStat(_fullnessStat, _session.Fullness);
                SetStat(_energyStat, _session.Energy);
                SetStat(_bondStat, _session.Bond);

                if (_editingPack != pack.Id || (!_nameBox.IsKeyboardFocused && _nameBox.Text != name))
                {
                    _editingPack = pack.Id;
                    _nameBox.Text = name;
                }

                int selectedSize = 1;
                double best = double.MaxValue;
                for (int i = 0; i < ScaleOptions.Length; i++)
                {
                    double diff = Math.Abs(ScaleOptions[i] - _session.Settings.PetScale);
                    if (diff < best)
                    {
                        best = diff;
                        selectedSize = i;
                    }
                }
                for (int i = 0; i < _sizeCards.Length; i++)
                {
                    bool selected = i == selectedSize;
                    _sizeCards[i].BorderBrush = selected ? Theme.Line : Brushes.Transparent;
                    _sizeCards[i].SetPalette(
                        selected ? Theme.Surface : Theme.Transparent,
                        selected ? Theme.Surface : SegmentHoverBrush,
                        selected ? Theme.Surface : Theme.LineSoft);
                    _sizeTexts[i].Foreground = selected ? Theme.Ink : Theme.InkSoft;
                    _sizeTexts[i].FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal;
                }

                int selectedStyle = Array.IndexOf(StyleKeys, _session.Settings.RenderStyle);
                for (int i = 0; i < _styleCards.Length; i++)
                {
                    bool selected = i == selectedStyle;
                    _styleCards[i].BorderBrush = selected ? Theme.Line : Brushes.Transparent;
                    _styleCards[i].SetPalette(
                        selected ? Theme.Surface : Theme.Transparent,
                        selected ? Theme.Surface : SegmentHoverBrush,
                        selected ? Theme.Surface : Theme.LineSoft);
                    _styleTexts[i].Foreground = selected ? Theme.Ink : Theme.InkSoft;
                    _styleTexts[i].FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal;
                }

                _topToggle.SetChecked(_session.Settings.AlwaysOnTop, false);
                _startupToggle.SetChecked(_session.Settings.LaunchAtStartup, false);
                _partyLabel.Text = _session.Settings.PartyMode ? "结束派对" : "开派对";
                RefreshShiftBar();
                _shiftToggle.SetChecked(_session.Settings.ShiftScheduleEnabled, false);
                _superLabel.Text = _session.Settings.SuperPartyMode ? "结束超级派对" : "超级派对";
                _styleHint.Text = (string)_styleCards[selectedStyle].ToolTip;
                _partyCount.Text = "可集结 " + _session.GetSuperPartyTotalCount() + " 位 · 上限 " + PetSession.MaxSuperPartyPets;
                int mode = _session.Settings.SuperPartyMode ? 2 : _session.Settings.PartyMode ? 1 : 0;
                for (int i = 0; i < _modes.Length; i++)
                {
                    bool active = i == mode;
                    _modes[i].SetPalette(active ? Theme.Ink : Theme.Transparent, active ? Theme.Ink : Theme.White, Theme.ForestMid);
                    ((TextBlock)_modes[i].Tag).Foreground = active ? Theme.White : Theme.InkSoft;
                }
                _shiftStatus.Text = _session.InParty ? "派对期间暂停轮班，演示会结束派对。" : "每次调整 30 分钟，修改后自动保存。";
                _wanderToggle.SetChecked(_session.Settings.WanderEnabled, false);

                _previewName.Text = name;
                _previewMeta.Text = SizeLabel(_session.Settings.PetScale) + " · " + pack.Name + " · " + PetSession.StyleName(_session.Settings.RenderStyle);
                _previewMeta.ToolTip = pack.Name;
            }
            finally
            {
                _updatingUi = false;
            }
        }

        private void SetStat(StatRef stat, double value)
        {
            if (stat == null)
            {
                return;
            }
            int shown = (int)Math.Round(value);
            string shownText = shown.ToString();
            if (stat.ValueText.Text != shownText)
            {
                stat.ValueText.Text = shownText;
            }

            double target = Math.Max(0.0, Math.Min(1.0, value / 100.0));
            if (Math.Abs(target - stat.Current) < 0.002)
            {
                return;
            }
            // 首帧和隐藏期间直接显示真实比例，避免打开面板时四项状态都从零开始。
            double from = stat.Scale.ScaleX;
            stat.Current = target;
            stat.Scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            stat.Scale.ScaleX = target;
            if (!stat.ValueText.IsVisible) return;
            DoubleAnimation animation = new DoubleAnimation(from, target, TimeSpan.FromMilliseconds(340));
            animation.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };
            stat.Scale.BeginAnimation(ScaleTransform.ScaleXProperty, animation);
        }

        private static string SizeLabel(double scale)
        {
            if (Math.Abs(scale - ScaleOptions[0]) < 0.08)
            {
                return "小巧";
            }
            if (Math.Abs(scale - ScaleOptions[2]) < 0.08)
            {
                return "大只";
            }
            return "标准";
        }
    }
}
