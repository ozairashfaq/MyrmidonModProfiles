using System;
using System.Collections.Generic;
using System.Linq;

namespace ModProfiles
{
    /// <summary>
    /// The list in the launcher when it is no profile's: changed in the launcher, by another program or by hand. It stands above the
    /// profiles as "Custom list", so that a profile only changes when the player asks for that by name.
    /// </summary>
    partial class MainWindow
    {
        public const string CustomKey = "*"; // no profile can have this key, as it can't be a file name
        bool OnCustom { get { return _s != null && _s.Custom != null && _selected == CustomKey; } }

        /// <summary>Lays the launcher's list beside the profiles when it matches none. The profile it came from is what it is compared with.</summary>
        void TakeCustom(Snapshot s, bool had)
        {
            var act = s.ActiveProfile; if (s.Problem != null || s.Unfinished || s.All.Count == 0 || act != null && !s.Changed || s.All.Any(q => Engine.Fits(s.Saved[q.Key], s.Current, s.Installed))) { if (_selected == CustomKey) _selected = s.Active; return; }
            var p = s.Custom = new Profile { Key = CustomKey, Name = "Custom list", Mods = Copy(s.Current) }; s.New[CustomKey] = Engine.AddNew(p.Mods, s.Installed); s.Missing[CustomKey] = new List<string>();
            s.Saves[CustomKey] = s.Saves[act != null ? act.Key : s.All[0].Key]; // no active profile means that all share them
            var here = p.Mods.ToDictionary(m => m.Id); var was = act == null ? Copy(p.Mods) : Copy(s.Saved[act.Key].Where(m => here.ContainsKey(m.Id))); var known = new HashSet<string>(was.Select(m => m.Id));
            was.AddRange(p.Mods.Where(m => !known.Contains(m.Id)).Select(m => { var c = m.Copy(); c.On = false; return c; })); s.Saved[CustomKey] = was;
            if (!had && (_selected == null || _selected == s.Active)) _selected = CustomKey;
        }

        string CustomSummary() { var act = _s.ActiveProfile; return act == null ? "It matches none of your profiles" : Summary(CustomKey); }

        /// <summary>Names what changed, a few of each kind.</summary>
        string CustomChanges()
        {
            var now = _s.Custom.Mods; var was = _s.Saved[CustomKey].ToDictionary(m => m.Id); var here = new HashSet<string>(now.Select(m => m.Id)); var say = new List<string>(); Dictionary<string, int> x;
            Action<string, List<string>> add = (what, l) => { if (l.Count > 0) say.Add(what + ": " + string.Join(", ", l.Take(6)) + (l.Count > 6 ? " and " + (l.Count - 6) + " more" : "")); };
            add("Turned on", now.Where(m => m.On && !was[m.Id].On).Select(m => m.Id).ToList()); add("Turned off", now.Where(m => !m.On && was[m.Id].On).Select(m => m.Id).ToList());
            add("Gone from the launcher", _s.Saved[_s.Active].Where(m => m.On && !here.Contains(m.Id)).Select(m => m.Id).ToList()); add("Moved", Moves(CustomKey, now.Where(m => m.On || was[m.Id].On).Select(m => m.Id).ToList(), out x).Keys.ToList());
            return string.Join("\n", say);
        }

        string AskCustomName()
        {
            var act = _s.ActiveProfile; int n = _s.Current.Count(m => m.On);
            return Dialog.Ask(this, "Save the custom list as a new profile", "It has " + Count(n, "mod") + " on." + (_s.Separate && act != null ? " The new profile starts without saves. " + act.Name + " keeps its own list and saves." : ""), "", "Save");
        }

        /// <summary>The custom list becomes a profile of its own, and that one is then in use.</summary>
        void SaveCustom()
        {
            var name = AskCustomName(); if (name == null) return; var cur = _s.Current;
            Work("Saving...", () => { var p = _e.Create(name, cur); if (_e.SeparateSaves) _e.SwitchTo(p.Key); else _e.SetActive(p.Key); return p.Key; }, k => { _selected = k; Note(name.Trim() + " saved", 8); });
        }

        /// <summary>Puts the custom list in the place of the profile's own. Only after a question that names the profile and the changes.</summary>
        void UpdateFromCustom()
        {
            var act = _s.ActiveProfile; if (act == null) return; var cur = _s.Current;
            var a = Dialog.Choose(this, "Replace the saved list of " + act.Name + "?", CustomChanges() + "\n\n" + (Unsaved(act.Key) ? "Your unsaved changes to " + act.Name + " here are lost. " : "") + "Saving it as a new profile leaves " + act.Name + " as it is.", "Save as new profile", "Replace the list", "Cancel"); if (a == 0) SaveCustom(); if (a != 1) return;
            _drafts.Remove(act.Key); Work("Saving...", () => { _e.Update(act.Key, cur); return 0; }, r => { _selected = act.Key; Note(act.Name + " updated", 8); });
        }
    }
}
