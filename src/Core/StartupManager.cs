using System;
using System.Diagnostics;
using System.Reflection;
using Microsoft.Win32;

namespace PetNook.Core
{
    /// <summary>当前用户的开机自启项（HKCU Run），不需要管理员权限。</summary>
    public static class StartupManager
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "PetNook";

        private static string _cachedExecutable;

        public static string ExecutablePath
        {
            get
            {
                if (!string.IsNullOrEmpty(_cachedExecutable))
                {
                    return _cachedExecutable;
                }
                try
                {
                    _cachedExecutable = Process.GetCurrentProcess().MainModule.FileName;
                }
                catch
                {
                    try
                    {
                        _cachedExecutable = Assembly.GetEntryAssembly().Location;
                    }
                    catch
                    {
                        _cachedExecutable = string.Empty;
                    }
                }
                return _cachedExecutable;
            }
        }

        public static bool Set(bool enabled)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKeyPath))
                {
                    if (key == null)
                    {
                        return false;
                    }
                    if (enabled)
                    {
                        string exe = ExecutablePath;
                        if (string.IsNullOrWhiteSpace(exe))
                        {
                            return false;
                        }
                        key.SetValue(ValueName, "\"" + exe + "\"", RegistryValueKind.String);
                    }
                    else
                    {
                        key.DeleteValue(ValueName, false);
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                AppLog.Write("更新开机启动项失败。", ex);
                return false;
            }
        }

        public static void RefreshIfEnabled(AppSettings settings)
        {
            if (settings != null && settings.LaunchAtStartup)
            {
                // 程序被移动过位置时，顺手把启动项里的路径更新到当前 exe。
                Set(true);
            }
        }
    }
}
