using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
using System.Xml;
using System.Xml.Linq;

namespace ModProfiles
{
    /// <summary>A problem to show to the player in plain words.</summary>
    public class UserError : Exception { public UserError(string m, Exception inner = null) : base(m, inner) { } }

    /// <summary>Windows does not let this program change the game's documents folder.</summary>
    public class BlockedError : UserError { public BlockedError(Exception inner) : base("Windows does not let this program change the game's saves and mod list. Nothing was changed.", inner) { } }

    public class Mod
    {
        public string Id; public bool On; public string Version = "";
        /// <summary>The version this profile uses, once the mod has had more than one. Null: whichever is installed.</summary>
        public string Use;
        public Mod Copy() { return (Mod)MemberwiseClone(); }
    }

    public class Profile
    {
        public string Key;    // also the name of its folder of saves; never changes
        public string Name;
        public bool Pinned;   // kept with the order, not in the profile itself
        public List<Mod> Mods = new List<Mod>();
        public int OnCount { get { return Mods.Count(m => m.On); } }
    }

    public class SaveInfo
    {
        public string Path, Name, Character = "", Day = "";
        public DateTime Written; public long Size;
        public string Campaign = "", Level = "", Gold = "", Influence = "", Fiefs = "", Troops = "", Wounded = "", Prisoners = "", Food = "", Health = "", GameVersion = "";
        public List<string> Mods = new List<string>();
        public Dictionary<string, string> Versions = new Dictionary<string, string>();
    }

    /// <summary>One rename. For a mod's folder, Hash is that of its SubModule.xml and there is no backup.</summary>
    public class Move { public string From, To, Hash, Backup; public bool Folder; }

    /// <summary>
    /// Everything that touches files. A switch is a list of renames written to a journal first, so that a switch
    /// that is cut off can be put back. A save is only ever removed by DeleteSaves, when the player asks for it.
    /// </summary>
    public partial class Engine
    {
        public readonly string LauncherFile, LiveSaves, ParkedSaves, Data;
        readonly Func<string> _running;
        /// <summary>Called before every file change; the tests use it to cut a switch off.</summary>
        public Action<string> Step = s => { };

        public string ActiveKey { get; private set; }
        public bool SeparateSaves { get; private set; }
        public string PreviousKey { get; private set; }
        public string PreviousList { get; private set; }

        public Engine(string gameDocuments, string data, Func<string> running = null, string game = null)
        {
            LauncherFile = Path.Combine(gameDocuments, "Configs", "LauncherData.xml");
            LiveSaves = Path.Combine(gameDocuments, "Game Saves");
            ParkedSaves = Path.Combine(gameDocuments, "Profile Saves");
            Data = data; Game = game;
            _running = running ?? RunningGame;
            LoadState();
        }

        string ProfilesDir { get { return Path.Combine(Data, "profiles"); } }
        string StateFile { get { return Path.Combine(Data, "state.xml"); } }
        string JournalFile { get { return Path.Combine(Data, "unfinished_switch.xml"); } }
        string CopiesFile { get { return Path.Combine(Data, "copied_saves.txt"); } }
        public string BackupsDir { get { return Path.Combine(Data, "backups"); } }

        // ---- the game -------------------------------------------------------------------------------------------

        public static string RunningGame()
        {
            foreach (var p in Process.GetProcesses())
                using (p)
                {
                    string n; try { n = p.ProcessName; } catch (Exception) { continue; }
                    if (n.StartsWith("TaleWorlds.MountAndBlade.Launcher", StringComparison.OrdinalIgnoreCase) || n.StartsWith("Launcher.Native", StringComparison.OrdinalIgnoreCase)) return "The game's launcher is open";
                    if (n.StartsWith("Bannerlord", StringComparison.OrdinalIgnoreCase)) return "The game is running";
                }
            return null;
        }

        public string Busy() { return _running(); }

        void RequireClosed()
        {
            var r = _running();
            if (r != null) throw new UserError(r + ". Close the game and its launcher, then try again. Nothing was changed.");
        }

        /// <summary>Makes a file in the game's documents folder and removes it again; the tests replace it.</summary>
        public Action<string> Probe = folder => { using (new FileStream(Path.Combine(folder, "mod_profiles_" + Guid.NewGuid().ToString("N") + ".tmp"), FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.DeleteOnClose)) { } };

        /// <summary>Asked before any change there. Windows' Controlled folder access says "file not found" when it blocks a program.</summary>
        void RequireAllowed()
        {
            try { Probe(Path.GetDirectoryName(LiveSaves)); }
            catch (UnauthorizedAccessException e) { throw new BlockedError(e); }
            catch (FileNotFoundException e) { throw new BlockedError(e); }
        }

        // ---- small file helpers ---------------------------------------------------------------------------------

        internal static void WriteSafely(string file, string text, bool bom)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            var tmp = file + ".new";
            using (var f = new FileStream(tmp, FileMode.Create, FileAccess.Write))
            {
                var enc = new UTF8Encoding(bom); var b = enc.GetPreamble().Concat(enc.GetBytes(text)).ToArray();
                f.Write(b, 0, b.Length); f.Flush(true);
            }
            if (File.Exists(file)) File.Replace(tmp, file, null); else File.Move(tmp, file);
        }

        static string Xml(XDocument d)
        {
            var s = new MemoryStream();
            using (var w = XmlWriter.Create(s, new XmlWriterSettings { Indent = true, NewLineChars = "\r\n", Encoding = new UTF8Encoding(false) })) d.Save(w);
            return Encoding.UTF8.GetString(s.ToArray());
        }

        static string Hash(string file)
        {
            using (var h = SHA256.Create()) using (var f = File.OpenRead(file)) return BitConverter.ToString(h.ComputeHash(f));
        }

        static string FreeName(string path)
        {
            if (!File.Exists(path)) return path;
            for (int i = 2; ; i++)
            {
                var p = Path.Combine(Path.GetDirectoryName(path), Path.GetFileNameWithoutExtension(path) + "_" + i + Path.GetExtension(path));
                if (!File.Exists(p)) return p;
            }
        }

        static string Stamp() { return DateTime.Now.ToString("yyyy-MM-dd_HHmmss_fff"); }

        static string[] SaveFiles(string dir) { return Directory.Exists(dir) ? Directory.GetFiles(dir, "*.sav").OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToArray() : new string[0]; }

        string Parked(string key) { return Path.Combine(ParkedSaves, key); }

        // ---- our own state --------------------------------------------------------------------------------------

        void LoadState()
        {
            ActiveKey = PreviousKey = PreviousList = null; SeparateSaves = false;
            if (!File.Exists(StateFile)) return;
            var r = XDocument.Load(StateFile).Root;
            ActiveKey = (string)r.Attribute("active"); SeparateSaves = (bool?)r.Attribute("separateSaves") ?? false;
            PreviousKey = (string)r.Attribute("previous"); PreviousList = (string)r.Attribute("previousList");
        }

        static string StateText(string active, bool separate, string previous, string previousList)
        {
            // "written" makes every state different, so a repair can tell whether the switch got as far as writing it
            return Xml(new XDocument(new XElement("State", new XAttribute("written", Stamp()), active == null ? null : new XAttribute("active", active), new XAttribute("separateSaves", separate),
                previous == null ? null : new XAttribute("previous", previous), previousList == null ? null : new XAttribute("previousList", previousList))));
        }

        // ---- the launcher's list --------------------------------------------------------------------------------

        static List<Mod> ParseLauncher(XDocument d)
        {
            var sp = d.Root.Element("SingleplayerData");
            var mods = sp == null ? null : sp.Element("ModDatas");
            if (mods == null) throw new UserError("The launcher's file has no mod list in it. Open the launcher once, close it, and try again.");
            return mods.Elements("UserModData").Select(m => new Mod { Id = (string)m.Element("Id"), On = (string)m.Element("IsSelected") == "true", Version = (string)m.Element("LastKnownVersion") ?? "" }).ToList();
        }

        public List<Mod> CurrentList()
        {
            if (!File.Exists(LauncherFile)) throw new UserError("The game's mod list was not found. If you have never opened the game's launcher, open it once and close it again. Or choose the saves folder in Settings. Looked for:\n" + LauncherFile);
            return ParseLauncher(XDocument.Load(LauncherFile));
        }

        /// <summary>Two lists are the same when the same mods are on, in the same order.</summary>
        public static bool Same(IEnumerable<Mod> a, IEnumerable<Mod> b)
        {
            return a.Where(m => m.On).Select(m => m.Id).SequenceEqual(b.Where(m => m.On).Select(m => m.Id));
        }

        /// <summary>
        /// The launcher's file with the order and ticks of a profile. Everything else in the file stays as it is.
        /// Mods the profile doesn't know are kept, unticked, at the end.
        /// </summary>
        string LauncherTextFor(List<Mod> want, List<string> missing)
        {
            var d = XDocument.Load(LauncherFile); ParseLauncher(d);
            var box = d.Root.Element("SingleplayerData").Element("ModDatas");
            var have = new Dictionary<string, XElement>();
            foreach (var m in box.Elements("UserModData")) { var id = (string)m.Element("Id"); if (id != null && !have.ContainsKey(id)) have[id] = new XElement(m); }
            var result = new List<XElement>(); Dictionary<string, ModInfo> installed = null;
            foreach (var w in want)
            {
                XElement e;
                if (!have.TryGetValue(w.Id, out e))
                {   // the launcher hasn't seen it yet: write it down as the launcher would, if it is there
                    ModInfo i; if (installed == null) installed = Installed(); if (!installed.TryGetValue(w.Id, out i) || i.Multiplayer || result.Any(r => (string)r.Element("Id") == w.Id)) { if (w.On) missing.Add(w.Id); continue; }
                    e = new XElement("UserModData", new XElement("Id", w.Id), new XElement("LastKnownVersion", Full(i.Version)), new XElement("IsSelected", "false"));
                }
                have.Remove(w.Id); e.SetElementValue("IsSelected", w.On ? "true" : "false"); if (w.Use != null && VersionsOf(w.Id).Any(v => v.Version == w.Use)) e.SetElementValue("LastKnownVersion", Full(w.Use)); result.Add(e);
            }
            foreach (var m in box.Elements("UserModData"))
            {
                XElement e; var id = (string)m.Element("Id");
                if (id == null || !have.TryGetValue(id, out e)) continue;
                have.Remove(id); e.SetElementValue("IsSelected", "false"); result.Add(e);
            }
            box.ReplaceNodes(result);
            return Xml(d);
        }

        public List<string> MissingMods(Profile p) { var l = new List<string>(); LauncherTextFor(p.Mods, l); return l; }

        // ---- profiles -------------------------------------------------------------------------------------------

        public List<Profile> Profiles()
        {
            var l = new List<Profile>();
            if (Directory.Exists(ProfilesDir))
                foreach (var f in Directory.GetFiles(ProfilesDir, "*.xml"))
                {
                    var r = XDocument.Load(f).Root;
                    l.Add(new Profile { Key = Path.GetFileNameWithoutExtension(f), Name = (string)r.Attribute("name"),
                        Mods = r.Elements("Mod").Select(m => new Mod { Id = (string)m.Attribute("id"), On = (bool)m.Attribute("on"), Version = (string)m.Attribute("version") ?? "", Use = (string)m.Attribute("use") }).ToList() });
                }
            return Arrange(l);
        }

        string OrderFile { get { return Path.Combine(Data, "order.xml"); } }
        /// <summary>Pinned profiles first, then the others, each in the player's order. A new profile comes last. Without an order: by name.</summary>
        List<Profile> Arrange(List<Profile> all)
        {
            var place = new Dictionary<string, int>(); var pins = new HashSet<string>();
            try { if (File.Exists(OrderFile)) foreach (var x in XDocument.Load(OrderFile).Root.Elements("Profile")) { var k = (string)x.Attribute("key"); if (k == null || place.ContainsKey(k)) continue; place[k] = place.Count; if ((string)x.Attribute("pinned") == "true") pins.Add(k); } }
            catch (System.Xml.XmlException) { } // only the order is lost, so go on by name
            foreach (var p in all) p.Pinned = pins.Contains(p.Key);
            return all.OrderBy(p => p.Pinned ? 0 : 1).ThenBy(p => place.ContainsKey(p.Key) ? place[p.Key] : int.MaxValue).ThenBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }
        /// <summary>Remembers the order of the profiles and which are pinned. Touches nothing else.</summary>
        public void SetOrder(List<Profile> order)
        {
            WriteSafely(OrderFile, Xml(new XDocument(new XElement("Order", order.Select(p => new XElement("Profile", new XAttribute("key", p.Key), new XAttribute("pinned", p.Pinned)))))), false);
        }

        public Profile Get(string key) { return key == null ? null : Profiles().FirstOrDefault(p => p.Key == key); }

        string FileOf(string key) { return Path.Combine(ProfilesDir, key + ".xml"); }
        static string TextOf(Profile p)
        {
            return Xml(new XDocument(new XElement("Profile", new XAttribute("name", p.Name),
                p.Mods.Select(m => new XElement("Mod", new XAttribute("id", m.Id), new XAttribute("on", m.On), new XAttribute("version", m.Version ?? ""), m.Use == null ? null : new XAttribute("use", m.Use))))));
        }
        void Store(Profile p) { WriteSafely(FileOf(p.Key), TextOf(p), false); }

        string CheckName(string name, string exceptKey)
        {
            name = (name ?? "").Trim();
            if (name == "") throw new UserError("Give the profile a name.");
            if (Profiles().Any(p => p.Key != exceptKey && string.Equals(p.Name, name, StringComparison.CurrentCultureIgnoreCase))) throw new UserError("There is already a profile called \"" + name + "\".");
            return name;
        }

        string NewKey(string name)
        {
            var b = new string(name.Select(c => c < 128 && char.IsLetterOrDigit(c) ? c : '_').ToArray()).Trim('_');
            if (b == "") b = "profile"; if (b.Length > 40) b = b.Substring(0, 40);
            b = "p_" + b; // never a name Windows keeps for itself, such as CON
            var k = b; int i = 2;
            while (File.Exists(Path.Combine(ProfilesDir, k + ".xml")) || Directory.Exists(Parked(k))) k = b + "_" + i++;
            return k;
        }

        /// <summary>Saves a list under a new name.</summary>
        public Profile Create(string name, List<Mod> mods)
        {
            name = CheckName(name, null);
            var p = new Profile { Key = NewKey(name), Name = name, Mods = WithVersions(mods, null) }; Store(p); return p;
        }

        /// <summary>
        /// Makes a second profile with the same saved list and mod versions, right below the first. It starts without saves, or with
        /// copies of the first one's. The first profile, its saves and the launcher's list stay as they are.
        /// </summary>
        public Profile CopyProfile(string key, string name, bool saves)
        {
            var from = Get(key); if (from == null) throw new UserError("That profile no longer exists."); if (saves) { RequireClosed(); RequireNoJournal(); if (SeparateSaves) RequireAllowed(); }
            var p = Create(name, from.Mods.Select(m => m.Copy()).ToList());
            var l = Profiles(); p = l.First(x => x.Key == p.Key); l.Remove(p); l.Insert(l.FindIndex(x => x.Key == key) + 1, p); SetOrder(l);
            if (saves && SeparateSaves)
                try { foreach (var s in SavesOf(key)) CopySave(s.Path, p.Key); }
                catch (Exception x) { throw new UserError(p.Name + " was made, but not all saves could be copied to it. The originals are untouched.\n\n" + x.Message, x); }
            return p;
        }

        /// <summary>Notes in a profile that the installed mods it didn't know were seen: they are off in it. Nothing else changes, so the game may be open.</summary>
        public void LeaveOff(string key) { var p = Get(key); if (p != null && AddNew(p.Mods, Installed()).Count > 0) Store(p); }

        public void Rename(string key, string name) { var p = Get(key); p.Name = CheckName(name, key); Store(p); }
        public void Update(string key, List<Mod> mods) { var p = Get(key); Keep(key); p.Mods = WithVersions(mods, p.Mods); Store(p); }

        void Keep(string key)
        {
            var dir = Path.Combine(BackupsDir, "profiles"); Directory.CreateDirectory(dir);
            File.Copy(Path.Combine(ProfilesDir, key + ".xml"), Path.Combine(dir, key + "__" + Stamp() + ".xml"));
        }

        /// <summary>Removes a profile. Its list is kept in the backups and its saves stay in their folder.</summary>
        public string Delete(string key)
        {
            if (key == ActiveKey) throw new UserError("This profile is in use. Switch to another one first.");
            var saves = SaveFiles(Parked(key)).Length;
            Keep(key); File.Delete(Path.Combine(ProfilesDir, key + ".xml"));
            return saves > 0 ? Parked(key) : null;
        }

        /// <summary>Records which profile the launcher's list belongs to. Only while saves are shared: after that, only a switch may.</summary>
        public void SetActive(string key)
        {
            if (SeparateSaves) throw new UserError("Switch to the profile instead.");
            WriteSafely(StateFile, StateText(key, false, null, null), false); LoadState();
        }

        // ---- saves ----------------------------------------------------------------------------------------------

        static readonly Dictionary<string, SaveInfo> _read = new Dictionary<string, SaveInfo>();
        public static SaveInfo ReadSave(string file)
        {
            var s = new SaveInfo { Path = file, Name = Path.GetFileNameWithoutExtension(file), Written = File.GetLastWriteTime(file) };
            var known = file + "|" + s.Written.Ticks; SaveInfo old; lock (_read) if (_read.TryGetValue(known, out old)) return old;
            try
            {
                s.Size = new FileInfo(file).Length; byte[] b;
                using (var f = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var r = new BinaryReader(f)) { int n = r.ReadInt32(); if (n <= 0 || n > 5000000) return s; b = r.ReadBytes(n); }
                var top = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(Encoding.UTF8.GetString(b));
                var d = (Dictionary<string, object>)top["List"];
                Func<string, string> get = k => { object v; return d.TryGetValue(k, out v) && v != null ? v.ToString() : ""; };
                s.Character = get("CharacterName"); s.Day = get("DayLong").Split('.', ',')[0];
                s.Campaign = get("UniqueGameId"); s.Level = get("MainHeroLevel"); s.Gold = get("MainHeroGold"); s.Influence = get("ClanInfluence"); s.Fiefs = get("ClanFiefs"); s.Food = get("MainPartyFood"); s.Health = get("HealthPercentage");
                s.Troops = get("MainPartyHealthyMemberCount"); s.Wounded = get("MainPartyWoundedMemberCount"); s.Prisoners = get("MainPartyPrisonerMemberCount"); s.GameVersion = get("ApplicationVersion");
                foreach (var k in d.Keys.Where(k => k.StartsWith("Module_"))) s.Versions[k.Substring(7)] = get(k);
                s.Mods = get("Modules").Split(';').Where(x => x != "").ToList();
            }
            catch (Exception) { }   // an unreadable save is still listed and still moved with its profile
            if (s.Mods.Count > 0) lock (_read) { if (_read.Count > 2000) _read.Clear(); _read[known] = s; }
            return s;
        }

        public List<SaveInfo> SavesOf(string key)
        {
            var dir = !SeparateSaves || key == ActiveKey ? LiveSaves : Parked(key);
            return SaveFiles(dir).Select(ReadSave).OrderByDescending(s => s.Written).ToList();
        }

        /// <summary>The profile whose mods are most like the ones a save was made with.</summary>
        public static Profile BestMatch(SaveInfo s, List<Profile> all)
        {
            if (s.Mods.Count == 0) return null;
            return all.Select(p => { var on = new HashSet<string>(p.Mods.Where(m => m.On).Select(m => m.Id)); double both = s.Mods.Count(on.Contains); return new { p, score = both / (on.Count + s.Mods.Count - both) }; })
                .OrderByDescending(x => x.score).Where(x => x.score >= 0.5).Select(x => x.p).FirstOrDefault();
        }

        /// <summary>Copies a save to another profile. The original stays, and nothing is overwritten.</summary>
        public string CopySave(string file, string toKey)
        {
            RequireClosed(); RequireNoJournal();
            if (!SeparateSaves) throw new UserError("All profiles still share the same saves, so there is nothing to copy.");
            RequireAllowed();
            var dir = toKey == ActiveKey ? LiveSaves : Parked(toKey); Directory.CreateDirectory(dir);
            var to = FreeName(Path.Combine(dir, Path.GetFileName(file))); File.Copy(file, to);
            if (Hash(file) != Hash(to)) throw new UserError("The copy does not match the original. Check the disk. The original is untouched.");
            File.AppendAllLines(CopiesFile, new[] { Hash(to) });
            return Path.GetFileNameWithoutExtension(to);
        }

        /// <summary>Copies saves into the backups and checks each copy. Returns the hash and the copy of each file.</summary>
        Dictionary<string, KeyValuePair<string, string>> BackUpSaves(IEnumerable<string> files)
        {
            var done = new Dictionary<string, KeyValuePair<string, string>>(StringComparer.OrdinalIgnoreCase);
            var dir = Path.Combine(BackupsDir, "saves"); Directory.CreateDirectory(dir);
            foreach (var f in files)
            {
                var i = new FileInfo(f);
                var hash = Hash(f);
                var to = Path.Combine(dir, Path.GetFileNameWithoutExtension(f) + "__" + i.LastWriteTime.ToString("yyyy-MM-dd_HHmmss") + "__" + hash.Replace("-", "").Substring(0, 12) + ".sav");
                if (File.Exists(to) && Hash(to) != hash) to = FreeName(to);
                done[f] = new KeyValuePair<string, string>(hash, to);
                if (File.Exists(to)) continue;
                var tmp = to + ".part"; File.Copy(f, tmp, true);
                if (hash != Hash(tmp)) throw new UserError("A backup copy of \"" + i.Name + "\" does not match the original, so nothing was switched. Check free disk space.");
                File.Move(tmp, to);
            }
            return done;
        }

        // ---- switching ------------------------------------------------------------------------------------------

        public bool Unfinished { get { return File.Exists(JournalFile); } }
        void RequireNoJournal() { if (Unfinished) throw new UserError("An earlier switch was cut off. Close and reopen this program to put it right first."); }

        public class Result { public List<string> Missing = new List<string>(); public List<string> Notes = new List<string>(), Notes2 = new List<string>(); }

        public Result SwitchTo(string key) { var p = Get(key); if (p == null) throw new UserError("That profile no longer exists."); AddNew(p.Mods, Installed()); return Switch(p.Key, p.Mods); } // new mods go in turned off, so the launcher has nothing to decide

        /// <summary>Goes back to the profile and the exact list from before the last switch.</summary>
        public Result Undo()
        {
            if (PreviousKey == null || PreviousList == null || !File.Exists(PreviousList) || Get(PreviousKey) == null) throw new UserError("There is no switch to undo.");
            return Switch(PreviousKey, WithVersions(ParseLauncher(XDocument.Load(PreviousList)), Get(PreviousKey).Mods));
        }

        Result Switch(string key, List<Mod> mods)
        {
            RequireClosed(); RequireNoJournal();
            var res = new Result(); var text = LauncherTextFor(mods, res.Missing);
            var moves = new List<Move>();
            if (SeparateSaves && key != ActiveKey)
            {
                var live = SaveFiles(LiveSaves);
                // Steam Cloud can bring back saves that were moved away. Such a copy stays with the profile in use, so nothing is
                // lost if this guess is wrong, and the player is told. Copies the player made are not reported.
                var parked = Directory.Exists(ParkedSaves) ? Directory.GetDirectories(ParkedSaves).Where(d => Path.GetFileName(d).StartsWith("p_") && Path.GetFileName(d) != ActiveKey).SelectMany(SaveFiles).ToList() : new List<string>();
                var ours = File.Exists(CopiesFile) ? new HashSet<string>(File.ReadAllLines(CopiesFile)) : new HashSet<string>();
                foreach (var f in live)
                {
                    var n = Path.GetFileName(f);
                    var twin = parked.Any(q => string.Equals(Path.GetFileName(q), n, StringComparison.OrdinalIgnoreCase) && new FileInfo(q).Length == new FileInfo(f).Length && Hash(q) == Hash(f));
                    if (twin && !ours.Contains(Hash(f))) res.Notes.Add(n);
                    moves.Add(new Move { From = f, To = Path.Combine(Parked(ActiveKey), n) });
                }
                foreach (var f in SaveFiles(Parked(key))) moves.Add(new Move { From = f, To = Path.Combine(LiveSaves, Path.GetFileName(f)) });
            }
            moves.AddRange(VersionMoves(mods, res.Notes2));
            Run(moves, text, key, SeparateSaves, true, null);
            return res;
        }

        /// <summary>Gives each profile its own saves. owner: save file name without extension, to profile key.</summary>
        public void StartSeparateSaves(Dictionary<string, string> owner)
        {
            RequireClosed(); RequireNoJournal();
            if (SeparateSaves) return;
            if (Get(ActiveKey) == null) throw new UserError("Save the current mod list as a profile first.");
            var moves = new List<Move>();
            foreach (var f in SaveFiles(LiveSaves))
            {
                string k; if (!owner.TryGetValue(Path.GetFileNameWithoutExtension(f), out k) || Get(k) == null) throw new UserError("Choose a profile for the save \"" + Path.GetFileNameWithoutExtension(f) + "\".");
                if (k != ActiveKey) moves.Add(new Move { From = f, To = Path.Combine(Parked(k), Path.GetFileName(f)) });
            }
            Run(moves, null, ActiveKey, true, false, null);
        }

        /// <summary>edited: the profile in use with its new list, when this is a change to that profile and not a switch.</summary>
        void Run(List<Move> moves, string launcherText, string newActive, bool separate, bool undoable, Profile edited)
        {
            RequireAllowed();
            // 1. copies first (a change to the profile in use moves no saves, so it needs none)
            var oldList = Path.Combine(BackupsDir, "launcher", "LauncherData__" + Stamp() + ".xml"); Directory.CreateDirectory(Path.GetDirectoryName(oldList));
            File.Copy(LauncherFile, oldList);
            var copies = edited != null ? null : BackUpSaves(SaveFiles(LiveSaves).Concat(moves.Where(m => !m.Folder).Select(m => m.From)).Distinct(StringComparer.OrdinalIgnoreCase));
            // 2. check that every step can work
            var leaving = new HashSet<string>(moves.Select(m => m.From), StringComparer.OrdinalIgnoreCase);
            foreach (var m in moves.Where(m => m.Folder))
            {
                m.Hash = Tag(m.From); m.Backup = "";
                if (m.Hash == null || Directory.Exists(m.To) && !leaving.Contains(m.To)) throw new UserError("A mod's folder is not where it should be:\n" + (m.Hash == null ? m.From : m.To) + "\nNothing was changed.");
                Directory.CreateDirectory(Path.GetDirectoryName(m.To));
            }
            foreach (var m in moves.Where(m => !m.Folder))
            {
                m.Hash = copies[m.From].Key; m.Backup = copies[m.From].Value;
                if (File.Exists(m.To) && !leaving.Contains(m.To)) throw new UserError("There is already a save at\n" + m.To + "\nNothing was changed.");
                try { using (new FileStream(m.From, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { } }
                catch (Exception e) { throw new UserError("\"" + Path.GetFileName(m.From) + "\" is being used by another program, or Windows does not allow changes to it. Nothing was changed.\n\n" + e.Message, e); }
                Directory.CreateDirectory(Path.GetDirectoryName(m.To));
            }
            RequireClosed();
            // 3. write down what is about to happen, then do it
            var state = edited != null ? StateText(newActive, separate, PreviousKey, PreviousList) : StateText(newActive, separate, undoable ? ActiveKey : null, undoable && ActiveKey != null ? oldList : null);
            WriteSafely(JournalFile, Xml(new XDocument(new XElement("Switch", new XAttribute("oldList", oldList), launcherText == null ? null : new XElement("NewList", launcherText), new XElement("NewState", state),
                edited == null ? null : new XElement("Edited", new XAttribute("file", FileOf(edited.Key)), new XElement("Old", Convert.ToBase64String(File.ReadAllBytes(FileOf(edited.Key)))), new XElement("New", TextOf(edited))),
                moves.Select(m => new XElement("Move", new XAttribute("from", m.From), new XAttribute("to", m.To), new XAttribute("hash", m.Hash), new XAttribute("backup", m.Backup), m.Folder ? new XAttribute("folder", true) : null))))), false);
            try
            {
                foreach (var m in moves) { Step("move " + Path.GetFileName(m.From)); if (m.Folder) Directory.Move(m.From, m.To); else File.Move(m.From, m.To); }
                if (launcherText != null) { Step("list"); WriteSafely(LauncherFile, launcherText, true); }
                if (edited != null) { Step("profile"); Store(edited); }
                Step("state"); WriteSafely(StateFile, state, false);
            }
            catch (Exception e)
            {
                if (e is OperationCanceledException) throw; // the tests' stand-in for the power going out
                PutBack();
                throw new UserError("The switch could not be finished, so everything was put back as it was.\n\n" + e.Message, e);
            }
            Step("journal"); File.Delete(JournalFile); LoadState();
            if (copies != null) Trim(new HashSet<string>(copies.Values.Select(c => c.Value), StringComparer.OrdinalIgnoreCase));
        }

        /// <summary>Puts back a switch that was cut off. Returns what to tell the player, or null when there was none.</summary>
        public string Recover()
        {
            if (!Unfinished) return null;
            var r = _running();
            if (r != null) throw new UserError("The last switch was cut off and must be put right, but this can't be done yet: " + r.ToLowerInvariant() + ". Close it and open this program again.");
            return PutBack();
        }

        static bool SameText(string a, string b) { return a.TrimStart('\uFEFF').Replace("\r\n", "\n").Trim() == b.TrimStart('\uFEFF').Replace("\r\n", "\n").Trim(); }

        string PutBack()
        {
            var j = XDocument.Load(JournalFile).Root;
            if (File.Exists(StateFile) && SameText(File.ReadAllText(StateFile), (string)j.Element("NewState")))
            { File.Delete(JournalFile); LoadState(); return "The last switch was finished, but the program closed before it could say so. Everything is in place."; }
            string aside = null;
            Action<string> setAside = f =>
            {
                aside = aside ?? Path.Combine(ParkedSaves, "_written_during_a_cut_off_switch", Stamp()); Directory.CreateDirectory(aside);
                File.Move(f, FreeName(Path.Combine(aside, Path.GetFileName(f))));
            };
            // Backwards, and by content: a name like saveauto1 is used by every profile, so a file being there proves nothing.
            foreach (var m in j.Elements("Move").Reverse())
            {
                if ((bool?)m.Attribute("folder") ?? false) { PutFolderBack((string)m.Attribute("from"), (string)m.Attribute("to"), (string)m.Attribute("hash")); continue; }
                string from = (string)m.Attribute("from"), to = (string)m.Attribute("to"), hash = (string)m.Attribute("hash");
                Func<string, bool> isIt = f => File.Exists(f) && Hash(f) == hash;
                if (isIt(from)) continue;                         // it never moved, or is already back
                if (File.Exists(from)) setAside(from);            // the game wrote a new save here after the cut
                if (isIt(to)) { File.Move(to, from); continue; }
                // the game wrote over the moved save: keep the new one aside and bring the old one back from its copy
                if (File.Exists(to) && !StillWaiting(j, m, to)) setAside(to);
                File.Copy((string)m.Attribute("backup"), from);
            }
            var list = (string)j.Element("NewList");
            if (list != null && File.Exists(LauncherFile) && SameText(File.ReadAllText(LauncherFile), list))
                WriteSafely(LauncherFile, File.ReadAllText((string)j.Attribute("oldList")), true);
            var ed = j.Element("Edited");
            if (ed != null && SameText(File.ReadAllText((string)ed.Attribute("file")), (string)ed.Element("New"))) WriteSafely((string)ed.Attribute("file"), Encoding.UTF8.GetString(Convert.FromBase64String((string)ed.Element("Old"))), false);
            File.Delete(JournalFile); LoadState();
            return "The last switch was cut off halfway. Everything was put back to how it was before it." + (aside == null ? "" : "\n\nThe game had written a save in the meantime. It is kept in:\n" + aside);
        }

        /// <summary>True when the file at "to" is the untouched start of another move, not something the game wrote.</summary>
        static bool StillWaiting(XElement j, XElement m, string to)
        {
            return j.Elements("Move").Any(x => x != m && x.Attribute("folder") == null && string.Equals((string)x.Attribute("from"), to, StringComparison.OrdinalIgnoreCase) && Hash(to) == (string)x.Attribute("hash"));
        }

        public long BackupSize() { return Directory.Exists(BackupsDir) ? new DirectoryInfo(BackupsDir).GetFiles("*", SearchOption.AllDirectories).Sum(f => f.Length) : 0; }
    }
}
