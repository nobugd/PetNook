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

    public sealed class SavedPetPlacement
    {
        public double Left { get; set; }
        public double Top { get; set; }
        public string DockEdge { get; set; }
    }

    public static class PetShiftSchedule
    {
        public const int StepMinutes = 30;
        public const int LatestStart = 1440 - StepMinutes;

        public static string FormatTime(int minutes)
        {
            return (minutes / 60).ToString("00") + ":" + (minutes % 60).ToString("00");
        }

        public static string GetShiftSummary(AppSettings settings)
        {
            return "早 " + FormatTime(settings.MorningShiftStartMinutes) + " " + settings.GetPetName(PetPack.CapybaraId, "豚豚")
                + " · 午 " + FormatTime(settings.NoonShiftStartMinutes) + " " + settings.GetPetName(PetPack.SquidwardId, "章鱼哥")
                + " · 下午 " + FormatTime(settings.AfternoonShiftStartMinutes) + " " + settings.GetPetName(PetPack.ButterBearId, "布丁");
        }

        public static string GetScheduledPackId(DateTime localNow, AppSettings settings = null)
        {
            if (settings == null) settings = new AppSettings();
            int minute = localNow.Hour * 60 + localNow.Minute;
            if (minute < settings.MorningShiftStartMinutes || minute >= settings.AfternoonShiftStartMinutes)
                return PetPack.ButterBearId;
            return minute < settings.NoonShiftStartMinutes ? PetPack.CapybaraId : PetPack.SquidwardId;
        }

        // 以本班结束时间标记手动选择，跨午夜仍保留，休眠跨过整天也不会误认成同一班。
        internal static DateTime ShiftEnd(DateTime now, AppSettings settings)
        {
            int minute = now.Hour * 60 + now.Minute;
            if (minute < settings.MorningShiftStartMinutes) return now.Date.AddMinutes(settings.MorningShiftStartMinutes);
            if (minute < settings.NoonShiftStartMinutes) return now.Date.AddMinutes(settings.NoonShiftStartMinutes);
            if (minute < settings.AfternoonShiftStartMinutes) return now.Date.AddMinutes(settings.AfternoonShiftStartMinutes);
            return now.Date.AddDays(1).AddMinutes(settings.MorningShiftStartMinutes);
        }

        public static string GetShiftLabel(DateTime localNow, AppSettings settings = null)
        {
            switch (GetScheduledPackId(localNow, settings))
            {
                case PetPack.CapybaraId: return "早班 · 豚豚发呆";
                case PetPack.SquidwardId: return "午班 · 章鱼哥打工";
                default: return "下午班 · 布丁陪伴";
            }
        }

        public static string GetNextShiftPackId(string currentPackId)
        {
            if (currentPackId == PetPack.CapybaraId) return PetPack.SquidwardId;
            if (currentPackId == PetPack.SquidwardId) return PetPack.ButterBearId;
            return PetPack.CapybaraId;
        }
    }

    public sealed class AppSettings
    {
        public string PetName { get; set; }
        public bool ShiftScheduleEnabled { get; set; }
        public int MorningShiftStartMinutes { get; set; }
        public int NoonShiftStartMinutes { get; set; }
        public int AfternoonShiftStartMinutes { get; set; }
        public bool SuperPartyMode { get; set; }
        public bool PartyMode { get; set; }
        public Dictionary<string, string> PetNames { get; set; }
        public Dictionary<string, SavedPetPlacement> PetPlacements { get; set; }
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
            // 旧配置缺少班次字段时沿用原来的值班时间。
            MorningShiftStartMinutes = 360;
            NoonShiftStartMinutes = 690;
            AfternoonShiftStartMinutes = 870;
            PetNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            PetPlacements = new Dictionary<string, SavedPetPlacement>(StringComparer.OrdinalIgnoreCase);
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

        internal void NormalizeShiftTimes()
        {
            // 按早、午、晚依次修复，为后续每班预留半小时，先限制上界再相加以防溢出。
            const int gap = PetShiftSchedule.StepMinutes;
            const int last = PetShiftSchedule.LatestStart;
            MorningShiftStartMinutes = Math.Max(0, Math.Min(last - 2 * gap, MorningShiftStartMinutes));
            NoonShiftStartMinutes = Math.Max(MorningShiftStartMinutes + gap, Math.Min(last - gap, NoonShiftStartMinutes));
            AfternoonShiftStartMinutes = Math.Max(NoonShiftStartMinutes + gap, Math.Min(last, AfternoonShiftStartMinutes));
        }

        public void Normalize()
        {
            if (SuperPartyMode) PartyMode = false;
            NormalizeShiftTimes();
            PetName = SanitizeName(PetName);
            if (double.IsNaN(PetScale) || double.IsInfinity(PetScale) || PetScale < 0.8 || PetScale > 1.3)
            {
                PetScale = 1.0;
            }
            // 已下架的形象不再参与旧版单宠昵称和位置的回填。
            if (string.Equals(AssetPackId, PetPack.LegacyId, StringComparison.OrdinalIgnoreCase))
            {
                PetName = "布丁";
                PetLeft = PetTop = null;
                AssetPackId = PetPack.ButterBearId;
            }
            if (string.IsNullOrWhiteSpace(AssetPackId))
            {
                AssetPackId = PetPack.ButterBearId;
            }
            RenderStyle = NormalizeRenderStyle(RenderStyle);
            DockEdge = NormalizeDockEdge(DockEdge);

            // JSON 反序列化会丢失比较器，逐条合并，兼容仅大小写不同的历史键。
            var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (PetNames != null)
                foreach (var entry in PetNames)
                    if (!string.IsNullOrWhiteSpace(entry.Value)) names[entry.Key] = SanitizeName(entry.Value);
            names.Remove(PetPack.LegacyId);
            PetNames = names;
            SetPetName(AssetPackId, GetPetName(AssetPackId, PetName));

            var positions = new Dictionary<string, SavedPetPlacement>(StringComparer.OrdinalIgnoreCase);
            if (PetPlacements != null)
                foreach (var entry in PetPlacements)
                {
                    var pos = entry.Value;
                    if (pos == null || double.IsInfinity(pos.Left) || double.IsNaN(pos.Left)
                        || double.IsInfinity(pos.Top) || double.IsNaN(pos.Top)) continue;
                    pos.DockEdge = NormalizeDockEdge(pos.DockEdge);
                    positions[entry.Key] = pos;
                }
            positions.Remove(PetPack.LegacyId);
            PetPlacements = positions;
            if (!positions.ContainsKey(AssetPackId) && PetLeft.HasValue && PetTop.HasValue)
                positions[AssetPackId] = new SavedPetPlacement { Left = PetLeft.Value, Top = PetTop.Value, DockEdge = DockEdge };
            SyncLegacyPosition();
        }

        public string GetPetName(string packId, string defaultName)
        {
            string name;
            return PetNames.TryGetValue(packId, out name) ? name : SanitizeName(defaultName);
        }

        public void SetPetName(string packId, string rawName)
        {
            string name = SanitizeName(rawName);
            PetNames[packId] = name;
            if (string.Equals(packId, AssetPackId, StringComparison.OrdinalIgnoreCase)) PetName = name;
        }

        internal void SyncLegacyPosition()
        {
            SavedPetPlacement pos;
            PetPlacements.TryGetValue(AssetPackId, out pos);
            PetLeft = pos == null ? (double?)null : pos.Left;
            PetTop = pos == null ? (double?)null : pos.Top;
            DockEdge = pos == null ? null : pos.DockEdge;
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
        internal const string LegacyId = "builtin";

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
                || string.Equals(id, LegacyId, StringComparison.OrdinalIgnoreCase);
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
