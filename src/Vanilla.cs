using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ModProfiles
{
    /// <summary>A ready-made profile for the plain game: the official modules, with War Sails when it is installed, and every mod off.</summary>
    public partial class Engine
    {
        const string Births = "BirthAndDeath", Settled = "2";
        static readonly string[] PlainOrder = { "Native", "SandBoxCore", "Sandbox", "StoryMode", "CustomBattle", "BirthAndDeath", "NavalDLC" };
        /// <summary>Holds the key of the profile that was made, and on a second line that it has birth and aging on and was pinned. While it exists none is made again, so one that was deleted stays away.</summary>
        string VanillaNote { get { return Path.Combine(Data, "vanilla_made.txt"); } }
        public string VanillaKey { get { return File.Exists(VanillaNote) ? File.ReadAllLines(VanillaNote).FirstOrDefault() ?? "" : null; } }

        /// <summary>On are the required modules, optional ones such as War Sails that ask for it, and the birth and aging options.</summary>
        public static List<Mod> PlainList(Dictionary<string, ModInfo> installed)
        {
            var l = installed.Values.Where(i => i.Official && !i.Multiplayer).OrderBy(i => { int n = Array.IndexOf(PlainOrder, i.Id); return n < 0 ? 99 : n; }).ThenBy(i => i.Id, StringComparer.Ordinal).Select(i => new Mod { Id = i.Id, Version = Full(i.Version), On = i.AlwaysOn || i.Default || i.Id == Births }).ToList();
            return Rules.Sort(l, installed);
        }

        /// <summary>Makes the profile once, as soon as the game's folder is known. Returns its key when it was made now.</summary>
        public string MakeVanilla()
        {
            if (Unfinished) return null; if (File.Exists(VanillaNote)) { Settle(); return null; } var installed = Installed(); if (!installed.ContainsKey("Native") || !installed.ContainsKey("Sandbox")) return null;
            var all = Profiles(); string key = "";
            if (!all.Any(p => string.Equals(p.Name, "Vanilla", StringComparison.CurrentCultureIgnoreCase)))
            {
                // the player's mods go in turned off, except those that no other profile has seen yet: they are still to be pointed out there
                var known = new HashSet<string>(all.SelectMany(p => p.Mods).Select(m => m.Id)); var mods = PlainList(installed); var had = new HashSet<string>(mods.Select(m => m.Id)); AddNew(mods, installed);
                if (all.Count > 0) mods.RemoveAll(m => !had.Contains(m.Id) && !known.Contains(m.Id)); key = Create("Vanilla", mods).Key; PinFirst(key);
            }
            WriteSafely(VanillaNote, key + "\r\n" + Settled, false); return key == "" ? null : key;
        }

        void PinFirst(string key) { var l = Profiles(); var p = l.First(x => x.Key == key); if (p.Pinned) return; p.Pinned = true; l.Remove(p); l.Insert(0, p); SetOrder(l); }

        /// <summary>Version 2.1 made the profile unpinned and without birth and aging. That is put right once, unless the player has changed which mods are on.</summary>
        void Settle()
        {
            if (File.ReadAllLines(VanillaNote).Skip(1).Any(x => x == Settled)) return; var key = VanillaKey; var p = Get(key);
            if (p != null)
            {
                var installed = Installed(); if (!installed.ContainsKey("Native")) return; var on = PlainList(installed).Where(m => m.On && m.Id != Births).Select(m => m.Id);
                if (p.Mods.Where(m => m.On).Select(m => m.Id).SequenceEqual(on) && p.Mods.Any(m => m.Id == Births)) { var mods = p.Mods.Select(m => m.Copy()).ToList(); mods.First(m => m.Id == Births).On = true; Edit(key, mods); }
                PinFirst(key);
            }
            WriteSafely(VanillaNote, key + "\r\n" + Settled, false);
        }
    }
}
