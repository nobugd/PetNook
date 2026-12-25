using System;
using System.Threading;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Threading;
using System.Windows.Media;
using PetNook.Core;
using PetNook.UI;

namespace PetNook
{
    public static class Program
    {
        private static Mutex _instanceMutex;

        [STAThread]
        public static void Main(string[] args)
        {
            bool createdNew;
            _instanceMutex = new Mutex(true, "Local\\PetNook.SingleInstance", out createdNew);
            if (!createdNew)
            {
                MessageBox.Show("栖宠已经在桌面运行啦。\n看看桌面右下角的托盘图标，或双击桌宠打开小窝。", "栖宠 PetNook", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            try
            {
                PetNookApplication app = new PetNookApplication();
                app.Run();
            }
            catch (Exception ex)
            {
                AppLog.Write("程序启动失败。", ex);
                try
                {
                    MessageBox.Show("栖宠启动失败了：\n" + ex.Message, "栖宠 PetNook", MessageBoxButton.OK, MessageBoxImage.Error);
                }
                catch
                {
                    // 忽略弹窗失败。
                }
            }
            finally
            {
                try
                {
                    _instanceMutex.ReleaseMutex();
                }
                catch
                {
                    // 忽略。
                }
                _instanceMutex.Dispose();
            }
        }
    }

    public sealed class PetNookApplication : Application
    {
        private PetSession _session;
        private PetWindow _petWindow;
        private DashboardWindow _dashboard;
        private TrayIcon _tray;
        private DispatcherTimer _greetTimer;
        private readonly Dictionary<string, PetWindow> _partyGuests =
            new Dictionary<string, PetWindow>(StringComparer.OrdinalIgnoreCase);
        private readonly Queue<string> _greetings = new Queue<string>();
        private readonly DispatcherTimer _partyTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(540) };
        private bool _exiting;
        private bool _cleaned;

        public PetNookApplication()
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            DispatcherUnhandledException += OnDispatcherUnhandledException;
        }

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            _session = PetSession.CreateDefault();
            StartupManager.RefreshIfEnabled(_session.Settings);
            _session.StartClock();

            _petWindow = CreatePetWindow(_session);
            _session.ShiftHandoverRequested += StartHandover;
            _partyTimer.Tick += GreetNext;
            _session.PartyModeChanged += delegate
            {
                CancelHandover();
                if (_session.InParty) ShowPet();
                ReconcileParty(null, EventArgs.Empty);
            };
            _session.PacksChanged += ReconcileParty;
            _session.PackChanging += delegate(string next)
            {
                if (_swapping) return;
                CancelHandover();
                // 在主窗口换身份前，先让目标客宠交还位置并释放窗口。
                _petWindow.SavePosition();
                if (_partyGuests.ContainsKey(next)) CloseGuest(next);
            };
            _session.PackChanged += delegate
            {
                if (_swapping) return;
                _petWindow.RestorePlacement();
                ReconcileParty(null, EventArgs.Empty);
            };

            _dashboard = new DashboardWindow(_session);
            _dashboard.ExitRequested += delegate { ExitApp(); };
            _dashboard.HiddenToTray += delegate
            {
                if (_tray != null)
                {
                    _tray.ShowBalloon("栖宠还在桌面陪你", "双击托盘图标可以回到小窝，右键托盘图标可以退出。");
                }
            };

            _tray = new TrayIcon(
                _session,
                ShowDashboard,
                TogglePetVisibility,
                delegate { return _petWindow != null && _petWindow.IsVisible; },
                ShowPet,
                ExitApp);

            _petWindow.Show();

            _greetTimer = new DispatcherTimer();
            _greetTimer.Interval = TimeSpan.FromMilliseconds(_session.InParty ? 150 : 700);
            _greetTimer.Tick += delegate
            {
                _greetTimer.Stop();
                _session.Greet();
            };
            _greetTimer.Start();
            ReconcileParty(null, EventArgs.Empty);
        }

        private PetWindow _incoming;
        private Point _origin, _anchor;
        private double _startTime, _entry, _meeting, _exit;
        private bool _swapping;
        private int _stage;

        private void StartHandover(string from, string to, string reason)
        {
            if (_exiting || _session.HandoverRunning || _session.InParty) return;
            if (reason == "演示交班") ShowPet();
            if (!_petWindow.IsVisible)
            {
                // 隐藏期间只更新形象，不主动唤出窗口。
                _session.SelectPack(to, false);
                return;
            }

            _greetTimer.Stop();
            _petWindow.SavePosition();
            _origin = new Point(_petWindow.Left, _petWindow.Top);
            Rect area = _petWindow.GetCurrentMonitorBoundsDip();
            double right = Math.Max(area.Left, area.Right - _petWindow.Width);
            double bottom = Math.Max(area.Top, area.Bottom - _petWindow.Height);
            _anchor = _session.IsDocked
                ? new Point(Math.Max(area.Left, Math.Min(right, _origin.X)), Math.Max(area.Top, Math.Min(bottom, _origin.Y)))
                : _origin;

            // 从空位较多的一侧进场。另一侧紧贴屏幕边缘时允许退场宠物淡出屏幕。
            int side = right - _anchor.X >= _anchor.X - area.Left ? 1 : -1;
            _entry = Math.Max(area.Left, Math.Min(right, _anchor.X + side * 190));
            _meeting = _anchor.X + side * Math.Min(78 * _session.Settings.PetScale, Math.Abs(_entry - _anchor.X));
            _exit = _anchor.X - side * 170;
            _incoming = new PetWindow(new PetSession(_session, to)) { Left = _entry, Top = _anchor.Y, Opacity = 0 };
            _session.HandoverRunning = true;
            _petWindow.BeginShift();
            _incoming.BeginShift();
            _session.PerformShift(PetAction.Pet, side);
            _incoming.Session.PerformShift(PetAction.Walk, -side);
            _petWindow.ShiftLine(from == PetPack.CapybaraId && to == PetPack.SquidwardId ? "早班发呆结束，换章鱼哥来打工了……" :
                from == PetPack.SquidwardId && to == PetPack.ButterBearId ? "终于熬到下班！布丁快过来顶班！" :
                from == PetPack.ButterBearId && to == PetPack.CapybaraId ? "我去补个回笼觉啦，早班交给豚豚咯~" :
                "交班时间到，我先去歇一会儿啦！", 1.38);
            _stage = 0;
            _startTime = _session.Now;
            CompositionTarget.Rendering += AnimateHandover;
        }

        private static double Ease(double progress)
        {
            double t = Math.Max(0, Math.Min(1, progress));
            return t * t * (3 - 2 * t);
        }

        private void AnimateHandover(object sender, EventArgs e)
        {
            if (_incoming == null) return;
            double t = _session.Now - _startTime;
            if (t < 0.85)
            {
                double emerge = Ease(t / 0.52);
                _petWindow.Left = _origin.X + (_anchor.X - _origin.X) * emerge;
                _petWindow.Top = _origin.Y + (_anchor.Y - _origin.Y) * emerge;
                return;
            }
            if (_stage == 0)
            {
                _stage = 1;
                _petWindow.Left = _anchor.X;
                _petWindow.Top = _anchor.Y;
                _incoming.Show();
            }
            if (_stage == 1)
            {
                double approach = Ease((t - 0.85) / 0.9);
                _incoming.Left = _entry + (_meeting - _entry) * approach;
                _incoming.Opacity = approach;
                if (t < 1.75) return;
                _stage = 2;
                _session.PerformShift(PetAction.Pet, _session.Facing);
                _incoming.Session.PerformShift(PetAction.Pet, _incoming.Session.Facing);
                string id = _incoming.Session.ActivePackId;
                _incoming.ShiftLine(id == PetPack.CapybaraId ? "早安，情绪稳定，准时上岗发呆。" :
                    id == PetPack.SquidwardId ? "哼，准点打卡上班……记得加薪。" : "布丁来接班啦！下午我来陪你~", 1.32);
            }
            if (t < 2.4)
            {
                // 两只错开一点起跳，落地后再向同一方向交错离场。
                double beat = (t - 1.75) / 0.65;
                _petWindow.Top = _anchor.Y - 15 * Math.Sin(Math.PI * Ease(beat / 0.85));
                _incoming.Top = _anchor.Y - 15 * Math.Sin(Math.PI * Ease((beat - 0.15) / 0.85));
                return;
            }
            if (_stage == 2)
            {
                _stage = 3;
                _petWindow.Top = _incoming.Top = _anchor.Y;
                _session.PerformShift(PetAction.Walk, _incoming.Session.Facing);
                _incoming.Session.PerformShift(PetAction.Walk, _incoming.Session.Facing);
            }
            double leave = Ease((t - 2.4) / 0.95);
            _incoming.Left = _meeting + (_anchor.X - _meeting) * leave;
            _petWindow.Left = _anchor.X + (_exit - _anchor.X) * leave;
            _petWindow.Opacity = 1 - leave;
            if (leave >= 1) FinishHandover(true);
        }

        private void CancelHandover()
        {
            if (_incoming != null) FinishHandover(false);
        }

        private void FinishHandover(bool complete)
        {
            CompositionTarget.Rendering -= AnimateHandover;
            PetWindow guest = _incoming;
            _incoming = null;
            _petWindow.Left = _anchor.X;
            _petWindow.Top = _anchor.Y;
            try
            {
                // 跳过手动换宠的位置恢复和问候，避免写入退场途中的坐标。
                _swapping = complete;
                if (complete) _session.SelectPack(guest.Session.ActivePackId, false);
                _petWindow.EndShift(complete ? guest : null);
            }
            finally
            {
                _swapping = false;
                _session.HandoverRunning = false;
                guest.Session.Shutdown();
                guest.Close();
            }
        }

        private PetWindow CreatePetWindow(PetSession session)
        {
            PetWindow window = new PetWindow(session);
            window.OpenDashboardRequested += delegate
            {
                if (session.IsGuest)
                {
                    _session.SelectPack(session.ActivePackId);
                    _dashboard.ShowPage(DashboardPage.Appearance);
                }
                ShowDashboard();
            };
            window.HideRequested += delegate { HidePet(); };
            window.ExitRequested += delegate { ExitApp(); };
            return window;
        }

        private void ReconcileParty(object sender, EventArgs e)
        {
            if (!_session.InParty)
            {
                EndParty();
                return;
            }
            // WPF 每次 Show 都可能同步绘制其他窗口，批量创建时先暂停客宠逐帧更新。
            _session.BuildingParty = true;
            try { PopulateParty(); }
            finally { _session.BuildingParty = false; }
        }

        private void PopulateParty()
        {
            // 主宠先占一个名额，即使它是排在上限之外的外部包也不会重复或超额。
            bool super = _session.Settings.SuperPartyMode;
            var wanted = new Dictionary<string, Tuple<string, string>>(StringComparer.OrdinalIgnoreCase);
            int total = super ? _session.GetSuperPartyTotalCount() : _session.Packs.Packs.Count;
            foreach (PetPack pack in _session.Packs.Packs)
            {
                if (wanted.Count >= total - 1) break;
                bool themed = super && pack.IsBuiltin;
                for (int i = 0; i < (themed ? PetSession.Styles.Length : 1) && wanted.Count < total - 1; i++)
                {
                    string style = themed ? PetSession.Styles[i] : null;
                    if (pack.Id == _session.ActivePackId && (!themed || style == _session.ActiveRenderStyle)) continue;
                    string key = _session.PartyKey(pack.Id, style);
                    wanted[key] = Tuple.Create(pack.Id, style);
                }
            }
            foreach (string key in new List<string>(_partyGuests.Keys))
                if (!wanted.ContainsKey(key) || _partyGuests[key].Session.ActivePackId != wanted[key].Item1)
                    CloseGuest(key);

            // 以宠物脚底为基准，从工作区右下角向上排。多留一行容纳主宠及已有的拖放位置。
            Rect area = _petWindow.GetCurrentMonitorBoundsDip();
            int columns = Math.Max(1, (int)Math.Ceiling(Math.Sqrt(total * area.Width / area.Height)));
            int rows = (total + columns - 1) / columns + 1;
            double dx = Math.Min(185 * _session.Settings.PetScale, area.Width / (columns + 0.5));
            double dy = Math.Min(205 * _session.Settings.PetScale, area.Height / rows);
            double limit = Math.Min(dx / 175, dy / 195);
            int cell = 0;
            foreach (var item in wanted.OrderByDescending(p => _session.Settings.PetPlacements.ContainsKey(p.Key)))
            {
                PetWindow existing;
                if (_partyGuests.TryGetValue(item.Key, out existing))
                {
                    existing.Session.PartyScaleLimit = limit;
                    continue;
                }
                PetSession guest = new PetSession(_session, item.Value.Item1, item.Value.Item2);
                guest.PartyScaleLimit = limit;
                PetWindow window = CreatePetWindow(guest);
                if (guest.Placement == null || (guest.Placement.DockEdge == null && Occupied(window.Left, window.Top, dx * 0.45, dy * 0.45)))
                {
                    do
                    {
                        int row = cell / columns;
                        window.Left = area.Right - window.Width / 2 - (cell % columns + 0.5 + (row % 2) * 0.5) * dx;
                        window.Top = area.Bottom - window.Height * 0.89 - dy * (row + 0.1);
                        cell++;
                    }
                    while (cell < rows * columns && Occupied(window.Left, window.Top, dx * 0.65, dy * 0.65));
                }
                _partyGuests.Add(item.Key, window);
                _session.Changed += window.SyncSharedSettings;
                guest.StartClock();
                if (_petWindow.IsVisible) window.Show();
                if (total <= 12) _greetings.Enqueue(item.Key);
            }
            if (_greetings.Count > 0) _partyTimer.Start();
        }

        private bool Occupied(double x, double y, double dx, double dy)
        {
            if (Math.Abs(_petWindow.Left - x) < dx && Math.Abs(_petWindow.Top - y) < dy) return true;
            foreach (PetWindow other in _partyGuests.Values)
                if (Math.Abs(other.Left - x) < dx && Math.Abs(other.Top - y) < dy) return true;
            return false;
        }

        private void GreetNext(object sender, EventArgs e)
        {
            PetWindow window;
            if (_greetings.Count > 0 && _partyGuests.TryGetValue(_greetings.Dequeue(), out window) && window.IsVisible)
                window.Session.Greet();
            if (_greetings.Count == 0) _partyTimer.Stop();
        }

        private void CloseGuest(string id)
        {
            PetWindow window = _partyGuests[id];
            _partyGuests.Remove(id);
            _session.Changed -= window.SyncSharedSettings;
            // 模式切换和退出会统一落盘，避免逐窗重写整份配置。
            window.SavePosition(false);
            window.Session.Shutdown();
            window.Close();
        }

        private void EndParty()
        {
            _partyTimer.Stop();
            _greetings.Clear();
            foreach (string id in new List<string>(_partyGuests.Keys)) CloseGuest(id);
        }

        private void ShowDashboard()
        {
            if (_dashboard == null)
            {
                return;
            }
            if (!_dashboard.IsVisible)
            {
                _dashboard.Show();
            }
            if (_dashboard.WindowState == WindowState.Minimized)
            {
                _dashboard.WindowState = WindowState.Normal;
            }
            _dashboard.Activate();
        }

        private void HidePet()
        {
            if (_petWindow == null)
            {
                return;
            }
            CancelHandover();
            _petWindow.HideBubble();
            _petWindow.Hide();
            foreach (PetWindow guest in _partyGuests.Values)
            {
                guest.HideBubble();
                guest.Hide();
            }
        }

        private void ShowPet()
        {
            if (_petWindow != null && !_petWindow.IsVisible)
            {
                _petWindow.Show();
                foreach (PetWindow guest in _partyGuests.Values) guest.Show();
            }
        }

        private void TogglePetVisibility()
        {
            if (_petWindow == null)
            {
                return;
            }
            if (_petWindow.IsVisible)
            {
                HidePet();
            }
            else
            {
                ShowPet();
            }
        }

        private void ExitApp()
        {
            if (_exiting)
            {
                return;
            }
            _exiting = true;
            CancelHandover();

            try
            {
                if (_greetTimer != null)
                {
                    _greetTimer.Stop();
                }
                if (_dashboard != null)
                {
                    _dashboard.PrepareForExit();
                    _dashboard.Close();
                }
                if (_petWindow != null)
                {
                    _petWindow.PersistCurrentState();
                    _petWindow.Close();
                }
            }
            catch (Exception ex)
            {
                AppLog.Write("退出时清理窗口失败。", ex);
            }
            finally
            {
                Cleanup();
            }
            Shutdown();
        }

        private void Cleanup()
        {
            if (_cleaned)
            {
                return;
            }
            _cleaned = true;
            CancelHandover();
            if (_greetTimer != null) _greetTimer.Stop();
            _partyTimer.Tick -= GreetNext;
            EndParty();
            try
            {
                if (_tray != null)
                {
                    _tray.Dispose();
                    _tray = null;
                }
            }
            catch (Exception ex)
            {
                AppLog.Write("释放托盘图标失败。", ex);
            }
            try
            {
                if (_session != null)
                {
                    _session.Shutdown();
                }
            }
            catch (Exception ex)
            {
                AppLog.Write("保存桌宠状态失败。", ex);
            }
        }

        protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
        {
            base.OnSessionEnding(e);
            if (e.Cancel) return;
            CancelHandover();
            EndParty();
            try
            {
                if (_petWindow != null)
                {
                    _petWindow.PersistCurrentState();
                }
                if (_session != null)
                {
                    _session.SaveAll();
                }
            }
            catch (Exception ex)
            {
                AppLog.Write("系统注销前保存失败。", ex);
            }
        }

        protected override void OnExit(ExitEventArgs e)
        {
            Cleanup();
            base.OnExit(e);
        }

        private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            AppLog.Write("界面线程发生未处理异常。", e.Exception);
            e.Handled = true;
            try
            {
                MessageBox.Show("栖宠遇到了一个小问题，已经记录到日志里。\n\n" + e.Exception.Message, "栖宠 PetNook", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            catch
            {
                // 忽略弹窗失败。
            }
        }
    }
}
