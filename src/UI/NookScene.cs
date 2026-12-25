using System.Windows;
using System.Windows.Media;
using PetNook.Core;

namespace PetNook.UI
{
    /// <summary>静态摄影棚独立于宠物动画，只有尺寸或伙伴改变时才重绘。</summary>
    public sealed class NookScene : FrameworkElement
    {
        internal const double FootSpace = 128;
        private PetCharacterKind _kind;

        public PetCharacterKind Kind
        {
            get { return _kind; }
            set
            {
                if (_kind == value) return;
                _kind = value;
                InvalidateVisual();
            }
        }

        public NookScene()
        {
            IsHitTestVisible = false;
            SnapsToDevicePixels = false;
        }

        // 头像与舞台共用角色色，经典款和外部包使用中性色。
        internal static Color Tint(PetCharacterKind kind)
        {
            switch (kind)
            {
                case PetCharacterKind.ButterBear: return Color.FromRgb(255, 205, 119);
                case PetCharacterKind.Squidward: return Color.FromRgb(133, 221, 200);
                case PetCharacterKind.Capybara: return Color.FromRgb(243, 191, 136);
                default: return Color.FromRgb(207, 211, 202);
            }
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth;
            double h = ActualHeight;
            if (w < 1 || h < 1) return;

            Rect bounds = new Rect(0, 0, w, h);
            dc.PushClip(new RectangleGeometry(bounds, 17, 17));
            dc.DrawRectangle(new LinearGradientBrush(Theme.SurfaceAlt.Color, Theme.CanvasWarm.Color, 90), null, bounds);

            // 以舞台中轴为原点排布点阵，避免窗口缩放时两侧留白不对称。
            Brush dot = Theme.Freeze(200, 200, 190, 96);
            for (double x = w / 2 % 16; x < w; x += 16)
                for (double y = 12; y < h; y += 16)
                    dc.DrawEllipse(dot, null, new Point(x, y), 0.75, 0.75);

            Color tint = Tint(Kind);
            Color edge = tint;
            edge.A = 0;
            tint.A = 148;
            dc.DrawEllipse(new RadialGradientBrush(tint, edge), null,
                new Point(w / 2, h * 0.46), w * 0.6, h * 0.41);

            // 与 PetView 的脚底基线对齐，下方留给姿势选择栏。
            double floor = (h - FootSpace) * 0.89;
            dc.DrawEllipse(Theme.Alpha(Colors.White, 115), new Pen(Theme.Alpha(Colors.White, 220), 1),
                new Point(w / 2, floor + 4), w * 0.43, 23);
            dc.DrawEllipse(new RadialGradientBrush(Color.FromArgb(44, 97, 78, 52), Color.FromArgb(0, 97, 78, 52)),
                null, new Point(w / 2, floor), w * 0.33, 13);
            dc.Pop();
        }
    }
}
