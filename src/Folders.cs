using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Win32;

namespace ModProfiles
{
    /// <summary>
    /// Where the game and its saves are. Both are looked up each time the program starts, unless the player has set a folder by hand;
    /// only those are written down, in data\settings.xml.
    /// </summary>
    public class Folders
    {
        public readonly string Data; string _docs, _game; readonly Func<string> _findDocs, _findGame;
        public Folders(string data, Func<string> findDocs, Func<string> findGame)
        {
            Data = data; _findDocs = findDocs; _findGame = findGame;
            try { if (File.Exists(FileName)) { var r = XDocument.Load(FileName).Root; _docs = (string)r.Attribute("saves"); _game = (string)r.Attribute("game"); } } catch (System.Xml.XmlException) { } // then we look them up
        }
        string FileName { get { return Path.Combine(Data, "settings.xml"); } }

        public string FoundDocs { get { return _findDocs(); } }
        public string FoundGame { get { return _findGame(); } }
        public string Docs { get { return _docs ?? FoundDocs; } }
        /// <summary>Null when there is no game there. A folder set by hand is never quietly replaced by another.</summary>
        public string Game { get { return _game == null ? FoundGame : AsGame(_game); } }
        public string GameAsSet { get { return _game ?? FoundGame; } }

        public static bool Same(string a, string b) { return string.Equals(Plain(a), Plain(b), StringComparison.OrdinalIgnoreCase); }
        static string Plain(string p) { if (string.IsNullOrWhiteSpace(p)) return ""; try { p = Path.GetFullPath(p.Trim().Trim('"')); } catch (Exception) { return p; } return p.Length > 3 ? p.TrimEnd('\\', '/') : p; }

        /// <summary>The game's folder at or just above a chosen one, or null: choosing its Modules or bin folder is fine too.</summary>
        public static string AsGame(string path) { return Up(path, p => File.Exists(Path.Combine(p, "Modules", "Native", "SubModule.xml"))); }
        /// <summary>The game's folder in Documents at or just above a chosen one, or null: choosing Game Saves is fine too.</summary>
        public static string AsDocs(string path) { return Up(path, p => File.Exists(Path.Combine(p, "Configs", "LauncherData.xml"))); }
        static string Up(string path, Func<string, bool> ok)
        {
            var p = Plain(path); bool full = false; try { full = p != "" && Path.IsPathRooted(p) && Path.IsPathRooted(path.Trim().Trim('"')); } catch (ArgumentException) { } if (!full) return null;
            for (int i = 0; i < 3 && !string.IsNullOrEmpty(p); i++) { if (ok(p)) return p; p = Path.GetDirectoryName(p); }
            return null;
        }

        /// <summary>Writes the choice down. A folder that we also find ourselves isn't written, so it follows when it moves.</summary>
        public void Set(string docs, string game)
        {
            _docs = docs == null || Same(docs, FoundDocs) ? null : docs; _game = game == null || Same(game, FoundGame) ? null : game;
            Engine.WriteSafely(FileName, new XDocument(new XElement("Settings", _docs == null ? null : new XAttribute("saves", _docs), _game == null ? null : new XAttribute("game", _game))).ToString(), false);
        }

        /// <summary>The game's folder as Steam knows it, or null.</summary>
        public static string FindGame()
        {
            var places = new List<string>();
            try { using (var k = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64).OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Steam App 261550")) if (k != null) places.Add(k.GetValue("InstallLocation") as string); } catch (Exception) { }
            try
            {
                string steam; using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam")) steam = k == null ? null : k.GetValue("SteamPath") as string;
                if (steam != null) foreach (Match m in Regex.Matches(File.ReadAllText(Path.Combine(steam, "steamapps", "libraryfolders.vdf")), "\"path\"\\s+\"([^\"]+)\"")) places.Add(Path.Combine(m.Groups[1].Value.Replace("\\\\", "\\"), "steamapps", "common", "Mount & Blade II Bannerlord"));
            }
            catch (Exception) { }
            return places.FirstOrDefault(p => !string.IsNullOrEmpty(p) && Directory.Exists(Path.Combine(p, "Modules", "Native")));
        }
    }

    public partial class Engine
    {
        /// <summary>Versions that would stay behind in the old game folder, or 0.</summary>
        public int VersionsLeftBehind(string game)
        {
            if (Game == null || Folders.Same(Game, game) || !Directory.Exists(VersionsDir) || game != null && Directory.Exists(Path.Combine(game, "Mod Versions"))) return 0;
            return Subfolders(VersionsDir).Where(d => !Path.GetFileName(d).StartsWith("_")).Sum(d => Subfolders(d).Length);
        }

        /// <summary>
        /// Points the program at other folders and gives back the engine that works there. Moves nothing. With separate saves the other
        /// profiles' saves lie beside the game's own, so the saves folder can only change to where those are too.
        /// </summary>
        public Engine ChangeFolders(Folders to, string docs, string game)
        {
            RequireClosed(); RequireNoJournal(); var now = Path.GetDirectoryName(LiveSaves); bool moved = !Folders.Same(now, docs);
            if (Folders.AsDocs(docs) == null) throw new UserError("There is no Bannerlord mod list in\n" + docs + "\nNothing was changed.");
            if (game != null && Folders.AsGame(game) == null) throw new UserError("Bannerlord isn't in\n" + game + "\nNothing was changed.");
            if (moved && SeparateSaves && !Directory.Exists(Path.Combine(docs, "Profile Saves")) && Directory.Exists(ParkedSaves) && Subfolders(ParkedSaves).Any(d => SaveFiles(d).Length > 0))
                throw new UserError("Your other profiles' saves are still in\n" + ParkedSaves + "\n\nMove that \"Profile Saves\" folder into the new folder first, or those profiles would lose sight of their saves. Nothing was changed.");
            // the last switch belongs to the old folder, so it can't be undone in the new one
            if (moved) { WriteSafely(StateFile, StateText(ActiveKey, SeparateSaves, null, null), false); LoadState(); }
            to.Set(docs, game);
            return new Engine(to.Docs, Data, _running, to.Game) { Recycle = Recycle, Probe = Probe };
        }
    }
}
