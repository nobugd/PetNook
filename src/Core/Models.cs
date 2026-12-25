using System;
using System.Collections.Generic;
using System.Windows.Media.Imaging;

namespace PetNook.Core
{
    public enum PetAction
    {
        Idle,
        LongIdle,
        Pet,
        Eat,
        Play,
        Sleep,
        Drag,
        Walk
    }

    public enum PetCharacterKind
    {
        ButterBear,
        Squidward,
        Capybara,
        BuiltinTuanzi,
        ExternalPack
    }

    public enum DockSide
    {
        None,
        Left,
        Right,
        Top,
        Bottom
    }

    public enum DockMode
    {
        None,
        Hidden,
        Peeking,
        Grabbing,
        Exposed
    }

    public static class PetActionInfo
    {
        public static string Key(PetAction action)
        {
            switch (action)
            {
                case PetAction.LongIdle: return "long_idle";
                case PetAction.Pet: return "pet";
                case PetAction.Eat: return "eat";
                case PetAction.Play: return "play";
                case PetAction.Sleep: return "sleep";
                case PetAction.Drag: return "drag";
                case PetAction.Walk: return "walk";
                default: return "idle";
            }
        }

        public static string DisplayName(PetAction action)
        {
            switch (action)
            {
                case PetAction.LongIdle: return "放空摸鱼中";
                case PetAction.Pet: return "开心互动中";
                case PetAction.Eat: return "大快朵颐";
                case PetAction.Play: return "玩得正嗨";
                case PetAction.Sleep: return "呼呼大睡";
                case PetAction.Drag: return "被拎起来啦";
                case PetAction.Walk: return "溜达散步";
                default: return "悠闲待机";
            }
        }
    }

    public sealed class AppSettings
    {
        public string PetName { get; set; }
        public double PetScale { get; set; }
        public bool AlwaysOnTop { get; set; }
        public bool WanderEnabled { get; set; }
        public bool LaunchAtStartup { get; set; }
        public string AssetPackId { get; set; }
        public string RenderStyle { get; set; }
        public double? PetLeft { get; set; }
        public double? PetTop { get; set; }
        public string DockEdge { get; set; }

        public AppSettings()
        {
            PetName = "布丁";
            PetScale = 1.0;
            AlwaysOnTop = true;
            WanderEnabled = true;
            LaunchAtStartup = false;
            AssetPackId = PetPack.ButterBearId;
            RenderStyle = "puppet";
            PetLeft = null;
            PetTop = null;
            DockEdge = null;
        }

        public void Normalize()
        {
            PetName = SanitizeName(PetName);
            if (double.IsNaN(PetScale) || double.IsInfinity(PetScale) || PetScale < 0.8 || PetScale > 1.3)
            {
                PetScale = 1.0;
            }
            if (string.IsNullOrWhiteSpace(AssetPackId))
            {
                AssetPackId = PetPack.ButterBearId;
            }
            RenderStyle = NormalizeRenderStyle(RenderStyle);
            DockEdge = NormalizeDockEdge(DockEdge);
        }

        public static string NormalizeRenderStyle(string style)
        {
            if (!string.IsNullOrWhiteSpace(style)
                && string.Equals(style.Trim(), "vector", StringComparison.OrdinalIgnoreCase))
            {
                return "vector";
            }
            return style != null && string.Equals(style.Trim(), "sprite", StringComparison.OrdinalIgnoreCase)
                ? "sprite" : "puppet";
        }

        public static string NormalizeDockEdge(string edge)
        {
            if (string.IsNullOrWhiteSpace(edge))
            {
                return null;
            }
            string normalized = edge.Trim().ToLowerInvariant();
            if (normalized == "left" || normalized == "right" || normalized == "top" || normalized == "bottom")
            {
                return normalized;
            }
            return null;
        }

        public static string SanitizeName(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return "布丁";
            }
            string trimmed = name.Trim();
            if (trimmed.Length > 8)
            {
                trimmed = trimmed.Substring(0, 8);
            }
            return trimmed;
        }
    }

    public sealed class PetStateData
    {
        public double Mood { get; set; }
        public double Fullness { get; set; }
        public double Energy { get; set; }
        public double Bond { get; set; }
        public long SavedAtUnix { get; set; }

        public PetStateData()
        {
            Mood = 84;
            Fullness = 78;
            Energy = 86;
            Bond = 14;
            SavedAtUnix = 0;
        }
    }

    public sealed class PetAnimation
    {
        public List<BitmapSource> Frames { get; private set; }
        public double FrameDurationMs { get; set; }
        public bool Loop { get; set; }
        public string Fallback { get; set; }

        public PetAnimation()
        {
            Frames = new List<BitmapSource>();
            FrameDurationMs = 160;
            Loop = true;
            Fallback = "idle";
        }
    }

    public sealed class PetPack
    {
        public const string ButterBearId = "butter-bear";
        public const string SquidwardId = "squidward";
        public const string CapybaraId = "capybara";
        public const string BuiltinTuanziId = "builtin";

        public string Id { get; set; }
        public string Name { get; set; }
        public string DefaultPetName { get; set; }
        public string Description { get; set; }
        public string DirectoryPath { get; set; }
        public bool IsBuiltin { get; set; }
        public PetCharacterKind CharacterKind { get; set; }
        public double DisplayScale { get; set; }
        public double OffsetX { get; set; }
        public double OffsetY { get; set; }
        public Dictionary<string, PetAnimation> Animations { get; private set; }

        public PetPack()
        {
            DisplayScale = 1.0;
            CharacterKind = PetCharacterKind.ExternalPack;
            DefaultPetName = "布丁";
            Animations = new Dictionary<string, PetAnimation>(StringComparer.OrdinalIgnoreCase);
        }

        public static bool IsReservedId(string id)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                return false;
            }
            return string.Equals(id, ButterBearId, StringComparison.OrdinalIgnoreCase)
                || string.Equals(id, SquidwardId, StringComparison.OrdinalIgnoreCase)
                || string.Equals(id, CapybaraId, StringComparison.OrdinalIgnoreCase)
                || string.Equals(id, BuiltinTuanziId, StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsDefaultCharacterName(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return true;
            }
            string trimmed = name.Trim();
            return trimmed == "布丁" || trimmed == "奶油熊" || trimmed == "章鱼哥" || trimmed == "豚豚" || trimmed == "卡皮巴拉" || trimmed == "团子";
        }

        public static PetPack CreateButterBear()
        {
            PetPack pack = new PetPack();
            pack.Id = ButterBearId;
            pack.Name = "奶油皇冠熊";
            pack.DefaultPetName = "布丁";
            pack.Description = "软萌皇冠小熊：靠近会害羞戳手指，久呆融化成饼，爱吃围巾薯条。";
            pack.IsBuiltin = true;
            pack.CharacterKind = PetCharacterKind.ButterBear;
            pack.DisplayScale = 1.0;
            return pack;
        }

        public static PetPack CreateSquidward()
        {
            PetPack pack = new PetPack();
            pack.Id = SquidwardId;
            pack.Name = "打工章鱼哥";
            pack.DefaultPetName = "章鱼哥";
            pack.Description = "蟹堡王傲娇打工仔：嫌弃盯梢、见钱眼开狂笑，贴边会伸长触手抓鼠标。";
            pack.IsBuiltin = true;
            pack.CharacterKind = PetCharacterKind.Squidward;
            pack.DisplayScale = 1.0;
            return pack;
        }

        public static PetPack CreateCapybara()
        {
            PetPack pack = new PetPack();
            pack.Id = CapybaraId;
            pack.Name = "滑板卡皮巴拉";
            pack.DefaultPetName = "豚豚";
            pack.Description = "情绪稳定的滑板豚：瞪大眼睛盯鼠标、头顶橘子入定、随时来个滑板豚跳。";
            pack.IsBuiltin = true;
            pack.CharacterKind = PetCharacterKind.Capybara;
            pack.DisplayScale = 1.0;
            return pack;
        }

        public static PetPack CreateBuiltin()
        {
            PetPack pack = new PetPack();
            pack.Id = BuiltinTuanziId;
            pack.Name = "团子 · 经典款";
            pack.DefaultPetName = "团子";
            pack.Description = "暖呼呼的初代糯米团子，保留经典手绘陪伴感。";
            pack.IsBuiltin = true;
            pack.CharacterKind = PetCharacterKind.BuiltinTuanzi;
            pack.DisplayScale = 1.0;
            return pack;
        }

        public PetAnimation Resolve(PetAction action)
        {
            if (Animations.Count == 0)
            {
                return null;
            }

            PetAnimation anim;
            string key = PetActionInfo.Key(action);
            if (Animations.TryGetValue(key, out anim) && anim.Frames.Count > 0)
            {
                return anim;
            }

            if (action == PetAction.LongIdle && Animations.TryGetValue("sleep", out anim) && anim.Frames.Count > 0)
            {
                return anim;
            }

            if (Animations.TryGetValue("idle", out anim) && anim.Frames.Count > 0)
            {
                return anim;
            }

            foreach (PetAnimation candidate in Animations.Values)
            {
                if (candidate.Frames.Count > 0)
                {
                    return candidate;
                }
            }
            return null;
        }

        public BitmapSource FrameAt(PetAction action, double elapsedSeconds, out bool hasAnimation)
        {
            PetAnimation anim = Resolve(action);
            if (anim == null)
            {
                hasAnimation = false;
                return null;
            }

            hasAnimation = true;
            double frameMs = anim.FrameDurationMs < 40 ? 40 : anim.FrameDurationMs;
            if (elapsedSeconds < 0)
            {
                elapsedSeconds = 0;
            }
            int index = (int)(elapsedSeconds * 1000.0 / frameMs);
            if (anim.Loop)
            {
                index = index % anim.Frames.Count;
            }
            else if (index >= anim.Frames.Count)
            {
                index = anim.Frames.Count - 1;
            }
            return anim.Frames[index];
        }
    }
}
