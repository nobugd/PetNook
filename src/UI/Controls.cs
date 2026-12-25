using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace PetNook.UI
{
    /// <summary>可点击的圆角卡片：比默认 Button 更容易做成统一的圆润风格。</summary>
    public class ClickCard : Border
    {
        private Brush _normal;
        private Brush _hover;
        private Brush _pressed;
        private bool _isDown;
        private bool _hovering;
        private ScaleTransform _pressScale;

        // 仅菜单按钮启用，避免覆盖其他页面已有的布局变换。
        internal void EnablePressFeedback()
        {
            _pressScale = new ScaleTransform();
            RenderTransformOrigin = new Point(0.5, 0.5);
            RenderTransform = _pressScale;
        }

        private void SetPressed(bool down)
        {
            if (_pressScale == null) return;
            var release = down ? null : new DoubleAnimation(1, TimeSpan.FromMilliseconds(120))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            _pressScale.BeginAnimation(ScaleTransform.ScaleXProperty, release);
            _pressScale.BeginAnimation(ScaleTransform.ScaleYProperty, release);
            if (down) _pressScale.ScaleX = _pressScale.ScaleY = 0.975;
        }

        public event EventHandler Click;

        public ClickCard()
        {
            _normal = Theme.Transparent;
            _hover = Theme.CanvasDeep;
            _pressed = Theme.CanvasDeep;
            Background = _normal;
            CornerRadius = new CornerRadius(12);
            Cursor = Cursors.Hand;
            Focusable = true;
            FocusVisualStyle = null;
            SnapsToDevicePixels = true;
            IsEnabledChanged += OnIsEnabledChanged;
        }

        public void SetPalette(Brush normal, Brush hover, Brush pressed)
        {
            _normal = normal ?? Theme.Transparent;
            _hover = hover ?? _normal;
            _pressed = pressed ?? _hover;
            RefreshBackground();
        }

        public void RefreshBackground()
        {
            if (!IsEnabled)
            {
                Background = _normal;
                return;
            }
            if (_isDown)
            {
                Background = _pressed;
            }
            else if (_hovering)
            {
                Background = _hover;
            }
            else
            {
                Background = _normal;
            }
        }

        protected override void OnMouseEnter(MouseEventArgs e)
        {
            base.OnMouseEnter(e);
            _hovering = true;
            if (IsEnabled)
            {
                RefreshBackground();
            }
        }

        protected override void OnMouseLeave(MouseEventArgs e)
        {
            base.OnMouseLeave(e);
            _hovering = false;
            if (_isDown) SetPressed(false);
            RefreshBackground();
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            if (!IsEnabled)
            {
                return;
            }
            _isDown = true;
            SetPressed(true);
            Focus();
            CaptureMouse();
            RefreshBackground();
            e.Handled = true;
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            if (!_isDown)
            {
                return;
            }
            _isDown = false;
            SetPressed(false);
            if (IsMouseCaptured)
            {
                ReleaseMouseCapture();
            }
            bool inside = IsMouseOver;
            RefreshBackground();
            e.Handled = true;
            if (inside && IsEnabled)
            {
                Activate();
            }
        }

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            base.OnLostMouseCapture(e);
            if (_isDown) SetPressed(false);
            _isDown = false;
            RefreshBackground();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (!IsEnabled)
            {
                return;
            }
            if (e.Key == Key.Enter || e.Key == Key.Space)
            {
                e.Handled = true;
                Activate();
            }
        }

        private void Activate()
        {
            if (_pressScale != null)
                BeginAnimation(OpacityProperty, new DoubleAnimation(0.72, 1, TimeSpan.FromMilliseconds(140)) { FillBehavior = FillBehavior.Stop });
            EventHandler handler = Click;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        private void OnIsEnabledChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            Opacity = IsEnabled ? 1.0 : 0.45;
            if (!IsEnabled)
            {
                _isDown = false;
                _hovering = false;
            }
            RefreshBackground();
        }
    }

    /// <summary>开关：46×26，带 170ms 的滑块动画。</summary>
    public sealed class ToggleSwitch : FrameworkElement
    {
        public static readonly DependencyProperty KnobProperty = DependencyProperty.Register(
            "Knob",
            typeof(double),
            typeof(ToggleSwitch),
            new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

        private static readonly Color TrackOffColor = Color.FromRgb(0xD4, 0xD4, 0xD8);

        private bool _checked;

        public bool IsChecked
        {
            get { return _checked; }
        }

        public double Knob
        {
            get { return (double)GetValue(KnobProperty); }
            set { SetValue(KnobProperty, value); }
        }

        public event EventHandler CheckedChanged;

        public ToggleSwitch()
        {
            Width = 46;
            Height = 26;
            Focusable = true;
            FocusVisualStyle = null;
            Cursor = Cursors.Hand;
            SnapsToDevicePixels = true;
        }

        /// <summary>由外部同步状态用，不触发 CheckedChanged。</summary>
        public void SetChecked(bool value, bool animate)
        {
            if (_checked == value)
            {
                return;
            }
            _checked = value;
            double target = value ? 1.0 : 0.0;
            if (!animate)
            {
                BeginAnimation(KnobProperty, null);
                Knob = target;
                return;
            }

            double from = Knob;
            BeginAnimation(KnobProperty, null);
            Knob = from;
            DoubleAnimation animation = new DoubleAnimation(from, target, TimeSpan.FromMilliseconds(170));
            CubicEase ease = new CubicEase();
            ease.EasingMode = EasingMode.EaseOut;
            animation.EasingFunction = ease;
            BeginAnimation(KnobProperty, animation);
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            return new Size(46, 26);
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            Toggle();
            e.Handled = true;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Key == Key.Space || e.Key == Key.Enter)
            {
                Toggle();
                e.Handled = true;
            }
        }

        protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
        {
            base.OnGotKeyboardFocus(e);
            InvalidateVisual();
        }

        protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
        {
            base.OnLostKeyboardFocus(e);
            InvalidateVisual();
        }

        private void Toggle()
        {
            _checked = !_checked;
            SetChecked(_checked, true);
            EventHandler handler = CheckedChanged;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth;
            double h = ActualHeight;
            if (w <= 1 || h <= 1)
            {
                return;
            }

            double t = Knob;
            if (t < 0) t = 0;
            if (t > 1) t = 1;
            Color trackColor = Theme.Lerp(TrackOffColor, Theme.ForestColor, t);
            SolidColorBrush track = new SolidColorBrush(trackColor);
            track.Freeze();
            Pen trackPen = new Pen(Theme.Alpha(Theme.InkColor, (byte)(18 * (1 - t))), 1);
            trackPen.Freeze();
            dc.DrawRoundedRectangle(track, trackPen, new Rect(0.5, 0.5, w - 1, h - 1), (h - 1) / 2.0, (h - 1) / 2.0);

            double diameter = h - 6;
            double x = 3 + t * (w - 6 - diameter);
            double y = 3;
            dc.DrawEllipse(Theme.Alpha(Theme.InkColor, 48), null, new Point(x + diameter / 2.0, y + diameter / 2.0 + 1.2), diameter / 2.0, diameter / 2.0);
            dc.DrawEllipse(Theme.White, null, new Point(x + diameter / 2.0, y + diameter / 2.0), diameter / 2.0, diameter / 2.0);

            if (IsKeyboardFocused)
            {
                Pen ring = new Pen(Theme.Accent, 1.6);
                ring.Freeze();
                dc.DrawRoundedRectangle(null, ring, new Rect(0.8, 0.8, w - 1.6, h - 1.6), (h - 1.6) / 2.0, (h - 1.6) / 2.0);
            }
        }
    }

    public sealed class DropdownItem
    {
        public string Id { get; set; }
        public string Label { get; set; }
        public string Caption { get; set; }

        public DropdownItem(string id, string label, string caption)
        {
            Id = id;
            Label = label;
            Caption = caption;
        }
    }

    /// <summary>自绘下拉选择器，弹出层可跟随界面缩放。</summary>
    public sealed class Dropdown : Grid
    {
        private readonly ClickCard _button;
        private readonly TextBlock _label;
        private readonly IconView _chevron;
        private readonly Popup _popup;
        private readonly StackPanel _list;
        private readonly Border _card;
        private readonly Border _host;
        private List<DropdownItem> _items;
        private string _selectedId;
        private DateTime _popupClosedAt;

        internal bool IsPopupOpen { get { return _popup.IsOpen; } }
        internal void ClosePopup() { _popup.IsOpen = false; }

        public double UiScale { get; set; }
        public event EventHandler SelectionChanged;

        public string SelectedId
        {
            get { return _selectedId; }
        }

        public DropdownItem SelectedItem
        {
            get
            {
                for (int i = 0; i < _items.Count; i++)
                {
                    if (string.Equals(_items[i].Id, _selectedId, StringComparison.OrdinalIgnoreCase))
                    {
                        return _items[i];
                    }
                }
                return null;
            }
        }

        internal string Placeholder { get; set; }

        public Dropdown()
        {
            UiScale = 1.0;
            _items = new List<DropdownItem>();
            Height = 42;
            _button = new ClickCard();
            _button.CornerRadius = new CornerRadius(12);
            _button.BorderBrush = Theme.Line;
            _button.BorderThickness = new Thickness(1);
            _button.Padding = new Thickness(14, 0, 10, 0);
            _button.SetPalette(Theme.Field, Theme.SurfaceAlt, Theme.CanvasDeep);

            Grid content = new Grid();
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _label = Theme.Text("请选择", 13, Theme.Ink);
            _label.VerticalAlignment = VerticalAlignment.Center;
            _label.TextTrimming = TextTrimming.CharacterEllipsis;
            _chevron = new IconView(IconKind.ChevronDown, Theme.Muted, 16);
            _chevron.VerticalAlignment = VerticalAlignment.Center;
            _chevron.Margin = new Thickness(8, 0, 0, 0);
            _chevron.RenderTransformOrigin = new Point(0.5, 0.5);
            Grid.SetColumn(_label, 0);
            Grid.SetColumn(_chevron, 1);
            content.Children.Add(_label);
            content.Children.Add(_chevron);
            _button.Child = content;
            _button.Click += OnButtonClick;
            Children.Add(_button);

            _list = new StackPanel();
            Border cardShadow = new Border();
            cardShadow.Background = Theme.Surface;
            cardShadow.CornerRadius = new CornerRadius(14);
            cardShadow.Effect = Theme.Shadow(22, 6, 0.16);
            cardShadow.IsHitTestVisible = false;

            _card = new Border();
            _card.Background = Theme.Surface;
            _card.BorderBrush = Theme.Line;
            _card.BorderThickness = new Thickness(1);
            _card.CornerRadius = new CornerRadius(14);
            _card.Padding = new Thickness(6);
            _card.SnapsToDevicePixels = true;
            _card.UseLayoutRounding = true;
            RenderOptions.SetClearTypeHint(_card, ClearTypeHint.Enabled);
            TextOptions.SetTextFormattingMode(_card, TextFormattingMode.Display);
            TextOptions.SetTextRenderingMode(_card, TextRenderingMode.ClearType);
            // 素材包较多时保留滚动入口，避免菜单底部超出屏幕。
            _card.Child = new ScrollViewer { Content = _list, MaxHeight = 265,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };

            Grid cardWrap = new Grid();
            cardWrap.Children.Add(cardShadow);
            cardWrap.Children.Add(_card);

            _host = new Border();
            _host.Background = Theme.Transparent;
            _host.Padding = new Thickness(8, 8, 8, 12);
            _host.Child = cardWrap;

            _popup = new Popup();
            _popup.AllowsTransparency = true;
            _popup.StaysOpen = false;
            _popup.PlacementTarget = _button;
            _popup.Placement = PlacementMode.Bottom;
            _popup.PopupAnimation = PopupAnimation.Fade;
            _popup.HorizontalOffset = -8;
            _popup.VerticalOffset = -10;
            _popup.Child = _host;
            _popup.Closed += OnPopupClosed;
        }

        public void SetItems(IEnumerable<DropdownItem> items, string selectedId)
        {
            _items = new List<DropdownItem>();
            if (items != null)
            {
                foreach (DropdownItem item in items)
                {
                    _items.Add(item);
                }
            }

            bool found = false;
            if (!string.IsNullOrEmpty(selectedId))
            {
                for (int i = 0; i < _items.Count; i++)
                {
                    if (string.Equals(_items[i].Id, selectedId, StringComparison.OrdinalIgnoreCase))
                    {
                        found = true;
                        break;
                    }
                }
            }
            if (!found)
            {
                _selectedId = Placeholder == null && _items.Count > 0 ? _items[0].Id : null;
            }
            else
            {
                _selectedId = selectedId;
            }

            DropdownItem selected = SelectedItem;
            _label.Text = selected != null ? selected.Label : (Placeholder ?? "暂无可选项");
            _button.IsEnabled = _items.Count > 0;
            if (_popup.IsOpen)
            {
                _popup.IsOpen = false;
            }
        }

        public void Select(string id, bool raiseEvent)
        {
            string previous = _selectedId;
            bool found = false;
            for (int i = 0; i < _items.Count; i++)
            {
                if (string.Equals(_items[i].Id, id, StringComparison.OrdinalIgnoreCase))
                {
                    found = true;
                    break;
                }
            }
            _selectedId = found ? id : (Placeholder == null && _items.Count > 0 ? _items[0].Id : null);
            DropdownItem selected = SelectedItem;
            _label.Text = selected != null ? selected.Label : (Placeholder ?? "暂无可选项");
            if (raiseEvent && !string.Equals(previous, _selectedId, StringComparison.OrdinalIgnoreCase))
            {
                EventHandler handler = SelectionChanged;
                if (handler != null)
                {
                    handler(this, EventArgs.Empty);
                }
            }
        }

        private void OnButtonClick(object sender, EventArgs e)
        {
            if (_popup.IsOpen)
            {
                _popup.IsOpen = false;
                return;
            }
            double sinceClosed = (DateTime.UtcNow - _popupClosedAt).TotalMilliseconds;
            if (sinceClosed < 180)
            {
                return;
            }
            OpenPopup();
        }

        private void OpenPopup()
        {
            if (_items.Count == 0)
            {
                return;
            }
            double scale = UiScale <= 0 ? 1.0 : UiScale;
            double buttonWidth = ActualWidth > 1 ? ActualWidth : 220;
            _list.Children.Clear();
            for (int i = 0; i < _items.Count; i++)
            {
                DropdownItem item = _items[i];
                bool selected = string.Equals(item.Id, _selectedId, StringComparison.OrdinalIgnoreCase);
                _list.Children.Add(BuildRow(item, selected));
            }
            _card.Width = buttonWidth;
            _list.Width = double.NaN;
            _list.LayoutTransform = new ScaleTransform(scale, scale);
            _chevron.RenderTransform = new RotateTransform(180);
            _popup.IsOpen = true;
        }

        private ClickCard BuildRow(DropdownItem item, bool selected)
        {
            ClickCard row = new ClickCard();
            row.CornerRadius = new CornerRadius(10);
            row.Padding = new Thickness(10, 8, 10, 8);
            row.Margin = new Thickness(0, 0, 0, 2);
            Brush normal = selected ? Theme.CanvasDeep : Theme.Transparent;
            row.SetPalette(normal, Theme.CanvasDeep, Theme.LineSoft);

            Grid grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(20) });

            StackPanel text = new StackPanel();
            TextBlock label = Theme.Text(item.Label, 12.5, Theme.Ink, selected ? FontWeights.SemiBold : FontWeights.Normal);
            label.TextTrimming = TextTrimming.CharacterEllipsis;
            text.Children.Add(label);
            if (!string.IsNullOrWhiteSpace(item.Caption))
            {
                TextBlock caption = Theme.Text(item.Caption, 10.5, Theme.Muted);
                caption.Margin = new Thickness(0, 2, 0, 0);
                caption.TextTrimming = TextTrimming.CharacterEllipsis;
                text.Children.Add(caption);
            }
            Grid.SetColumn(text, 0);
            grid.Children.Add(text);

            IconView check = new IconView(IconKind.Check, Theme.Forest, 16);
            check.VerticalAlignment = VerticalAlignment.Center;
            check.HorizontalAlignment = HorizontalAlignment.Right;
            check.Visibility = selected ? Visibility.Visible : Visibility.Hidden;
            Grid.SetColumn(check, 1);
            grid.Children.Add(check);

            row.Child = grid;
            row.ToolTip = item.Label + Environment.NewLine + item.Caption;
            row.Click += delegate
            {
                _popup.IsOpen = false;
                Select(item.Id, true);
            };
            return row;
        }

        private void OnPopupClosed(object sender, EventArgs e)
        {
            _popupClosedAt = DateTime.UtcNow;
            _chevron.RenderTransform = new RotateTransform(0);
        }
    }

    /// <summary>桌宠的对话气泡：圆角药丸 + 小尖角，自动淡出。</summary>
    public sealed class SpeechBubble : Grid
    {
        private readonly TextBlock _text;
        private readonly DispatcherTimer _timer;

        public SpeechBubble()
        {
            IsHitTestVisible = false;
            HorizontalAlignment = HorizontalAlignment.Center;
            VerticalAlignment = VerticalAlignment.Top;
            Visibility = Visibility.Collapsed;
            MaxWidth = 286;

            Border tail = new Border();
            tail.Width = 11;
            tail.Height = 11;
            tail.Background = Theme.Surface;
            tail.CornerRadius = new CornerRadius(2);
            tail.HorizontalAlignment = HorizontalAlignment.Center;
            tail.VerticalAlignment = VerticalAlignment.Bottom;
            tail.RenderTransformOrigin = new Point(0.5, 0.5);
            tail.RenderTransform = new RotateTransform(45);
            tail.IsHitTestVisible = false;
            Children.Add(tail);

            Border pillShadow = new Border();
            pillShadow.Background = Theme.Surface;
            pillShadow.CornerRadius = new CornerRadius(18);
            pillShadow.Margin = new Thickness(0, 0, 0, 5);
            pillShadow.Effect = Theme.Shadow(16, 4, 0.11);
            pillShadow.IsHitTestVisible = false;

            Border pill = new Border();
            pill.Background = Theme.Surface;
            pill.BorderBrush = Theme.Line;
            pill.BorderThickness = new Thickness(1);
            pill.CornerRadius = new CornerRadius(18);
            pill.Padding = new Thickness(14, 8, 14, 8);
            pill.Margin = new Thickness(0, 0, 0, 5);
            pill.HorizontalAlignment = HorizontalAlignment.Center;
            pill.SnapsToDevicePixels = true;
            pill.UseLayoutRounding = true;
            RenderOptions.SetClearTypeHint(pill, ClearTypeHint.Enabled);
            TextOptions.SetTextFormattingMode(pill, TextFormattingMode.Display);
            TextOptions.SetTextRenderingMode(pill, TextRenderingMode.ClearType);
            _text = Theme.Text(string.Empty, 12.5, Theme.Ink);
            _text.TextWrapping = TextWrapping.Wrap;
            _text.TextAlignment = TextAlignment.Center;
            _text.LineHeight = 19;
            _text.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
            _text.MaxWidth = 246;
            pill.Child = _text;

            Grid pillWrap = new Grid();
            pillWrap.HorizontalAlignment = HorizontalAlignment.Center;
            pillWrap.Children.Add(pillShadow);
            pillWrap.Children.Add(pill);
            Children.Add(pillWrap);

            _timer = new DispatcherTimer();
            _timer.Tick += OnTimerTick;
        }

        public void Show(string text, double seconds)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return;
            }
            BeginAnimation(OpacityProperty, null);
            Opacity = 1;
            _text.Text = text;
            Visibility = Visibility.Visible;
            _timer.Stop();
            _timer.Interval = TimeSpan.FromSeconds(Math.Max(0.9, seconds));
            _timer.Start();
        }

        public void HideImmediately()
        {
            _timer.Stop();
            BeginAnimation(OpacityProperty, null);
            Opacity = 1;
            Visibility = Visibility.Collapsed;
        }

        private void OnTimerTick(object sender, EventArgs e)
        {
            _timer.Stop();
            DoubleAnimation fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(220));
            fade.Completed += delegate
            {
                Visibility = Visibility.Collapsed;
                BeginAnimation(OpacityProperty, null);
                Opacity = 1;
            };
            BeginAnimation(OpacityProperty, fade);
        }
    }

    public static class UiFactory
    {
        /// <summary>圆角输入框：重写 TextBox 模板，去掉系统方框外观。</summary>
        public static TextBox RoundedTextBox()
        {
            TextBox box = new TextBox();
            box.FontFamily = Theme.UiFont;
            box.FontSize = 13;
            box.Foreground = Theme.Ink;
            box.Background = Theme.Field;
            box.BorderThickness = new Thickness(0);
            box.Padding = new Thickness(10, 0, 10, 0);
            box.Height = 36;
            box.VerticalContentAlignment = VerticalAlignment.Center;
            box.CaretBrush = Theme.Ink;
            box.SelectionBrush = Theme.Accent;
            box.SelectionOpacity = 0.4;
            box.MaxLength = 8;
            box.FocusVisualStyle = null;

            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.BackgroundProperty, Theme.Field);
            border.SetValue(Border.BorderBrushProperty, Theme.Line);
            border.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(10));
            border.SetValue(Border.PaddingProperty, new Thickness(0));

            FrameworkElementFactory host = new FrameworkElementFactory(typeof(ScrollViewer));
            host.Name = "PART_ContentHost";
            host.SetValue(ScrollViewer.VerticalAlignmentProperty, VerticalAlignment.Center);
            host.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Hidden);
            host.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Hidden);
            host.SetValue(UIElement.FocusableProperty, false);
            border.AppendChild(host);

            ControlTemplate template = new ControlTemplate(typeof(TextBox));
            template.VisualTree = border;
            template.Seal();
            box.Template = template;
            return box;
        }
    }

    /// <summary>侧栏顶部的品牌小标：炭黑圆角底上的白色爪印。</summary>
    public sealed class BrandMark : FrameworkElement
    {
        public BrandMark()
        {
            Width = 42;
            Height = 42;
            IsHitTestVisible = false;
        }

        protected override void OnRender(DrawingContext dc)
        {
            const double S = 42.0;
            double s = Math.Min(ActualWidth, ActualHeight) / S;
            dc.PushTransform(new ScaleTransform(s, s));

            // 掌心与四枚趾垫共用 42 单位的画布，缩放后仍保持左右对称。
            dc.DrawRoundedRectangle(Theme.Ink, null, new Rect(0, 0, S, S), 13, 13);
            dc.DrawGeometry(Theme.White, null, Geometry.Parse(
                "M 12,26 Q 21,12 30,26 C 34,34 26,32 21,31 C 16,32 8,34 12,26 Z"));
            dc.DrawEllipse(Theme.White, null, new Point(10, 18), 2.6, 3.6);
            dc.DrawEllipse(Theme.White, null, new Point(17, 13), 3, 4);
            dc.DrawEllipse(Theme.White, null, new Point(25, 13), 3, 4);
            dc.DrawEllipse(Theme.White, null, new Point(32, 18), 2.6, 3.6);
            dc.Pop();
        }
    }
}
