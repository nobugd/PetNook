using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PetNook.Core;

namespace PetNook.UI
{
    /// <summary>
    /// 高还原度透明精灵 + 连续阻尼弹簧/淡入淡出混合引擎：
    /// 结合原画风一致的 280x280 透明底关键姿态图、丝滑交叉淡化过渡、弹性呼吸/点击回弹、
    /// 实时光标朝向与贴边扑抓缩放，以及动态矢量特效粒子（爱心、飞钞票、音符、热气、速度线、Zzz）。
    /// </summary>
    public sealed class SpritePetRenderer : IPetCharacterRenderer
    {
        private static readonly object CacheGate = new object();
        private static readonly Dictionary<string, Dictionary<string, BitmapSource>> SpriteCache =
            new Dictionary<string, Dictionary<string, BitmapSource>>(StringComparer.OrdinalIgnoreCase);

        private static readonly Brush CashGreenBrush = Theme.B(0x7A, 0xD6, 0x7E);
        private static readonly Brush CashBandBrush = Theme.B(0xC9, 0x91, 0x52);
        private static readonly Pen CashInkPen = ArtHelper.MakePen(Theme.B(0x1E, 0x2F, 0x24), 1.8);
        private static readonly Brush NoteBrush = Theme.B(0x2F, 0x45, 0x4E);
        private static readonly Pen NotePen = ArtHelper.MakePen(NoteBrush, 2.6);
        private static readonly Pen SpeedLinePen = ArtHelper.MakePen(Theme.Alpha(Color.FromRgb(0x24, 0x1B, 0x15), 210), 3.4);

        private readonly string _packId;
        private readonly PetCharacterKind _kind;
        private readonly IPetCharacterRenderer _fallback;

        private string _activeKey;
        private string _previousKey;
        private double _crossfade;
        private double _crossfadeSpeed;

        public SpritePetRenderer(string packId, PetCharacterKind kind, IPetCharacterRenderer fallback)
        {
            _packId = packId;
            _kind = kind;
            _fallback = fallback;
            _activeKey = "idle";
            _previousKey = null;
            _crossfade = 1.0;
            _crossfadeSpeed = 7.5;
        }

        /// <summary>供小窝管理界面与图鉴卡片读取角色高清透明头像。</summary>
        public static BitmapSource LoadPortrait(string packId)
        {
            if (string.IsNullOrWhiteSpace(packId))
            {
                return null;
            }
            Dictionary<string, BitmapSource> map = GetSprites(packId);
            BitmapSource bmp;
            if (map != null && map.TryGetValue("idle", out bmp))
            {
                return bmp;
            }
            return null;
        }

        internal static Dictionary<string, BitmapSource> GetSprites(string packId)
        {
            lock (CacheGate)
            {
                Dictionary<string, BitmapSource> cached;
                if (SpriteCache.TryGetValue(packId, out cached))
                {
                    return cached;
                }

                Dictionary<string, BitmapSource> loaded = new Dictionary<string, BitmapSource>(StringComparer.OrdinalIgnoreCase);
                string dir = Path.Combine(DataPaths.PetsDirectory, packId);
                if (!Directory.Exists(dir))
                {
                    // 兼容开发态从项目根目录运行
                    string devDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..\\assets\\Pets\\" + packId);
                    if (Directory.Exists(devDir))
                    {
                        dir = Path.GetFullPath(devDir);
                    }
                }

                string[] keys = new string[] { "idle", "long_idle", "approach", "pet", "eat", "sleep", "walk", "edge_peek", "edge_grab" };
                if (Directory.Exists(dir))
                {
                    for (int i = 0; i < keys.Length; i++)
                    {
                        string filePath = Path.Combine(dir, keys[i] + ".png");
                        if (!File.Exists(filePath))
                        {
                            continue;
                        }
                        try
                        {
                            BitmapImage img = new BitmapImage();
                            img.BeginInit();
                            img.UriSource = new Uri(filePath, UriKind.Absolute);
                            img.CacheOption = BitmapCacheOption.OnLoad;
                            img.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                            img.EndInit();
                            if (img.CanFreeze)
                            {
                                img.Freeze();
                            }
                            loaded[keys[i]] = img;
                        }
                        catch
                        {
                        }
                    }
                }

                SpriteCache[packId] = loaded;
                return loaded;
            }
        }

        public void GetHitBounds(PetPose pose, out double left, out double top, out double right, out double bottom)
        {
            if (_kind == PetCharacterKind.Squidward)
            {
                left = -76.0;
                right = 76.0;
                top = -205.0;
                bottom = 8.0;
                return;
            }
            if (_kind == PetCharacterKind.Capybara)
            {
                left = -94.0;
                right = 94.0;
                top = -188.0;
                bottom = 8.0;
                return;
            }
            left = -88.0;
            right = 88.0;
            top = -184.0;
            bottom = 8.0;
        }

        public void Draw(DrawingContext dc, PetPose pose)
        {
            Dictionary<string, BitmapSource> sprites = GetSprites(_packId);
            if (sprites == null || sprites.Count == 0)
            {
                if (_fallback != null)
                {
                    _fallback.Draw(dc, pose);
                }
                return;
            }

            string targetKey = SelectPoseKey(pose);
            if (!string.Equals(targetKey, _activeKey, StringComparison.OrdinalIgnoreCase))
            {
                _previousKey = _activeKey;
                _activeKey = targetKey;
                _crossfade = 0.0;
                // 睡觉和长待机过渡更舒缓柔和，点击和抓鼠标响应更利落
                _crossfadeSpeed = (targetKey == "sleep" || targetKey == "long_idle") ? 4.2 : 9.2;
            }

            if (_crossfade < 1.0)
            {
                double dt = pose.Dt > 0 ? pose.Dt : 0.016;
                _crossfade += dt * _crossfadeSpeed;
                if (_crossfade >= 1.0)
                {
                    _crossfade = 1.0;
                    _previousKey = null;
                }
            }

            BitmapSource activeBmp = ResolveFrame(sprites, _activeKey);
            BitmapSource prevBmp = (!string.IsNullOrEmpty(_previousKey) && _crossfade < 0.99)
                ? ResolveFrame(sprites, _previousKey)
                : null;
            if (activeBmp == null)
            {
                return;
            }

            // 1. 柔和地面阴影（贴边时自动淡出）
            double shadowScale = _kind == PetCharacterKind.Capybara ? 1.16 : (_kind == PetCharacterKind.Squidward ? 0.88 : 1.02);
            ArtHelper.DrawGroundShadow(dc, pose.AirHeight, shadowScale, 1.0 - pose.EdgeBlend * 0.88);

            // 2. 连续物理位移、呼吸、弹跳、朝向与抓鼠标扑伸计算
            double t = pose.Time;
            double grab = pose.EdgeGrabBlend;
            double swipe = Math.Sin(pose.GrabSwipePhase);

            double drawX = pose.BodyX;
            double drawY = pose.BodyY;
            double tilt = pose.BodyTilt;
            double sx = pose.SquashX;
            double sy = pose.SquashY;

            // 点击 / 连击弹跳与卡皮巴拉 360° 豚跳特技
            if (pose.PetBlend > 0.01)
            {
                double e = pose.ActionElapsed;
                if (_kind == PetCharacterKind.Capybara)
                {
                    double arc = Math.Sin(Math.Min(1.0, e / 0.62) * Math.PI);
                    if (arc < 0) arc = 0;
                    drawY -= arc * (20.0 + pose.ComboEnergy * 16.0) * pose.PetBlend;
                    if (pose.ComboEnergy > 0.30 && e < 0.72)
                    {
                        tilt += (e / 0.72) * 360.0 * pose.ComboEnergy;
                    }
                }
                else if (_kind == PetCharacterKind.ButterBear)
                {
                    double wiggle = Math.Sin(e * 12.0) * (5.0 + pose.ComboEnergy * 4.0) * pose.PetBlend;
                    tilt += wiggle;
                }
                else if (_kind == PetCharacterKind.Squidward)
                {
                    double laughBounce = Math.Abs(Math.Sin(e * 11.0)) * 6.0 * pose.PetBlend;
                    drawY -= laughBounce;
                    tilt += Math.Sin(e * 11.0) * 3.5 * pose.PetBlend;
                }
            }

            // 睡觉柔和深呼吸起伏
            if (pose.SleepBlend > 0.05)
            {
                double snore = Math.Sin(t * 1.35);
                sy += snore * 0.024 * pose.SleepBlend;
                sx -= snore * 0.014 * pose.SleepBlend;
            }

            // 贴边抓鼠标动态扑伸 + 实时瞄准光标方向（窗口已在 PetView 中按四条边旋转好法向，局部空间统一朝上/朝前）
            bool flipHorizontal = false;
            if (pose.EdgeSide != DockSide.None && pose.EdgeMode == DockMode.Grabbing)
            {
                flipHorizontal = pose.GrabTargetX < -12.0;
            }
            else if (pose.EdgeSide != DockSide.None && (pose.EdgeMode == DockMode.Hidden || pose.EdgeMode == DockMode.Peeking))
            {
                flipHorizontal = false;
            }
            else if (pose.WalkBlend > 0.25)
            {
                flipHorizontal = pose.FacingSmooth < 0;
            }
            else if (pose.ApproachBlend > 0.25 && _kind == PetCharacterKind.Capybara)
            {
                flipHorizontal = pose.EyeLookX < -0.18;
            }

            double lungeX = 0.0;
            double lungeY = 0.0;
            double grabAngleDeg = 0.0;
            if (grab > 0.04)
            {
                double dx = pose.GrabTargetX;
                double dy = pose.GrabTargetY - (-105.0);
                double len = Math.Sqrt(dx * dx + dy * dy);
                if (len > 1.0)
                {
                    double nx = dx / len;
                    double ny = dy / len;
                    double lungeAmp = (8.0 + 13.0 * Math.Max(0.0, swipe)) * grab;
                    lungeX = nx * lungeAmp;
                    lungeY = ny * lungeAmp * 0.72;

                    // 依据实际鼠标相对高度微调身体探出角度（限制在自然舒适的 ±18°）
                    double aimAngle = Math.Atan2(ny, Math.Abs(nx) + 0.35) * 180.0 / Math.PI;
                    aimAngle = ArtHelper.Clamp(aimAngle, -18.0, 18.0);
                    tilt += (flipHorizontal ? -aimAngle : aimAngle) * grab * 0.75;
                    grabAngleDeg = Math.Atan2(ny, nx) * 180.0 / Math.PI;
                }
                sx += Math.Max(0.0, swipe) * 0.055 * grab;
                sy -= Math.Max(0.0, swipe) * 0.03 * grab;
            }

            // 速度线（卡皮巴拉滑板滑行或玩耍时在后方浮现）
            if (_kind == PetCharacterKind.Capybara && pose.EdgeBlend < 0.4)
            {
                double speedAlpha = Math.Max(pose.WalkBlend * 0.9, pose.PlayBlend * 0.75);
                if (speedAlpha > 0.05)
                {
                    DrawSpeedLines(dc, t, speedAlpha, flipHorizontal ? -1.0 : 1.0, drawY);
                }
            }

            // 3. 绘制平滑交叉淡化的透明精灵（标准尺寸对齐舞台脚底中心）
            double spriteSize = _kind == PetCharacterKind.Squidward ? 236.0 : (_kind == PetCharacterKind.Capybara ? 232.0 : 226.0);
            Rect destRect = new Rect(-spriteSize * 0.5, -spriteSize + 10.0, spriteSize, spriteSize);

            dc.PushTransform(new TranslateTransform(drawX + lungeX, drawY + lungeY));
            dc.PushTransform(new RotateTransform(tilt, 0, -90.0));
            dc.PushTransform(new ScaleTransform(sx, sy, 0, 0));

            if (flipHorizontal)
            {
                dc.PushTransform(new ScaleTransform(-1, 1));
            }

            double ease = SmoothStep(_crossfade);
            if (prevBmp != null && ease < 0.99)
            {
                dc.PushOpacity(1.0 - ease);
                dc.DrawImage(prevBmp, FrameBounds(_previousKey, destRect));
                dc.Pop();

                dc.PushOpacity(ease);
                dc.DrawImage(activeBmp, FrameBounds(_activeKey, destRect));
                dc.Pop();
            }
            else
            {
                dc.DrawImage(activeBmp, FrameBounds(_activeKey, destRect));
            }

            if (flipHorizontal)
            {
                dc.Pop();
            }

            dc.Pop(); // Scale
            dc.Pop(); // Rotate
            dc.Pop(); // Translate

            // 4. 动态氛围特效层（让精灵拥有活灵活现的交互生命力）
            DrawDynamicOverlays(dc, pose, flipHorizontal, grabAngleDeg, drawX + lungeX, drawY + lungeY);
        }

        private Rect FrameBounds(string key, Rect rect)
        {
            // 探头原画自带大片顶部透明区，按各自的爪尖基线对齐新的统一裁剪深度。
            if (key == "edge_peek")
                rect.Y -= _kind == PetCharacterKind.Squidward ? 62 : 87;
            return rect;
        }

        private string SelectPoseKey(PetPose pose)
        {
            if (pose.EdgeMode == DockMode.Grabbing || pose.EdgeGrabBlend > 0.35)
            {
                return "edge_grab";
            }
            if (pose.EdgeSide != DockSide.None && (pose.EdgeMode == DockMode.Hidden || pose.EdgeMode == DockMode.Peeking))
            {
                return "edge_peek";
            }
            if (pose.SleepBlend > 0.35 || pose.Action == PetAction.Sleep)
            {
                return "sleep";
            }
            if (pose.EatBlend > 0.35 || pose.Action == PetAction.Eat)
            {
                return "eat";
            }
            if (pose.PetBlend > 0.25 || pose.Action == PetAction.Pet)
            {
                return "pet";
            }
            if (pose.PlayBlend > 0.30 || pose.Action == PetAction.Play)
            {
                return "pet";
            }
            if (pose.DragBlend > 0.30 || pose.Action == PetAction.Drag)
            {
                return _kind == PetCharacterKind.ButterBear ? "pet" : "walk";
            }
            if (pose.WalkBlend > 0.30 || pose.Action == PetAction.Walk)
            {
                return "walk";
            }
            if (pose.ApproachBlend > 0.32)
            {
                return "approach";
            }
            if (pose.LongIdleBlend > 0.35 || pose.Action == PetAction.LongIdle)
            {
                return "long_idle";
            }
            return "idle";
        }

        private static BitmapSource ResolveFrame(Dictionary<string, BitmapSource> map, string key)
        {
            BitmapSource bmp;
            if (!string.IsNullOrEmpty(key) && map.TryGetValue(key, out bmp))
            {
                return bmp;
            }
            if (map.TryGetValue("idle", out bmp))
            {
                return bmp;
            }
            foreach (BitmapSource candidate in map.Values)
            {
                return candidate;
            }
            return null;
        }

        private void DrawDynamicOverlays(DrawingContext dc, PetPose pose, bool flipHorizontal, double grabAngleDeg, double ox, double oy)
        {
            double t = pose.Time;
            double e = pose.ActionElapsed;

            // 贴边抓鼠标爪风弧线（精准落在伸出爪子尖端）
            if (pose.EdgeGrabBlend > 0.12)
            {
                double dir = flipHorizontal ? -1.0 : 1.0;
                double tipX = ox + dir * (_kind == PetCharacterKind.Squidward ? 104.0 : 94.0);
                double tipY = oy + (_kind == PetCharacterKind.Squidward ? -104.0 : -86.0);
                ArtHelper.DrawGrabSwipeArcs(dc, tipX, tipY, flipHorizontal ? 180.0 : 0.0, pose.GrabSwipeIntensity, pose.GrabSwipePhase);
            }

            // 奶油皇冠熊专属特效：点击冒粉红爱心、吃薯条冒热气、玩耍冒小星星
            if (_kind == PetCharacterKind.ButterBear)
            {
                if (pose.PetBlend > 0.05)
                {
                    int hearts = pose.ComboEnergy > 0.25 ? 6 : 4;
                    ArtHelper.DrawFloatingHearts(dc, e, pose.PetBlend, hearts, -168.0 + oy * 0.4);
                }
                if (pose.EatBlend > 0.05)
                {
                    ArtHelper.DrawSteamWisps(dc, t, pose.EatBlend, -46.0 + ox, -124.0 + oy);
                }
                if (pose.PlayBlend > 0.05)
                {
                    ArtHelper.DrawSparkleStars(dc, t, pose.PlayBlend, -118.0 + oy);
                }
            }
            // 章鱼哥专属特效：点击钞票满天飞、长待机吹竖笛冒音符
            else if (_kind == PetCharacterKind.Squidward)
            {
                if (pose.PetBlend > 0.05 || pose.PlayBlend > 0.05)
                {
                    double cashAlpha = Math.Max(pose.PetBlend, pose.PlayBlend);
                    DrawFlyingCashBills(dc, t, cashAlpha, pose.ComboEnergy > 0.25 ? 6 : 4, ox, oy);
                }
                if (pose.LongIdleBlend > 0.15)
                {
                    DrawMusicalNotes(dc, t, pose.LongIdleBlend, -52.0 + ox, -122.0 + oy);
                }
            }
            // 卡皮巴拉专属特效：连击/玩耍星星闪耀
            else if (_kind == PetCharacterKind.Capybara)
            {
                double starAlpha = Math.Max(pose.PlayBlend * 0.9, pose.ComboEnergy * pose.PetBlend);
                if (starAlpha > 0.05)
                {
                    ArtHelper.DrawSparkleStars(dc, t * 1.2, starAlpha, -120.0 + oy);
                }
            }

            // 三宠共用的柔和漂浮 Zzz
            if (pose.SleepBlend > 0.08)
            {
                double zx = _kind == PetCharacterKind.Squidward ? 48.0 : 44.0;
                double zy = _kind == PetCharacterKind.Capybara ? -128.0 : -118.0;
                ArtHelper.DrawZzz(dc, t, pose.SleepBlend, zx + ox * 0.4, zy + oy * 0.4);
            }
        }

        private static void DrawFlyingCashBills(DrawingContext dc, double t, double intensity, int count, double ox, double oy)
        {
            dc.PushOpacity(ArtHelper.Clamp(intensity, 0, 1));
            for (int i = 0; i < count; i++)
            {
                double p = ((t * 0.72 + i * (1.0 / count)) % 1.0);
                double alpha = p < 0.15 ? (p / 0.15) : (p > 0.7 ? (1.0 - p) / 0.3 : 1.0);
                if (alpha <= 0.03) continue;

                double spread = ((double)i / Math.Max(1, count - 1) - 0.5) * 145.0;
                double x = ox + spread + Math.Sin(p * 6.0 + i * 1.7) * 16.0;
                double y = oy - 135.0 - p * 78.0;
                double rot = Math.Sin(p * 7.0 + i * 2.1) * 32.0;

                dc.PushOpacity(alpha);
                dc.PushTransform(new TranslateTransform(x, y));
                dc.PushTransform(new RotateTransform(rot));
                dc.DrawRoundedRectangle(CashGreenBrush, CashInkPen, new Rect(-13, -7, 26, 14), 2.5, 2.5);
                dc.DrawRectangle(CashBandBrush, null, new Rect(-3, -6.5, 6, 13));
                dc.Pop();
                dc.Pop();
                dc.Pop();
            }
            dc.Pop();
        }

        internal static void DrawMusicalNotes(DrawingContext dc, double t, double intensity, double originX, double originY)
        {
            dc.PushOpacity(ArtHelper.Clamp(intensity, 0, 1));
            for (int i = 0; i < 3; i++)
            {
                double p = ((t * 0.48 + i * 0.33) % 1.0);
                double alpha = Math.Sin(p * Math.PI);
                if (alpha <= 0.04) continue;

                double x = originX - p * 34.0 + Math.Sin(p * 5.0 + i) * 7.0;
                double y = originY - p * 64.0;
                double sc = 0.7 + 0.35 * p;

                dc.PushOpacity(alpha);
                dc.PushTransform(new TranslateTransform(x, y));
                dc.PushTransform(new ScaleTransform(sc, sc));
                dc.DrawEllipse(NoteBrush, null, new Point(0, 0), 4.8, 3.6);
                dc.DrawLine(NotePen, new Point(4, 0), new Point(4, -15));
                dc.DrawLine(NotePen, new Point(4, -15), new Point(12, -12));
                dc.Pop();
                dc.Pop();
                dc.Pop();
            }
            dc.Pop();
        }

        private static void DrawSpeedLines(DrawingContext dc, double t, double alpha, double dir, double bodyY)
        {
            dc.PushOpacity(alpha);
            double back = -dir;
            for (int i = 0; i < 3; i++)
            {
                double shift = (t * 52.0 + i * 19.0) % 26.0;
                double x0 = back * (86.0 + i * 8.0 + shift);
                double len = 28.0 - i * 4.5;
                double y = bodyY - 26.0 - i * 18.0;
                dc.DrawLine(SpeedLinePen, new Point(x0, y), new Point(x0 + back * len, y));
            }
            dc.Pop();
        }

        private static double SmoothStep(double x)
        {
            if (x <= 0) return 0;
            if (x >= 1) return 1;
            return x * x * (3.0 - 2.0 * x);
        }
    }
}
