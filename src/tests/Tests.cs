// Runs the switcher on throw-away copies. mods.json beside this file lists the mods of a real game folder. usage: Tests.exe <folder with LauncherData files> <folder with mods.json> [folder with real saves]
using System; using System.Collections.Generic; using System.IO; using System.Linq; using System.Text; using ModProfiles;
static class Tests
{
    static int _n, _bad; static string _src, _root;
    static void Check(bool ok, string what) { _n++; if (!ok) { _bad++; Console.WriteLine("FAILED: " + what); } }
    static bool Throws(Action a) { try { a(); return false; } catch (UserError) { return true; } }
    static void Save(string f, string text) { Directory.CreateDirectory(Path.GetDirectoryName(f)); File.WriteAllText(f, text); }
    static string Snap(string dir) { return !Directory.Exists(dir) ? "" : string.Join("|", Directory.GetFiles(dir, "*", SearchOption.AllDirectories).OrderBy(x => x, StringComparer.Ordinal).Select(x => x.Substring(dir.Length) + "=" + (new FileInfo(x).Length < 200 ? File.ReadAllText(x) : new FileInfo(x).Length.ToString()))); }
    static string Live(Engine e) { return Snap(e.LiveSaves); }
    static HashSet<string> AllContent(Engine e) { return new HashSet<string>(new[] { e.LiveSaves, e.ParkedSaves }.Where(Directory.Exists).SelectMany(d => Directory.GetFiles(d, "*.sav", SearchOption.AllDirectories)).Select(File.ReadAllText)); }

    // a game folder with profile A in use (3 saves) and profile B parked (2 saves, one with the same name)
    static Engine Setup(string name, out string a, out string b, Func<string> busy = null)
    {
        var docs = Path.Combine(_root, name, "docs"); var data = Path.Combine(_root, name, "data"); if (Directory.Exists(Path.Combine(_root, name))) Directory.Delete(Path.Combine(_root, name), true);
        Directory.CreateDirectory(Path.Combine(docs, "Configs")); File.Copy(Path.Combine(_src, "OzairPlay.xml"), Path.Combine(docs, "Configs", "LauncherData.xml"));
        var e = new Engine(docs, data, busy ?? (() => null)); var A = e.Create("Main game", e.CurrentList());
        var list = e.CurrentList(); foreach (var m in list) m.On = m.Id == "Native" || m.Id == "SandBoxCore"; list.Reverse(); var B = e.Create("Test: a/b?", list);
        e.SetActive(A.Key); a = A.Key; b = B.Key;
        Save(Path.Combine(e.LiveSaves, "steam_autocloud.vdf"), "steam"); Save(Path.Combine(e.LiveSaves, "saveauto1.sav"), "A-auto1"); Save(Path.Combine(e.LiveSaves, "saveauto2.sav"), "A-auto2"); Save(Path.Combine(e.LiveSaves, "save001.sav"), "A-1"); Save(Path.Combine(e.LiveSaves, "b only.sav"), "B-2");
        e.StartSeparateSaves(new Dictionary<string, string> { { "saveauto1", a }, { "saveauto2", a }, { "save001", a }, { "b only", b } });
        Save(Path.Combine(e.ParkedSaves, b, "saveauto1.sav"), "B-auto1"); return e;
    }
    class Cut : OperationCanceledException { }

    // ---- a game folder with the same mods as the real one, but only their SubModule.xml
    static string _mods;
    static void Module(string dir, string id, string version, string type, IEnumerable<object[]> needs, IEnumerable<object> before, IEnumerable<object> clash)
    {
        Func<string, IEnumerable<System.Xml.Linq.XElement>, System.Xml.Linq.XElement> box = (n, l) => new System.Xml.Linq.XElement(n, l);
        Func<string, string, System.Xml.Linq.XElement> val = (n, v) => new System.Xml.Linq.XElement(n, new System.Xml.Linq.XAttribute("value", v));
        Save(Path.Combine(dir, "SubModule.xml"), new System.Xml.Linq.XElement("Module", val("Name", id), val("Id", id), val("Version", version), id == "Multiplayer" ? val("ModuleCategory", id) : null, type == "" ? null : val("ModuleType", type), id == "NavalDLC" || type == "Official" && id != "Native" && id != "StoryMode" ? val("DefaultModule", "true") : null,
            box("DependedModules", needs.Select(n => new System.Xml.Linq.XElement("DependedModule", new System.Xml.Linq.XAttribute("Id", n[0]), new System.Xml.Linq.XAttribute("DependentVersion", n[1]), new System.Xml.Linq.XAttribute("Optional", (int)n[2] == 1 ? "true" : "false")))),
            box("ModulesToLoadAfterThis", before.Select(n => new System.Xml.Linq.XElement("Module", new System.Xml.Linq.XAttribute("Id", n)))), box("IncompatibleModules", clash.Select(n => new System.Xml.Linq.XElement("Module", new System.Xml.Linq.XAttribute("Id", n))))).ToString());
        Save(Path.Combine(dir, "bin", "x.dll"), id + " " + version);
    }
    static object[] Arr(object o) { return ((System.Collections.IEnumerable)o).Cast<object>().ToArray(); }
    static string Game(string name)
    {
        var g = Path.Combine(_root, name, "steamapps", "common", "Game");
        foreach (var m in Arr(new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(File.ReadAllText(_mods))).Select(Arr)) Module(Path.Combine(g, "Modules", (string)m[0]), (string)m[1], (string)m[2], (string)m[3], Arr(m[4]).Select(Arr), Arr(m[5]), Arr(m[6]));
        Module(Path.Combine(_root, name, "steamapps", "workshop", "content", "261550", "2875478172"), "BetterExceptionWindow", "v9.0.0", "", new object[0][], new object[0], new object[0]);
        Module(Path.Combine(_root, name, "steamapps", "workshop", "content", "261550", "3815085733"), "CavalryChargeAI", "v1.1.1", "", new[] { new object[] { "Native", "", 0 } }, new object[0], new object[0]);
        return g;
    }
    static Engine WithGame(string name, out string a, out string b)
    {
        var e = Setup(name, out a, out b); var g = Game(name); e = new Engine(Path.GetDirectoryName(e.LiveSaves), e.Data, () => null, g);
        var bin = Path.Combine(_root, name, "bin"); Directory.CreateDirectory(bin); e.Recycle = f => { var to = Path.Combine(bin, Guid.NewGuid().ToString("N")); if (Directory.Exists(f)) Directory.Move(f, to); else File.Move(f, to); return true; };
        return e;
    }
    static string HarmonyIn(Engine e) { return File.ReadAllText(Path.Combine(e.Game, "Modules", "Bannerlord.Harmony", "bin", "x.dll")); }
    static string Mods(Engine e) { return Snap(Path.Combine(e.Game, "Modules")) + "#" + Snap(e.VersionsDir); }
    static string Zip(string name, Action<string> fill) { var d = Path.Combine(_root, "zips", name); if (Directory.Exists(d)) Directory.Delete(d, true); Directory.CreateDirectory(d); fill(d); if (File.Exists(d + ".zip")) File.Delete(d + ".zip"); System.IO.Compression.ZipFile.CreateFromDirectory(d, d + ".zip"); return d + ".zip"; }
    static string Harmony(string v) { return Zip("harmony " + v, d => Module(Path.Combine(d, "Modules", "Bannerlord.Harmony"), "Bannerlord.Harmony", v, "Community", new object[0][], new object[] { "Native" }, new object[0])); }
    static List<Mod> Copy(Engine e, string k) { return e.Get(k).Mods.Select(m => m.Copy()).ToList(); }

    /// <summary>Copying a whole profile.</summary>
    static void Copies()
    {
        string a, b; string busy = null; var e = WithGame("copies", out a, out b); var docs = Path.GetDirectoryName(e.LiveSaves); e = new Engine(docs, e.Data, () => busy, e.Game); var s0 = Snap(docs) + Mods(e); var file = Path.Combine(e.Data, "profiles", a + ".xml"); var was = File.ReadAllText(file);
        var c = e.CopyProfile(a, "Second", false); Check(File.ReadAllText(Path.Combine(e.Data, "profiles", c.Key + ".xml")).Replace("Second", "Main game") == was && c.Key != a, "same list and versions"); Check(e.Profiles().FindIndex(p => p.Key == c.Key) == e.Profiles().FindIndex(p => p.Key == a) + 1, "right below the first"); Check(Snap(docs) + Mods(e) == s0 && e.ActiveKey == a && File.ReadAllText(file) == was && e.SavesOf(c.Key).Count == 0, "nothing else changed, no saves");
        Func<string, string> held = k => string.Join("|", e.SavesOf(k).Select(s => s.Name + File.ReadAllText(s.Path)).OrderBy(x => x)); var live = held(a); var parked = held(b);
        var d = e.CopyProfile(a, "Third", true); Check(held(d.Key) == live && held(a) == live && live != "", "with the saves of the one in use"); var f = e.CopyProfile(b, "Fourth", true); Check(held(f.Key) == parked && held(b) == parked && parked != "", "with the saves of another one");
        Check(Throws(() => e.CopyProfile(a, "second", true)) && e.Profiles().Count == 5, "a name that is taken"); busy = "The game is running"; Check(Throws(() => e.CopyProfile(a, "Fifth", true)) && e.Profiles().Count == 5, "saves wait for the game to close, and then nothing is made"); Check(!Throws(() => e.CopyProfile(a, "Fifth", false)), "the list alone does not"); busy = null;
        var r = e.SwitchTo(d.Key); Check(held(d.Key) == live && held(a) == live && r.Notes.Count == 0, "the copy can be put in use"); e.SwitchTo(a); Check(held(a) == live && held(d.Key) == live, "and left again");
        var ps = e.Profiles(); ps.First(p => p.Key == b).Pinned = true; e.SetOrder(ps); var g = e.CopyProfile(b, "Sixth", false); Check(e.Profiles()[0].Key == b && e.Profiles()[1].Key == g.Key && !e.Profiles()[1].Pinned, "the copy of a pinned one is first below the pins");
    }

    /// <summary>The ready-made profile for the plain game.</summary>
    static void Plain()
    {
        string a, b; var e = WithGame("plain", out a, out b); var before = Snap(Path.GetDirectoryName(e.LiveSaves)) + Mods(e); var known = e.Get(a).Mods.Concat(e.Get(b).Mods).Select(m => m.Id).Distinct().ToList();
        var k = e.MakeVanilla(); var p = e.Get(k); Check(k != null && p.Name == "Vanilla" && e.VanillaKey == k, "made"); var on = p.Mods.Where(m => m.On).Select(m => m.Id).ToList();
        Check(on.SequenceEqual(new[] { "Native", "SandBoxCore", "Sandbox", "StoryMode", "CustomBattle", "BirthAndDeath", "NavalDLC" }), "the game and War Sails are on: " + string.Join(",", on)); Check(p.Mods.All(m => m.Id != "Multiplayer") && e.Profiles()[0].Key == k && p.Pinned && e.Profiles().Count(x => x.Pinned) == 1, "pinned at the top");
        Check(p.Mods.All(m => known.Contains(m.Id) || e.Installed()[m.Id].Official) && e.Installed().Keys.Any(i => !known.Contains(i) && p.Mods.All(m => m.Id != i)), "mods no profile has seen are left to be pointed out");
        Check(e.ActiveKey == a && Snap(Path.GetDirectoryName(e.LiveSaves)) + Mods(e) == before, "nothing else changed"); Check(e.MakeVanilla() == null && e.Profiles().Count == 3, "made once");
        var saves = Live(e); var r = e.SwitchTo(k); Check(r.Missing.Count == 0 && Engine.Same(e.CurrentList(), p.Mods) && !Live(e).Contains(".sav"), "can be put in use, without saves"); e.SwitchTo(a); Check(Live(e) == saves, "and left again"); e.Delete(k); Check(e.MakeVanilla() == null && e.Profiles().Count == 2, "stays away once deleted");
        e = WithGame("plain2", out a, out b); Directory.Delete(Path.Combine(e.Game, "Modules", "NavalDLC"), true); k = e.MakeVanilla(); Check(e.Get(k).Mods.Where(m => m.On).Select(m => m.Id).SequenceEqual(on.Take(6)) && e.MissingMods(e.Get(k)).Count == 0, "without War Sails");
        e = WithGame("plain3", out a, out b); e.Rename(b, "vanilla"); Check(e.MakeVanilla() == null && e.Profiles().Count == 2 && e.MakeVanilla() == null, "the player's own Vanilla is left alone");
        e = WithGame("plain4", out a, out b); foreach (var f in Directory.GetFiles(Path.Combine(e.Data, "profiles"))) File.Delete(f); k = e.MakeVanilla(); Check(e.Get(k).Mods.Count == e.Installed().Values.Count(i => !i.Multiplayer), "as the first profile it knows every mod");
        // one that version 2.1 made
        for (int v = 0; v < 4; v++)
        {
            e = WithGame("plain6", out a, out b); k = e.MakeVanilla(); var note = Path.Combine(e.Data, "vanilla_made.txt"); var old = Copy(e, k); old.First(m => m.Id == "BirthAndDeath").On = false; if (v == 1) old.First(m => m.Id == "RTSCamera").On = true; e.Edit(k, old); File.WriteAllText(note, k); var ps = e.Profiles(); foreach (var x in ps) x.Pinned = v == 2; if (v == 2) ps.Reverse(); e.SetOrder(ps); if (v == 3) e.SwitchTo(k); var order = string.Join(",", e.Profiles().Select(x => x.Key)); var others = File.ReadAllText(Path.Combine(e.Data, "profiles", a + ".xml"));
            e.MakeVanilla(); Check(e.Get(k).Mods.First(m => m.Id == "BirthAndDeath").On == (v != 1), "birth and aging, unless the list was changed, " + v); Check(v == 2 ? string.Join(",", e.Profiles().Select(x => x.Key)) == order : e.Profiles()[0].Key == k && e.Get(k).Pinned, "pinned, " + v); Check(File.ReadAllText(Path.Combine(e.Data, "profiles", a + ".xml")) == others && (v != 3 || Engine.Same(e.CurrentList(), e.Get(k).Mods)), "the launcher follows, others stay, " + v);
            e.Edit(k, old); ps = e.Profiles(); foreach (var x in ps) x.Pinned = false; e.SetOrder(ps); e.MakeVanilla(); Check(!e.Get(k).Mods.First(m => m.Id == "BirthAndDeath").On && !e.Get(k).Pinned, "only once, " + v);
        }
        e = Setup("plain5", out a, out b); Check(e.MakeVanilla() == null && e.VanillaKey == null, "waits until the game is found");
    }

    /// <summary>Starting the game without its launcher, and lists that were changed outside this program.</summary>
    static void Outside()
    {
        string a, b; var e = WithGame("play", out a, out b); List<Mod> l0; var wrong = new List<string>(); var words = e.StartWords(wrong); var on = e.CurrentList().Where(m => m.On).Select(m => m.Id).ToList();
        Check(words == "/singleplayer _MODULES_*" + string.Join("*", on) + "*_MODULES_" && wrong.Count == 0 && on.Count > 80, "the real list goes to the game whole and in order: " + string.Join("; ", wrong)); Save(Path.Combine(_root, "words.txt"), words);
        Check(e.GameExe == null && !e.NeedsSteam, "no game program there"); Save(Path.Combine(e.Game, "bin", "Win64_Shipping_Client", "Bannerlord.exe"), "x"); Save(Path.Combine(e.Game, "Modules", "Native", "steam.target"), ""); Check(e.GameExe != null && e.NeedsSteam, "found");
        e.SwitchTo(b); words = e.StartWords(wrong); Check(words.Contains("*Native*SandBoxCore*") && words.Contains("*StoryMode*") && !words.Contains("*RCM*") && !words.Contains("*Multiplayer*"), "and the other profile's after a switch, with the official mods the launcher always turns on"); e.SwitchTo(a);
        // what the launcher does by itself is not a change
        l0 = Copy(e, a); l0.Insert(3, new Mod { Id = "Long gone", On = true }); l0.First(m => m.Id == "StoryMode").On = false; var inst = e.Installed(); Check(Engine.Fits(l0, e.CurrentList(), inst) && Engine.Fits(e.CurrentList(), l0, inst) && !Engine.Same(l0, e.CurrentList()), "a mod that is gone and an official one don't count"); l0.First(m => m.Id == "RCM").On = false; Check(!Engine.Fits(l0, e.CurrentList(), inst), "another one does");
        // changed by hand: nothing in the profile changes, not even when it is edited itself
        var file = Path.Combine(e.Data, "profiles", a + ".xml"); var saved = File.ReadAllText(file); var d = System.Xml.Linq.XDocument.Load(e.LauncherFile); Func<string, System.Xml.Linq.XElement> row = id => d.Root.Element("SingleplayerData").Descendants("UserModData").First(x => (string)x.Element("Id") == id);
        row("RCM").SetElementValue("IsSelected", "false"); row("Native").SetElementValue("IsSelected", "false"); row("ROT-Core").SetElementValue("IsSelected", "false"); d.Save(e.LauncherFile); var hand = File.ReadAllText(e.LauncherFile);
        words = e.StartWords(wrong); Check(words.Contains("*Native*") && !words.Contains("*RCM*") && !words.Contains("*ROT-Core*") && wrong.Any(w => w.Contains("needs ROT-Core, which is off")), "official mods stay on, a mod that lacks another is named: " + wrong.Count);
        var l = Copy(e, a); l.First(m => m.Id == "RTSCamera").On = !l.First(m => m.Id == "RTSCamera").On; e.Edit(a, l); Check(File.ReadAllText(e.LauncherFile) == hand && File.ReadAllText(file) != saved, "editing the profile leaves the list made by hand alone"); 
        var cur = e.CurrentList(); var n = e.Create("By hand", cur); saved = File.ReadAllText(file); var before = Snap(e.LiveSaves); e.SwitchTo(n.Key); Check(e.ActiveKey == n.Key && Engine.Same(e.CurrentList(), cur) && File.ReadAllText(file) == saved, "saved as its own profile and in use, the first one untouched"); e.SwitchTo(a); Check(Engine.Same(e.CurrentList(), e.Get(a).Mods) && Snap(e.LiveSaves) == before, "and back again");
    }

    /// <summary>Mods that were put in the game's folder after the profiles were saved.</summary>
    static void NewlyInstalled()
    {
        string a, b; var e = WithGame("fresh", out a, out b); var m = Path.Combine(e.Game, "Modules"); var none = new object[0][]; var no = new object[0];
        foreach (var k in new[] { a, b }) { var full = Copy(e, k); Engine.AddNew(full, e.Installed()); e.Edit(k, full); } Check(Engine.AddNew(Copy(e, a), e.Installed()).Count == 0, "nothing new in a list that knows every mod");
        Module(Path.Combine(m, "QuickStart"), "QuickStart", "v1.2", "Community", new[] { new object[] { "Sandbox", "", 0 } }, no, no); Module(Path.Combine(m, "EarlyBird"), "EarlyBird", "v2.0.0", "Community", none, new object[] { "Native" }, no); Module(Path.Combine(m, "ForServers"), "ForServers", "v1", "Community", none, no, no);
        var f = Path.Combine(m, "ForServers", "SubModule.xml"); File.WriteAllText(f, File.ReadAllText(f).Replace("<DependedModules", "<ModuleCategory value=\"Multiplayer\" /><DependedModules"));
        var all = e.Installed(); Check(all["ForServers"].Multiplayer && !all["QuickStart"].Multiplayer && !all["Native"].Multiplayer, "multiplayer mods are recognised");
        var was = Copy(e, a); var l = Copy(e, a); var added = Engine.AddNew(l, all); Check(added.OrderBy(x => x).SequenceEqual(new[] { "EarlyBird", "QuickStart" }) && l.Count == was.Count + 2 && l.Where(x => added.Contains(x.Id)).All(x => !x.On), "new mods are listed, turned off: " + string.Join(",", added));
        Check(l.Last().Id == "QuickStart" && l.FindIndex(x => x.Id == "EarlyBird") < l.FindIndex(x => x.Id == "Native") && l.Where(x => !added.Contains(x.Id)).Select(x => x.Id).SequenceEqual(was.Select(x => x.Id)) && Rules.Sort(l, all).Select(x => x.Id).SequenceEqual(l.Select(x => x.Id)), "each where the launcher loads it, the others stay");
        Check(Engine.Same(l, was) && e.CurrentList().All(x => x.Id != "QuickStart"), "looking at them changes nothing");
        var note = e.Get(b).Mods.Count; e.LeaveOff(b); Check(e.Get(b).Mods.Count == note + 2 && Engine.Same(e.Get(b).Mods, Copy(e, b)) && e.CurrentList().All(x => x.Id != "QuickStart") && Engine.AddNew(Copy(e, b), all).Count == 0, "leaving new mods off is noted in the profile alone");
        // ticking one before the launcher has ever seen it
        Rules.Tick(l, "QuickStart", true, all); e.Edit(a, l); var now = e.CurrentList(); var q = now.FirstOrDefault(x => x.Id == "QuickStart"); Check(q != null && q.On && q.Version == "v1.2.0.0" && Engine.Same(now, l) && now.Select(x => x.Id).Distinct().Count() == now.Count, "the launcher's list gets it");
        Check(e.MissingMods(e.Get(a)).Count == 0 && Engine.AddNew(Copy(e, a), all).Count == 0, "it isn't missing, and no longer new once saved");
        // another profile that has never seen it: a switch leaves it off, and back again it is on
        Check(e.SwitchTo(b).Missing.Count == 0 && e.CurrentList().First(x => x.Id == "QuickStart").On == false && Engine.Same(e.CurrentList(), e.Get(b).Mods), "off in the other profile"); e.SwitchTo(a); Check(e.CurrentList().First(x => x.Id == "QuickStart").On && Engine.Same(e.CurrentList(), e.Get(a).Mods), "on again after switching back");
        // ticked in a profile that is not in use, for a mod the launcher has never seen
        Module(Path.Combine(m, "Later"), "Later", "v1", "Community", none, no, no); all = e.Installed(); l = Copy(e, b); Engine.AddNew(l, all); Rules.Tick(l, "Later", true, all); e.Edit(b, l); Check(e.CurrentList().All(x => x.Id != "Later") && e.MissingMods(e.Get(b)).Count == 0, "waits for the switch"); Check(e.SwitchTo(b).Missing.Count == 0 && e.CurrentList().First(x => x.Id == "Later").On, "and is on after it");
        Directory.Delete(Path.Combine(m, "Later"), true); e.SwitchTo(a); l = e.CurrentList(); Check(e.Get(b).Mods.Any(x => x.Id == "Later" && x.On) && !Engine.AddNew(Copy(e, a), e.Installed()).Contains("Later"), "a removed mod isn't offered");
    }

    static void NewParts()
    {
        string a, b; var e = WithGame("versions", out a, out b); var all = e.Installed();
        Check(all.Count == 93 && all["CavalryChargeAI"].Workshop && !all["Native"].Workshop, "mods found: " + all.Count);
        // order: the launcher must find nothing to change in the real list
        var real = e.CurrentList(); Check(Rules.Sort(real, all).Select(m => m.Id).SequenceEqual(real.Select(m => m.Id)), "the real list is already in the launcher's order");
        var ids = real.Select(m => m.Id).ToList(); var rnd = new Random(5); int moved = 0;
        for (int n = 0; n < 3000; n++)
        {   // any move we allow must survive the launcher's own sorting
            var id = ids[rnd.Next(ids.Count)]; var rest = ids.Where(x => x != id).ToList(); var room = Rules.RoomFor(id, rest, all); if (room.Lowest > room.Highest) { Check(false, "no room for " + id); break; }
            var at = rnd.Next(room.Lowest, room.Highest + 1); rest.Insert(at, id); var made = rest.Select(x => new Mod { Id = x }).ToList();
            if (!Rules.Sort(made, all).Select(m => m.Id).SequenceEqual(rest)) { Check(false, "launcher would move something after " + id + " to " + at); break; }
            if (!rest.SequenceEqual(ids)) moved++; ids = rest;
        }
        Check(moved > 1500, "many moves tried: " + moved);
        var r0 = Rules.RoomFor("Sandbox", real.Select(m => m.Id).Where(x => x != "Sandbox").ToList(), all); Check(r0.Above == "SandBoxCore" && r0.Below != null, "limits name the mods: " + r0.Above + ", " + r0.Below);
        // ticks
        var t = Copy(e, a); var also = Rules.Tick(t, "ROT-Core", false, all); Check(also.Contains("ROT_Map") && also.Contains("ROT.LargerTaverns") && !also.Contains("MyrmidonsMoreTaverns"), "turning a mod off turns off what needs it, not what only likes it: " + string.Join(",", also));
        also = Rules.Tick(t, "ROT.LargerTaverns", true, all); Check(t.First(m => m.Id == "ROT-Core").On && also.Contains("ROT_essos"), "turning it on brings back what it needs"); Check(Throws(() => Rules.Tick(t, "Native", false, all)), "Native can't be off");
        all.Remove("VB_Armors"); Check(Throws(() => Rules.Tick(t.Select(m => new Mod { Id = m.Id }).ToList(), "TavernmaidsNavalDLC", true, all)), "a mod whose need is gone can't go on");
        // editing: the profile in use changes the launcher's list, another one doesn't
        var l = Copy(e, a); var q = l.First(m => m.Id == "BannerEditor"); l.Remove(q); l.Insert(25, q); l.First(m => m.Id == "RCM").On = false; e.Edit(a, l); Check(Engine.Same(e.CurrentList(), l) && Engine.Same(e.Get(a).Mods, l), "edit of the profile in use reaches the launcher");
        var before = File.ReadAllText(e.LauncherFile); l = Copy(e, b); l.First(m => m.Id == "RTSCamera").On = true; e.Edit(b, l); Check(File.ReadAllText(e.LauncherFile) == before && e.Get(b).Mods.First(m => m.Id == "RTSCamera").On, "edit of another profile doesn't");
        Check(Rules.Sort(e.Get(b).Mods, e.Installed()).Select(m => m.Id).SequenceEqual(e.Get(b).Mods.Select(m => m.Id)), "an edited profile is stored in the launcher's order");
        NewlyInstalled(); Outside(); Plain(); Copies();
        // versions
        var s0 = Mods(e); Check(Throws(() => e.AddVersion(Harmony("v2.4.2.225"))), "same version refused"); Check(e.AddVersion(Harmony("v2.3.3")).SequenceEqual(new[] { "Bannerlord.Harmony v2.3.3" }), "version added");
        Check(HarmonyIn(e).EndsWith("v2.4.2.225"), "adding changes nothing in Modules"); Check(e.Profiles().All(p => p.Mods.First(m => m.Id == "Bannerlord.Harmony").Use == "v2.4.2.225"), "every profile keeps the version it had"); Check(!Directory.GetDirectories(e.VersionsDir).Any(d => Path.GetFileName(d).StartsWith("_")), "nothing left over from adding");
        var ch = e.Choices(e.Installed(), e.Profiles()); Check(ch.Count == 1 && ch["Bannerlord.Harmony"].Count == 2 && ch["Bannerlord.Harmony"][0].UsedBy.Count == 2 && ch["Bannerlord.Harmony"][1].UsedBy.Count == 0, "choices");
        l = Copy(e, b); l.First(m => m.Id == "Bannerlord.Harmony").Use = "v2.3.3"; e.Edit(b, l); Check(HarmonyIn(e).EndsWith("v2.4.2.225"), "choosing for another profile waits for the switch");
        var sA = Mods(e); e.SwitchTo(b); Check(HarmonyIn(e).EndsWith("v2.3.3"), "switch swaps the version"); Check(e.CurrentList().First(m => m.Id == "Bannerlord.Harmony").Version == "v2.3.3.0", "launcher is told the version"); Check(Directory.GetDirectories(Path.Combine(e.Game, "Modules")).Length == 91, "still one folder for each mod");
        e.SwitchTo(a); Check(Mods(e) == sA, "switching back puts every folder back"); e.Undo(); Check(HarmonyIn(e).EndsWith("v2.3.3"), "undo swaps versions too"); e.Undo(); Check(Mods(e) == sA, "and back");
        l = Copy(e, a); l.First(m => m.Id == "Bannerlord.Harmony").Use = "v2.3.3"; var liveBefore = Live(e); e.Edit(a, l); Check(HarmonyIn(e).EndsWith("v2.3.3") && Live(e) == liveBefore, "choosing for the profile in use swaps at once and leaves the saves alone"); Check(e.PreviousKey == b, "undo of the last switch still there");
        Check(Throws(() => e.RemoveVersion("Bannerlord.Harmony", "v2.3.3")), "version in use can't be removed"); Check(!Throws(() => e.RemoveVersion("Bannerlord.Harmony", "v2.4.2.225")) && e.VersionsOf("Bannerlord.Harmony").Count == 1, "unused version removed");
        var r = e.SwitchTo(b); r = e.SwitchTo(a); Check(HarmonyIn(e).EndsWith("v2.3.3"), "only one version left: it stays");
        // adding: refusals
        Check(Throws(() => e.AddVersion(Zip("workshop", d => Module(Path.Combine(d, "CavalryChargeAI"), "CavalryChargeAI", "v9", "", new object[0][], new object[0], new object[0])))), "Workshop mod refused"); Check(Throws(() => e.AddVersion(Zip("new", d => Module(Path.Combine(d, "Other"), "Other", "v9", "", new object[0][], new object[0], new object[0])))), "mod that isn't installed refused");
        Check(Throws(() => e.AddVersion(Zip("empty", d => Save(Path.Combine(d, "readme.txt"), "x")))), "zip without a mod refused"); Save(Path.Combine(_root, "zips", "broken.zip"), "not a zip"); Check(Throws(() => e.AddVersion(Path.Combine(_root, "zips", "broken.zip"))), "broken zip refused");
        var evil = Harmony("v6.6.6"); using (var z = System.IO.Compression.ZipFile.Open(evil, System.IO.Compression.ZipArchiveMode.Update)) using (var w = new StreamWriter(z.CreateEntry("../../../evil.txt").Open())) w.Write("x"); Check(Throws(() => e.AddVersion(evil)) && !Directory.GetFiles(_root, "evil.txt", SearchOption.AllDirectories).Any(), "zip that writes outside its folder refused");
        var folder = Path.Combine(_root, "zips", "harmony v2.4.0"); Harmony("v2.4.0"); e.AddVersion(folder); Check(e.VersionsOf("Bannerlord.Harmony").Count == 2 && Directory.Exists(Path.Combine(folder, "Modules")), "added from a folder, which stays where it was");
        // the power goes out while a switch also swaps a mod's folder, and while the profile in use is changed
        for (int kind = 0; kind < 2; kind++) for (int at = 1; at < 40; at++)
        {
            e = WithGame("cutv", out a, out b); e.AddVersion(Harmony("v2.3.3")); l = Copy(e, b); l.First(m => m.Id == "Bannerlord.Harmony").Use = "v2.3.3"; e.Edit(b, l); var want = Mods(e) + Live(e) + Snap(e.ParkedSaves) + File.ReadAllText(e.LauncherFile) + Snap(Path.Combine(e.Data, "profiles")); int n = 0; e.Step = st => { if (++n == at) throw new Cut(); };
            var x = Copy(e, a); x.First(m => m.Id == "Bannerlord.Harmony").Use = "v2.3.3"; x.First(m => m.Id == "RCM").On = false;
            try { if (kind == 0) e.SwitchTo(b); else e.Edit(a, x); Check(HarmonyIn(e).EndsWith("v2.3.3"), "swapped"); break; } catch (Cut) { }
            e = new Engine(Path.GetDirectoryName(e.LiveSaves), e.Data, () => null, e.Game); var msg = e.Recover(); var now = Mods(e) + Live(e) + Snap(e.ParkedSaves) + File.ReadAllText(e.LauncherFile) + Snap(Path.Combine(e.Data, "profiles"));
            if (msg.Contains("was finished")) Check(HarmonyIn(e).EndsWith("v2.3.3"), "finished stays finished"); else Check(now == want, "all put back, kind " + kind + " step " + at); _cuts++;
        }
        // a folder that Windows won't let go of
        e = WithGame("stuck", out a, out b); e.AddVersion(Harmony("v2.3.3")); l = Copy(e, a); l.First(m => m.Id == "Bannerlord.Harmony").Use = "v2.3.3"; s0 = Mods(e) + Snap(Path.Combine(e.Data, "profiles")); int k = 0; e.Step = st => { if (++k == 2) throw new IOException("in use"); }; Check(Throws(() => e.Edit(a, l)) && Mods(e) + Snap(Path.Combine(e.Data, "profiles")) == s0 && !e.Unfinished, "all put back when a folder is in use");
        // Windows blocks the documents folder: nothing at all may change
        foreach (var x in new Exception[] { new FileNotFoundException("no"), new UnauthorizedAccessException("no") })
        {
            e = WithGame("blocked", out a, out b); var dir = Path.GetDirectoryName(e.LiveSaves); var one = Path.Combine(e.LiveSaves, "saveauto1.sav"); var all0 = Snap(dir) + Snap(e.Data) + Mods(e); e.Probe = d => { throw x; };
            Action<Action, string> no = (what, name) => { bool hit = false; try { what(); } catch (BlockedError) { hit = true; } Check(hit && Snap(dir) + Snap(e.Data) + Mods(e) == all0, "blocked, nothing changed: " + name); };
            no(() => e.SwitchTo(b), "switch"); no(() => e.DeleteSaves(new List<string> { one }), "delete"); no(() => e.CopySave(one, b), "copy"); var l2 = Copy(e, a); l2.Reverse(); no(() => e.Edit(a, l2), "order");
        }
        e = WithGame("probe", out a, out b); var d0 = Snap(Path.GetDirectoryName(e.LiveSaves)); e.Probe(Path.GetDirectoryName(e.LiveSaves)); Check(Snap(Path.GetDirectoryName(e.LiveSaves)) == d0, "the check leaves nothing behind");
        // the player's order of the profiles, and pins
        e = WithGame("order", out a, out b); Func<string> keys = () => string.Join(",", e.Profiles().Select(p => p.Key + (p.Pinned ? "*" : ""))); var by = e.Profiles(); var first = by[0].Key; var second = by[1].Key; by.Reverse(); var mods0 = Mods(e) + Snap(Path.GetDirectoryName(e.LiveSaves)) + Snap(Path.Combine(e.Data, "profiles"));
        e.SetOrder(by); Check(Mods(e) + Snap(Path.GetDirectoryName(e.LiveSaves)) + Snap(Path.Combine(e.Data, "profiles")) == mods0, "the order touches nothing else"); Check(keys() == second + "," + first, "own order: " + keys()); by[1].Pinned = true; e.SetOrder(by); Check(keys() == first + "*," + second, "pinned comes first: " + keys());
        var third = e.Create("AAA new", e.CurrentList()).Key; Check(keys() == first + "*," + second + "," + third, "a new profile comes last"); e.Delete(third); e.Rename(second, "zzz"); Check(keys() == first + "*," + second, "renaming and deleting keep the order"); e.Rename(second, "BBB"); e.SwitchTo(b); e.Undo(); Check(keys() == first + "*," + second, "switching keeps the order");
        File.WriteAllText(Path.Combine(e.Data, "order.xml"), "<Order><Prof"); Check(e.Profiles().Count == 2 && !e.Profiles().Any(p => p.Pinned), "a damaged order only loses the order");
        // other folders for the game and its saves
        e = WithGame("folders", out a, out b); var here = Path.GetDirectoryName(e.LiveSaves); string found = e.Game; var f1 = new Folders(e.Data, () => here, () => found);
        Check(f1.Docs == here && f1.Game == e.Game && Folders.AsGame(Path.Combine(e.Game, "Modules")) == e.Game && Folders.AsDocs(e.LiveSaves) == here && Folders.AsGame(here) == null && Folders.AsDocs(e.Game) == null && Folders.AsGame("Modules") == null && Folders.AsGame("") == null && Folders.AsGame(null) == null, "folders are recognised");
        var there = Path.Combine(_root, "folders_new"); Directory.CreateDirectory(Path.Combine(there, "Configs")); File.Copy(e.LauncherFile, Path.Combine(there, "Configs", "LauncherData.xml")); Directory.CreateDirectory(Path.Combine(there, "Game Saves"));
        var other = WithGame("folders2", out a, out b).Game; string a1, b1; e = WithGame("folders", out a1, out b1); e.AddVersion(Harmony("v2.3.3")); Check(e.VersionsLeftBehind(other) == 1 && e.VersionsLeftBehind(e.Game) == 0, "versions left behind are counted");
        e.SwitchTo(b1); Check(e.PreviousKey != null && e.SeparateSaves, "there is a switch to undo"); var still = Snap(e.Data) + Snap(here) + Snap(there);
        Check(Throws(() => e.ChangeFolders(f1, there, e.Game)) && Snap(e.Data) + Snap(here) + Snap(there) == still, "other profiles' saves would stay behind: refused, nothing changed");
        Check(Throws(() => e.ChangeFolders(f1, Path.Combine(_root, "nowhere"), e.Game)) && Throws(() => e.ChangeFolders(f1, here, there)) && Snap(e.Data) + Snap(here) + Snap(there) == still, "wrong folders are refused");
        var running = new Engine(here, e.Data, () => "The game is running", e.Game); Check(Throws(() => running.ChangeFolders(f1, here, other)), "not while the game runs");
        Directory.CreateDirectory(Path.Combine(there, "Profile Saves")); var files = Snap(here) + Snap(there); var e2 = e.ChangeFolders(f1, there, other); Check(Snap(here) + Snap(there) == files, "changing folders moves no files");
        Check(e2.LiveSaves.StartsWith(there) && e2.Game == other && e2.SeparateSaves && e2.ActiveKey == b1 && e2.PreviousKey == null, "the new folders are used, the old switch can't be undone there");
        var f2 = new Folders(e.Data, () => here, () => found); Check(f2.Docs == there && f2.Game == other, "remembered after a restart"); e2.ChangeFolders(f2, here, found); f2 = new Folders(e.Data, () => "moved", () => "elsewhere"); Check(f2.Docs == "moved" && f2.GameAsSet == "elsewhere", "found folders are not pinned down");
        File.WriteAllText(Path.Combine(e.Data, "settings.xml"), "<Sett"); f2 = new Folders(e.Data, () => here, () => found); Check(f2.Docs == here && f2.Game == found, "damaged settings: back to what is found");
        File.WriteAllText(Path.Combine(e.Data, "settings.xml"), "<Settings game=\"/gone\" />"); f2 = new Folders(e.Data, () => here, () => found); Check(f2.Game == null && f2.GameAsSet == "/gone", "a set folder that is gone is not replaced");
        // backups: only the latest switch
        e = WithGame("trim", out a, out b); var sav = Path.Combine(e.BackupsDir, "saves"); e.SwitchTo(b); Save(Path.Combine(e.LiveSaves, "saveauto1.sav"), "B-later"); e.SwitchTo(a); Save(Path.Combine(e.LiveSaves, "saveauto1.sav"), "A-later"); e.SwitchTo(b);
        Check(Directory.GetFiles(sav).Select(File.ReadAllText).OrderBy(x => x, StringComparer.Ordinal).SequenceEqual(new[] { "A-1", "A-auto2", "A-later", "B-2", "B-later" }), "only the latest switch is kept: " + string.Join(",", Directory.GetFiles(sav).Select(File.ReadAllText))); Check(Directory.GetFiles(Path.Combine(e.BackupsDir, "launcher")).Length == 1, "one launcher list"); e.Undo(); Check(e.ActiveKey == a, "undo still works after clearing");
        // deleting saves
        var f = Path.Combine(e.LiveSaves, "saveauto1.sav"); var c = e.CopySave(f, b); e.DeleteSaves(new List<string> { f }); Check(!File.Exists(f) && Directory.GetFiles(Path.Combine(_root, "trim", "bin")).Select(File.ReadAllText).SequenceEqual(new[] { "A-later" }), "save is in the bin"); Check(!Directory.GetFiles(sav).Select(File.ReadAllText).Contains("A-later") && Directory.GetFiles(sav).Length == 4, "its backup is gone, the others stay"); Check(File.ReadAllText(Path.Combine(e.ParkedSaves, b, c + ".sav")) == "A-later", "the player's own copy in another profile stays");
        Check(Throws(() => e.DeleteSaves(new List<string> { e.LauncherFile })), "only saves can be deleted"); f = Path.Combine(e.LiveSaves, "save001.sav"); e.Recycle = x => false; Check(Throws(() => e.DeleteSaves(new List<string> { f })) && File.Exists(f), "bin refuses: save stays, and so does its backup"); Check(Directory.GetFiles(sav).Select(File.ReadAllText).Contains("A-1"), "backup stays too");
        // two states of one autosave in the same campaign, and another profile's autosave of the same name
        Func<string, string, byte[]> made2 = (id, day) => { var j = Encoding.UTF8.GetBytes("{\"List\":{\"UniqueGameId\":\"" + id + "\",\"DayLong\":\"" + day + "\",\"Modules\":\"Native\"}}"); return BitConverter.GetBytes(j.Length).Concat(j).ToArray(); };
        e = WithGame("states", out a, out b); sav = Path.Combine(e.BackupsDir, "saves"); f = Path.Combine(e.LiveSaves, "saveauto1.sav"); File.WriteAllBytes(f, made2("campA", "1")); File.WriteAllBytes(Path.Combine(e.ParkedSaves, b, "saveauto1.sav"), made2("campB", "5")); e.SwitchTo(b); e.SwitchTo(a); File.WriteAllBytes(f, made2("campA", "9")); File.SetLastWriteTime(f, DateTime.Now.AddMinutes(1)); e.DeleteSaves(new List<string> { f });
        var left = Directory.GetFiles(sav, "saveauto1__*").Select(x => Engine.ReadSave(x).Campaign).ToList(); Check(left.SequenceEqual(new[] { "campB" }), "earlier state deleted, the other campaign's kept: " + string.Join(",", left));
    }
    static int _cuts;

    /// <summary>The marks beside moved mods.</summary>
    static void MovedMarks()
    {
        var was = "a b c d e f g h".Split(' ').ToList(); var now = was.ToList(); var hand = new List<string>(); Action<string, int> move = (x, to) => { now.Remove(x); now.Insert(to, x); hand.Remove(x); hand.Add(x); };
        Func<string> marks = () => string.Join(" ", Rules.Moves(was, now, hand).OrderBy(m => m.Key).Select(m => m.Key + m.Value)); Check(marks() == "", "an unchanged list has no marks");
        move("e", 1); Check(marks() == "e3", "one mod moved up 3 is the only one marked: " + marks()); move("e", 4); Check(marks() == "", "moved back: no mark"); move("b", 6); Check(marks() == "b-5", "moved down 5: " + marks());
        move("b", 1); move("d", 2); Check(marks() == "d1", "of two neighbours the one that was taken is marked: " + marks()); move("h", 0); Check(marks() == "d0 h7" || marks() == "h7", "the last one to the top: " + marks());
        now = "a c b d e f g h".Split(' ').ToList(); hand.Clear(); Check(Rules.Moves(was, now, hand).Count == 1, "a swap nobody made by hand marks one mod");
        var r = new Random(3); for (int n = 0; n < 200; n++) { now = was.ToList(); hand.Clear(); for (int k = r.Next(1, 6); k > 0; k--) move(was[r.Next(8)], r.Next(8)); var m = Rules.Moves(was, now, hand); var rest = now.Where(x => !m.ContainsKey(x) && was.IndexOf(x) != now.IndexOf(x)); if (m.Any(x => was.IndexOf(x.Key) - now.IndexOf(x.Key) != x.Value || !hand.Contains(x.Key))) Check(false, "marks are true and only on mods taken by hand"); }
        Check(true, "random moves");
    }
    static void Main(string[] args)
    {
        _src = args[0]; _mods = Path.Combine(args[1], "mods.json"); args = new[] { args[0] }.Concat(args.Skip(2)).ToArray(); _root = Path.Combine(Path.GetTempPath(), "mptest"); string a, b;
        MovedMarks(); NewParts();
        // the launcher's file
        var e = Setup("plain", out a, out b); var before = File.ReadAllBytes(e.LauncherFile); var liveA = Live(e); var r = e.SwitchTo(b);
        Check(r.Missing.Count == 0 && e.ActiveKey == b, "switch to B"); Check(Engine.Same(e.CurrentList(), e.Get(b).Mods), "B list in the launcher"); Check(e.CurrentList().Count == 91, "no mod dropped from the list");
        Check(e.CurrentList().Select(m => m.Id).SequenceEqual(e.Get(b).Mods.Select(m => m.Id)), "B order"); Check(Live(e) == "/b only.sav=B-2|/saveauto1.sav=B-auto1|/steam_autocloud.vdf=steam", "B saves live: " + Live(e));
        var x = System.Xml.Linq.XDocument.Load(e.LauncherFile).Root; var o = System.Xml.Linq.XDocument.Load(Path.Combine(_src, "OzairPlay.xml")).Root;
        Check(System.Xml.Linq.XNode.DeepEquals(x.Element("MultiplayerData"), o.Element("MultiplayerData")) && System.Xml.Linq.XNode.DeepEquals(x.Element("DLLCheckData"), o.Element("DLLCheckData")), "other parts of the file untouched");
        Save(Path.Combine(e.LiveSaves, "saveauto1.sav"), "B-auto1-newer"); e.SwitchTo(a);
        Check(Live(e) == liveA, "A saves back"); Check(File.ReadAllBytes(e.LauncherFile).SequenceEqual(before), "launcher file byte for byte the same after going back");
        e.Undo(); Check(e.ActiveKey == b && Live(e).Contains("B-auto1-newer"), "undo goes to B"); e.Undo(); Check(e.ActiveKey == a && Live(e) == liveA, "undo again goes to A");
        Check(new Engine(Path.GetDirectoryName(e.LiveSaves), e.Data, () => null).ActiveKey == a, "remembered after reopening");
        Check(Directory.GetFiles(Path.Combine(e.BackupsDir, "saves")).Select(File.ReadAllText).Contains("B-auto1-newer"), "save backed up");
        // copies, Steam bringing saves back
        var nm = e.CopySave(Path.Combine(e.LiveSaves, "saveauto1.sav"), b); Check(nm == "saveauto1_2", "copy gets a free name: " + nm); r = e.SwitchTo(b); Check(r.Notes.Count == 0, "own copy not reported"); e.SwitchTo(a); Check(Live(e) == liveA, "A keeps its save after copying it");
        File.Copy(Path.Combine(e.ParkedSaves, b, "b only.sav"), Path.Combine(e.LiveSaves, "b only.sav")); r = e.SwitchTo(b); Check(r.Notes.SequenceEqual(new[] { "b only.sav" }), "save brought back by Steam is reported");
        // refusals change nothing
        string busy = null; e = Setup("busy", out a, out b, () => busy); busy = "The game is running"; var s0 = Snap(Path.GetDirectoryName(e.LiveSaves)); Check(Throws(() => e.SwitchTo(b)), "refuses while the game runs"); Check(Snap(Path.GetDirectoryName(e.LiveSaves)) == s0, "nothing changed"); busy = null;
        Check(Throws(() => e.Delete(a)), "can't delete the profile in use"); Check(Throws(() => e.Create("main GAME", new List<Mod>())), "no double names"); var kept = e.Delete(b); Check(kept != null && Directory.GetFiles(kept).Length == 2, "deleting a profile keeps its saves"); Check(e.Create("Test: a/b?", new List<Mod>()).Key != b, "a new profile never picks up old saves");
        // mods gone and mods new
        e = Setup("mods", out a, out b); var l = e.CurrentList(); l.RemoveAll(m => m.Id == "RTSCamera"); l.Insert(0, new Mod { Id = "GoneMod", On = true }); var c = e.Create("c", l); r = e.SwitchTo(c.Key);
        Check(r.Missing.SequenceEqual(new[] { "GoneMod" }), "missing mod reported"); var now = e.CurrentList(); Check(now.Last().Id == "RTSCamera" && !now.Last().On, "unknown mod kept, unticked"); Check(Live(e) == "/steam_autocloud.vdf=steam", "new profile starts without saves");
        // an error halfway puts everything back at once
        e = Setup("error", out a, out b); s0 = Live(e) + Snap(e.ParkedSaves) + File.ReadAllText(e.LauncherFile); int k = 0; e.Step = st => { if (++k == 5) throw new IOException("disk"); }; Check(Throws(() => e.SwitchTo(b)), "error reported"); Check(s0 == Live(e) + Snap(e.ParkedSaves) + File.ReadAllText(e.LauncherFile) && !e.Unfinished, "all put back after an error");
        // the power goes out at every possible step, with and without the game writing saves before we get to repair it
        int cuts = 0;
        for (int at = 1; at < 40; at++)
        {
            bool done = false;
            for (int v = 0; v < 3; v++)
            {
                e = Setup("cut", out a, out b); var want = Live(e) + Snap(e.ParkedSaves); var all = AllContent(e); var list = File.ReadAllText(e.LauncherFile); int n = 0; e.Step = st => { if (++n == at) throw new Cut(); };
                try { e.SwitchTo(b); done = true; break; } catch (Cut) { }
                cuts++; Check(e.Unfinished, "journal is there"); Check(Throws(() => e.SwitchTo(a)), "no new switch before the repair");
                if (v > 0) { Save(Path.Combine(e.LiveSaves, "saveauto1.sav"), "written-after-cut"); all.Add("written-after-cut"); }
                e = new Engine(Path.GetDirectoryName(e.LiveSaves), e.Data, () => null);
                if (v == 2) { var j = File.ReadAllBytes(Path.Combine(e.Data, "unfinished_switch.xml")); e.Recover(); File.WriteAllBytes(Path.Combine(e.Data, "unfinished_switch.xml"), j); } // the repair itself is cut off at its very end
                var msg = e.Recover(); Check(msg != null && !e.Unfinished, "repaired at step " + at);
                if (e.ActiveKey == a) { Check(File.ReadAllText(e.LauncherFile) == list, "list put back, step " + at + " v" + v); if (v == 0) Check(Live(e) + Snap(e.ParkedSaves) == want, "saves put back, step " + at); else Check(Live(e) == want.Substring(0, Live(e).Length), "A's saves put back, step " + at + " v" + v); }
                else Check(e.ActiveKey == b && Engine.Same(e.CurrentList(), e.Get(b).Mods), "finished switch stays finished");
                if (v == 0 || e.ActiveKey == a) Check(all.All(AllContent(e).Contains), "no save lost, step " + at + " v" + v);
                Check(!Throws(() => e.SwitchTo(e.ActiveKey == a ? b : a)), "can switch after the repair, step " + at + " v" + v);
            }
            if (done) break;
        }
        Check(cuts >= 21, "enough cuts: " + cuts);
        // the real saves
        if (args.Length > 1)
        {
            e = Setup("real", out a, out b); foreach (var f in Directory.GetFiles(args[1], "*.sav")) { var i = Engine.ReadSave(f); var m = Engine.BestMatch(i, e.Profiles()); Console.WriteLine(i.Name + ": " + i.Character + ", day " + i.Day + ", " + i.Mods.Count + " mods, belongs to " + (m == null ? "?" : m.Name)); Check(m != null && m.Key == a, "real save matched"); File.Copy(f, Path.Combine(e.LiveSaves, i.Name + ".sav"), true); }
            var w = System.Diagnostics.Stopwatch.StartNew(); e.SwitchTo(b); Console.WriteLine("switch with real saves: " + w.ElapsedMilliseconds + " ms"); e.SwitchTo(a);
            foreach (var f in Directory.GetFiles(args[1], "*.sav")) Check(File.ReadAllBytes(f).SequenceEqual(File.ReadAllBytes(Path.Combine(e.LiveSaves, Path.GetFileName(f)))), "real save identical after two switches");
        }
        Console.WriteLine(_n + " checks, " + _bad + " failed, " + (cuts + _cuts) + " cut-off switches"); Environment.Exit(_bad == 0 ? 0 : 1);
    }
}
