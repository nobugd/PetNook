using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using Icon = System.Drawing.Icon;
using PetNook.Core;

namespace PetNook.UI
{
    /// <summary>通知区域只负责图标和气泡，菜单由同一界面线程上的小窝窗口呈现。</summary>
    public sealed class TrayIcon : IDisposable
    {
        private readonly Forms.NotifyIcon _notify;
        private readonly TrayMenuWindow _menu;
        private Icon _ownedIcon;

        public TrayIcon(PetSession session, Action openDashboard, Action togglePetVisibility, Func<bool> isPetVisible, Action showPet, Action exit)
        {
            _menu = new TrayMenuWindow(session, openDashboard, togglePetVisibility, isPetVisible, showPet, exit);
            _notify = new Forms.NotifyIcon { Icon = LoadIcon(), Text = "栖宠 PetNook" };
            _notify.MouseUp += OnMouseUp;
            _notify.MouseDoubleClick += delegate(object sender, Forms.MouseEventArgs e)
            {
                if (e.Button == Forms.MouseButtons.Left) openDashboard();
            };
            _notify.Visible = true;
        }

        private void OnMouseUp(object sender, Forms.MouseEventArgs e)
        {
            if (e.Button == Forms.MouseButtons.Right) _menu.OpenAtCursor();
        }

        private Icon LoadIcon()
        {
            try
            {
                string path = DataPaths.IconPath;
                if (File.Exists(path))
                {
                    _ownedIcon = new Icon(path, Forms.SystemInformation.SmallIconSize);
                    return _ownedIcon;
                }
            }
            catch (Exception ex)
            {
                AppLog.Write("加载托盘图标失败，改用程序图标。", ex);
            }
            try
            {
                Icon extracted = Icon.ExtractAssociatedIcon(StartupManager.ExecutablePath);
                if (extracted != null)
                {
                    _ownedIcon = extracted;
                    return _ownedIcon;
                }
            }
            catch
            {
            }
            return System.Drawing.SystemIcons.Application;
        }

        public void ShowBalloon(string title, string text)
        {
            try
            {
                _notify.BalloonTipTitle = title;
                _notify.BalloonTipText = text;
                _notify.BalloonTipIcon = Forms.ToolTipIcon.Info;
                _notify.ShowBalloonTip(2600);
            }
            catch
            {
            }
        }

        public void Dispose()
        {
            _notify.MouseUp -= OnMouseUp;
            _notify.Visible = false;
            _notify.Dispose();
            _menu.Close();
            if (_ownedIcon != null)
            {
                _ownedIcon.Dispose();
                _ownedIcon = null;
            }
        }
    }

    internal sealed class TrayMenuWindow : Window
    {
        private readonly PetSession _session;
        private readonly Action _openDashboard, _toggleVisibility, _showPet, _exit;
        private readonly Func<bool> _isPetVisible;
        private readonly StackPanel _list = new StackPanel();
        private TextBlock _status, _name;
        private Border _avatar;
        private PetPack _portraitPack;
        private Dropdown _dropdown;
        private ClickCard _sleep, _visibility, _party, _superParty, _shift;
        private Action _refreshChips;
        private readonly ScaleTransform _scale = new ScaleTransform();
        private readonly TranslateTransform _slide = new TranslateTransform();
        private bool _isClosing;
        private int _animationId;

        public TrayMenuWindow(PetSession session, Action openDashboard, Action toggleVisibility, Func<bool> isPetVisible, Action showPet, Action exit)
        {
            _session = session;
            _openDashboard = openDashboard;
            _toggleVisibility = toggleVisibility;
            _isPetVisible = isPetVisible;
            _showPet = showPet;
            _exit = exit;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            Topmost = true;
            SizeToContent = SizeToContent.WidthAndHeight;
            ResizeMode = ResizeMode.NoResize;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;

            // 阴影单独放在卡片背后，避免文字参与模糊效果的离屏合成。
            Grid host = new Grid { Margin = new Thickness(24, 16, 24, 32), Width = 232 };
            host.Children.Add(new Border { Background = Theme.White, CornerRadius = new CornerRadius(16),
                Effect = Theme.Shadow(24, 8, 0.18), IsHitTestVisible = false });
            Border card = new Border { Background = Theme.White, BorderBrush = Theme.Line, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(16), Padding = new Thickness(8),
                Child = new ScrollViewer { Content = _list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false } };
            RenderOptions.SetClearTypeHint(card, ClearTypeHint.Enabled);
            TextOptions.SetTextFormattingMode(card, TextFormattingMode.Display);
            TextOptions.SetTextRenderingMode(card, TextRenderingMode.ClearType);
            host.Children.Add(card);
            Content = host;

            TransformGroup motion = new TransformGroup();
            motion.Children.Add(_scale);
            motion.Children.Add(_slide);
            host.RenderTransformOrigin = new Point(0.5, 1);
            host.RenderTransform = motion;
            Deactivated += delegate
            {
                // 下拉列表拥有独立窗口，等本轮焦点切换完成后再决定是否收起菜单。
                Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate
                {
                    if (IsVisible && !IsActive && (_dropdown == null || !_dropdown.IsPopupOpen))
                        FadeOut(null);
                }));
            };
            PreviewKeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key == Key.Escape)
                {
                    e.Handled = true;
                    if (_dropdown != null && _dropdown.IsPopupOpen) _dropdown.ClosePopup();
                    else FadeOut(null);
                }
            };
            IsVisibleChanged += delegate
            {
                if (IsVisible) _session.Changed += RefreshStatus;
                else _session.Changed -= RefreshStatus;
            };
        }

        protected override void OnClosed(EventArgs e)
        {
            // 应用退出时直接销毁，不执行尚未结束的淡出回调。
            _animationId++;
            _session.Changed -= RefreshStatus;
            if (_dropdown != null) _dropdown.ClosePopup();
            base.OnClosed(e);
        }

        private static DoubleAnimation Motion(double from, double to, bool opening)
        {
            return new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(opening ? 160 : 130))
            {
                EasingFunction = new CubicEase { EasingMode = opening ? EasingMode.EaseOut : EasingMode.EaseIn }
            };
        }

        private void FadeOut(Action after)
        {
            if (_isClosing || !IsVisible) return;
            _isClosing = true;
            int id = ++_animationId;
            FrameworkElement host = (FrameworkElement)Content;
            host.IsHitTestVisible = false;
            DoubleAnimation fade = Motion(host.Opacity, 0, false);
            fade.Completed += delegate
            {
                if (id != _animationId) return;
                Hide();
                _isClosing = false;
                if (after != null) after();
            };
            _slide.BeginAnimation(TranslateTransform.YProperty, Motion(_slide.Y, 6, false));
            host.BeginAnimation(OpacityProperty, fade);
        }

        public void OpenAtCursor()
        {
            // 首次显示前先建句柄取得 DPI。鼠标是物理像素，窗口和工作区使用设备无关单位。
            HwndSource source = HwndSource.FromHwnd(new WindowInteropHelper(this).EnsureHandle());
            Matrix fromDevice = source.CompositionTarget.TransformFromDevice;
            var cursor = Forms.Cursor.Position;
            Point point = fromDevice.Transform(new Point(cursor.X, cursor.Y));
            Rect area = SystemParameters.WorkArea;
            var screen = Forms.Screen.FromPoint(cursor);
            if (!screen.Primary)
            {
                var work = screen.WorkingArea;
                area = new Rect(fromDevice.Transform(new Point(work.Left, work.Top)),
                    fromDevice.Transform(new Point(work.Right, work.Bottom)));
            }
            _animationId++;
            _isClosing = false;
            if (_dropdown != null) _dropdown.ClosePopup();
            BuildMenu();
            MaxHeight = area.Height;
            FrameworkElement host = (FrameworkElement)Content;
            host.Measure(new Size(area.Width, area.Height));
            Size size = host.DesiredSize;
            Left = Math.Max(area.Left, Math.Min(point.X - size.Width / 2, area.Right - size.Width));
            Top = Math.Max(area.Top, Math.Min(point.Y + 24, area.Bottom) - size.Height);
            host.IsHitTestVisible = true;
            host.BeginAnimation(OpacityProperty, Motion(IsVisible ? host.Opacity : 0, 1, true));
            _slide.BeginAnimation(TranslateTransform.YProperty, Motion(IsVisible ? _slide.Y : 8, 0, true));
            DoubleAnimation scale = Motion(IsVisible ? _scale.ScaleX : 0.97, 1, true);
            _scale.BeginAnimation(ScaleTransform.ScaleXProperty, scale);
            _scale.BeginAnimation(ScaleTransform.ScaleYProperty, scale);
            Show();
            Activate();
        }

        private void BuildMenu()
        {
            _list.Children.Clear();
            _refreshChips = null;
            _dropdown = null;
            _portraitPack = null;
            PetPack pack = _session.CurrentPack;
            DockPanel header = new DockPanel { Margin = new Thickness(6, 5, 6, 10) };
            _avatar = new Border { Width = 40, Height = 40, CornerRadius = new CornerRadius(20) };
            header.Children.Add(_avatar);
            StackPanel info = new StackPanel { Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            _name = Theme.Text(_session.PetName, 14, Theme.Ink, FontWeights.Bold);
            _name.TextTrimming = TextTrimming.CharacterEllipsis;
            info.Children.Add(_name);
            _status = Theme.Text("", 11, Theme.Muted);
            _status.TextTrimming = TextTrimming.CharacterEllipsis;
            info.Children.Add(_status);
            header.Children.Add(info);
            _list.Children.Add(header);

            UniformGrid partners = new UniformGrid { Rows = 1 };
            List<DropdownItem> extra = new List<DropdownItem>();
            foreach (PetPack item in _session.Packs.Packs)
            {
                string id = item.Id;
                string label = id == PetPack.ButterBearId ? "奶油熊" : id == PetPack.SquidwardId ? "章鱼哥" :
                    id == PetPack.CapybaraId ? "卡皮巴拉" : null;
                if (label == null) extra.Add(new DropdownItem(id, item.Name, item.Description));
                else partners.Children.Add(Chip(label, id, true, delegate { _session.SelectPack(id); }));
            }
            _list.Children.Add(partners);
            if (extra.Count > 0)
            {
                Dropdown more = new Dropdown { Height = 30, Margin = new Thickness(3, 5, 3, 0), Placeholder = "外部素材包" };
                _dropdown = more;
                more.SetItems(extra, pack.Id);
                more.SelectionChanged += delegate { Run(delegate { _session.SelectPack(more.SelectedId); }, true); };
                _list.Children.Add(more);
            }

            TextBlock title = Theme.Text("画风模式", 11, Theme.Muted, FontWeights.SemiBold);
            title.Margin = new Thickness(6, 10, 0, 4);
            _list.Children.Add(title);
            UniformGrid styles = new UniformGrid { Rows = 1 };
            foreach (string key in new[] { "puppet", "sprite", "vector" })
                styles.Children.Add(Chip(PetSession.StyleName(key), key, false,
                    delegate { _session.SetRenderStyle(key); }));
            _list.Children.Add(new Border { Background = Theme.CanvasDeep, Padding = new Thickness(2),
                CornerRadius = new CornerRadius(11), Margin = new Thickness(3, 0, 3, 3), Child = styles });
            _list.Children.Add(PetWindow.Divider());
            AddRow("打开小窝", IconKind.Home, Theme.ForestMid, delegate { FadeOut(_openDashboard); }, false, true);
            _party = AddRow("一起开派对", IconKind.Sparkle, Theme.Gold,
                delegate { _session.SetPartyMode(!_session.Settings.PartyMode); }, true, false);
            _superParty = AddRow("超级派对", IconKind.Sparkle, Theme.Coral,
                delegate { _session.SetSuperPartyMode(!_session.Settings.SuperPartyMode); }, true, false);
            _shift = AddRow("按时间轮班", IconKind.Sun, Theme.Gold,
                delegate { _session.SetShiftScheduleEnabled(!_session.Settings.ShiftScheduleEnabled); }, true, false);
            AddRow("演示交班", IconKind.Sparkle, Theme.Sky, _session.RequestDemoHandover, true, false);
            AddRow("互动摸摸", IconKind.Heart, Theme.Coral, delegate { _session.Trigger(PetAction.Pet); }, true, false);
            AddRow("喂点好吃的", IconKind.Cookie, Theme.AccentDeep, delegate { _session.Trigger(PetAction.Eat); }, true, false);
            AddRow("一起玩耍", IconKind.Ball, Theme.Sky, delegate { _session.Trigger(PetAction.Play); }, true, false);
            _sleep = AddRow("哄它睡觉", IconKind.Moon, Theme.ForestMid, delegate { _session.Trigger(PetAction.Sleep); }, true, false);
            _list.Children.Add(PetWindow.Divider());
            _visibility = AddRow("隐藏桌宠", IconKind.Minimize, Theme.InkSoft, _toggleVisibility, false, false);
            AddRow("退出栖宠", IconKind.Exit, Theme.Coral, delegate { FadeOut(_exit); }, false, false);
            RefreshStatus(null, EventArgs.Empty);
        }

        private void RefreshStatus(object sender, EventArgs e)
        {
            // 保留原控件及其焦点、按压动画和滚动位置，只替换变化的数据。
            PetPack pack = _session.CurrentPack;
            if (_portraitPack != pack)
            {
                _portraitPack = pack;
                _avatar.Background = Theme.Alpha(NookScene.Tint(pack.CharacterKind), 80);
                _avatar.Child = DashboardWindow.Portrait(pack);
                if (_dropdown != null) _dropdown.Select(pack.Id, false);
            }
            _name.Text = _session.PetName;
            _refreshChips();
            bool shift = _session.Settings.ShiftScheduleEnabled;
            PetWindow.UpdateMenuRow(_shift, "按时间轮班", shift ? IconKind.Check : IconKind.Sun, shift ? Theme.Sage : Theme.Gold);
            bool super = _session.Settings.SuperPartyMode;
            PetWindow.UpdateMenuRow(_superParty, super ? "结束超级派对" : "超级派对",
                super ? IconKind.Check : IconKind.Sparkle, super ? Theme.Sage : Theme.Coral);
            bool party = _session.Settings.PartyMode;
            PetWindow.UpdateMenuRow(_party, party ? "结束派对" : "一起开派对",
                party ? IconKind.Check : IconKind.Sparkle, party ? Theme.Sage : Theme.Gold);
            bool asleep = _session.IsAsleep;
            PetWindow.UpdateMenuRow(_sleep, asleep ? "叫醒它" : "哄它睡觉", asleep ? IconKind.Sun : IconKind.Moon,
                asleep ? Theme.Gold : Theme.ForestMid);
            bool visible = _isPetVisible();
            PetWindow.UpdateMenuRow(_visibility, visible ? "隐藏桌宠" : "显示桌宠",
                visible ? IconKind.Minimize : IconKind.Sparkle, Theme.InkSoft);
            _status.Text = "亲密 Lv." + _session.BondLevel + " · " + _session.StatusLine;
        }

        private ClickCard Chip(string label, string key, bool partner, Action action)
        {
            ClickCard chip = new ClickCard { Height = 27, Margin = new Thickness(2, 1, 2, 1),
                CornerRadius = new CornerRadius(partner ? 14 : 8) };
            chip.EnablePressFeedback();
            TextBlock text = Theme.Text(label, 11.5, Theme.Ink);
            _refreshChips += delegate
            {
                bool active = key == (partner ? _session.ActivePackId : _session.Settings.RenderStyle);
                Brush fill = active ? (partner ? Theme.Ink : Theme.White) : (partner ? Theme.CanvasDeep : Theme.Transparent);
                chip.SetPalette(fill, active ? fill : Theme.LineSoft, active ? fill : Theme.Line);
                text.Foreground = active && partner ? Theme.White : Theme.Ink;
                text.FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
            };
            text.HorizontalAlignment = HorizontalAlignment.Center;
            text.VerticalAlignment = VerticalAlignment.Center;
            chip.Child = text;
            chip.Click += delegate { Run(action, true); };
            return chip;
        }

        private ClickCard AddRow(string label, IconKind icon, Brush color, Action action, bool withPet, bool primary)
        {
            ClickCard row = PetWindow.CreateMenuRow(label, icon, color, primary);
            row.Click += delegate { Run(action, withPet); };
            _list.Children.Add(row);
            return row;
        }

        private void Run(Action action, bool withPet)
        {
            if (_isClosing) return;
            if (withPet && !_isPetVisible()) _showPet();
            action();
            if (!_isClosing) RefreshStatus(null, EventArgs.Empty);
        }
    }
}
