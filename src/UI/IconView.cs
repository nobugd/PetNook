using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace PetNook.UI
{
    public enum IconKind
    {
        Home,
        Sparkle,
        Heart,
        Cookie,
        Ball,
        Moon,
        Sun,
        Minimize,
        Close,
        Folder,
        Refresh,
        ArrowRight,
        ChevronDown,
        Check,
        Exit
    }

    /// <summary>统一的线性小图标，全部用矢量路径绘制，不依赖图标字体。</summary>
    public sealed class IconView : FrameworkElement
    {
        private static readonly Dictionary<IconKind, Geometry> Cache = new Dictionary<IconKind, Geometry>();
        private static readonly object Gate = new object();

        private IconKind _kind;
        private Brush _foreground;
        private double _strokeThickness;

        public IconKind Kind
        {
            get { return _kind; }
            set
            {
                if (_kind != value)
                {
                    _kind = value;
                    InvalidateVisual();
                }
            }
        }

        public Brush Foreground
        {
            get { return _foreground; }
            set
            {
                _foreground = value;
                InvalidateVisual();
            }
        }

        public double StrokeThickness
        {
            get { return _strokeThickness; }
            set
            {
                _strokeThickness = value;
                InvalidateVisual();
            }
        }

        public IconView()
        {
            _foreground = Theme.Ink;
            _strokeThickness = 1.9;
            SnapsToDevicePixels = true;
            IsHitTestVisible = false;
        }

        public IconView(IconKind kind, Brush foreground, double size)
            : this()
        {
            _kind = kind;
            _foreground = foreground;
            Width = size;
            Height = size;
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth;
            double h = ActualHeight;
            double side = Math.Min(w, h);
            if (side <= 0.5)
            {
                return;
            }

            double scale = side / 24.0;
            double ox = (w - 24.0 * scale) / 2.0;
            double oy = (h - 24.0 * scale) / 2.0;

            dc.PushTransform(new TranslateTransform(ox, oy));
            dc.PushTransform(new ScaleTransform(scale, scale));

            Brush brush = _foreground ?? Theme.Ink;
            Geometry geometry = GetGeometry(_kind);
            bool filled = _kind == IconKind.Sparkle || _kind == IconKind.Heart || _kind == IconKind.Moon;
            Pen pen = null;
            double thickness = filled ? 0.8 : _strokeThickness;
            if (thickness > 0)
            {
                pen = new Pen(brush, thickness);
                pen.LineJoin = PenLineJoin.Round;
                pen.StartLineCap = PenLineCap.Round;
                pen.EndLineCap = PenLineCap.Round;
                pen.Freeze();
            }

            dc.DrawGeometry(filled ? brush : null, pen, geometry);

            if (_kind == IconKind.Cookie)
            {
                dc.DrawEllipse(brush, null, new Point(8.6, 9.2), 1.25, 1.25);
                dc.DrawEllipse(brush, null, new Point(14.5, 8.6), 1.15, 1.15);
                dc.DrawEllipse(brush, null, new Point(10.2, 14.6), 1.35, 1.35);
                dc.DrawEllipse(brush, null, new Point(15.1, 14.0), 1.15, 1.15);
            }

            dc.Pop();
            dc.Pop();
        }

        private static Geometry GetGeometry(IconKind kind)
        {
            lock (Gate)
            {
                Geometry geometry;
                if (Cache.TryGetValue(kind, out geometry))
                {
                    return geometry;
                }
                geometry = Geometry.Parse(PathData(kind));
                if (geometry.CanFreeze)
                {
                    geometry.Freeze();
                }
                Cache[kind] = geometry;
                return geometry;
            }
        }

        private static string PathData(IconKind kind)
        {
            switch (kind)
            {
                case IconKind.Home:
                    return "M 3.5,11 L 12,3.8 L 20.5,11 M 6,9.6 L 6,19.5 L 18,19.5 L 18,9.6 M 9.8,19.5 L 9.8,14.2 L 14.2,14.2 L 14.2,19.5";
                case IconKind.Sparkle:
                    return "M 10,3.5 L 11.9,8.3 L 16.7,10.2 L 11.9,12.1 L 10,16.9 L 8.1,12.1 L 3.3,10.2 L 8.1,8.3 Z M 17.8,3.0 L 18.7,5.3 L 21,6.2 L 18.7,7.1 L 17.8,9.4 L 16.9,7.1 L 14.6,6.2 L 16.9,5.3 Z";
                case IconKind.Heart:
                    return "M 12,20.2 C 10.5,19 3.8,14.6 3.8,9.3 C 3.8,6.4 6,4.4 8.7,4.4 C 10.4,4.4 11.4,5.3 12,6.4 C 12.6,5.3 13.6,4.4 15.3,4.4 C 18,4.4 20.2,6.4 20.2,9.3 C 20.2,14.6 13.5,19 12,20.2 Z";
                case IconKind.Cookie:
                    return "M 12,3.6 A 8.4,8.4 0 1 1 11.99,3.6 Z";
                case IconKind.Ball:
                    return "M 12,3.6 A 8.4,8.4 0 1 1 11.99,3.6 Z M 4.2,9.4 C 8.2,11.2 13.2,11.2 18.8,8.0 M 7.4,19.4 C 8.2,15.0 11.0,10.2 15.2,5.0";
                case IconKind.Moon:
                    return "M 19.5,14.8 C 17.2,16.2 14.4,16.2 12,15 C 8.4,13.1 6.9,9.1 8.1,5.5 C 4.3,6.6 2.1,10.8 3.4,15 C 4.8,19.5 9.7,22.1 14.2,20.7 C 16.7,19.9 18.6,17.8 19.5,14.8 Z";
                case IconKind.Sun:
                    return "M 12,8.2 A 3.8,3.8 0 1 1 11.99,8.2 Z M 12,2.5 L 12,5 M 12,19 L 12,21.5 M 2.5,12 L 5,12 M 19,12 L 21.5,12 M 5.3,5.3 L 7.1,7.1 M 16.9,16.9 L 18.7,18.7 M 18.7,5.3 L 16.9,7.1 M 7.1,16.9 L 5.3,18.7";
                case IconKind.Minimize:
                    return "M 5.5,12 L 18.5,12";
                case IconKind.Close:
                    return "M 6,6 L 18,18 M 18,6 L 6,18";
                case IconKind.Folder:
                    return "M 3.5,7.4 C 3.5,6.3 4.4,5.4 5.5,5.4 L 9.2,5.4 L 11.3,7.6 L 18.5,7.6 C 19.6,7.6 20.5,8.5 20.5,9.6 L 20.5,17 C 20.5,18.1 19.6,19 18.5,19 L 5.5,19 C 4.4,19 3.5,18.1 3.5,17 Z";
                case IconKind.Refresh:
                    return "M 19.2,8.2 C 17.8,5.6 15.0,3.9 11.9,3.9 C 7.1,3.9 3.2,7.7 3.2,12.2 C 3.2,16.7 7.1,20.5 11.9,20.5 C 15.6,20.5 18.9,18.3 20.1,15 M 19.4,4.2 L 19.2,8.4 L 15.0,8.2";
                case IconKind.ArrowRight:
                    return "M 4.5,12 L 19.5,12 M 13.5,6 L 19.5,12 L 13.5,18";
                case IconKind.ChevronDown:
                    return "M 6,9 L 12,15 L 18,9";
                case IconKind.Check:
                    return "M 5,12.5 L 10,17.5 L 19,7.5";
                case IconKind.Exit:
                    return "M 10,4 L 5,4 L 5,20 L 10,20 M 10,12 L 20,12 M 16,8 L 20,12 L 16,16";
                default:
                    return "M 4,12 L 20,12";
            }
        }
    }
}
