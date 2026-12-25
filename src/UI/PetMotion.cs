using System;
using PetNook.Core;

namespace PetNook.UI
{
    /// <summary>
    /// 所有角色共享的连续动画姿态参数（零每帧堆分配）。
    /// 所有通道均由 PetMotionController 以帧率无关的阻尼/弹簧插值驱动，
    /// 保证任意动作切换、靠近互动、长待机融化与贴边抓鼠标之间过渡丝滑连贯。
    /// </summary>
    public sealed class PetPose
    {
        public double Time;
        public double Dt;
        public double ActionElapsed;
        public PetAction Action;

        // 朝向（-1..+1 连续插值，转身也有自然压缩）
        public double FacingSmooth;

        // 核心身体变换（舞台坐标系：原点在脚底中心，Y 向上为负）
        public double BodyX;
        public double BodyY;
        public double BodyTilt;
        public double SquashX;
        public double SquashY;
        public double AirHeight;

        // 视线追踪（-1..+1）与眨眼（0=睁开, 1=闭眼）
        public double EyeLookX;
        public double EyeLookY;
        public double Blink;
        public double Breath;

        // 各行为状态的连续混合权重（0..1），确保任意切态无硬切
        public double LongIdleBlend;
        public double ApproachBlend;
        public double HoverBlend;
        public double PetBlend;
        public double EatBlend;
        public double PlayBlend;
        public double SleepBlend;
        public double WalkBlend;
        public double DragBlend;

        // 点击弹跳脉冲与连击等级
        public double ClickPulse;
        public double ComboEnergy;
        public int ClickCombo;
        public int ClickSeed;

        // 贴边躲藏 / 探头 / 抓鼠标连续通道
        public DockSide EdgeSide;
        public DockMode EdgeMode;
        public double EdgeBlend;
        public double EdgeHideBlend;
        public double EdgePeekBlend;
        public double EdgeGrabBlend;

        // 抓鼠标目标（已转换到宠物局部舞台坐标，原点为脚底中心）
        public double GrabTargetX;
        public double GrabTargetY;
        public double GrabSwipePhase;
        public double GrabSwipeIntensity;

        // 拆件坐标不继承整体缩放。EdgeLine 是工作区边界在脚底坐标系中的实时高度。
        public double HeadTilt, HeadOffsetX, HeadOffsetY, SecondaryLag, PropTilt;
        public double LeftHandPlant, RightHandPlant, ActiveGrabSide;
        public double LeftHandX, LeftHandY, RightHandX, RightHandY;
        public double EdgeLine, EdgeEmerge, GripBlend;

        // 行走与滑板轮子相位
        public double WalkPhase;
        public double WheelSpin;
        public double Ollie, TrickAngle;

        // 情绪与场景标识
        public bool LowMood;
        public bool IsPreview;
    }

    /// <summary>
    /// 连续动画与弹簧阻尼控制器：每个 PetView 持有一个实例，
    /// 根据 PetSession 实时状态输出丝滑过渡的 PetPose。
    /// </summary>
    public sealed class PetMotionController
    {
        private readonly PetPose _pose;
        private double _springY;
        private double _springVelY;
        private double _springSquash;
        private double _springSquashVel;
        private double _lastClickSeen;
        private PetAction _lastAction;
        private DockMode _lastEdgeMode;
        private double _blinkNextAt;
        private double _blinkTimer;
        private double _peekScanSeed;
        private double _vx, _vy, _turn, _lag, _prop;
        private int _hand = 1;
        private double _trickProgress = 1;

        public PetPose Pose { get { return _pose; } }

        public PetMotionController()
        {
            _pose = new PetPose();
            _pose.FacingSmooth = 1.0;
            _pose.SquashX = 1.0;
            _pose.SquashY = 1.0;
            _pose.GrabTargetX = 95.0;
            _pose.GrabTargetY = -105.0;
            _lastClickSeen = -10.0;
            _lastAction = PetAction.Idle;
            _lastEdgeMode = DockMode.None;
            _blinkNextAt = 2.6;
            _blinkTimer = -1.0;
        }

        /// <summary>用于离屏静态快照或快速预览时直接稳定到目标姿态。</summary>
        public void Warmup(PetSession session, bool isPreview, double seconds, double stepDt)
        {
            double elapsed = 0.0;
            while (elapsed < seconds)
            {
                double dt = Math.Min(stepDt, seconds - elapsed);
                Step(session, dt, isPreview);
                elapsed += dt;
            }
        }

        public PetPose Step(PetSession session, double dt, bool isPreview)
        {
            if (dt <= 0.0001) dt = 0.016;
            if (dt > 0.08) dt = 0.08;

            double t = session.Now;
            PetAction action = session.Action;
            DockSide edgeSide = isPreview ? DockSide.None : session.EdgeSide;
            DockMode edgeMode = isPreview ? DockMode.None : session.EdgeMode;

            // 检测瞬时事件，注入弹簧弹性脉冲（点击、落地、开始玩耍、抓鼠标发力）
            if (session.LastClickAt > _lastClickSeen + 0.001)
            {
                _lastClickSeen = session.LastClickAt;
                // 连点不会打断已起跳的翻转，按实际帧间隔完整转一圈再落地。
                if (session.ClickCombo >= 3 && _trickProgress >= 1 && edgeSide == DockSide.None)
                    _trickProgress = 0;
                double strength = session.ClickCombo >= 3 ? 1.35 : 1.0;
                _springVelY -= 210.0 * strength;
                _springSquashVel += 7.5 * strength;
            }
            if (_lastAction == PetAction.Drag && action != PetAction.Drag)
            {
                _springSquashVel -= 6.2; // 落地轻微压缩回弹
            }
            if (_lastEdgeMode != DockMode.Grabbing && edgeMode == DockMode.Grabbing)
            {
                _springSquashVel += 4.5;
            }
            if (_lastEdgeMode != DockMode.Peeking && edgeMode == DockMode.Peeking)
            {
                _peekScanSeed = t * 1.7;
            }
            _lastAction = action;
            _lastEdgeMode = edgeMode;

            // 阻尼弹簧更新
            StepSpring(ref _springY, ref _springVelY, 175.0, 17.5, dt);
            StepSpring(ref _springSquash, ref _springSquashVel, 210.0, 15.0, dt);

            _pose.Time = t;
            _pose.Dt = dt;
            _pose.Action = action;
            _pose.ActionElapsed = session.ActionElapsed;
            _pose.EdgeSide = edgeSide;
            _pose.EdgeMode = edgeMode;
            _pose.ClickCombo = session.ClickCombo;
            _pose.ClickSeed = session.ClickSeed;
            _pose.IsPreview = isPreview;
            _pose.LowMood = action == PetAction.Idle && (session.Mood < 28 || session.Fullness < 22 || session.Energy < 18);

            // 状态权重平滑（不同动作有契合体感的过渡速率）
            bool inNormal = edgeSide == DockSide.None;
            bool approachTarget = !isPreview && inNormal && session.CursorApproaching
                && action != PetAction.Sleep && action != PetAction.Drag && action != PetAction.Walk;
            bool hoverTarget = !isPreview && inNormal && session.CursorHovering
                && action != PetAction.Sleep && action != PetAction.Drag;

            _pose.LongIdleBlend = Damp(_pose.LongIdleBlend, action == PetAction.LongIdle ? 1.0 : 0.0, 2.3, dt);
            _pose.ApproachBlend = Damp(_pose.ApproachBlend, approachTarget ? 1.0 : 0.0, 7.5, dt);
            _pose.HoverBlend = Damp(_pose.HoverBlend, hoverTarget ? 1.0 : 0.0, 9.0, dt);
            _pose.PetBlend = Damp(_pose.PetBlend, action == PetAction.Pet ? 1.0 : 0.0, 11.0, dt);
            _pose.EatBlend = Damp(_pose.EatBlend, action == PetAction.Eat ? 1.0 : 0.0, 7.5, dt);
            _pose.PlayBlend = Damp(_pose.PlayBlend, action == PetAction.Play ? 1.0 : 0.0, 8.5, dt);
            _pose.SleepBlend = Damp(_pose.SleepBlend, action == PetAction.Sleep ? 1.0 : 0.0, 3.2, dt);
            _pose.WalkBlend = Damp(_pose.WalkBlend, action == PetAction.Walk ? 1.0 : 0.0, 9.0, dt);
            _pose.DragBlend = Damp(_pose.DragBlend, action == PetAction.Drag ? 1.0 : 0.0, 12.0, dt);

            _pose.EdgeBlend = Damp(_pose.EdgeBlend, edgeSide != DockSide.None ? 1.0 : 0.0, 9.0, dt);
            _pose.EdgeHideBlend = Damp(_pose.EdgeHideBlend, edgeMode == DockMode.Hidden ? 1.0 : 0.0, 7.0, dt);
            _pose.EdgePeekBlend = Damp(_pose.EdgePeekBlend, edgeMode == DockMode.Peeking ? 1.0 : 0.0, 8.0, dt);
            double grabTargetWeight = edgeMode == DockMode.Grabbing ? Math.Max(0.45, session.EdgeGrabIntensity) : 0.0;
            _pose.EdgeGrabBlend = Damp(_pose.EdgeGrabBlend, grabTargetWeight, 11.0, dt);

            double sinceClick = t - session.LastClickAt;
            double clickPulseTarget = (sinceClick >= 0 && sinceClick < 0.45) ? (1.0 - sinceClick / 0.45) : 0.0;
            _pose.ClickPulse = Damp(_pose.ClickPulse, clickPulseTarget, 16.0, dt);
            _pose.ComboEnergy = Damp(_pose.ComboEnergy, session.ClickCombo >= 3 && action == PetAction.Pet ? 1.0 : 0.0, 6.5, dt);

            // 朝向平滑（正常散步用 session.Facing；贴边时自然朝向屏幕内侧）
            double targetFacing = session.Facing < 0 ? -1.0 : 1.0;
            if (edgeSide == DockSide.Left) targetFacing = 1.0;
            else if (edgeSide == DockSide.Right) targetFacing = -1.0;
            else if (!isPreview && inNormal && session.CursorTracked && session.CursorDistance < 210.0 && action != PetAction.Walk && action != PetAction.Sleep)
            {
                if (session.CursorStageX < -24.0) targetFacing = -1.0;
                else if (session.CursorStageX > 24.0) targetFacing = 1.0;
            }
            _pose.FacingSmooth = Damp(_pose.FacingSmooth, targetFacing, 8.5, dt);

            // 呼吸与步态相位
            _pose.Breath = Math.Sin(t * (2.1 - _pose.SleepBlend * 1.0 - _pose.LongIdleBlend * 0.6));
            if (_pose.WalkBlend > 0.01)
            {
                _pose.WalkPhase += dt * (6.8 * _pose.WalkBlend);
                _pose.WheelSpin += dt * (11.5 * _pose.WalkBlend * (session.Facing < 0 ? -1.0 : 1.0));
            }
            else if (_pose.PlayBlend > 0.02)
            {
                _pose.WheelSpin += dt * 13.0 * _pose.PlayBlend;
            }
            else
            {
                _pose.WheelSpin += dt * 0.35 * Math.Sin(t * 1.4);
            }

            // 实时眼睛追踪与自然眨眼
            double targetLookX = 0.0;
            double targetLookY = 0.0;
            if (!isPreview && session.CursorTracked && session.CursorDistance < 320.0 && _pose.SleepBlend < 0.5
                && !(session.IsPuppetStyle && edgeMode == DockMode.Peeking && session.CursorDistance > 195))
            {
                double dx = session.CursorStageX;
                double dy = session.CursorStageY + (session.IsPuppetStyle ? 133 : 110);
                double len = Math.Sqrt(dx * dx + dy * dy);
                if (len > 1.0)
                {
                    double factor = Math.Min(1.0, len / (session.IsPuppetStyle && edgeMode == DockMode.Grabbing ? 24 : 135));
                    targetLookX = Clamp((dx / len) * factor, -1.0, 1.0);
                    targetLookY = Clamp((dy / len) * factor, -1.0, 1.0);
                }
            }
            else if (_pose.EdgePeekBlend > 0.2)
            {
                // 贴边探头时好奇地左右张望
                targetLookX = Math.Sin((t - _peekScanSeed) * 2.1) * 0.85;
                targetLookY = Math.Sin((t - _peekScanSeed) * 1.1) * 0.25;
            }
            else if (_pose.LongIdleBlend > 0.2)
            {
                targetLookX = Math.Sin(t * 0.55) * 0.3;
                targetLookY = 0.22;
            }
            else
            {
                targetLookX = Math.Sin(t * 0.65) * 0.18;
                targetLookY = Math.Cos(t * 0.45) * 0.08;
            }

            _pose.EyeLookX = Damp(_pose.EyeLookX, targetLookX, 11.5, dt);
            _pose.EyeLookY = Damp(_pose.EyeLookY, targetLookY, 11.5, dt);

            // 自然眨眼
            if (_pose.SleepBlend > 0.55)
            {
                _pose.Blink = Damp(_pose.Blink, 1.0, 10.0, dt);
            }
            else
            {
                if (_blinkTimer < 0 && t >= _blinkNextAt)
                {
                    _blinkTimer = 0.0;
                    _blinkNextAt = t + 3.1 + Math.Abs(Math.Sin(t * 1.93)) * 2.7;
                }
                double blinkVal = 0.0;
                if (_blinkTimer >= 0.0)
                {
                    _blinkTimer += dt;
                    if (_blinkTimer < 0.16)
                    {
                        double u = _blinkTimer / 0.16;
                        blinkVal = Math.Sin(u * Math.PI);
                    }
                    else
                    {
                        _blinkTimer = -1.0;
                    }
                }
                _pose.Blink = blinkVal;
            }

            // 抓鼠标目标点平滑（限制在自然伸手范围内，并叠加抓挠/拍打的周期摆动）
            double rawGrabX = session.CursorTracked ? session.CursorStageX : (edgeSide == DockSide.Right ? -105.0 : 105.0);
            double rawGrabY = session.CursorTracked ? session.CursorStageY : -105.0;
            rawGrabX = Clamp(rawGrabX, -155.0, 155.0);
            rawGrabY = Clamp(rawGrabY, -215.0, 28.0);
            _pose.GrabTargetX = Damp(_pose.GrabTargetX, rawGrabX, 14.0, dt);
            _pose.GrabTargetY = Damp(_pose.GrabTargetY, rawGrabY, 14.0, dt);

            if (_pose.EdgeGrabBlend > 0.05)
            {
                _pose.GrabSwipePhase += dt * (7.2 + _pose.EdgeGrabBlend * 3.2);
                _pose.GrabSwipeIntensity = Damp(_pose.GrabSwipeIntensity, _pose.EdgeGrabBlend, 10.0, dt);
            }
            else
            {
                _pose.GrabSwipeIntensity = Damp(_pose.GrabSwipeIntensity, 0.0, 9.0, dt);
            }

            // 合成整体身体位移、倾斜、挤压与离地高度（连续融合所有权重）
            double targetBodyX = 0.0;
            double targetBodyY = _pose.Breath * 2.1;
            double targetTilt = Math.Sin(t * 0.9) * 1.1;
            double targetSx = 1.0 - _pose.Breath * 0.008;
            double targetSy = 1.0 + _pose.Breath * 0.014;
            double targetAir = 0.0;

            // 长时间待机：沉降/摊软
            if (_pose.LongIdleBlend > 0.001)
            {
                double li = _pose.LongIdleBlend;
                targetBodyY += 7.5 * li;
                targetSx += 0.06 * li;
                targetSy -= 0.05 * li;
                targetTilt += Math.Sin(t * 0.5) * 1.2 * li;
            }

            // 正常鼠标靠近：轻微探身/害羞扭捏
            if (_pose.ApproachBlend > 0.001)
            {
                double ap = _pose.ApproachBlend;
                targetBodyX += _pose.EyeLookX * 5.0 * ap;
                targetTilt += _pose.EyeLookX * 3.8 * ap;
                targetBodyY -= 1.8 * ap;
            }

            // 摸摸/点击：弹跳+欢快摇摆
            if (_pose.PetBlend > 0.001)
            {
                double pb = _pose.PetBlend;
                double e = session.ActionElapsed;
                double hop = Math.Abs(Math.Sin(e * 6.0)) * (8.0 + _pose.ComboEnergy * 10.0);
                targetBodyY -= hop * pb;
                targetTilt += Math.Sin(e * 10.5) * (4.5 + _pose.ComboEnergy * 4.0) * pb;
                targetAir = Math.Max(targetAir, hop * pb);
            }

            // 吃东西：咀嚼节奏
            if (_pose.EatBlend > 0.001)
            {
                double eb = _pose.EatBlend;
                double chew = Math.Sin(session.ActionElapsed * 9.0);
                targetBodyY += chew * 1.8 * eb;
                targetSy += chew * 0.022 * eb;
                targetSx -= chew * 0.015 * eb;
                targetTilt += Math.Sin(session.ActionElapsed * 4.5) * 2.2 * eb;
            }

            // 玩耍：高跳
            if (_pose.PlayBlend > 0.001)
            {
                double pl = _pose.PlayBlend;
                double hop = Math.Abs(Math.Sin(session.ActionElapsed * 4.8));
                double h = hop * 26.0 * pl;
                targetBodyY -= h;
                targetTilt += Math.Sin(session.ActionElapsed * 4.8) * 6.5 * pl;
                targetSy += (hop - 0.35) * 0.05 * pl;
                targetSx -= (hop - 0.35) * 0.04 * pl;
                targetAir = Math.Max(targetAir, h);
            }

            // 散步
            if (_pose.WalkBlend > 0.001)
            {
                double wb = _pose.WalkBlend;
                double stepHop = Math.Abs(Math.Sin(_pose.WalkPhase)) * 5.5;
                targetBodyY -= (2.5 + stepHop) * wb;
                targetTilt += Math.Sin(_pose.WalkPhase) * 4.2 * wb;
                targetAir = Math.Max(targetAir, stepHop * wb);
            }

            // 拖拽悬空
            if (_pose.DragBlend > 0.001)
            {
                double db = _pose.DragBlend;
                double lift = 15.0 - Math.Sin(t * 7.0) * 2.0;
                targetBodyY -= lift * db;
                targetTilt += Math.Sin(t * 4.8) * 6.2 * db;
                targetSy += 0.045 * db;
                targetSx -= 0.035 * db;
                targetAir = Math.Max(targetAir, 15.0 * db);
            }

            // 睡觉
            if (_pose.SleepBlend > 0.001)
            {
                double sb = _pose.SleepBlend;
                targetBodyY += 3.5 * sb;
                targetTilt += (-3.0 + Math.Sin(t * 1.1) * 0.9) * sb;
                targetSy += Math.Sin(t * 1.1) * 0.02 * sb;
            }

            // 贴边抓鼠标 / 探头：身体朝鼠标或屏幕内侧微倾
            if (_pose.EdgeBlend > 0.001)
            {
                double eb = _pose.EdgeBlend;
                if (edgeSide == DockSide.Left)
                {
                    targetTilt += (6.5 * _pose.EdgePeekBlend + 11.0 * _pose.EdgeGrabBlend) * eb;
                }
                else if (edgeSide == DockSide.Right)
                {
                    targetTilt -= (6.5 * _pose.EdgePeekBlend + 11.0 * _pose.EdgeGrabBlend) * eb;
                }
                else if (edgeSide == DockSide.Bottom)
                {
                    targetTilt += _pose.EyeLookX * (5.0 * _pose.EdgePeekBlend + 9.0 * _pose.EdgeGrabBlend) * eb;
                }
                else if (edgeSide == DockSide.Top)
                {
                    targetTilt -= _pose.EyeLookX * (5.0 * _pose.EdgePeekBlend + 9.0 * _pose.EdgeGrabBlend) * eb;
                }

                if (_pose.EdgeGrabBlend > 0.01)
                {
                    double swipeOsc = Math.Sin(_pose.GrabSwipePhase);
                    targetBodyY -= Math.Abs(swipeOsc) * 3.5 * _pose.EdgeGrabBlend;
                }
            }

            // 叠加阻尼弹簧脉冲
            targetBodyY += Clamp(_springY, -28.0, 14.0);
            double sq = Clamp(_springSquash, -0.14, 0.16);
            targetSy += sq;
            targetSx -= sq * 0.72;

            _pose.BodyX = Damp(_pose.BodyX, targetBodyX, 13.0, dt);
            _pose.BodyY = Damp(_pose.BodyY, targetBodyY, 15.0, dt);
            _pose.BodyTilt = Damp(_pose.BodyTilt, targetTilt, 12.0, dt);
            _pose.SquashX = Damp(_pose.SquashX, Clamp(targetSx, 0.80, 1.24), 16.0, dt);
            _pose.SquashY = Damp(_pose.SquashY, Clamp(targetSy, 0.78, 1.22), 16.0, dt);
            _pose.AirHeight = Damp(_pose.AirHeight, targetAir, 14.0, dt);

            if (session.IsPuppetStyle) StepPuppet(_pose, session, dt);
            return _pose;
        }

        // 临界阻尼的解析解。即使隐藏时降低刷新频率，也不依赖固定步长或临时对象。
        private static void Follow(ref double x, ref double v, double goal, double speed, double dt)
        {
            double delta = x - goal;
            double c = v + speed * delta;
            double decay = Math.Exp(-speed * dt);
            x = goal + (delta + c * dt) * decay;
            v = (v - speed * c * dt) * decay;
        }

        private void StepPuppet(PetPose p, PetSession session, double dt)
        {
            _trickProgress = Math.Min(1, _trickProgress + dt / 0.72);
            p.TrickAngle = 360 * _trickProgress * _trickProgress * (3 - 2 * _trickProgress);
            double hop = Math.Sin(Math.PI * Math.Min(1, p.ActionElapsed / 0.72));
            p.Ollie = Math.Max(Math.Sin(Math.PI * _trickProgress), hop * Math.Max(p.PlayBlend, p.PetBlend));
            bool grab = p.EdgeMode == DockMode.Grabbing;
            bool grip = grab || p.EdgeMode == DockMode.Peeking || p.EdgeMode == DockMode.Hidden;
            p.GripBlend = Damp(p.GripBlend, grip ? 1 : 0, 16, dt);
            double look = p.EyeLookX;
            Follow(ref p.HeadOffsetX, ref _vx, look * (5 + 7 * p.EdgeGrabBlend), 16, dt);
            Follow(ref p.HeadOffsetY, ref _vy, p.Breath * 2 + p.EyeLookY * 3 - 3 * p.EdgeGrabBlend, 14, dt);
            Follow(ref p.HeadTilt, ref _turn, 7 * look + 2 * Math.Sin(p.Time * 1.7), 12, dt);
            Follow(ref p.SecondaryLag, ref _lag, -_vx * 0.11 - _turn * 0.14 + 3 * Math.Sin(p.Time * 3), 9, dt);
            Follow(ref p.PropTilt, ref _prop, p.SecondaryLag - p.BodyTilt + p.ClickPulse * 19, 10, dt);

            // 中线留出死区防抖。交接时必须先落回原手，再允许另一只手离开边缘。
            int requested = session.CursorStageX < -5 ? -1 : session.CursorStageX > 5 ? 1 : _hand;
            if (requested != _hand && Math.Abs(p.ActiveGrabSide) < 0.01)
            {
                _hand = requested;
                p.ActiveGrabSide = 0;
            }
            double lift = grab && requested == _hand ? Clamp(session.EdgeGrabIntensity / 0.45, 0, 1) : 0;
            p.ActiveGrabSide = Damp(p.ActiveGrabSide, _hand * lift, 21, dt);
            if (lift == 0 && Math.Abs(p.ActiveGrabSide) < 0.01) p.ActiveGrabSide = 0;
            p.LeftHandPlant = p.GripBlend * (1 + Math.Min(0, p.ActiveGrabSide));
            p.RightHandPlant = p.GripBlend * (1 - Math.Max(0, p.ActiveGrabSide));
            SetEdgeLine(p.EdgeLine, session.CurrentKind);
        }

        // 窗口和动画的刷新率可能不同，任一方更新都按最新裁剪线重新求解，不再对锚点做二次阻尼。
        internal void SetEdgeLine(double edgeLine, PetCharacterKind kind)
        {
            PetPose p = _pose;
            p.EdgeLine = edgeLine;
            p.EdgeEmerge = Clamp((edgeLine + PetWindow.EdgeHideSink) /
                (PetWindow.EdgeHideSink - PetWindow.EdgeGrabSink), 0, 1);
            double width = kind == PetCharacterKind.Squidward ? 43 : 52;
            width += 12 * Math.Max(0, 1 - p.EdgeEmerge * 2);
            double line = p.EdgeLine + 4 - 8 * Math.Min(1, p.EdgeEmerge * 2);
            double x = Clamp(p.GrabTargetX + 6 * Math.Cos(p.GrabSwipePhase), -133, 133);
            double y = Clamp(p.GrabTargetY + 9 * Math.Sin(p.GrabSwipePhase), -226, line - 16);
            Hand(-width, line, x, y, Math.Max(0, -p.ActiveGrabSide), out p.LeftHandX, out p.LeftHandY);
            Hand(width, line, x, y, Math.Max(0, p.ActiveGrabSide), out p.RightHandX, out p.RightHandY);
        }

        private static void Hand(double start, double line, double x, double y, double lift, out double hx, out double hy)
        {
            hx = start + (x - start) * lift;
            hy = line + (y - line) * lift - 13 * Math.Sin(Math.PI * lift);
        }

        private static void StepSpring(ref double value, ref double velocity, double stiffness, double damping, double dt)
        {
            double force = -stiffness * value - damping * velocity;
            velocity += force * dt;
            value += velocity * dt;
            if (Math.Abs(value) < 0.0005 && Math.Abs(velocity) < 0.0005)
            {
                value = 0.0;
                velocity = 0.0;
            }
        }

        public static double Damp(double current, double target, double speed, double dt)
        {
            double factor = 1.0 - Math.Exp(-speed * dt);
            return current + (target - current) * factor;
        }

        public static double Clamp(double value, double min, double max)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) return min;
            return value < min ? min : (value > max ? max : value);
        }
    }
}
