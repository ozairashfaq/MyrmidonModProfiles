using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Xml;
using System.Xml.Linq;

namespace ModProfiles
{
    /// <summary>What a mod's SubModule.xml says about it.</summary>
    public class ModInfo
    {
        public string Id = "", Name = "", Version = "", Folder; public bool Workshop, Official, AlwaysOn, Multiplayer, Default;
        public List<Need> Needs = new List<Need>(); public List<string> Before = new List<string>(), Clashes = new List<string>();
    }
    public class Need { public string Id, Version; public bool Optional; }
    public class ModVersion { public string Version, Folder; public bool Installed; public List<string> UsedBy = new List<string>(); }

    /// <summary>The launcher's own rules for order and ticks (LauncherModsVM and ModuleHelper in game 1.5.7), so that it has nothing to change afterwards.</summary>
    public static class Rules
    {
        /// <summary>
        /// Which mods moved between two orders of the same mods, and how many places (up is positive). Moving one mod shifts others along; those don't count.
        /// "hand" names the mods the person moved, the latest last: when either of two mods could be the one that moved, it is the one they took.
        /// </summary>
        public static Dictionary<string, int> Moves(List<string> was, List<string> now, List<string> hand)
        {
            var at = was.Select((x, i) => new { x, i }).ToDictionary(x => x.x, x => x.i); var to = now.Select((x, i) => new { x, i }).ToDictionary(x => x.x, x => x.i); var by = new HashSet<string>(hand);
            // the longest run of the others that kept its order stayed where it was
            var rest = now.Where(x => !by.Contains(x)).ToList(); var len = new int[rest.Count]; var prev = new int[rest.Count]; int best = -1;
            for (int i = 0; i < rest.Count; i++) { len[i] = 1; prev[i] = -1; for (int k = 0; k < i; k++) if (at[rest[k]] < at[rest[i]] && len[k] + 1 > len[i]) { len[i] = len[k] + 1; prev[i] = k; } if (best < 0 || len[i] > len[best]) best = i; }
            var stayed = new List<string>(); for (int i = best; i >= 0; i = prev[i]) stayed.Add(rest[i]);
            // a mod moved by hand stayed too if it is back among the same neighbours
            foreach (var h in hand.Where(at.ContainsKey)) if (stayed.All(x => at[x] < at[h] == to[x] < to[h])) stayed.Add(h);
            var still = new HashSet<string>(stayed); return now.Where(x => !still.Contains(x) && at[x] != to[x]).ToDictionary(x => x, x => at[x] - to[x]);
        }

        /// <summary>True when the game loads "first" before "then", whatever order the player asks for.</summary>
        public static bool Must(string first, string then, Dictionary<string, ModInfo> all)
        {
            ModInfo f, t;
            return all.TryGetValue(then, out t) && t.Needs.Any(n => n.Id == first) || all.TryGetValue(first, out f) && f.Before.Contains(then);
        }

        public class Room { public int Lowest, Highest; public string Above, Below; }
        /// <summary>Where a mod may go among the others: between Lowest and Highest. Above and Below are the mods that stop it there.</summary>
        public static Room RoomFor(string id, List<string> others, Dictionary<string, ModInfo> all)
        {
            var r = new Room { Highest = others.Count };
            for (int i = 0; i < others.Count; i++) if (Must(others[i], id, all)) { r.Lowest = i + 1; r.Above = others[i]; }
            for (int i = others.Count - 1; i >= 0; i--) if (Must(id, others[i], all)) { r.Highest = i; r.Below = others[i]; }
            return r;
        }

        /// <summary>The order the launcher makes of a list: each mod, preceded by the ones that must come before it.</summary>
        public static List<Mod> Sort(List<Mod> mods, Dictionary<string, ModInfo> all)
        {
            var done = new HashSet<string>(); var result = new List<Mod>(); Action<Mod> visit = null;
            visit = m =>
            {
                if (!done.Add(m.Id)) return;
                ModInfo i; if (all.TryGetValue(m.Id, out i)) foreach (var n in i.Needs) { var x = mods.FirstOrDefault(o => o.Id == n.Id); if (x != null) visit(x); }
                foreach (var o in mods) { ModInfo k; if (all.TryGetValue(o.Id, out k) && k.Before.Contains(m.Id)) visit(o); }
                result.Add(m);
            };
            foreach (var m in mods) visit(m);
            return result;
        }

        /// <summary>Turns a mod on or off, together with the mods it needs or that need it, as the launcher does. Returns the others that changed.</summary>
        public static List<string> Tick(List<Mod> mods, string id, bool on, Dictionary<string, ModInfo> all)
        {
            var also = new List<string>(); var todo = new Queue<string>(new[] { id }); Func<string, ModInfo> info = x => { ModInfo i; return all.TryGetValue(x, out i) ? i : new ModInfo(); };
            if (!on && info(id).AlwaysOn) throw new UserError("The game's launcher always turns " + id + " on.");
            var plan = new Dictionary<string, bool>();
            while (todo.Count > 0)
            {
                var x = todo.Dequeue(); if (plan.ContainsKey(x)) continue; plan[x] = on;
                if (on) foreach (var n in info(x).Needs.Where(n => !n.Optional))
                {
                    if (all.Count > 0 && !all.ContainsKey(n.Id) || mods.All(m => m.Id != n.Id)) throw new UserError(x + " needs " + n.Id + ", which isn't installed.");
                    if (!mods.First(m => m.Id == n.Id).On) todo.Enqueue(n.Id);
                }
                else foreach (var m in mods.Where(m => m.On && info(m.Id).Needs.Any(n => n.Id == x && !n.Optional))) if (!info(m.Id).AlwaysOn) todo.Enqueue(m.Id);
            }
            if (on)
            {
                var clash = mods.FirstOrDefault(m => (m.On || plan.ContainsKey(m.Id)) && plan.Keys.Any(k => k != m.Id && (info(k).Clashes.Contains(m.Id) || info(m.Id).Clashes.Contains(k))));
                if (clash != null) { var k = plan.Keys.First(q => q != clash.Id && (info(q).Clashes.Contains(clash.Id) || info(clash.Id).Clashes.Contains(q))); throw new UserError(k + " doesn't work together with " + clash.Id + ". Turn that one off first."); }
            }
            foreach (var m in mods) if (plan.ContainsKey(m.Id) && m.On != on) { m.On = on; if (m.Id != id) also.Add(m.Id); }
            return also;
        }
    }

    public partial class Engine
    {
        /// <summary>The game's own folder, or null when it was not found. Without it there are no mod versions and no order rules.</summary>
        public readonly string Game;
        string ModulesDir { get { return Path.Combine(Game, "Modules"); } }
        /// <summary>Versions that are not in use. In the game's folder, so that swapping one in is a rename and not a copy.</summary>
        public string VersionsDir { get { return Path.Combine(Game, "Mod Versions"); } }
        string WorkshopDir { get { return Path.GetFullPath(Path.Combine(Game, "..", "..", "workshop", "content", "261550")); } }

        // ---- the mods on the disk -------------------------------------------------------------------------------

        readonly Dictionary<string, ModInfo> _infos = new Dictionary<string, ModInfo>();

        ModInfo Info(string folder)
        {
            var f = Path.Combine(folder, "SubModule.xml"); if (!File.Exists(f)) return null;
            var key = folder + "|" + File.GetLastWriteTimeUtc(f).Ticks + "|" + new FileInfo(f).Length; ModInfo i;
            lock (_infos) if (_infos.TryGetValue(key, out i)) return i;
            try { i = Parse(f); i.Folder = folder; } catch (Exception) { i = null; } // the launcher can't read it either
            lock (_infos) _infos[key] = i;
            return i;
        }

        static ModInfo Parse(string file)
        {
            XElement r;
            using (var t = new StreamReader(file)) using (var x = XmlReader.Create(t, new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null })) r = XDocument.Load(x).Root;
            Func<string, string> val = n => { var e = r.Element(n); return e == null ? "" : ((string)e.Attribute("value") ?? "").Trim(); };
            Func<string, List<Need>> list = n => { var e = r.Element(n); return e == null ? new List<Need>() : e.Elements().Where(m => !string.IsNullOrEmpty((string)m.Attribute("Id"))).Select(m => new Need { Id = (string)m.Attribute("Id"), Version = (string)m.Attribute("DependentVersion") ?? "", Optional = string.Equals((string)m.Attribute("Optional"), "true", StringComparison.OrdinalIgnoreCase) }).ToList(); };
            if (val("Id") == "") return null;
            var type = val("ModuleType"); var kind = val("ModuleCategory");
            return new ModInfo { Id = val("Id"), Name = val("Name"), Version = val("Version"), Official = type.StartsWith("Official"), AlwaysOn = type == "Official", Default = val("DefaultModule") == "true", Multiplayer = kind == "Multiplayer" || kind == "Server" || kind == "" && val("SingleplayerModule") == "false", Needs = list("DependedModules"), Before = list("ModulesToLoadAfterThis").Select(n => n.Id).ToList(), Clashes = list("IncompatibleModules").Select(n => n.Id).ToList() };
        }

        static string[] Subfolders(string dir) { return Directory.Exists(dir) ? Directory.GetDirectories(dir).OrderBy(d => d, StringComparer.OrdinalIgnoreCase).ToArray() : new string[0]; }

        /// <summary>Every installed mod by Id. With two copies the game uses the one in Modules before the one from the Workshop, and so do we.</summary>
        public Dictionary<string, ModInfo> Installed()
        {
            var all = new Dictionary<string, ModInfo>(); if (Game == null) return all;
            foreach (var d in Subfolders(ModulesDir)) { var i = Info(d); if (i != null && !all.ContainsKey(i.Id)) all[i.Id] = i; }
            foreach (var d in Subfolders(WorkshopDir)) { var i = Info(d); if (i != null && !all.ContainsKey(i.Id)) { i.Workshop = true; all[i.Id] = i; } }
            return all;
        }

        /// <summary>
        /// Puts the installed mods that a list doesn't know yet into it, turned off, where the launcher would load them: at the end, or
        /// higher when other mods must come after them. The mods already in the list keep their order. Returns the ones that were added.
        /// </summary>
        public static List<string> AddNew(List<Mod> mods, Dictionary<string, ModInfo> installed)
        {
            var there = new HashSet<string>(mods.Select(m => m.Id));
            var fresh = installed.Values.Where(i => !i.Multiplayer && !there.Contains(i.Id)).Select(i => new Mod { Id = i.Id, Version = Full(i.Version) }).ToList(); if (fresh.Count == 0) return new List<string>();
            var was = mods.Select(m => m.Id).ToList(); mods.AddRange(fresh); var sorted = Rules.Sort(mods, installed);
            if (sorted.Where(m => there.Contains(m.Id)).Select(m => m.Id).SequenceEqual(was)) { mods.Clear(); mods.AddRange(sorted); }
            return fresh.Select(m => m.Id).ToList();
        }

        // ---- versions -------------------------------------------------------------------------------------------

        /// <summary>A version as numbers, for comparing: v2.4.2 is the same as v2.4.2.0.</summary>
        static long[] Numbers(string v) { var n = (v ?? "").TrimStart('v', 'e', 'a', 'b', 'd', 'V').Split('.').Select(x => { long k; return long.TryParse(x, out k) ? k : 0; }).Take(4).ToList(); while (n.Count < 4) n.Add(0); return n.ToArray(); }
        public static int Compare(string a, string b) { var x = Numbers(a); var y = Numbers(b); for (int i = 0; i < 4; i++) if (x[i] != y[i]) return x[i].CompareTo(y[i]); return 0; }
        static string Full(string v) { return (v.Length > 0 && char.IsLetter(v[0]) ? v.Substring(0, 1) : "v") + string.Join(".", Numbers(v)); }

        static string Safe(string s) { var bad = Path.GetInvalidFileNameChars().Concat("\\/:*?\"<>|").ToArray(); return new string(s.Select(c => bad.Contains(c) ? '_' : c).ToArray()).Trim(' ', '.'); }

        /// <summary>The versions there are of a mod, the installed one first. Empty for a mod that isn't in the game's Modules folder.</summary>
        public List<ModVersion> VersionsOf(string id) { return VersionsOf(id, null, null); }
        List<ModVersion> VersionsOf(string id, Dictionary<string, ModInfo> installed, List<Profile> profiles)
        {
            var l = new List<ModVersion>(); if (Game == null) return l;
            var kept = Subfolders(Path.Combine(VersionsDir, Safe(id))).Select(Info).Where(i => i != null && i.Id == id).ToList();
            ModInfo now; if ((installed ?? Installed()).TryGetValue(id, out now) && !now.Workshop) l.Add(new ModVersion { Version = now.Version, Folder = now.Folder, Installed = true });
            foreach (var i in kept.OrderByDescending(i => i.Version, Comparer<string>.Create(Compare))) if (l.All(v => v.Version != i.Version)) l.Add(new ModVersion { Version = i.Version, Folder = i.Folder });
            if (profiles != null) foreach (var v in l) v.UsedBy = profiles.Where(p => p.Mods.Any(m => m.Id == id && (m.Use == v.Version || v.Installed && (m.Use == null || l.All(o => o.Version != m.Use))))).Select(p => p.Name).ToList();
            return l;
        }

        /// <summary>Mods with more than one version to choose from.</summary>
        public Dictionary<string, List<ModVersion>> Choices(Dictionary<string, ModInfo> installed, List<Profile> profiles)
        {
            var all = new Dictionary<string, List<ModVersion>>(); if (Game == null) return all;
            foreach (var id in Subfolders(VersionsDir).SelectMany(Subfolders).Select(Info).Where(i => i != null).Select(i => i.Id).Distinct()) { var l = VersionsOf(id, installed, profiles); if (l.Count > 1) all[id] = l; }
            return all;
        }

        /// <summary>A list from the launcher knows nothing of our versions: take them from the profile it belongs to, or else from what is installed.</summary>
        List<Mod> WithVersions(List<Mod> mods, List<Mod> from)
        {
            var installed = Installed();
            foreach (var m in mods.Where(m => m.Use == null))
            {
                var o = from == null ? null : from.FirstOrDefault(x => x.Id == m.Id); if (o != null) { m.Use = o.Use; continue; }
                var v = VersionsOf(m.Id, installed, null); if (v.Count > 1 && v[0].Installed) m.Use = v[0].Version;
            }
            return mods;
        }

        List<Move> VersionMoves(List<Mod> mods, List<string> notes)
        {
            var moves = new List<Move>(); if (Game == null) return moves;
            foreach (var m in mods.Where(m => m.Use != null))
            {
                var l = VersionsOf(m.Id); if (l.Count == 0) continue; var now = l.FirstOrDefault(v => v.Installed); var want = l.FirstOrDefault(v => v.Version == m.Use);
                if (want == null) { if (m.On && now != null) notes.Add(m.Id + " " + m.Use + " isn't there any more, so " + now.Version + " is used."); continue; }
                if (want.Installed) continue;
                var place = now != null ? now.Folder : Path.Combine(ModulesDir, Safe(m.Id));
                if (now != null) moves.Add(new Move { Folder = true, From = place, To = FreeFolder(Path.Combine(VersionsDir, Safe(m.Id), Safe(now.Version))) });
                moves.Add(new Move { Folder = true, From = want.Folder, To = place });
            }
            return moves;
        }

        static string FreeFolder(string d) { var f = d; for (int i = 2; Directory.Exists(f); i++) f = d + "_" + i; return f; }
        static string Tag(string folder) { var f = Path.Combine(folder, "SubModule.xml"); return File.Exists(f) ? Hash(f) : null; }

        void PutFolderBack(string from, string to, string tag)
        {
            if (Tag(from) == tag) return;                      // it never moved, or is already back
            if (Tag(to) != tag) return;                        // someone moved it away in the meantime; there is nothing to put back
            if (Directory.Exists(from)) Directory.Move(from, FreeFolder(Path.Combine(VersionsDir, "_put_aside_" + Path.GetFileName(from))));
            Directory.Move(to, from);
        }

        /// <summary>Adds another version of an installed mod, from a zip or a folder. Returns what was added.</summary>
        public List<string> AddVersion(string source)
        {
            if (Game == null) throw new UserError("The game's folder was not found, so mod versions can't be used.");
            RequireNoJournal();
            bool zip = File.Exists(source); if (zip && !source.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) throw new UserError("This program opens zip files and folders. Unpack \"" + Path.GetFileName(source) + "\" first, then add the folder.");
            var work = FreeFolder(Path.Combine(VersionsDir, "_adding")); Directory.CreateDirectory(work);
            try
            {
                string root = source;
                if (zip) { Unpack(source, work); root = work; }
                var found = new List<ModInfo>(); Find(root, 0, found);
                if (found.Count == 0) throw new UserError("There is no Bannerlord mod in \"" + Path.GetFileName(source) + "\": it has no SubModule.xml.");
                var have = Installed(); var added = new List<string>(); var why = new List<string>();
                foreach (var i in found)
                {
                    ModInfo now;
                    if (!have.TryGetValue(i.Id, out now)) { why.Add(i.Id + " isn't installed yet. Install it in the game's Modules folder first; after that you can add other versions here."); continue; }
                    if (now.Workshop) { why.Add("You can't have multiple versions of Steam Workshop mods, and " + i.Id + " is one."); continue; }
                    if (now.Official) { why.Add(i.Id + " is part of the game."); continue; }
                    if (i.Version == "") { why.Add(i.Id + " doesn't say which version it is."); continue; }
                    if (i.Version == now.Version || VersionsOf(i.Id).Any(v => v.Version == i.Version)) { why.Add("You already have " + i.Id + " " + i.Version + "."); continue; }
                    var to = FreeFolder(Path.Combine(VersionsDir, Safe(i.Id), Safe(i.Version))); Directory.CreateDirectory(Path.GetDirectoryName(to));
                    if (zip) Directory.Move(i.Folder, to); else { var part = FreeFolder(Path.Combine(work, "copy")); CopyFolder(i.Folder, part); Directory.Move(part, to); }
                    // from now on every profile says which version it uses, so none changes by surprise
                    foreach (var p in Profiles()) { var m = p.Mods.FirstOrDefault(x => x.Id == i.Id); if (m != null && m.Use == null) { m.Use = now.Version; Store(p); } }
                    added.Add(i.Id + " " + i.Version);
                }
                if (added.Count == 0) throw new UserError(string.Join("\n", why.Take(8)));
                return added;
            }
            catch (InvalidDataException x) { throw new UserError("\"" + Path.GetFileName(source) + "\" is not a zip file this program can open.", x); }
            finally { try { Directory.Delete(work, true); } catch (IOException) { } }
        }

        static void Find(string dir, int deep, List<ModInfo> found)
        {
            var f = Path.Combine(dir, "SubModule.xml");
            if (File.Exists(f)) { ModInfo i; try { i = Parse(f); } catch (XmlException) { i = null; } if (i != null) { i.Folder = dir; found.Add(i); } return; }
            if (deep < 5) foreach (var d in Subfolders(dir)) Find(d, deep + 1, found);
        }

        static void Unpack(string zip, string to)
        {
            var root = Path.GetFullPath(to) + Path.DirectorySeparatorChar;
            using (var z = ZipFile.OpenRead(zip))
                foreach (var e in z.Entries)
                {
                    var f = Path.GetFullPath(Path.Combine(root, e.FullName.Replace('\\', '/')));
                    if (!f.StartsWith(root, StringComparison.OrdinalIgnoreCase) && f + Path.DirectorySeparatorChar != root) throw new UserError("This zip tries to write outside its own folder, so it was not opened. Don't use it.");
                    if (e.FullName.EndsWith("/") || e.FullName.EndsWith("\\")) { Directory.CreateDirectory(f); continue; }
                    Directory.CreateDirectory(Path.GetDirectoryName(f)); e.ExtractToFile(f, true);
                }
        }

        static void CopyFolder(string from, string to)
        {
            Directory.CreateDirectory(to);
            foreach (var f in Directory.GetFiles(from)) File.Copy(f, Path.Combine(to, Path.GetFileName(f)));
            foreach (var d in Directory.GetDirectories(from)) CopyFolder(d, Path.Combine(to, Path.GetFileName(d)));
        }

        /// <summary>Moves a version that no profile uses to the Recycle Bin.</summary>
        public void RemoveVersion(string id, string version)
        {
            RequireNoJournal();
            var v = VersionsOf(id, Installed(), Profiles()).FirstOrDefault(x => x.Version == version); if (v == null) return;
            if (v.Installed || v.UsedBy.Count > 0) throw new UserError("This version is in use.");
            if (!Recycle(v.Folder)) throw new UserError("Windows could not move it to the Recycle Bin. Nothing was removed.");
        }

        // ---- changing a profile ---------------------------------------------------------------------------------

        /// <summary>
        /// Gives a profile a new order, ticks or versions. For the profile in use the launcher's list and the mod folders change with it.
        /// </summary>
        public void Edit(string key, List<Mod> mods)
        {
            RequireNoJournal(); var p = Get(key); if (p == null) throw new UserError("That profile no longer exists.");
            var was = p.Mods; var installed = Installed(); p.Mods = Rules.Sort(mods, installed);
            if (key != ActiveKey || !Fits(was, CurrentList(), installed)) { Store(p); return; } // a list that was changed outside this program isn't this profile's any more, and stays as it is
            RequireClosed();
            var text = LauncherTextFor(p.Mods, new List<string>()); var moves = VersionMoves(p.Mods, new List<string>());
            if (moves.Count > 0) Run(moves, text, ActiveKey, SeparateSaves, false, p);
            else { RequireAllowed(); WriteSafely(LauncherFile, text, true); Store(p); }
        }

        // ---- deleting saves, and the copies we made of them -----------------------------------------------------

        /// <summary>Moves a file or folder to the Recycle Bin. The tests put their own in its place.</summary>
        public Func<string, bool> Recycle = ToRecycleBin;

        /// <summary>
        /// Deletes saves: the save goes to the Recycle Bin, and our own backups of it go for good. A backup belongs to a save when it is
        /// the same file, or an earlier state of the same save in the same campaign. Copies the player gave to another profile stay.
        /// </summary>
        public void DeleteSaves(List<string> files)
        {
            RequireClosed(); RequireNoJournal();
            foreach (var f in files)
            {
                var d = Path.GetDirectoryName(f);
                if (!string.Equals(d, LiveSaves, StringComparison.OrdinalIgnoreCase) && !string.Equals(Path.GetDirectoryName(d), ParkedSaves, StringComparison.OrdinalIgnoreCase) || !f.EndsWith(".sav", StringComparison.OrdinalIgnoreCase)) throw new UserError("That is not one of the game's saves.");
            }
            RequireAllowed();
            foreach (var f in files.Where(File.Exists))
            {
                var s = ReadSave(f); var hash = Hash(f);
                if (!Recycle(f) || File.Exists(f)) throw new UserError("Windows could not move \"" + s.Name + "\" to the Recycle Bin, so it was not deleted.");
                foreach (var b in SaveFiles(Path.Combine(BackupsDir, "saves")))
                {
                    bool same = Hash(b) == hash; if (!same && s.Campaign != "" && Path.GetFileName(b).StartsWith(s.Name + "__", StringComparison.OrdinalIgnoreCase)) same = ReadSave(b).Campaign == s.Campaign;
                    if (same) File.Delete(b);
                }
            }
        }

        /// <summary>Clears the backups of earlier switches. Only what the latest switch copied is kept.</summary>
        void Trim(HashSet<string> keep)
        {
            try
            {
                foreach (var f in SaveFiles(Path.Combine(BackupsDir, "saves"))) if (!keep.Contains(f)) File.Delete(f);
                var lists = Path.Combine(BackupsDir, "launcher"); var last = Directory.GetFiles(lists, "LauncherData__*.xml").OrderBy(f => f, StringComparer.Ordinal).LastOrDefault();
                foreach (var f in Directory.GetFiles(lists, "LauncherData__*.xml")) if (f != last && !string.Equals(f, PreviousList, StringComparison.OrdinalIgnoreCase)) File.Delete(f);
            }
            catch (IOException) { } catch (UnauthorizedAccessException) { } // tried again after the next switch
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct FileOp { public IntPtr Window; public uint What; [MarshalAs(UnmanagedType.LPWStr)] public string From; [MarshalAs(UnmanagedType.LPWStr)] public string To; public ushort Flags; [MarshalAs(UnmanagedType.Bool)] public bool Stopped; public IntPtr Names; [MarshalAs(UnmanagedType.LPWStr)] public string Title; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHFileOperationW(ref FileOp op);

        static bool ToRecycleBin(string path)
        {
            // delete, with undo, no questions or error windows, but ask if it would be gone for good (0x4000)
            var op = new FileOp { What = 3, From = path + "\0\0", Flags = 0x0040 | 0x0010 | 0x0004 | 0x0400 | 0x4000 };
            return SHFileOperationW(ref op) == 0 && !op.Stopped;
        }
    }
}
