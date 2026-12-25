using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace PetNook.UI
{
    /// <summary>栖宠的视觉常量：暖白画布、石灰色侧栏与炭黑主控件。</summary>
    public static class Theme
    {
        public static readonly Color CanvasColor = Color.FromRgb(0xF6, 0xF6, 0xF3);
        public static readonly Color SurfaceColor = Color.FromRgb(0xFF, 0xFF, 0xFF);
        public static readonly Color InkColor = Color.FromRgb(0x18, 0x18, 0x1B);
        public static readonly Color ForestColor = Color.FromRgb(0x18, 0x18, 0x1B);
        public static readonly Color ForestDeepColor = Color.FromRgb(0x10, 0x10, 0x13);
        public static readonly Color AccentColor = Color.FromRgb(0xD9, 0x8A, 0x36);
        public static readonly Color CoralColor = Color.FromRgb(0xE0, 0x5D, 0x50);

        public static readonly SolidColorBrush CardLine = Freeze(0xE8, 0xE8, 0xE2);
        public static readonly SolidColorBrush Divider = Freeze(0xE2, 0xE2, 0xDA);
        public static readonly SolidColorBrush Canvas = Freeze(0xF6, 0xF6, 0xF3);
        public static readonly SolidColorBrush CanvasDeep = Freeze(0xEC, 0xEC, 0xE7);
        public static readonly SolidColorBrush CanvasWarm = Freeze(0xF4, 0xF3, 0xEE);
        public static readonly SolidColorBrush Surface = Freeze(0xFF, 0xFF, 0xFF);
        public static readonly SolidColorBrush SurfaceAlt = Freeze(0xFD, 0xFD, 0xFB);
        public static readonly SolidColorBrush Field = Freeze(0xF7, 0xF7, 0xF5);
        public static readonly SolidColorBrush Ink = Freeze(0x18, 0x18, 0x1B);
        public static readonly SolidColorBrush InkSoft = Freeze(0x52, 0x52, 0x5B);
        public static readonly SolidColorBrush Muted = Freeze(0x8A, 0x8A, 0x93);
        public static readonly SolidColorBrush Line = Freeze(0xE6, 0xE6, 0xE0);
        public static readonly SolidColorBrush LineSoft = Freeze(0xEF, 0xEF, 0xEB);
        public static readonly SolidColorBrush Forest = Freeze(0x18, 0x18, 0x1B);
        public static readonly SolidColorBrush ForestDeep = Freeze(0x10, 0x10, 0x13);
        public static readonly SolidColorBrush ForestMid = Freeze(0x23, 0x33, 0x2D);
        public static readonly SolidColorBrush ForestHover = Freeze(0x34, 0x34, 0x39);
        public static readonly SolidColorBrush ForestSoft = Freeze(0xE9, 0xEF, 0xEC);
        public static readonly SolidColorBrush OnDark = Freeze(0xF8, 0xF3, 0xE8);
        public static readonly SolidColorBrush OnDarkMuted = Freeze(0xA9, 0xBF, 0xB5);
        public static readonly SolidColorBrush OnDarkFaint = Freeze(0x7F, 0x9C, 0x90);
        public static readonly SolidColorBrush Accent = Freeze(0xD9, 0x8A, 0x36);
        public static readonly SolidColorBrush AccentDeep = Freeze(0xB6, 0x66, 0x21);
        public static readonly SolidColorBrush AccentSoft = Freeze(0xFB, 0xED, 0xDF);
        public static readonly SolidColorBrush Coral = Freeze(0xE0, 0x5D, 0x50);
        public static readonly SolidColorBrush CoralSoft = Freeze(0xFB, 0xEA, 0xE4);
        public static readonly SolidColorBrush Sky = Freeze(0x4C, 0x82, 0xA8);
        public static readonly SolidColorBrush SkySoft = Freeze(0xE6, 0xF1, 0xF2);
        public static readonly SolidColorBrush Sage = Freeze(0x2F, 0x94, 0x6E);
        public static readonly SolidColorBrush SageSoft = Freeze(0xEB, 0xF2, 0xE8);
        public static readonly SolidColorBrush Gold = Freeze(0xD9, 0x8A, 0x36);
        public static readonly SolidColorBrush GoldSoft = Freeze(0xFA, 0xF1, 0xDF);
        public static readonly SolidColorBrush GreenDot = Freeze(0x2F, 0x94, 0x6E);
        public static readonly SolidColorBrush White = Freeze(0xFF, 0xFF, 0xFF);
        public static readonly SolidColorBrush Transparent = Freeze(0x00, 0x00, 0x00, 0x00);
        public static readonly SolidColorBrush Scrim = Freeze(0x14, 0x28, 0x22, 0x40);

        public static readonly FontFamily UiFont = new FontFamily("Microsoft YaHei UI, Microsoft YaHei, Segoe UI");
        public static readonly FontFamily NumFont = new FontFamily("Segoe UI, Microsoft YaHei UI, Microsoft YaHei");

        public static SolidColorBrush B(byte r, byte g, byte b)
        {
            return Freeze(r, g, b);
        }

        public static SolidColorBrush Freeze(byte r, byte g, byte b)
        {
            SolidColorBrush brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        public static SolidColorBrush Freeze(byte r, byte g, byte b, byte a)
        {
            SolidColorBrush brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
            brush.Freeze();
            return brush;
        }

        public static SolidColorBrush Alpha(Color color, byte alpha)
        {
            SolidColorBrush brush = new SolidColorBrush(Color.FromArgb(alpha, color.R, color.G, color.B));
            brush.Freeze();
            return brush;
        }

        public static Color Lerp(Color from, Color to, double t)
        {
            if (t < 0) t = 0;
            if (t > 1) t = 1;
            return Color.FromRgb(
                (byte)Math.Round(from.R + (to.R - from.R) * t),
                (byte)Math.Round(from.G + (to.G - from.G) * t),
                (byte)Math.Round(from.B + (to.B - from.B) * t));
        }

        public static TextBlock Text(string text, double fontSize, Brush foreground)
        {
            return Text(text, fontSize, foreground, FontWeights.Normal);
        }

        public static TextBlock Text(string text, double fontSize, Brush foreground, FontWeight weight)
        {
            TextBlock block = new TextBlock();
            block.Text = text;
            block.FontFamily = UiFont;
            block.FontSize = fontSize;
            block.Foreground = foreground;
            block.FontWeight = weight;
            TextOptions.SetTextFormattingMode(block, TextFormattingMode.Display);
            TextOptions.SetTextRenderingMode(block, TextRenderingMode.ClearType);
            return block;
        }

        public static DropShadowEffect Shadow(double blur, double depth, double opacity)
        {
            DropShadowEffect effect = new DropShadowEffect();
            effect.Color = InkColor;
            effect.BlurRadius = blur;
            effect.ShadowDepth = depth;
            effect.Direction = 270;
            effect.Opacity = opacity;
            effect.RenderingBias = RenderingBias.Quality;
            return effect;
        }

        public static CornerRadius Radius(double all)
        {
            return new CornerRadius(all);
        }
    }
}
