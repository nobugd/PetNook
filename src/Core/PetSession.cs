using System;
using System.Diagnostics;
using System.Windows.Threading;

namespace PetNook.Core
{
    public sealed class BubbleEventArgs : EventArgs
    {
        public string Text { get; private set; }
        public double Seconds { get; private set; }

        public BubbleEventArgs(string text, double seconds)
        {
            Text = text;
            Seconds = seconds;
        }
    }

    /// <summary>
    /// 桌宠的状态、个性对话、鼠标感知、长时间待机与贴边互动中枢。
    /// </summary>
    public sealed class PetSession
    {
        private const double LongIdleDelaySeconds = 22.0;

        private readonly PackStore _packs;
        private readonly PetSession _primary;
        private readonly string _fixedPackId;
        private readonly string _fixedRenderStyle;
        public const int MaxSuperPartyPets = 200;
        internal static readonly string[] Styles = { "puppet", "sprite", "vector" };
        public string ActiveRenderStyle { get { return _fixedRenderStyle ?? Settings.RenderStyle; } }
        internal bool HasFixedStyle { get { return _fixedRenderStyle != null; } }
        internal bool InParty { get { return Settings.PartyMode || Settings.SuperPartyMode; } }
        internal string PlacementKey { get { return PartyKey(ActivePackId, _fixedRenderStyle); } }

        internal string PartyKey(string packId, string style)
        {
            if (style == null) return packId;
            // 外部包 ID 允许冒号，优先保留其原有位置键，避免覆盖同名画风。
            string key = packId + ":" + style;
            while (string.Equals(Packs.Find(key).Id, key, StringComparison.OrdinalIgnoreCase)) key = ":" + key;
            return key;
        }
        internal bool BuildingParty;
        internal bool PauseGuestFrames { get { return IsGuest && _primary.BuildingParty; } }
        internal double PartyScaleLimit = double.MaxValue;
        internal double DisplayScale { get { return Math.Min(Settings.PetScale, PartyScaleLimit); } }
        internal bool ManyGuests { get { return IsGuest && (Settings.SuperPartyMode || Packs.Packs.Count > 6); } }
        public bool IsGuest { get { return _primary != null; } }
        public string ActivePackId { get { return _fixedPackId ?? Settings.AssetPackId; } }
        public string PetName
        {
            get
            {
                PetPack pack = CurrentPack;
                return Settings.GetPetName(ActivePackId, string.IsNullOrWhiteSpace(pack.DefaultPetName) ? pack.Name : pack.DefaultPetName);
            }
        }

        public SavedPetPlacement Placement
        {
            get
            {
                SavedPetPlacement pos;
                Settings.PetPlacements.TryGetValue(PlacementKey, out pos);
                return pos;
            }
        }
        private readonly PetStateData _state;
        private readonly Random _random;
        private readonly Stopwatch _clock;
        private DispatcherTimer _timer;
        private double _lastTickAt;
        private int _ticks;
        private int _lastMood;
        private int _lastFullness;
        private int _lastEnergy;
        private int _lastBond;

        private PetAction _action;
        private double _actionStartedAt;
        private double _actionDuration;

        // 连续点击互动反馈
        private int _clickCombo;
        private double _lastClickAt;
        private int _clickSeed;

        // 气泡节流（靠近/抓鼠标时避免刷屏）
        private double _lastApproachBubbleAt = -30.0;
        private double _lastEdgeGrabBubbleAt = -30.0;
        private double _lastEdgePeekBubbleAt = -30.0;
        private double _lastLongIdleBubbleAt = -60.0;

        public AppSettings Settings { get; private set; }
        public PackStore Packs { get { return _packs; } }

        public PetAction Action { get { return _action; } }
        public int Facing { get; private set; }
        public double ActionDuration { get { return _actionDuration; } }
        public double Now { get { return _clock.Elapsed.TotalSeconds; } }
        public double LastInteractionAt { get; private set; }

        // 实时光标与贴边状态（由桌面 PetWindow 每帧更新，供渲染层实现连续过渡与抓鼠标）
        public bool CursorTracked { get; private set; }
        public double CursorStageX { get; private set; }
        public double CursorStageY { get; private set; }
        public double CursorDistance { get; private set; }
        public bool CursorApproaching { get; private set; }
        public bool CursorHovering { get; private set; }

        public DockSide EdgeSide { get; private set; }
        public DockMode EdgeMode { get; private set; }
        public double EdgeGrabIntensity { get; private set; }

        public int ClickCombo { get { return _clickCombo; } }
        public double LastClickAt { get { return _lastClickAt; } }
        public int ClickSeed { get { return _clickSeed; } }

        public double ActionElapsed
        {
            get
            {
                double elapsed = Now - _actionStartedAt;
                return elapsed < 0 ? 0 : elapsed;
            }
        }

        public double Mood { get { return _state.Mood; } }
        public double Fullness { get { return _state.Fullness; } }
        public double Energy { get { return _state.Energy; } }
        public double Bond { get { return _state.Bond; } }
        public bool IsAsleep { get { return _action == PetAction.Sleep; } }
        public bool IsDocked { get { return EdgeSide != DockSide.None; } }
        public bool IsPuppetStyle { get { return ActiveRenderStyle == "puppet"; } }
        public string NextStyle { get { return IsPuppetStyle ? "sprite" : IsVectorStyle ? "puppet" : "vector"; } }
        public static string StyleName(string key)
        {
            return key == "puppet" ? "灵动版" : key == "vector" ? "简笔版" : "绘本版";
        }

        public bool IsVectorStyle { get { return string.Equals(ActiveRenderStyle, "vector", StringComparison.OrdinalIgnoreCase); } }

        public PetPack CurrentPack
        {
            get { return _packs.Find(ActivePackId); }
        }

        public PetCharacterKind CurrentKind
        {
            get
            {
                PetPack pack = CurrentPack;
                return pack != null ? pack.CharacterKind : PetCharacterKind.ButterBear;
            }
        }

        public int BondLevel
        {
            get
            {
                int level = 1 + (int)(_state.Bond / 10.0);
                return level > 10 ? 10 : level;
            }
        }

        public string BondTitle
        {
            get
            {
                if (_state.Bond < 10) return "初来乍到";
                if (_state.Bond < 25) return "点头之交";
                if (_state.Bond < 45) return "渐渐熟络";
                if (_state.Bond < 70) return "贴心伙伴";
                return "形影不离";
            }
        }

        public string StatusLine
        {
            get
            {
                if (EdgeSide != DockSide.None)
                {
                    if (EdgeMode == DockMode.Grabbing) return "正探头抓鼠标";
                    if (EdgeMode == DockMode.Peeking) return "偷偷探头观察";
                    if (EdgeMode == DockMode.Hidden) return "贴边藏猫猫中";
                }
                if (_action == PetAction.LongIdle)
                {
                    switch (CurrentKind)
                    {
                        case PetCharacterKind.ButterBear: return "已经融化成熊饼";
                        case PetCharacterKind.Squidward: return "带薪放空摸鱼中";
                        case PetCharacterKind.Capybara: return "头顶橘子佛系入定";
                        default: return "静静发呆中";
                    }
                }
                if (_action != PetAction.Idle)
                {
                    return PetActionInfo.DisplayName(_action);
                }
                if (CursorApproaching)
                {
                    switch (CurrentKind)
                    {
                        case PetCharacterKind.ButterBear: return "害羞地戳着手指";
                        case PetCharacterKind.Squidward: return "警惕地盯着鼠标";
                        case PetCharacterKind.Capybara: return "淡定凝视着鼠标";
                        default: return "正看着鼠标";
                    }
                }
                if (_state.Fullness < 25) return "肚子咕咕叫";
                if (_state.Energy < 20) return "眼皮在打架";
                if (_state.Mood < 30) return "想要你陪一会儿";
                return "悠闲待机";
            }
        }

        public event EventHandler Changed;
        public event EventHandler PacksChanged;
        public event EventHandler PartyModeChanged;
        public event Action<string, string, string> ShiftHandoverRequested;
        internal bool HandoverRunning { get; set; }
        private DateTime? _manualShiftEnd;

        internal event Action<string> PackChanging;
        internal event Action PackChanged;
        public event EventHandler<BubbleEventArgs> Bubble;

        public PetSession(PackStore packs, AppSettings settings, PetStateData state, bool applyOfflineDecay)
            : this(packs, settings, state, applyOfflineDecay, null, null) { }

        public PetSession(PetSession primary, string fixedPackId, string fixedRenderStyle = null)
            : this(primary.Packs, primary.Settings, null, false, primary, fixedPackId)
        {
            if (fixedRenderStyle != null) _fixedRenderStyle = AppSettings.NormalizeRenderStyle(fixedRenderStyle);
        }

        private PetSession(PackStore packs, AppSettings settings, PetStateData state, bool applyOfflineDecay,
            PetSession primary, string fixedPackId)
        {
            _primary = primary;
            _fixedPackId = fixedPackId;
            _packs = packs;
            Settings = settings ?? new AppSettings();
            if (!IsGuest)
            {
                if (string.IsNullOrWhiteSpace(Settings.PetName)) Settings.PetName = packs.Find(Settings.AssetPackId).DefaultPetName;
                Settings.Normalize();
            }
            _state = state ?? new PetStateData();
            _random = new Random();
            // 客宠沿用主宠时间轴，交接渲染器时呼吸、眨眼等周期动作不会重置。
            _clock = IsGuest ? primary._clock : Stopwatch.StartNew();
            _action = PetAction.Idle;
            Facing = 1;
            CursorDistance = 9999.0;

            NormalizeState();
            if (applyOfflineDecay)
            {
                ApplyOfflineDecay();
            }

            if (!IsGuest) ActivatePack(_packs.Find(Settings.AssetPackId));

            _lastTickAt = Now;
            SnapshotNotifiedValues();
            LastInteractionAt = Now;
        }

        public static PetSession CreateDefault()
        {
            PackStore packs = new PackStore();
            packs.Rescan();
            AppSettings settings = DataStore.LoadSettings();
            PetStateData state = DataStore.LoadState();
            return new PetSession(packs, settings, state, true);
        }

        public void StartClock()
        {
            if (_timer != null)
            {
                return;
            }
            _ticks = 0;
            _lastTickAt = Now;
            _timer = new DispatcherTimer(DispatcherPriority.Background);
            _timer.Interval = TimeSpan.FromSeconds(1);
            _timer.Tick += OnTick;
            _timer.Start();
        }

        public void StopClock()
        {
            if (_timer != null)
            {
                _timer.Stop();
                _timer.Tick -= OnTick;
                _timer = null;
            }
        }

        private void OnTick(object sender, EventArgs e)
        {
            double now = Now;
            double dt = now - _lastTickAt;
            _lastTickAt = now;
            if (dt < 0) dt = 0;
            if (dt > 5) dt = 5;

            CheckShift(DateTime.Now);
            bool shouldNotify = false;

            if ((_action == PetAction.Pet || _action == PetAction.Eat || _action == PetAction.Play)
                && now - _actionStartedAt >= _actionDuration)
            {
                _action = PetAction.Idle;
                _actionDuration = 0;
                shouldNotify = true;
            }
            else if (_action == PetAction.Sleep)
            {
                _state.Energy = Clamp(_state.Energy + 0.9 * dt, 0, 100);
                _state.Mood = Clamp(_state.Mood + 0.08 * dt, 0, 100);
                shouldNotify = true;
            }
            else if (_action != PetAction.Drag)
            {
                double hours = dt / 3600.0;
                _state.Fullness = Clamp(_state.Fullness - 2.4 * hours, 5, 100);
                _state.Energy = Clamp(_state.Energy - 1.4 * hours, 5, 100);
                double moodDrop = 0.8 * hours;
                if (_state.Fullness < 20) moodDrop += 1.2 * hours;
                _state.Mood = Clamp(_state.Mood - moodDrop, 5, 100);

                // 正常桌面长时间无互动：丝滑转入长时间待机（融化/摸鱼/头顶橘子）
                if (_action == PetAction.Idle
                    && EdgeSide == DockSide.None
                    && !CursorApproaching
                    && now - LastInteractionAt >= LongIdleDelaySeconds)
                {
                    StartAction(PetAction.LongIdle, 0);
                    shouldNotify = true;
                    if (now - _lastLongIdleBubbleAt > 45.0)
                    {
                        _lastLongIdleBubbleAt = now;
                        Say(PickLongIdleLine(), 3.0);
                    }
                }
            }

            if (now - _lastClickAt > 2.2)
            {
                _clickCombo = 0;
            }

            if (!shouldNotify && NotifiedValuesChanged())
            {
                shouldNotify = true;
            }
            if (shouldNotify)
            {
                SnapshotNotifiedValues();
                RaiseChanged();
            }

            _ticks++;
            if (!IsGuest && _ticks % 30 == 0)
            {
                SaveAll();
            }
        }

        private void SnapshotNotifiedValues()
        {
            _lastMood = (int)Math.Round(_state.Mood);
            _lastFullness = (int)Math.Round(_state.Fullness);
            _lastEnergy = (int)Math.Round(_state.Energy);
            _lastBond = (int)Math.Round(_state.Bond);
        }

        private bool NotifiedValuesChanged()
        {
            return _lastMood != (int)Math.Round(_state.Mood)
                || _lastFullness != (int)Math.Round(_state.Fullness)
                || _lastEnergy != (int)Math.Round(_state.Energy)
                || _lastBond != (int)Math.Round(_state.Bond);
        }

        // ------------------------------------------------------------------
        // 实时光标与贴边状态同步（由 PetWindow 驱动，轻量零分配）
        // ------------------------------------------------------------------

        public void UpdateCursorContext(bool tracked, double stageX, double stageY, double distance, bool approaching, bool hovering)
        {
            bool wasApproaching = CursorApproaching;
            CursorTracked = tracked;
            CursorStageX = stageX;
            CursorStageY = stageY;
            CursorDistance = distance;
            CursorApproaching = approaching;
            CursorHovering = hovering;

            double now = Now;
            if (approaching && EdgeSide == DockSide.None)
            {
                // 鼠标靠近时把角色从长时间待机温柔唤醒回正常状态
                if (_action == PetAction.LongIdle)
                {
                    _action = PetAction.Idle;
                    _actionDuration = 0;
                    LastInteractionAt = now;
                    RaiseChanged();
                }

                // 初次靠近时的趣味小气泡（带节流）
                if (!wasApproaching && _action == PetAction.Idle && now - _lastApproachBubbleAt > 14.0)
                {
                    _lastApproachBubbleAt = now;
                    if (_random.NextDouble() < 0.72)
                    {
                        Say(PickApproachLine(), 2.3);
                    }
                }
            }
        }

        public void UpdateEdgeContext(DockSide side, DockMode mode, double grabIntensity)
        {
            DockMode prevMode = EdgeMode;
            DockSide prevSide = EdgeSide;
            EdgeSide = side;
            EdgeMode = mode;
            EdgeGrabIntensity = Clamp(grabIntensity, 0, 1);

            if (side != DockSide.None && _action == PetAction.LongIdle)
            {
                _action = PetAction.Idle;
                _actionDuration = 0;
            }

            double now = Now;
            if (mode == DockMode.Grabbing && prevMode != DockMode.Grabbing && now - _lastEdgeGrabBubbleAt > 7.5)
            {
                _lastEdgeGrabBubbleAt = now;
                Say(PickEdgeGrabLine(), 2.2);
            }
            else if (mode == DockMode.Peeking && prevMode == DockMode.Hidden && now - _lastEdgePeekBubbleAt > 16.0)
            {
                _lastEdgePeekBubbleAt = now;
                if (_random.NextDouble() < 0.55)
                {
                    Say(PickEdgePeekLine(), 2.1);
                }
            }

            if (prevSide != side || prevMode != mode)
            {
                RaiseChanged();
            }
        }

        // ------------------------------------------------------------------
        // 用户互动
        // ------------------------------------------------------------------

        public void Trigger(PetAction requested)
        {
            if (requested == PetAction.Sleep)
            {
                if (_action == PetAction.Sleep)
                {
                    WakeUp(true);
                }
                else
                {
                    StartSleep();
                }
                return;
            }

            if (_action == PetAction.Sleep || _action == PetAction.LongIdle)
            {
                _action = PetAction.Idle;
            }

            double now = Now;
            LastInteractionAt = now;

            switch (requested)
            {
                case PetAction.Pet:
                    if (now - _lastClickAt <= 1.65)
                    {
                        _clickCombo = Math.Min(_clickCombo + 1, 5);
                    }
                    else
                    {
                        _clickCombo = 1;
                    }
                    _lastClickAt = now;
                    _clickSeed++;

                    _state.Mood = Clamp(_state.Mood + 6, 0, 100);
                    _state.Bond = Clamp(_state.Bond + 2, 0, 100);
                    StartAction(PetAction.Pet, _clickCombo >= 3 ? 2.4 : 1.9);
                    Say(_clickCombo >= 3 ? PickComboClickLine() : PickClickLine(), IsPuppetStyle ? ActionDuration : 2.6);
                    break;

                case PetAction.Eat:
                    if (_state.Fullness >= 96.5)
                    {
                        Say(PickFullLine(), 2.5);
                        return;
                    }
                    _state.Fullness = Clamp(_state.Fullness + 26, 0, 100);
                    _state.Mood = Clamp(_state.Mood + 5, 0, 100);
                    _state.Bond = Clamp(_state.Bond + 1, 0, 100);
                    StartAction(PetAction.Eat, 3.3);
                    Say(PickEatLine(), 2.8);
                    break;

                case PetAction.Play:
                    if (_state.Energy < 12)
                    {
                        Say(PickTiredLine(), 2.8);
                        return;
                    }
                    _state.Mood = Clamp(_state.Mood + 16, 0, 100);
                    _state.Energy = Clamp(_state.Energy - 10, 0, 100);
                    _state.Fullness = Clamp(_state.Fullness - 4, 0, 100);
                    _state.Bond = Clamp(_state.Bond + 3, 0, 100);
                    StartAction(PetAction.Play, 3.4);
                    Say(PickPlayLine(), 2.8);
                    break;

                case PetAction.LongIdle:
                    StartAction(PetAction.LongIdle, 0);
                    Say(PickLongIdleLine(), 2.8);
                    break;

                default:
                    if (_action == PetAction.Walk || _action == PetAction.Drag)
                    {
                        _action = PetAction.Idle;
                        _actionDuration = 0;
                    }
                    break;
            }

            SnapshotNotifiedValues();
            RaiseChanged();
        }

        private void StartSleep()
        {
            LastInteractionAt = Now;
            StartAction(PetAction.Sleep, 0);
            Say(PickSleepLine(), 3.0);
            RaiseChanged();
        }

        private void WakeUp(bool announce)
        {
            LastInteractionAt = Now;
            _action = PetAction.Idle;
            _actionDuration = 0;
            if (announce)
            {
                Say(PickWakeLine(), 2.6);
            }
            RaiseChanged();
        }

        public void BeginDrag()
        {
            if (_action == PetAction.Sleep || _action == PetAction.LongIdle)
            {
                _action = PetAction.Idle;
            }
            LastInteractionAt = Now;
            StartAction(PetAction.Drag, 0);
            Say(PickDragLine(), 2.0);
            RaiseChanged();
        }

        public void EndDrag()
        {
            if (_action != PetAction.Drag)
            {
                return;
            }
            _action = PetAction.Idle;
            _actionDuration = 0;
            LastInteractionAt = Now;
            Say(PickLandLine(), 2.0);
            RaiseChanged();
        }

        public bool CanStartWalk
        {
            get
            {
                return (_action == PetAction.Idle || _action == PetAction.LongIdle)
                    && EdgeSide == DockSide.None
                    && !CursorApproaching
                    && _state.Energy >= 15;
            }
        }

        public void StartWalk(int direction, double distance)
        {
            if (!CanStartWalk)
            {
                return;
            }
            Facing = direction < 0 ? -1 : 1;
            LastInteractionAt = Now;
            StartAction(PetAction.Walk, 0);
            if (_random.NextDouble() < 0.38)
            {
                Say(PickWalkLine(), 2.2);
            }
            RaiseChanged();
        }

        public void FinishWalk()
        {
            if (_action != PetAction.Walk)
            {
                return;
            }
            _action = PetAction.Idle;
            _actionDuration = 0;
            LastInteractionAt = Now;
            RaiseChanged();
        }

        private void StartAction(PetAction action, double duration)
        {
            _action = action;
            _actionStartedAt = Now;
            _actionDuration = duration;
        }

        private void Say(string text, double seconds)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return;
            }
            EventHandler<BubbleEventArgs> handler = Bubble;
            if (handler != null)
            {
                handler(this, new BubbleEventArgs(text, seconds));
            }
        }

        private string Pick(params string[] lines)
        {
            if (lines == null || lines.Length == 0)
            {
                return string.Empty;
            }
            return lines[_random.Next(lines.Length)];
        }

        public void Greet()
        {
            if (IsGuest)
            {
                Say(PetName + "来开派对啦！", 3.2);
                return;
            }
            switch (CurrentKind)
            {
                case PetCharacterKind.ButterBear:
                    Say("嗨！我是" + PetName + "，戴好皇冠来陪你啦~", 3.6);
                    break;
                case PetCharacterKind.Squidward:
                    Say("哼，我是" + PetName + "。别指望我免费加班。", 3.6);
                    break;
                case PetCharacterKind.Capybara:
                    Say("……我是" + PetName + "。情绪稳定，滑板待命。", 3.6);
                    break;
                default:
                    Say("嗨，我是" + PetName + "。今天也一起发呆吧。", 3.6);
                    break;
            }
        }

        // ------------------------------------------------------------------
        // 分角色个性台词库
        // ------------------------------------------------------------------

        private string PickApproachLine()
        {
            switch (CurrentKind)
            {
                case PetCharacterKind.ButterBear:
                    return Pick("诶…要摸我吗 👉👈", "鼠标靠好近呀，有点害羞…", "戳手指…在看我吗？");
                case PetCharacterKind.Squidward:
                    return Pick("干嘛？别拿鼠标指着我。", "离我远点，除非发奖金。", "……你最好有正事。");
                case PetCharacterKind.Capybara:
                    return Pick("（目不转睛盯鼠标）", "……你在晃什么？", "很淡定，但眼睛跟着走了。");
                default:
                    return Pick("呀，是鼠标来啦。", "在找我玩吗？");
            }
        }

        private string PickClickLine()
        {
            switch (CurrentKind)
            {
                case PetCharacterKind.ButterBear:
                    return Pick("嘿嘿好开心！踢踢小脚~", "最喜欢你啦，给你冒爱心！", "再戳一下下嘛~");
                case PetCharacterKind.Squidward:
                    return Pick("哈哈哈哈！有钱好说！", "看在钞票的面子上原谅你！", "别乱戳…诶这沓不错！");
                case PetCharacterKind.Capybara:
                    return Pick("帅气豚跳！稳稳落地。", "来个滑板 Ollie。", "嗯，情绪依然稳定。");
                default:
                    return Pick("嘿嘿，再摸一下下。", "呼噜呼噜，好舒服。");
            }
        }

        private string PickComboClickLine()
        {
            switch (CurrentKind)
            {
                case PetCharacterKind.ButterBear:
                    return Pick("哇啊啊爱心要溢出来啦！！", "转圈圈——开心到起飞！", "皇冠都要晃掉啦嘿嘿！");
                case PetCharacterKind.Squidward:
                    return Pick("停！别戳了！加钱才陪笑！", "哇哈哈哈哈发财啦！！", "离我远点！！…真香！");
                case PetCharacterKind.Capybara:
                    return Pick("360度滑板大乱！淡定收尾。", "连跳三下，头顶橘子没掉。", "专业滑手，毫无波澜。");
                default:
                    return Pick("超级开心！！再来再来！");
            }
        }

        private string PickLongIdleLine()
        {
            switch (CurrentKind)
            {
                case PetCharacterKind.ButterBear:
                    return Pick("太久没人理我…融化成熊饼了…", "摊平…像黄油一样化开…", "挂机中，变成一滩小熊。");
                case PetCharacterKind.Squidward:
                    return Pick("好无聊…什么时候下班啊。", "带薪发呆，顺便吹段竖笛。", "唉，艺术家的孤独。");
                case PetCharacterKind.Capybara:
                    return Pick("头顶橘子，进入禅定模式。", "……（与世无争）", "发呆也是很重要的修行。");
                default:
                    return Pick("发一会儿呆……");
            }
        }

        private string PickEatLine()
        {
            switch (CurrentKind)
            {
                case PetCharacterKind.ButterBear:
                    return Pick("围上围巾吃热乎乎的薯条！", "咔嚓咔嚓，刚出锅最香啦~", "分你一根薯条吗？");
                case PetCharacterKind.Squidward:
                    return Pick("勉强尝一口，其实还挺香。", "精致下午茶时间，别打扰。", "嗯…比蟹堡王的还行。");
                case PetCharacterKind.Capybara:
                    return Pick("嚼嚼嚼……好甜的橘子。", "淡定干饭，补充维C。", "慢慢嚼，不着急。");
                default:
                    return Pick("啊呜——是脆脆的小饼！", "咔嚓咔嚓，好香呀。");
            }
        }

        private string PickPlayLine()
        {
            switch (CurrentKind)
            {
                case PetCharacterKind.ButterBear:
                    return Pick("蹦蹦跳跳！接住小星星！", "耶——陪我玩最开心啦！");
                case PetCharacterKind.Squidward:
                    return Pick("听听我的竖笛独奏吧！", "钞票漫天飞，哈哈哈哈！");
                case PetCharacterKind.Capybara:
                    return Pick("滑板花式巡航开始。", "丝滑转弯，毫无压力。");
                default:
                    return Pick("接住啦！再来一次！");
            }
        }

        private string PickSleepLine()
        {
            switch (CurrentKind)
            {
                case PetCharacterKind.ButterBear:
                    return Pick("盖好小肚皮，呼呼大睡~", "晚安，梦里有好多薯条。");
                case PetCharacterKind.Squidward:
                    return Pick("终于能睡个好觉了，勿扰。", "请把帽子盖好，谢绝加班。");
                case PetCharacterKind.Capybara:
                    return Pick("趴在滑板上眯一会儿……", "橘子放头顶，安心入睡。");
                default:
                    return Pick("晚安，做个软乎乎的梦。");
            }
        }

        private string PickWakeLine()
        {
            switch (CurrentKind)
            {
                case PetCharacterKind.ButterBear:
                    return Pick("唔…皇冠扶正，醒来啦！", "睡饱饱，元气满满！");
                case PetCharacterKind.Squidward:
                    return Pick("才睡一会儿怎么又上班了…", "行吧行吧，醒了。");
                case PetCharacterKind.Capybara:
                    return Pick("睁眼，继续淡定。", "电充满了，随时发车。");
                default:
                    return Pick("睡饱啦，精神满满！");
            }
        }

        private string PickDragLine()
        {
            switch (CurrentKind)
            {
                case PetCharacterKind.ButterBear:
                    return Pick("哇呀！拎起小熊起飞咯~", "脚脚悬空啦，慢点慢点！");
                case PetCharacterKind.Squidward:
                    return Pick("喂！放我下来！弄皱我工服了！", "别拽我的帽子！！");
                case PetCharacterKind.Capybara:
                    return Pick("（连豚带滑板一起升空）", "……高空视野还可以。");
                default:
                    return Pick("哇，起飞咯——");
            }
        }

        private string PickLandLine()
        {
            switch (CurrentKind)
            {
                case PetCharacterKind.ButterBear:
                    return Pick("软软落地！站稳啦~", "这里视野好棒！");
                case PetCharacterKind.Squidward:
                    return Pick("总算脚踏实地了，哼。", "下次提前打招呼。");
                case PetCharacterKind.Capybara:
                    return Pick("四轮着地，稳如老狗。", "……新据点确认。");
                default:
                    return Pick("落地，稳稳的。");
            }
        }

        private string PickWalkLine()
        {
            switch (CurrentKind)
            {
                case PetCharacterKind.ButterBear:
                    return Pick("哒哒哒，散个小步~", "去那边巡逻一下！");
                case PetCharacterKind.Squidward:
                    return Pick("随便溜达两步，绝不加班。", "换个地方发呆。");
                case PetCharacterKind.Capybara:
                    return Pick("嗖——滑板巡航中。", "脚不沾地，滑过去。");
                default:
                    return Pick("去那边看看。");
            }
        }

        private string PickEdgePeekLine()
        {
            switch (CurrentKind)
            {
                case PetCharacterKind.ButterBear:
                    return Pick("偷偷冒个头看看你~", "暗中观察中…");
                case PetCharacterKind.Squidward:
                    return Pick("看看你有没有在摸鱼…", "下班了吗？没有？那我缩回去了。");
                case PetCharacterKind.Capybara:
                    return Pick("（悄悄探头凝视）", "……路过看一下。");
                default:
                    return Pick("悄悄探出头~");
            }
        }

        private string PickEdgeGrabLine()
        {
            switch (CurrentKind)
            {
                case PetCharacterKind.ButterBear:
                    return Pick("抓！抓住你的小鼠标啦~", "别跑呀，让我扒拉一下！", "嘿咻——抓到了吗？");
                case PetCharacterKind.Squidward:
                    return Pick("触手攻击！把鼠标交出来！", "别在我门口晃悠，拍你哦！", "拿来吧你！");
                case PetCharacterKind.Capybara:
                    return Pick("（淡定伸爪扒拉鼠标）", "碰一下你的指针。", "……抓住了，但很冷静。");
                default:
                    return Pick("抓到鼠标啦！");
            }
        }

        private string PickFullLine()
        {
            switch (CurrentKind)
            {
                case PetCharacterKind.ButterBear: return "吃不下啦，肚皮圆滚滚的~";
                case PetCharacterKind.Squidward: return "饱了，别塞了，我要保持身材。";
                case PetCharacterKind.Capybara: return "够了，先消化一下。";
                default: return "吃不下啦，肚子已经圆滚滚的。";
            }
        }

        private string PickTiredLine()
        {
            switch (CurrentKind)
            {
                case PetCharacterKind.ButterBear: return "呼…小短腿跑不动啦，想歇会儿。";
                case PetCharacterKind.Squidward: return "没电了，拒绝一切高耗能活动。";
                case PetCharacterKind.Capybara: return "……电量低，先躺平。";
                default: return "呼……有点跑不动了，让我先歇一会儿。";
            }
        }

        // ------------------------------------------------------------------
        // 设置变更
        // ------------------------------------------------------------------

        public void SetPetName(string rawName)
        {
            string sanitized = AppSettings.SanitizeName(string.IsNullOrWhiteSpace(rawName) ? CurrentPack.DefaultPetName : rawName);
            if (string.Equals(PetName, sanitized, StringComparison.Ordinal))
            {
                return;
            }
            Settings.SetPetName(ActivePackId, sanitized);
            DataStore.SaveSettings(Settings);
            RaiseChanged();
        }

        public void SetShiftScheduleEnabled(bool enabled)
        {
            if (IsGuest) { _primary.SetShiftScheduleEnabled(enabled); return; }
            if (Settings.ShiftScheduleEnabled == enabled) return;
            Settings.ShiftScheduleEnabled = enabled;
            SaveShiftSchedule();
        }

        public void SetShiftStartMinutes(int morning, int noon, int afternoon)
        {
            if (IsGuest) { _primary.SetShiftStartMinutes(morning, noon, afternoon); return; }
            Settings.MorningShiftStartMinutes = morning;
            Settings.NoonShiftStartMinutes = noon;
            Settings.AfternoonShiftStartMinutes = afternoon;
            Settings.NormalizeShiftTimes();
            SaveShiftSchedule();
        }

        private void SaveShiftSchedule()
        {
            // 新班表立即生效，原班次的手动选角不再阻止交班。
            _manualShiftEnd = null;
            SaveSettings();
            RaiseChanged();
            CheckShift(DateTime.Now);
        }

        private void CheckShift(DateTime now)
        {
            // 只由主宠发起交班，拖动时等用户放手再读取桌面锚点。
            if (IsGuest || !Settings.ShiftScheduleEnabled || InParty || HandoverRunning
                || Action == PetAction.Drag || _manualShiftEnd == PetShiftSchedule.ShiftEnd(now, Settings)) return;
            string next = PetShiftSchedule.GetScheduledPackId(now, Settings);
            if (next != ActivePackId && ShiftHandoverRequested != null)
                ShiftHandoverRequested(ActivePackId, next, PetShiftSchedule.GetShiftLabel(now, Settings));
        }

        public void RequestDemoHandover()
        {
            if (IsGuest) { _primary.RequestDemoHandover(); return; }
            if (HandoverRunning || Action == PetAction.Drag || ShiftHandoverRequested == null) return;
            SetPartyModes(false, false);
            if (Settings.ShiftScheduleEnabled) _manualShiftEnd = PetShiftSchedule.ShiftEnd(DateTime.Now, Settings);
            ShiftHandoverRequested(ActivePackId, PetShiftSchedule.GetNextShiftPackId(ActivePackId), "演示交班");
        }

        // 演出不走普通互动的随机台词、体力消耗和亲密度奖励。
        internal void PerformShift(PetAction action, int facing)
        {
            // 不让交班前的点击在接管客宠动作控制器时再次触发弹跳。
            if (action == PetAction.Idle) _lastClickAt = 0;
            Facing = facing;
            LastInteractionAt = Now;
            StartAction(action, action == PetAction.Pet ? 1.8 : 0);
            RaiseChanged();
        }

        public int GetSuperPartyTotalCount()
        {
            return Math.Min(MaxSuperPartyPets, Packs.BuiltinCount * Styles.Length + Packs.ExternalCount);
        }

        public void SetPartyMode(bool enabled)
        {
            SetPartyModes(enabled, !enabled && Settings.SuperPartyMode);
        }

        public void SetSuperPartyMode(bool enabled)
        {
            SetPartyModes(!enabled && Settings.PartyMode, enabled);
        }

        internal void SetPartyModes(bool regular, bool super)
        {
            if (IsGuest) { _primary.SetPartyModes(regular, super); return; }
            if (Settings.PartyMode == regular && Settings.SuperPartyMode == super) return;
            // 一次通知完成模式切换，避免中间状态触发轮班或重复创建窗口。
            Settings.PartyMode = regular;
            Settings.SuperPartyMode = super;
            if (PartyModeChanged != null) PartyModeChanged(this, EventArgs.Empty);
            SaveSettings();
            RaiseChanged();
        }

        public void SyncFromSharedSettings()
        {
            if (IsGuest) RaiseChanged();
        }

        public void SetScale(double scale)
        {
            if (IsGuest) { _primary.SetScale(scale); return; }
            if (double.IsNaN(scale) || double.IsInfinity(scale))
            {
                return;
            }
            scale = scale < 0.8 ? 0.8 : (scale > 1.3 ? 1.3 : scale);
            if (Math.Abs(Settings.PetScale - scale) < 0.0001)
            {
                return;
            }
            Settings.PetScale = scale;
            DataStore.SaveSettings(Settings);
            RaiseChanged();
        }

        public void SetAlwaysOnTop(bool value)
        {
            if (IsGuest) { _primary.SetAlwaysOnTop(value); return; }
            if (Settings.AlwaysOnTop == value)
            {
                return;
            }
            Settings.AlwaysOnTop = value;
            DataStore.SaveSettings(Settings);
            RaiseChanged();
        }

        public void SetWanderEnabled(bool value)
        {
            if (IsGuest) { _primary.SetWanderEnabled(value); return; }
            if (Settings.WanderEnabled == value)
            {
                return;
            }
            Settings.WanderEnabled = value;
            DataStore.SaveSettings(Settings);
            RaiseChanged();
        }

        public void SetRenderStyle(string style)
        {
            if (IsGuest) { _primary.SetRenderStyle(style); return; }
            string normalized = AppSettings.NormalizeRenderStyle(style);
            if (string.Equals(Settings.RenderStyle, normalized, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
            Settings.RenderStyle = normalized;
            if (Settings.SuperPartyMode && PartyModeChanged != null) PartyModeChanged(this, EventArgs.Empty);
            DataStore.SaveSettings(Settings);
            Say("已切换到" + StyleName(normalized) + "啦！", 2.4);
            RaiseChanged();
        }

        public bool SetLaunchAtStartup(bool value)
        {
            if (Settings.LaunchAtStartup == value)
            {
                return true;
            }
            if (!StartupManager.Set(value))
            {
                Say("开机启动没设置成功，稍后再试试。", 2.8);
                RaiseChanged();
                return false;
            }
            Settings.LaunchAtStartup = value;
            DataStore.SaveSettings(Settings);
            RaiseChanged();
            return true;
        }

        // 切换前按旧身份保存窗口，切换后才恢复新伙伴的名字和停靠点。
        private void ActivatePack(PetPack pack)
        {
            if (PackChanging != null) PackChanging(pack.Id);
            Settings.AssetPackId = pack.Id;
            Settings.SetPetName(pack.Id, PetName);
            Settings.SyncLegacyPosition();
            if (PackChanged != null) PackChanged();
        }

        public void SelectPack(string packId)
        {
            if (IsGuest) { _primary.SelectPack(packId); return; }
            SelectPack(packId, true);
        }

        internal void SelectPack(string packId, bool greet)
        {
            if (greet && Settings.ShiftScheduleEnabled && !InParty)
                _manualShiftEnd = PetShiftSchedule.ShiftEnd(DateTime.Now, Settings);
            PetPack pack = _packs.Find(packId);
            if (string.Equals(Settings.AssetPackId, pack.Id, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            ActivatePack(pack);
            if (_action == PetAction.LongIdle || _action == PetAction.Walk)
            {
                _action = PetAction.Idle;
            }
            LastInteractionAt = Now;

            DataStore.SaveSettings(Settings);
            if (greet) Greet();
            RaiseChanged();
        }

        public void RescanPacks()
        {
            if (IsGuest) { _primary.RescanPacks(); return; }
            _packs.Rescan();
            PetPack resolved = _packs.Find(Settings.AssetPackId);
            if (!string.Equals(resolved.Id, Settings.AssetPackId, StringComparison.OrdinalIgnoreCase))
            {
                ActivatePack(resolved);
                DataStore.SaveSettings(Settings);
                Say("原来的素材包不见了，已切换回默认形象。", 3.0);
            }
            EventHandler packsHandler = PacksChanged;
            if (packsHandler != null)
            {
                packsHandler(this, EventArgs.Empty);
            }
            RaiseChanged();
        }

        public void ResetStats()
        {
            _state.Mood = 84;
            _state.Fullness = 78;
            _state.Energy = 86;
            _action = PetAction.Idle;
            _actionDuration = 0;
            LastInteractionAt = Now;
            SnapshotNotifiedValues();
            SaveAll();
            Say("又是元气满满的一天！", 2.4);
            RaiseChanged();
        }

        public void ForgetPosition()
        {
            Settings.PetPlacements.Remove(PlacementKey);
            if (!IsGuest) Settings.SyncLegacyPosition();
            SaveSettings();
        }

        public void RememberPosition(double left, double top)
        {
            RememberPosition(left, top, Placement == null ? null : Placement.DockEdge);
        }

        public void RememberPosition(double left, double top, string dockEdge, bool save = true)
        {
            Settings.PetPlacements[PlacementKey] = new SavedPetPlacement
            {
                Left = left, Top = top, DockEdge = AppSettings.NormalizeDockEdge(dockEdge)
            };
            if (!IsGuest) Settings.SyncLegacyPosition();
            if (save) SaveSettings();
        }

        public void SaveSettings()
        {
            DataStore.SaveSettings(Settings);
        }

        public void SaveAll()
        {
            if (IsGuest) return;
            _state.SavedAtUnix = NowUnix();
            DataStore.SaveState(_state);
            DataStore.SaveSettings(Settings);
        }

        public void Shutdown()
        {
            StopClock();
            if (!IsGuest) _clock.Stop();
            SaveAll();
        }

        public void RaiseChanged()
        {
            EventHandler handler = Changed;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        // ------------------------------------------------------------------
        // 初始化与离线衰减
        // ------------------------------------------------------------------

        private void NormalizeState()
        {
            _state.Mood = Clamp(_state.Mood, 5, 100);
            _state.Fullness = Clamp(_state.Fullness, 5, 100);
            _state.Energy = Clamp(_state.Energy, 5, 100);
            _state.Bond = Clamp(_state.Bond, 0, 100);
        }

        private void ApplyOfflineDecay()
        {
            long nowUnix = NowUnix();
            if (_state.SavedAtUnix <= 0)
            {
                _state.SavedAtUnix = nowUnix;
                return;
            }
            double seconds = Math.Max(0, nowUnix - _state.SavedAtUnix);
            double hours = Math.Min(seconds / 3600.0, 72.0);
            if (hours <= 0.001)
            {
                return;
            }

            _state.Fullness = Clamp(_state.Fullness - 2.4 * hours, 5, 100);
            _state.Energy = Clamp(_state.Energy - 1.4 * hours, 5, 100);
            double moodDrop = 0.8 * hours;
            if (_state.Fullness < 20)
            {
                moodDrop += 1.2 * hours;
            }
            _state.Mood = Clamp(_state.Mood - moodDrop, 5, 100);
            _state.SavedAtUnix = nowUnix;
        }

        private static double Clamp(double value, double min, double max)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
            {
                return min;
            }
            return value < min ? min : (value > max ? max : value);
        }

        private static long NowUnix()
        {
            return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
        }
    }
}
