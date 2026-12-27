using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ModProfiles
{
    public partial class Engine
    {
        /// <summary>The game itself. The launcher runs this same program code with the same words when Play is pressed there (game 1.5.7).</summary>
        public string GameExe { get { var f = Game == null ? null : Path.Combine(Game, "bin", "Win64_Shipping_Client", "Bannerlord.exe"); return f != null && File.Exists(f) ? f : null; } }
        /// <summary>The Steam version finds Workshop mods and reports playtime through Steam, so Steam has to be running.</summary>
        public bool NeedsSteam { get { return Game != null && File.Exists(Path.Combine(ModulesDir, "Native", "steam.target")); } }

        /// <summary>
        /// Whether the launcher's list is still this saved one. What the launcher does by itself is no change: it always turns the game's
        /// official mods on, and it drops mods that aren't installed any more.
        /// </summary>
        public static bool Fits(List<Mod> saved, List<Mod> now, Dictionary<string, ModInfo> installed)
        {
            if (installed.Count == 0) return Same(saved, now); ModInfo i;
            Func<List<Mod>, List<Mod>> clean = l => l.Where(m => installed.ContainsKey(m.Id)).Select(m => { var c = m.Copy(); c.On = m.On || installed.TryGetValue(m.Id, out i) && i.AlwaysOn && !i.Multiplayer; return c; }).ToList();
            return Same(clean(saved), clean(now));
        }

        /// <summary>
        /// The words the game is started with, made from the launcher's list as the launcher makes them: the mods that are on, in load order.
        /// "wrong" gets what the launcher would have put right by itself; then it is up to the player.
        /// </summary>
        public string StartWords(List<string> wrong)
        {
            var all = Installed(); var list = Rules.Sort(CurrentList(), all); ModInfo i;
            foreach (var x in all.Values.Where(x => x.AlwaysOn && !x.Multiplayer)) { var m = list.FirstOrDefault(y => y.Id == x.Id); if (m == null) list.Add(m = new Mod { Id = x.Id }); m.On = true; }
            list = Rules.Sort(list, all); var on = new HashSet<string>(list.Where(m => m.On).Select(m => m.Id));
            foreach (var m in list.Where(m => m.On))
            {
                if (!all.TryGetValue(m.Id, out i)) { wrong.Add(m.Id + " isn't installed"); continue; }
                foreach (var n in i.Needs.Where(n => !n.Optional && !on.Contains(n.Id))) wrong.Add(m.Id + " needs " + n.Id + ", which " + (all.ContainsKey(n.Id) ? "is off" : "isn't installed"));
            }
            return "/singleplayer _MODULES_*" + string.Join("*", list.Where(m => m.On && all.TryGetValue(m.Id, out i) && !i.Multiplayer).Select(m => m.Id)) + "*_MODULES_";
        }
    }
}
