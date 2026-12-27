using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace ModProfiles
{
    /// <summary>A profile's list as it is being changed here. Nothing is written until it is saved.</summary>
    class Draft
    {
        public List<Mod> Mods; public List<string> Hand = new List<string>(); // the mods moved by hand, the latest last
        public readonly List<KeyValuePair<List<Mod>, List<string>>> Past = new List<KeyValuePair<List<Mod>, List<string>>>();
    }

    /// <summary>Changes to a mod list: they stay unsaved, are shown against the saved list, and are asked about before they could be lost.</summary>
    partial class MainWindow
    {
        readonly Dictionary<string, Draft> _drafts = new Dictionary<string, Draft>(); bool _saving, _asking, _leave; int _edits; string _note; DateTime _noteUntil;

        void WireUnsaved()
        {
            Btn("SaveList").Click += async (s, a) => { if (OnCustom) SaveCustom(); else await SaveDraft(_selected); }; Btn("Discard").Click += (s, a) => { if (!OnCustom) Discard(_selected); else { _selected = _s.Active; Fill(true); SwitchNow(null); } }; Btn("SaveAsNew").Click += async (s, a) => { if (OnCustom) UpdateFromCustom(); else await SaveAsNew(_selected); };
            PreviewKeyDown += async (s, a) => { if (a.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control && Layer.Visibility != Visibility.Visible && !_busy && Unsaved(_selected)) { a.Handled = true; await SaveDraft(_selected); } };
            Application.Current.SessionEnding += (s, a) => _leave = true; // never hold up Windows shutting down
            Closing += (s, a) => { if (_leave || !_saving && !UnsavedKeys.Any()) return; a.Cancel = true; if (!_asking) Dispatcher.BeginInvoke(new Action(AskAndClose)); };
        }

        static List<Mod> Copy(IEnumerable<Mod> l) { return l.Select(m => m.Copy()).ToList(); }
        string VersionOf(Mod m) { List<ModVersion> v; return _s.Choices.TryGetValue(m.Id, out v) ? VersionUsed(m, v) : ""; }
        bool SameList(List<Mod> a, List<Mod> b) { return a.Count == b.Count && a.Zip(b, (x, y) => x.Id == y.Id && x.On == y.On && VersionOf(x) == VersionOf(y)).All(x => x); }
        bool Unsaved(string key) { Draft d; List<Mod> saved; return key != null && _s != null && _drafts.TryGetValue(key, out d) && _s.Saved.TryGetValue(key, out saved) && !SameList(d.Mods, saved); }
        List<string> UnsavedKeys { get { return _drafts.Keys.Where(Unsaved).ToList(); } }
        string NameOf(string key) { var p = _s.All.FirstOrDefault(q => q.Key == key); return p == null ? "" : p.Name; }

        /// <summary>Takes over what was just read from the disk, and lays the unsaved changes over it.</summary>
        void Take(Snapshot s)
        {
            var open = new HashSet<string>(UnsavedKeys); bool had = _s != null && _s.Custom != null && _s != s; _s = s; foreach (var p in s.All) s.Saved[p.Key] = Copy(p.Mods);
            foreach (var key in _drafts.Keys.ToList())
            {
                var p = s.All.FirstOrDefault(q => q.Key == key); if (p == null) { _drafts.Remove(key); continue; }
                var d = _drafts[key]; var saved = s.Saved[key]; var there = new HashSet<string>(d.Mods.Select(m => m.Id)); var known = saved.ToDictionary(m => m.Id);
                d.Mods.RemoveAll(m => !known.ContainsKey(m.Id)); d.Mods.AddRange(saved.Where(m => !there.Contains(m.Id)).Select(m => m.Copy())); foreach (var m in d.Mods) if (m.Use == null) m.Use = known[m.Id].Use;
                if (!open.Contains(key) && !SameList(d.Mods, saved)) { _drafts.Remove(key); continue; } // it had no changes of its own, and the saved list moved on
                p.Mods = Copy(d.Mods);
            }
            TakeCustom(s, had);
            CountVersions();
        }
        /// <summary>A version counts as used when a saved or an unsaved list needs it.</summary>
        void CountVersions() { foreach (var c in _s.Choices) foreach (var v in c.Value) v.UsedBy = _s.All.Where(q => q.Mods.Concat(_s.Saved[q.Key]).Any(m => m.Id == c.Key && m.Use == v.Version)).Select(q => q.Name).ToList(); }

        // ---- changing -------------------------------------------------------------------------------------------

        bool CanUndoChange { get { Draft d; return _selected != null && _drafts.TryGetValue(_selected, out d) && d.Past.Count > 0; } }
        void ForgetUndo() { foreach (var d in _drafts.Values) d.Past.Clear(); }

        /// <summary>Why the selected profile can't be changed now, or null. Only the profile in use depends on the game being closed.</summary>
        string WhyNot()
        {
            var p = Sel; if (p == null || _busy) return "One moment"; if (_s.Unfinished) return "The last switch must be put right first"; if (OnCustom) return "Save this list as a profile to change it here"; if (p.Key != _s.Active || _s.Changed) return null;
            return _s.Busy != null ? _s.Busy + ". Close it to change the profile in use." : _s.Problem != null ? "The launcher's file can't be read" : null;
        }

        void Change(List<Mod> mods, string note, string moved = null)
        {
            var p = Sel; Draft d; if (!_drafts.TryGetValue(p.Key, out d)) d = _drafts[p.Key] = new Draft { Mods = Copy(p.Mods) };
            foreach (var m in d.Mods.Concat(mods).Where(m => m.Use == null && _s.Choices.ContainsKey(m.Id))) m.Use = VersionOf(m); // so that an undo knows which one it was
            d.Past.Add(new KeyValuePair<List<Mod>, List<string>>(Copy(d.Mods), d.Hand.ToList())); if (d.Past.Count > 100) d.Past.RemoveAt(0);
            if (moved != null) { d.Hand.Remove(moved); d.Hand.Add(moved); } Apply(p, d, Rules.Sort(mods, _s.Installed), note);
        }

        void UndoChange()
        {
            if (!CanUndoChange || WhyNot() != null) return; var d = _drafts[_selected]; var back = d.Past[d.Past.Count - 1]; d.Past.RemoveAt(d.Past.Count - 1); d.Hand = back.Value; Apply(Sel, d, back.Key, "Last change undone");
        }

        void Discard(string key)
        {
            Draft d; if (!Unsaved(key) || !_drafts.TryGetValue(key, out d)) return; d.Past.Add(new KeyValuePair<List<Mod>, List<string>>(Copy(d.Mods), d.Hand.ToList())); d.Hand = new List<string>();
            Apply(_s.All.First(p => p.Key == key), d, Copy(_s.Saved[key]), "Changes discarded");
        }

        void Apply(Profile p, Draft d, List<Mod> mods, string note) { _edits++; d.Mods = mods; p.Mods = Copy(mods); Note(note, 8); CountVersions(); Fill(true); }
        void Note(string text, int seconds) { _note = text; _noteUntil = DateTime.Now.AddSeconds(seconds); }

        // ---- saving ---------------------------------------------------------------------------------------------

        /// <summary>Writes a profile's changes, and the launcher's list too when it is the profile in use. False if that didn't work; the changes are still there then.</summary>
        async Task<bool> SaveDraft(string key) { if (!Unsaved(key)) return true; var mods = Copy(_drafts[key].Mods); var name = NameOf(key); return await Write(() => _e.Edit(key, mods), name + " saved"); }

        async Task<bool> SaveAsNew(string key)
        {
            if (!Unsaved(key)) return true; var mods = Copy(_drafts[key].Mods);
            var name = Dialog.Ask(this, "Save as a new profile", "The new profile gets this list (" + Count(mods.Count(m => m.On), "mod") + " on)" + (_s.Separate ? " and starts without saves" : "") + ". " + NameOf(key) + " goes back to how it was saved.", "", "Save"); if (name == null) return false;
            string made = null; if (!await Write(() => made = _e.Create(name, mods).Key, name.Trim() + " saved")) return false;
            _drafts.Remove(key); Take(_s = await Task.Run(() => Snapshot.Take(_e))); _selected = made; Fill(true); return true;
        }

        async Task<bool> Write(Action work, string done)
        {
            while (_saving || _reading) await Task.Delay(15); _saving = true; string title = null, text = null; bool blocked = false; Txt("Status").Text = "Saving...";
            try { await Task.Run(work); }
            catch (BlockedError) { blocked = true; title = ""; }
            catch (UserError x) { title = "That was not saved"; text = x.Message; }
            catch (UnauthorizedAccessException x) { title = "Windows did not allow this change"; text = x.Message + "\n\n" + Allow; }
            catch (Exception x) { title = "That was not saved"; text = x.Message; }
            try { Take(await Task.Run(() => Snapshot.Take(_e))); } catch (Exception) { }
            _saving = false; if (title == null) Note(done, 8); Fill(true); if (title != null) { if (blocked) Blocked(); else Dialog.Say(this, title, text + "\n\nYour changes are still here, unsaved."); } return title == null;
        }

        /// <summary>Asks about the unsaved changes of these profiles before a switch. False: stay where we are.</summary>
        async Task<bool> Settle(params string[] keys)
        {
            foreach (var key in keys.Where(k => k != null).Distinct().Where(Unsaved).ToList())
            {
                var a = Dialog.Choose(this, "Save your changes to " + NameOf(key) + " first?", Summary(key) + ". The launcher only gets what is saved.", "Save", "Discard changes", "Cancel");
                if (a == 1) Discard(key); else if (a != 0 || !await SaveDraft(key)) return false;
            }
            return true;
        }

        async void AskAndClose()
        {
            _asking = true;
            try
            {
                while (_saving) await Task.Delay(15); var keys = UnsavedKeys;
                if (keys.Count == 1)
                {
                    var a = Dialog.Choose(this, "Save your changes to " + NameOf(keys[0]) + "?", Summary(keys[0]) + ". If you close without saving, " + NameOf(keys[0]) + " stays as it was last saved.", "Save", "Save as new profile", "Don't save", "Cancel");
                    if (a < 0 || a > 2 || a == 0 && !await SaveDraft(keys[0]) || a == 1 && !await SaveAsNew(keys[0])) return;
                }
                else if (keys.Count > 1)
                {
                    var a = Dialog.Choose(this, "Save your changes to " + keys.Count + " profiles?", string.Join("\n", keys.Select(k => NameOf(k) + ": " + Summary(k))) + "\n\nIf you close without saving, they stay as they were last saved.", "Save all", "Don't save", "Cancel"); if (a < 0 || a > 1) return;
                    if (a == 0) foreach (var k in keys) if (!await SaveDraft(k)) return;
                }
                _leave = true; Close();
            }
            finally { _asking = false; }
        }

        // ---- showing --------------------------------------------------------------------------------------------

        /// <summary>How the shown list differs from the saved one: what moved, and by how many places in the list as shown.</summary>
        Dictionary<string, int> Moves(string key, List<string> shown, out Dictionary<string, int> was)
        {
            var there = new HashSet<string>(shown); var old = _s.Saved[key].Select(m => m.Id).Where(there.Contains).ToList(); was = old.Select((x, i) => new { x, i }).ToDictionary(x => x.x, x => x.i);
            Draft d; return Rules.Moves(old, shown, _drafts.TryGetValue(key, out d) ? d.Hand : new List<string>());
        }

        string Summary(string key)
        {
            var now = key == CustomKey ? _s.Custom.Mods : _drafts[key].Mods; var was = _s.Saved[key].ToDictionary(m => m.Id); Dictionary<string, int> x; var say = new List<string>();
            int moved = Moves(key, now.Where(m => m.On || was[m.Id].On).Select(m => m.Id).ToList(), out x).Count, on = now.Count(m => m.On && !was[m.Id].On), off = now.Count(m => !m.On && was[m.Id].On), other = now.Count(m => VersionOf(m) != VersionOf(was[m.Id]));
            if (moved > 0) say.Add(Count(moved, "mod") + " moved"); if (on > 0) say.Add(Count(on, "mod") + " turned on"); if (off > 0) say.Add(Count(off, "mod") + " turned off"); if (other > 0) say.Add(Count(other, "version") + " changed");
            return say.Count == 0 ? key == CustomKey ? "Some mods are gone from the launcher's list" : "The order of mods that are off changed" : string.Join(", ", say);
        }

        void FillUnsaved(Profile p)
        {
            bool custom = p != null && OnCustom, on = custom || p != null && Unsaved(p.Key); Get<Border>("UnsavedBar").Visibility = Look.Show(on); _mods.Foot = on ? 74 : 0; if (!on) return; var no = WhyNot(); var act = _s.ActiveProfile;
            Txt("UnsavedTitle").Text = custom ? "Not saved as a profile" : "Unsaved changes"; Btn("Discard").Content = custom ? "Go back" : "Discard"; Btn("Discard").ToolTip = custom ? (act == null ? null : "Put the list of " + act.Name + " back") : "Go back to the saved list"; Btn("Discard").Visibility = Btn("SaveAsNew").Visibility = Look.Show(!custom || act != null);
            Btn("SaveAsNew").Content = custom ? "Update profile..." : "Save as new profile"; Btn("SaveAsNew").ToolTip = custom && act != null ? "Replace the saved list of " + act.Name + " with this one. You are asked first." : null; Btn("SaveList").Content = custom ? "Save as new profile" : "Save";
            if (custom)
            {
                bool closed = _s.Busy == null; Txt("UnsavedText").Text = CustomSummary(); Txt("UnsavedText").ToolTip = CustomSummary(); Btn("Discard").IsEnabled = closed; Btn("SaveList").IsEnabled = closed || !_s.Separate; Btn("SaveList").ToolTip = closed || !_s.Separate ? "The new profile is then in use" : _s.Busy + ". Close it first."; ToolTipService.SetShowOnDisabled(Btn("SaveList"), true); return;
            }
            Txt("UnsavedText").ToolTip = null;
            Txt("UnsavedText").Text = Summary(p.Key); foreach (var b in new[] { "SaveList", "Discard" }) Btn(b).IsEnabled = no == null; Btn("SaveList").ToolTip = no ?? "Save to " + p.Name + " (Ctrl+S)"; ToolTipService.SetShowOnDisabled(Btn("SaveList"), true);
        }
    }
}
