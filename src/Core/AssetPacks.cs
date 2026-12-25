using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Media.Imaging;

namespace PetNook.Core
{
    /// <summary>
    /// 管理内置的 3+1 只桌宠形象，并扫描 Assets/Pets 下的扩展素材包。
    /// 文件夹名称以 "_" 或 "." 开头时会被忽略，方便放模板或草稿。
    /// </summary>
    public sealed class PackStore
    {
        private sealed class PackManifest
        {
            public string id { get; set; }
            public string name { get; set; }
            public string description { get; set; }
            public double? displayScale { get; set; }
            public double? offsetX { get; set; }
            public double? offsetY { get; set; }
            public Dictionary<string, AnimationManifest> animations { get; set; }
        }

        private sealed class AnimationManifest
        {
            public string[] frames { get; set; }
            public double? frameDurationMs { get; set; }
            public bool? loop { get; set; }
            public string fallback { get; set; }
        }

        public List<PetPack> Packs { get; private set; }
        public List<string> Warnings { get; private set; }
        public string DirectoryPath { get; private set; }

        public int BuiltinCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < Packs.Count; i++)
                {
                    if (Packs[i].IsBuiltin)
                    {
                        count++;
                    }
                }
                return count;
            }
        }

        public int ExternalCount
        {
            get { return Packs.Count - BuiltinCount; }
        }

        public PackStore()
        {
            Packs = new List<PetPack>();
            Warnings = new List<string>();
            DirectoryPath = DataPaths.PetsDirectory;
            AddBuiltinPacks();
        }

        private void AddBuiltinPacks()
        {
            Packs.Add(PetPack.CreateButterBear());
            Packs.Add(PetPack.CreateSquidward());
            Packs.Add(PetPack.CreateCapybara());
            Packs.Add(PetPack.CreateBuiltin());
        }

        public PetPack Find(string id)
        {
            if (!string.IsNullOrEmpty(id))
            {
                foreach (PetPack pack in Packs)
                {
                    if (string.Equals(pack.Id, id, StringComparison.OrdinalIgnoreCase))
                    {
                        return pack;
                    }
                }
            }
            return Packs[0];
        }

        public void Rescan()
        {
            Packs.Clear();
            Warnings.Clear();
            AddBuiltinPacks();

            try
            {
                if (!Directory.Exists(DirectoryPath))
                {
                    Directory.CreateDirectory(DirectoryPath);
                }
            }
            catch (Exception ex)
            {
                Warnings.Add("无法创建素材目录：" + ex.Message);
                return;
            }

            string[] directories;
            try
            {
                directories = Directory.GetDirectories(DirectoryPath);
            }
            catch (Exception ex)
            {
                Warnings.Add("无法读取素材目录：" + ex.Message);
                return;
            }
            Array.Sort(directories, StringComparer.OrdinalIgnoreCase);

            foreach (string directory in directories)
            {
                string folderName = Path.GetFileName(directory);
                if (folderName.StartsWith("_", StringComparison.Ordinal)
                    || folderName.StartsWith(".", StringComparison.Ordinal)
                    || PetPack.IsReservedId(folderName))
                {
                    continue;
                }

                string manifestPath = Path.Combine(directory, "pet.json");
                if (!File.Exists(manifestPath))
                {
                    Warnings.Add("「" + folderName + "」缺少 pet.json，已跳过。");
                    continue;
                }

                try
                {
                    PetPack pack = LoadPack(directory, manifestPath, folderName);
                    if (pack == null)
                    {
                        continue;
                    }
                    bool duplicate = false;
                    foreach (PetPack existing in Packs)
                    {
                        if (string.Equals(existing.Id, pack.Id, StringComparison.OrdinalIgnoreCase))
                        {
                            duplicate = true;
                            break;
                        }
                    }
                    if (duplicate)
                    {
                        Warnings.Add("「" + folderName + "」的 id 与已有素材包重复，已跳过。");
                        continue;
                    }
                    Packs.Add(pack);
                }
                catch (Exception ex)
                {
                    Warnings.Add("「" + folderName + "」加载失败：" + ex.Message);
                }
            }
        }

        private PetPack LoadPack(string directory, string manifestPath, string folderName)
        {
            string json = File.ReadAllText(manifestPath, System.Text.Encoding.UTF8);
            PackManifest manifest = JsonCodec.Deserialize<PackManifest>(json);
            if (manifest == null || manifest.animations == null || manifest.animations.Count == 0)
            {
                Warnings.Add("「" + folderName + "」的 pet.json 里没有 animations。");
                return null;
            }

            string id = string.IsNullOrWhiteSpace(manifest.id) ? folderName : manifest.id.Trim();
            if (PetPack.IsReservedId(id))
            {
                Warnings.Add("「" + folderName + "」使用了内置保留 id「" + id + "」，已跳过。");
                return null;
            }

            PetPack pack = new PetPack();
            pack.Id = id;
            pack.Name = string.IsNullOrWhiteSpace(manifest.name) ? folderName : manifest.name.Trim();
            pack.DefaultPetName = pack.Name;
            pack.Description = manifest.description ?? string.Empty;
            pack.DirectoryPath = directory;
            pack.IsBuiltin = false;
            pack.CharacterKind = PetCharacterKind.ExternalPack;
            pack.DisplayScale = Clamp(manifest.displayScale ?? 1.0, 0.3, 3.0);
            pack.OffsetX = Clamp(manifest.offsetX ?? 0.0, -500.0, 500.0);
            pack.OffsetY = Clamp(manifest.offsetY ?? 0.0, -500.0, 500.0);

            string fullDirectory = Path.GetFullPath(directory);
            if (!fullDirectory.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal))
            {
                fullDirectory += Path.DirectorySeparatorChar;
            }

            foreach (KeyValuePair<string, AnimationManifest> pair in manifest.animations)
            {
                if (pair.Value == null || pair.Value.frames == null || pair.Value.frames.Length == 0)
                {
                    continue;
                }

                PetAnimation anim = new PetAnimation();
                anim.FrameDurationMs = Clamp(pair.Value.frameDurationMs ?? 160.0, 40.0, 5000.0);
                anim.Loop = pair.Value.loop ?? true;
                anim.Fallback = string.IsNullOrWhiteSpace(pair.Value.fallback) ? "idle" : pair.Value.fallback.Trim();

                for (int i = 0; i < pair.Value.frames.Length; i++)
                {
                    string relative = pair.Value.frames[i];
                    if (string.IsNullOrWhiteSpace(relative))
                    {
                        continue;
                    }
                    string framePath = Path.GetFullPath(Path.Combine(directory, relative.Replace('/', Path.DirectorySeparatorChar)));
                    if (!framePath.StartsWith(fullDirectory, StringComparison.OrdinalIgnoreCase))
                    {
                        Warnings.Add("「" + folderName + "」的 " + pair.Key + " 引用了素材目录之外的文件，已忽略：" + relative);
                        continue;
                    }
                    if (!File.Exists(framePath))
                    {
                        Warnings.Add("「" + folderName + "」缺少帧文件：" + relative);
                        continue;
                    }
                    LoadFrames(framePath, anim.Frames);
                }

                if (anim.Frames.Count > 0)
                {
                    pack.Animations[pair.Key.Trim()] = anim;
                }
            }

            if (pack.Animations.Count == 0)
            {
                Warnings.Add("「" + folderName + "」没有可用的帧图。");
                return null;
            }
            return pack;
        }

        private static void LoadFrames(string path, List<BitmapSource> target)
        {
            string extension = Path.GetExtension(path).ToLowerInvariant();
            Uri uri = new Uri(path, UriKind.Absolute);

            if (extension == ".gif")
            {
                GifBitmapDecoder decoder = new GifBitmapDecoder(uri, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                foreach (BitmapFrame frame in decoder.Frames)
                {
                    BitmapSource source = frame;
                    if (source.CanFreeze)
                    {
                        source.Freeze();
                    }
                    target.Add(source);
                }
                return;
            }

            BitmapImage image = new BitmapImage();
            image.BeginInit();
            image.UriSource = uri;
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            image.EndInit();
            if (image.CanFreeze)
            {
                image.Freeze();
            }
            target.Add(image);
        }

        private static double Clamp(double value, double min, double max)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
            {
                return min <= 0 && max >= 0 ? 0.0 : min;
            }
            return value < min ? min : (value > max ? max : value);
        }
    }
}
