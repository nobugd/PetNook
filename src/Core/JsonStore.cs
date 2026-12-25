using System;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace PetNook.Core
{
    public static class DataPaths
    {
        public static string DataDirectory
        {
            get
            {
                string overridden = Environment.GetEnvironmentVariable("PETNOOK_DATA_DIR");
                if (!string.IsNullOrWhiteSpace(overridden))
                {
                    return overridden;
                }
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PetNook");
            }
        }

        public static string AssetsDirectory
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets"); }
        }

        public static string PetsDirectory
        {
            get { return Path.Combine(AssetsDirectory, "Pets"); }
        }

        public static string IconPath
        {
            get { return Path.Combine(AssetsDirectory, "app.ico"); }
        }
    }

    public static class JsonCodec
    {
        private static readonly JavaScriptSerializer Serializer = CreateSerializer();

        private static JavaScriptSerializer CreateSerializer()
        {
            JavaScriptSerializer s = new JavaScriptSerializer();
            s.MaxJsonLength = 4 * 1024 * 1024;
            s.RecursionLimit = 32;
            return s;
        }

        public static string Serialize(object value)
        {
            return Serializer.Serialize(value);
        }

        public static T Deserialize<T>(string json) where T : class
        {
            return Serializer.Deserialize<T>(json);
        }
    }

    public static class DataStore
    {
        public static AppSettings LoadSettings()
        {
            string path = Path.Combine(DataPaths.DataDirectory, "settings.json");
            try
            {
                if (File.Exists(path))
                {
                    AppSettings loaded = JsonCodec.Deserialize<AppSettings>(File.ReadAllText(path, Encoding.UTF8));
                    if (loaded != null)
                    {
                        loaded.Normalize();
                        return loaded;
                    }
                }
            }
            catch (Exception ex)
            {
                AppLog.Write("读取 settings.json 失败，已使用默认设置。", ex);
            }
            AppSettings defaults = new AppSettings();
            defaults.Normalize();
            return defaults;
        }

        public static PetStateData LoadState()
        {
            string path = Path.Combine(DataPaths.DataDirectory, "pet-state.json");
            try
            {
                if (File.Exists(path))
                {
                    PetStateData loaded = JsonCodec.Deserialize<PetStateData>(File.ReadAllText(path, Encoding.UTF8));
                    if (loaded != null)
                    {
                        return loaded;
                    }
                }
            }
            catch (Exception ex)
            {
                AppLog.Write("读取 pet-state.json 失败，已使用初始状态。", ex);
            }
            return new PetStateData();
        }

        public static bool SaveSettings(AppSettings settings)
        {
            return TryWrite(Path.Combine(DataPaths.DataDirectory, "settings.json"), JsonCodec.Serialize(settings), "settings.json");
        }

        public static bool SaveState(PetStateData state)
        {
            return TryWrite(Path.Combine(DataPaths.DataDirectory, "pet-state.json"), JsonCodec.Serialize(state), "pet-state.json");
        }

        private static bool TryWrite(string path, string content, string label)
        {
            try
            {
                string directory = Path.GetDirectoryName(path);
                if (!Directory.Exists(directory))
                {
                    Directory.CreateDirectory(directory);
                }
                string temp = path + ".tmp";
                File.WriteAllText(temp, content, new UTF8Encoding(false));
                if (File.Exists(path))
                {
                    File.Replace(temp, path, null);
                }
                else
                {
                    File.Move(temp, path);
                }
                return true;
            }
            catch (Exception ex)
            {
                AppLog.Write("写入 " + label + " 失败。", ex);
                return false;
            }
        }
    }

    public static class AppLog
    {
        private static readonly object Gate = new object();

        public static void Write(string message, Exception ex)
        {
            try
            {
                lock (Gate)
                {
                    string dir = DataPaths.DataDirectory;
                    if (!Directory.Exists(dir))
                    {
                        Directory.CreateDirectory(dir);
                    }
                    string line = "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "] " + message;
                    if (ex != null)
                    {
                        line += Environment.NewLine + ex;
                    }
                    File.AppendAllText(Path.Combine(dir, "petnook.log"), line + Environment.NewLine, new UTF8Encoding(false));
                }
            }
            catch
            {
                // 日志失败不能影响桌宠本身。
            }
        }
    }
}
