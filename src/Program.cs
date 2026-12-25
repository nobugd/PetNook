using System;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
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

            _petWindow = new PetWindow(_session);
            _petWindow.OpenDashboardRequested += delegate { ShowDashboard(); };
            _petWindow.HideRequested += delegate { HidePet(); };
            _petWindow.ExitRequested += delegate { ExitApp(); };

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
            _greetTimer.Interval = TimeSpan.FromMilliseconds(700);
            _greetTimer.Tick += delegate
            {
                _greetTimer.Stop();
                _session.Greet();
            };
            _greetTimer.Start();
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
            _petWindow.HideBubble();
            _petWindow.Hide();
        }

        private void ShowPet()
        {
            if (_petWindow != null && !_petWindow.IsVisible)
            {
                _petWindow.Show();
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
