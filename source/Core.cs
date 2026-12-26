using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Serialization;

namespace Ra2Launcher
{
    public class ModEntry
    {
        public string Name = "";
        public string Folder = "";      // empty for the Steam entry
        public string Exe = "";         // file name inside Folder, or a steam:// address
        public string Args = "";
        [XmlIgnore] public bool IsSteam { get { return Exe.StartsWith("steam://", StringComparison.OrdinalIgnoreCase); } }
    }

    public class Config
    {
        public string CleanGame = "";
        public string ModsFolder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Mods");
        public List<ModEntry> Mods = new List<ModEntry>();
    }

    /// <summary>A problem to show the user as it is, without technical detail.</summary>
    public class UserError : Exception { public UserError(string m) : base(m) { } }

    public class Core
    {
        readonly string file;
        public Config Config;
        public Action<string, int> Progress = delegate { };

        public Core(string configFile)
        {
            file = configFile;
            if (File.Exists(file))
                using (var s = File.OpenRead(file)) Config = (Config)new XmlSerializer(typeof(Config)).Deserialize(s);
            else Config = new Config();
        }

        public void Save()
        {
            // Write to a second file first, so a crash can't leave a half-written list.
            string tmp = file + ".tmp";
            using (var s = File.Create(tmp)) new XmlSerializer(typeof(Config)).Serialize(s, Config);
            if (File.Exists(file)) File.Replace(tmp, file, null); else File.Move(tmp, file);
        }

        // ---------- first start and settings ----------

        public const string SteamAddress = "steam://rungameid/2229850";
        const string SteamFolder = @"steamapps\common\Command & Conquer Red Alert II";

        /// <summary>Looks for the game in every Steam library; returns "" if it isn't there.</summary>
        public static string FindSteamGame(string steam)
        {
            if (string.IsNullOrEmpty(steam)) return "";
            var libraries = new List<string> { steam.Replace('/', '\\') };
            string vdf = Path.Combine(libraries[0], @"steamapps\libraryfolders.vdf");
            if (File.Exists(vdf))
                foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
                    libraries.Add(m.Groups[1].Value.Replace(@"\\", @"\"));
            foreach (var l in libraries)
            {
                string game = Path.Combine(l, SteamFolder);
                if (Directory.Exists(game) && IsFullGame(game)) return Path.GetFullPath(game);
            }
            return "";
        }

        /// <summary>Fills in the settings the first time the launcher starts.</summary>
        public void FirstStart(string steam)
        {
            if (File.Exists(file)) return;
            string game = FindSteamGame(steam);
            if (game != "") { Config.CleanGame = game; AddOriginal(); }
            Save();
        }

        public void ChangeFolders(string game, string mods)
        {
            if (!Path.IsPathRooted(mods)) throw new UserError("Choose a full path for the mods folder.");
            if (game != "")
            {
                if (!Directory.Exists(game) || !IsFullGame(game))
                    throw new UserError("Red Alert 2 with Yuri's Revenge wasn't found in:\n" + game);
                if (IsInside(mods, game)) throw new UserError("The mods folder can't be inside the clean game folder.");
            }
            bool changed = !game.Equals(Config.CleanGame, StringComparison.OrdinalIgnoreCase);
            Config.CleanGame = game; Config.ModsFolder = mods;
            if (changed && game != "") AddOriginal();
            Save();
        }

        void AddOriginal()
        {
            bool steam = Config.CleanGame.TrimEnd('\\').EndsWith(SteamFolder, StringComparison.OrdinalIgnoreCase);
            var m = new ModEntry { Name = steam ? "Red Alert 2 / Yuri's Revenge" : "Yuri's Revenge" };
            if (steam) m.Exe = SteamAddress; else { m.Folder = Config.CleanGame; GuessStart(m.Folder, m); }
            if (Config.Mods.Any(x => x.Name == m.Name || (steam && x.IsSteam))) return;
            Config.Mods.Insert(0, m);
        }

        // ---------- looking at folders ----------

        /// <summary>Zips often wrap everything in one folder; step inside it.</summary>
        public static string FindRoot(string dir)
        {
            while (true)
            {
                var dirs = Directory.GetDirectories(dir);
                if (dirs.Length != 1 || Directory.GetFiles(dir).Any(f => !IsNote(f))) return dir;
                dir = dirs[0];
            }
        }

        static bool IsNote(string f)
        {
            string e = Path.GetExtension(f).ToLowerInvariant();
            return e == ".txt" || e == ".md" || e == ".url" || e == ".pdf" || e == ".rtf";
        }

        public static bool IsFullGame(string dir)
        {
            return new[] { "gamemd.exe", "ra2.mix", "ra2md.mix", "language.mix" }.All(f => File.Exists(Path.Combine(dir, f)));
        }

        static readonly string[] ModTypes = { ".mix", ".ini", ".csf", ".dll", ".map", ".mpr", ".yrm", ".yro", ".mmx", ".shp", ".vxl", ".bag", ".idx", ".fnt" };

        public static bool LooksLikeMod(string dir)
        {
            return Directory.GetFiles(dir).Any(f => ModTypes.Contains(Path.GetExtension(f).ToLowerInvariant()));
        }

        public static string[] Programs(string dir)
        {
            return Directory.GetFiles(dir).Where(f => { string e = Path.GetExtension(f).ToLowerInvariant(); return e == ".exe" || e == ".bat"; })
                .Select(Path.GetFileName).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToArray();
        }

        /// <summary>Best guess at what starts the mod: its own client, then Syringe (Ares/Phobos), then the normal game.</summary>
        public static void GuessStart(string dir, ModEntry m)
        {
            var p = Programs(dir);
            Func<string, string> has = n => p.FirstOrDefault(f => f.Equals(n, StringComparison.OrdinalIgnoreCase));
            m.Args = "";
            m.Exe = p.FirstOrDefault(f => f.EndsWith("client.exe", StringComparison.OrdinalIgnoreCase) || f.EndsWith("launcher.exe", StringComparison.OrdinalIgnoreCase));
            if (m.Exe != null) return;
            m.Exe = has("Syringe.exe");
            if (m.Exe != null) { m.Args = "\"gamemd.exe\" -CD"; return; }
            m.Exe = has("RA2MD.exe") ?? has("gamemd.exe") ?? p.FirstOrDefault() ?? "";
        }

        // ---------- safety checks ----------

        static string Norm(string p) { return Path.GetFullPath(p).TrimEnd('\\') + "\\"; }

        public static bool IsInside(string path, string parent)
        {
            if (string.IsNullOrEmpty(path) || string.IsNullOrEmpty(parent)) return false;
            return Norm(path).StartsWith(Norm(parent), StringComparison.OrdinalIgnoreCase);
        }

        string NewFolder(string name)
        {
            CheckName(name);
            string dest = Path.Combine(Config.ModsFolder, name);
            if (IsInside(dest, Config.CleanGame)) throw new UserError("The mods folder can't be inside the clean game folder.");
            if (Directory.Exists(dest) || File.Exists(dest)) throw new UserError("There is already a folder called \"" + name + "\" in " + Config.ModsFolder + ". Pick another name.");
            return dest;
        }

        public void CheckName(string name)
        {
            if (string.IsNullOrWhiteSpace(name) || name != name.Trim() || name.EndsWith(".") || name.StartsWith(".") ||
                name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                throw new UserError("That name can't be used as a folder name. Avoid \\ / : * ? \" < > | and dots at the start or end.");
            if (Config.Mods.Any(m => m.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
                throw new UserError("There is already a mod called \"" + name + "\" in the list.");
        }

        void NeedSpace(long bytes)
        {
            long free = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(Config.ModsFolder))).AvailableFreeSpace;
            if (free < bytes + (1L << 30))
                throw new UserError("Not enough free space: this needs about " + (bytes >> 20) + " MB plus 1 GB spare.");
        }

        void CheckCleanGame()
        {
            if (Config.CleanGame == "" || !Directory.Exists(Config.CleanGame) || !IsFullGame(Config.CleanGame))
                throw new UserError("The clean game wasn't found. Open Settings and choose the folder with your unmodded Red Alert 2.");
            string[] signs = { "Ares.dll", "Phobos.dll", "Syringe.exe" };
            string found = signs.FirstOrDefault(f => File.Exists(Path.Combine(Config.CleanGame, f)));
            if (found != null)
                throw new UserError("The clean game folder contains " + found + ", so a mod seems to be installed in it. Restore it first.");
        }

        // ---------- adding ----------

        public ModEntry AddZip(string zip, string name)
        {
            string dest = NewFolder(name);
            return InStaging(delegate(string stage)
            {
                string raw = Path.Combine(stage, "zip");
                Unzip(zip, raw);
                return Install(FindRoot(raw), true, stage, dest, name);
            });
        }

        public ModEntry AddFolder(string folder, string name)
        {
            if (IsInside(folder, Config.CleanGame) || IsInside(Config.CleanGame, folder))
                throw new UserError("That is the clean game folder. It is kept free of mods, so pick the mod's own folder.");
            string root = FindRoot(folder);
            if (IsFullGame(root))
            {
                CheckName(name);
                return Register(root, name);    // already playable: use it where it is
            }
            string dest = NewFolder(name);
            return InStaging(stage => Install(root, false, stage, dest, name));
        }

        /// <summary>A fresh copy of the clean game, for mods that come as an installer.</summary>
        public ModEntry AddCleanCopy(string name)
        {
            string dest = NewFolder(name);
            CheckCleanGame();
            return InStaging(delegate(string stage)
            {
                string game = Path.Combine(stage, "game");
                CopyTree(Config.CleanGame, game, "Copying the clean game");
                Directory.Move(game, dest);
                return Register(dest, name);
            });
        }

        ModEntry Install(string root, bool ownFiles, string stage, string dest, string name)
        {
            if (IsFullGame(root) && ownFiles) { Directory.Move(root, dest); return Register(dest, name); }
            if (!LooksLikeMod(root))
                throw new UserError(Programs(root).Length > 0
                    ? "This looks like an installer, not mod files. Use \"Clean copy\" to make a game folder for it, then run the installer yourself and point it at that folder."
                    : "No mod files (.mix, .ini, .dll and so on) were found at the top level, so nothing was added.");
            CheckCleanGame();
            string game = Path.Combine(stage, "game");
            CopyTree(Config.CleanGame, game, "Copying the clean game");
            CopyTree(root, game, "Adding the mod's files");
            Directory.Move(game, dest);
            return Register(dest, name);
        }

        ModEntry Register(string folder, string name)
        {
            var m = new ModEntry { Name = name, Folder = folder };
            GuessStart(folder, m);
            Config.Mods.Add(m);
            Save();
            return m;
        }

        // Work happens in a temporary folder that only gets its final name when everything succeeded.
        ModEntry InStaging(Func<string, ModEntry> work)
        {
            Directory.CreateDirectory(Config.ModsFolder);
            string stage = Path.Combine(Config.ModsFolder, ".adding-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(stage);
            try { return work(stage); }
            finally { try { DeleteStage(stage); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        }

        static void DeleteStage(string stage)
        {
            foreach (var f in Directory.GetFiles(stage, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal);
            Directory.Delete(stage, true);
        }

        void Unzip(string zip, string to)
        {
            Directory.CreateDirectory(to);
            ZipArchive a;
            try { a = ZipFile.OpenRead(zip); }
            catch (InvalidDataException) { throw new UserError("That file isn't a readable .zip. For .rar or .7z, extract it yourself and add the folder."); }
            using (a)
            {
                long total = a.Entries.Sum(e => e.Length), done = 0;
                NeedSpace(total);
                foreach (var e in a.Entries)
                {
                    string path = Path.GetFullPath(Path.Combine(to, e.FullName));
                    if (!IsInside(path, to)) throw new UserError("This zip tries to write outside its own folder, so it was refused.");
                    if (e.FullName.EndsWith("/") || e.FullName.EndsWith("\\")) { Directory.CreateDirectory(path); continue; }
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    e.ExtractToFile(path, false);
                    done += e.Length;
                    Progress("Extracting", Percent(done, total));
                }
            }
        }

        void CopyTree(string from, string to, string label)
        {
            var files = new DirectoryInfo(from).GetFiles("*", SearchOption.AllDirectories);
            long total = files.Sum(f => f.Length), done = 0;
            NeedSpace(total);
            int skip = Path.GetFullPath(from).TrimEnd('\\').Length + 1;
            foreach (var f in files)
            {
                string path = Path.Combine(to, f.FullName.Substring(skip));
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                f.CopyTo(path, true);
                File.SetAttributes(path, FileAttributes.Normal);
                done += f.Length;
                Progress(label, Percent(done, total));
            }
        }

        static int Percent(long done, long total) { return total == 0 ? 100 : (int)(done * 100 / total); }

        // ---------- playing ----------

        public static ProcessStartInfo StartInfo(ModEntry m)
        {
            if (m.IsSteam) return new ProcessStartInfo(m.Exe) { UseShellExecute = true };
            string exe = Path.Combine(m.Folder, m.Exe ?? "");
            if (string.IsNullOrEmpty(m.Exe) || !File.Exists(exe))
                throw new UserError("Can't find what to start:\n" + exe + "\n\nUse Edit to choose the right program.");
            return new ProcessStartInfo(exe, m.Args) { WorkingDirectory = m.Folder, UseShellExecute = true };
        }
    }
}
