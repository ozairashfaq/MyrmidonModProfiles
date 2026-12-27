using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;

namespace ModProfiles
{
    public class Markable : INotifyPropertyChanged { bool? _m = false; public bool? Marked { get { return _m; } set { if (_m == value) return; _m = value; Say("Marked"); } } protected void Say(string what) { if (PropertyChanged != null) PropertyChanged(this, new PropertyChangedEventArgs(what)); } public event PropertyChangedEventHandler PropertyChanged; }
    /// <summary>The saves of one playthrough: the game gives each campaign its own id, so two with the same hero name stay apart.</summary>
    public class Campaign : Markable
    {
        public string Id; public string Name { get; set; } public string About { get; set; } public string Last { get; set; } public string DeleteTip { get; set; }
        bool _open; public bool Open { get { return _open; } set { if (_open == value) return; _open = value; Say("Open"); } }
    }
    public class SaveRow : Markable { public SaveInfo S; public Campaign Group { get; set; } public string Name { get; set; } public string Day { get; set; } public string When { get; set; } }
    public class Fact { public string Key { get; set; } public string Value { get; set; } public Brush Colour { get; set; } }

    /// <summary>The two tabs: a profile's mods, which can be changed here, and its saves.</summary>
    partial class MainWindow
    {
        // ---- changing the list ----------------------------------------------------------------------------------

        Dialog _adding; List<string> _new = new List<string>(); int _newAt;

        void WireMods()
        {
            _mods.Blocked = WhyNot; _mods.Moved = Move; _mods.Ticked = Tick; _mods.Picked = PickVersion; Btn("AddVersion").Click += (s, a) => AddVersion();
            Btn("LeaveOff").Click += async (s, a) => { var key = _selected; if (key != null && !OnCustom) await Write(() => _e.LeaveOff(key), "Left off. You find new mods in the full list."); };
            Btn("ShowNew").Click += (s, a) => { if (_new.Count == 0) return; var id = _new[_newAt++ % _new.Count]; SearchText.Text = ""; _mods.GoTo(id); }; // with several, one after the other
            AllowDrop = true; DragEventHandler over = (s, a) => { a.Effects = a.Data.GetDataPresent(DataFormats.FileDrop) && !_busy && (Layer.Visibility != Visibility.Visible || _adding != null) ? DragDropEffects.Copy : DragDropEffects.None; a.Handled = true; }; PreviewDragOver += over;
            Drop += (s, a) => { var f = a.Data.GetData(DataFormats.FileDrop) as string[]; if (f == null || _busy || Layer.Visibility == Visibility.Visible && _adding == null) return; if (_adding != null) _adding.Close(1); Dispatcher.BeginInvoke(new Action(() => Add(f[0]))); };
        }

        void Move(List<string> shown, string id)
        {
            // mods hidden by the filter stay behind the mod they came after
            var p = Sel; var full = p.Mods.Select(m => m.Id).ToList(); var made = shown.ToList(); var there = new HashSet<string>(shown);
            for (int i = 0; i < full.Count; i++) if (there.Add(full[i])) made.Insert(i == 0 ? 0 : made.IndexOf(full[i - 1]) + 1, full[i]);
            var by = Copy(p.Mods).ToDictionary(m => m.Id); Change(made.Select(x => by[x]).ToList(), id + " is now number " + (shown.IndexOf(id) + 1), id);
        }

        void Tick(string id)
        {
            var mods = Copy(Sel.Mods); bool on = !mods.First(m => m.Id == id).On; List<string> also;
            try { also = Rules.Tick(mods, id, on, _s.Installed); } catch (UserError x) { _mods.Say(id, x.Message); return; }
            Change(mods, id + " is " + (on ? "on" : "off") + (also.Count == 0 ? "" : ", and so " + (also.Count == 1 ? "is " + also[0] : "are " + Count(also.Count, "mod")) + (on ? " it needs" : also.Count == 1 ? ", which needs it" : " that need it")));
        }

        void FillMods(Profile p, bool onlyOn)
        {
            var missing = new HashSet<string>(_s.Missing[p.Key]); var fresh = new HashSet<string>(_s.New[p.Key]); _mods.All = _s.Installed;
            // a mod that was just turned off stays in sight until the list is saved, and so does one that this profile has never seen
            var was = _s.Saved[p.Key].ToDictionary(m => m.Id); var shown = p.Mods.Where(m => m.On || !onlyOn || was[m.Id].On || fresh.Contains(m.Id)).ToList(); Dictionary<string, int> from; var moves = Moves(p.Key, shown.Select(m => m.Id).ToList(), out from); _mods.Was = from; FillUnsaved(p);
            // a search shows its finds from the whole list, with the numbers they have in the list without it
            var look = SearchText.Text.Trim(); bool search = Searching; var place = new Dictionary<string, string>(); for (int n = 0; n < shown.Count; n++) place[shown[n].Id] = (n + 1).ToString();
            var see = !search ? shown : p.Mods.Where(m => Found(look, m.Id) || Found(look, NameOfMod(m.Id))).ToList(); _mods.Searching = search;
            _mods.Show(search ? p.Key + "?" + look : p.Key, see.Select(m =>
            {
                ModInfo i; _s.Installed.TryGetValue(m.Id, out i); List<ModVersion> v; bool choice = _s.Choices.TryGetValue(m.Id, out v);
                string at; return new ModRow { Id = m.Id, Place = place.TryGetValue(m.Id, out at) ? at : "", Name = search && !Found(look, m.Id) ? NameOfMod(m.Id) : null, On = m.On, Locked = m.On && i != null && i.AlwaysOn, Missing = m.On && (missing.Contains(m.Id) || _s.Installed.Count > 0 && i == null), Workshop = i != null && i.Workshop, Choice = choice, Version = choice ? VersionUsed(m, v) : i != null ? i.Version : m.Version, Steps = moves.ContainsKey(m.Id) ? moves[m.Id] : 0, Flag = m.On != was[m.Id].On ? (m.On ? "Now on" : "Now off") : VersionOf(m) != VersionOf(was[m.Id]) ? "Was " + VersionOf(was[m.Id]) : fresh.Contains(m.Id) ? "New" : null };
            }).ToList());
            var gone = p.Mods.Count(m => m.On && (missing.Contains(m.Id) || _s.Installed.Count > 0 && !_s.Installed.ContainsKey(m.Id)));
            if (OnCustom) fresh.Clear();
            _new = shown.Where(m => fresh.Contains(m.Id) && !m.On).Select(m => m.Id).ToList(); Btn("ShowNew").Visibility = Btn("LeaveOff").Visibility = Look.Show(!search && !OnCustom && gone == 0 && _new.Count > 0); Get<CheckBox>("OnlyOn").IsEnabled = !search; Get<CheckBox>("OnlyOn").Opacity = search ? 0.4 : 1;
            Txt("Sub").Text = search ? (see.Count == 0 ? "No mod here matches \"" + look + "\"." : Count(see.Count, "mod") + " found, on or off. The numbers are their places in the load order.") : OnCustom ? "Changed outside this program." + (_s.ActiveProfile == null ? "" : " " + _s.ActiveProfile.Name + " is still as you saved it.") : gone > 0 ? Count(gone, "mod") + " in this profile can't be found any more." : _e.Game == null ? "The game's folder was not found, so mod versions are off. You can set it in Settings." : _new.Count == 1 ? "Newly installed and still off: " + NameOfMod(_new[0]) : _new.Count > 1 ? _new.Count + " newly installed mods are still off" : "Drag a mod to move it, or click it and use the arrow keys.";
        }

        string NameOfMod(string id) { ModInfo i; return _s.Installed.TryGetValue(id, out i) && i.Name != "" ? i.Name : id; }

        static string VersionUsed(Mod m, List<ModVersion> v) { return v.Any(x => x.Version == m.Use) ? m.Use : (v.FirstOrDefault(x => x.Installed) ?? v[0]).Version; }

        // ---- versions -------------------------------------------------------------------------------------------

        void AddVersion()
        {
            var zone = new Border { CornerRadius = new CornerRadius(8), Background = Look.Brush("Side"), Padding = new Thickness(20, 24, 20, 24), Child = new TextBlock { Text = "Drop a mod's zip or folder here", HorizontalAlignment = HorizontalAlignment.Center, Foreground = Look.Brush("Soft") } };
            _adding = new Dialog(this, "Add a mod version", "For another version of a mod you already have. The program reads its name and version from the file.", zone, "Choose a zip...", "Cancel"); int a; try { a = _adding.Run(); } finally { _adding = null; }
            if (a != 0) return; var d = new Microsoft.Win32.OpenFileDialog { Title = "Choose the mod's zip", Filter = "Zip files|*.zip" }; if (d.ShowDialog(this) == true) Add(d.FileName);
        }

        void Add(string file)
        {
            var had = new HashSet<string>(_s.Choices.Keys);
            Work("Adding the mod version...", () => _e.AddVersion(file), l =>
            {
                ForgetUndo(); // an undo must not bring back a list from before the versions were written down
                if (l.Count == 1 && Sel != null) PickVersion(l[0].Substring(0, l[0].LastIndexOf(' ')));
                else Dialog.Say(this, "Added", string.Join("\n", l) + "\n\nEvery profile keeps the version it had until you choose another one.");
            });
        }

        void PickVersion(string id)
        {
            var p = Sel; List<ModVersion> all; var m = p == null ? null : p.Mods.FirstOrDefault(x => x.Id == id); if (m == null || !_s.Choices.TryGetValue(id, out all)) return;
            var now = VersionUsed(m, all); var pick = now; string remove = null; var box = new StackPanel(); Dialog d = null; var no = WhyNot();
            var warn = new Border { Background = Look.Brush("Chosen"), CornerRadius = new CornerRadius(8), Padding = new Thickness(13, 9, 13, 9), Child = new TextBlock { FontSize = 13, TextWrapping = TextWrapping.Wrap } };
            Action check = () =>
            {
                var ask = p.Mods.Where(x => { ModInfo i; return x.On && _s.Installed.TryGetValue(x.Id, out i) && i.Needs.Any(n => n.Id == id && n.Version != "" && Engine.Compare(n.Version.TrimEnd('.', '*'), pick) > 0); }).Select(x => x.Id).ToList();
                ((TextBlock)warn.Child).Text = no ?? Count(ask.Count, "mod") + " in this profile ask" + (ask.Count == 1 ? "s" : "") + " for a newer version than " + pick + " and may not work with it: " + string.Join(", ", ask.Take(4)) + (ask.Count > 4 ? " and " + (ask.Count - 4) + " more" : "") + ".";
                warn.Visibility = Look.Show(no != null || ask.Count > 0); if (d != null) d.Allow(no == null && pick != now);
            };
            foreach (var v in all)
            {
                var ver = v.Version; var row = new DockPanel(); if (!v.Installed && v.UsedBy.Count == 0) { var x = new Button { Content = "Remove", Style = (Style)Application.Current.Resources["QuietButton"], FontSize = 13, Padding = new Thickness(10, 5, 10, 5), VerticalAlignment = VerticalAlignment.Center }; DockPanel.SetDock(x, Dock.Right); x.Click += (s, a) => { remove = ver; d.Close(1); }; row.Children.Add(x); }
                var t = new StackPanel(); t.Children.Add(new TextBlock { Text = ver, FontWeight = FontWeights.SemiBold }); t.Children.Add(new TextBlock { Text = v.UsedBy.Count == 0 ? "Not used by any profile" : "Used by " + string.Join(", ", v.UsedBy), Foreground = Look.Brush("Soft"), FontSize = 12.5, TextTrimming = TextTrimming.CharacterEllipsis }); row.Children.Add(t);
                var o = new RadioButton { Style = (Style)Application.Current.Resources["Option"], GroupName = "version", FocusVisualStyle = null, IsChecked = ver == now, Content = row, HorizontalContentAlignment = HorizontalAlignment.Stretch }; o.Checked += (s, a) => { pick = ver; check(); }; box.Children.Add(o);
            }
            box.Children.Add(warn); d = new Dialog(this, id, "Which version should " + p.Name + " use?", new ScrollViewer { Content = box, MaxHeight = 330, Focusable = false, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, "Use this version", "Cancel"); check();
            int answer = d.Run();
            if (remove != null) { if (Dialog.Choose(this, "Remove " + remove + "?", "No profile uses it. It goes to the Recycle Bin.", "Remove", "Cancel") == 0) Work("Removing...", () => { _e.RemoveVersion(id, remove); return 0; }, null); return; }
            if (answer != 0 || pick == now) return; var mods = Copy(p.Mods); mods.First(x => x.Id == id).Use = pick; Change(mods, p.Name + " uses " + id + " " + pick);
        }

        // ---- saves ----------------------------------------------------------------------------------------------

        void WireSaves()
        {
            Lst("Saves").SelectionChanged += (s, a) => { if (!_filling) Details(); }; Get<ToggleButton>("SaveMods").Click += (s, a) => Details();
            Btn("CopySave").Click += (s, a) => CopySaves(Shown); Btn("DeleteSave").Click += (s, a) => DeleteSaves(Shown); Btn("CopyMarked").Click += (s, a) => CopySaves(Marked); Btn("DeleteMarked").Click += (s, a) => DeleteSaves(Marked); Btn("ClearMarks").Click += (s, a) => { foreach (var r in SaveRows) r.Marked = false; Marks(); };
            Lst("Saves").AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler((s, a) =>
            {
                var button = a.OriginalSource as Button; if (button != null && button.DataContext is CollectionViewGroup) { if (!Btn("DeleteSave").IsEnabled) Dialog.Say(this, "Saves can't be deleted now", _s.Busy != null ? _s.Busy + ". Close it first." : "The last switch must be put right first."); else DeleteSaves(((CollectionViewGroup)button.DataContext).Items.Cast<SaveRow>().ToList(), true); return; }
                var box = a.OriginalSource as CheckBox; if (box == null) return; var row = box.DataContext as SaveRow; var group = box.DataContext as CollectionViewGroup;
                if (row != null) row.Marked = row.Marked != true; else if (group != null) { var l = group.Items.Cast<SaveRow>().ToList(); bool all = l.All(r => r.Marked == true); foreach (var r in l) r.Marked = !all; } Marks();
            }));
            Lst("Saves").PreviewKeyDown += (s, a) =>
            {
                if (a.Key == System.Windows.Input.Key.Delete && Btn("DeleteSave").IsEnabled) { a.Handled = true; DeleteSaves(Marked.Count > 0 ? Marked : Shown); }
                else if (a.Key == System.Windows.Input.Key.Space && Shown.Count > 0 && !(a.OriginalSource is ButtonBase)) { a.Handled = true; Shown[0].Marked = Shown[0].Marked != true; Marks(); }
            };
        }

        List<SaveRow> SaveRows { get { return Lst("Saves").Items.Cast<SaveRow>().ToList(); } }
        List<SaveRow> Shown { get { return Lst("Saves").SelectedItem == null ? new List<SaveRow>() : new List<SaveRow> { (SaveRow)Lst("Saves").SelectedItem }; } }
        List<SaveRow> Marked { get { return SaveRows.Where(r => r.Marked == true).ToList(); } }

        /// <summary>The bar for the ticked saves, and the campaigns' own ticks.</summary>
        void Marks()
        {
            var l = Marked; bool any = l.Count > 0, ok = _s.Busy == null && !_s.Unfinished; foreach (var g in SaveRows.GroupBy(r => r.Group)) { int n = g.Count(r => r.Marked == true); g.Key.Marked = n == 0 ? false : n == g.Count() ? true : (bool?)null; }
            Get<Border>("MarkedBar").Visibility = Look.Show(any); Get<Grid>("SavesColumns").Margin = new Thickness(0, 0, 0, any ? 74 : 0); if (!any) return;
            Txt("MarkedText").Text = Count(l.Count, "save") + " ticked"; Txt("MarkedSize").Text = (l.Sum(r => r.S.Size) / 1048576.0).ToString("0.0") + " MB"; Btn("DeleteMarked").Content = "Delete " + Count(l.Count, "save"); Btn("CopyMarked").Visibility = Look.Show(_s.Separate && _s.All.Count > 1); Btn("CopyMarked").IsEnabled = Btn("DeleteMarked").IsEnabled = ok;
            Btn("DeleteMarked").ToolTip = _s.Busy == null ? null : _s.Busy + ". Close it first."; ToolTipService.SetShowOnDisabled(Btn("DeleteMarked"), true);
        }

        readonly Dictionary<string, bool> _open = new Dictionary<string, bool>(); // which campaigns are unfolded; at first only the one last played
        static string CampaignOf(SaveInfo v) { return v.Campaign != "" ? v.Campaign : "?" + v.Character; }

        void FillSaves(Profile p)
        {
            var list = Lst("Saves"); var chosen = Shown.Select(r => r.S.Path).FirstOrDefault(); var ticked = new HashSet<string>(Marked.Select(r => r.S.Path)); var saves = _s.Saves[p.Key]; foreach (var r in SaveRows) _open[r.Group.Id] = r.Group.Open;
            var groups = saves.GroupBy(CampaignOf).ToDictionary(g => g.Key, g =>
            {
                var last = g.OrderByDescending(v => v.Written).First(); double x; var days = g.Select(v => double.TryParse(v.Day, NumberStyles.Any, CultureInfo.InvariantCulture, out x) ? (int)x : -1).Where(d => d >= 0).ToList(); bool open;
                return new Campaign { Id = g.Key, Name = last.Character == "" ? "Can't be read" : last.Character, About = Count(g.Count(), "save") + (days.Count == 0 ? "" : days.Min() == days.Max() ? "  ·  day " + days.Min() : "  ·  day " + days.Min() + " to " + days.Max()), Last = "Last saved " + last.Written.ToString("d MMM"),
                    DeleteTip = last.Character == "" ? "Delete all of these" : "Delete this whole campaign", Open = _open.TryGetValue(g.Key, out open) && open };
            });
            var rows = saves.Select(v => new SaveRow { S = v, Group = groups[CampaignOf(v)], Name = v.Name, Day = v.Day == "" ? "" : "Day " + v.Day, When = v.Written.ToString("d MMM, h:mm tt"), Marked = ticked.Contains(v.Path) }).ToList();
            var view = new ListCollectionView(rows); view.GroupDescriptions.Add(new PropertyGroupDescription("Group")); list.ItemsSource = view;
            list.SelectedItem = rows.FirstOrDefault(r => r.S.Path == chosen) ?? view.Cast<SaveRow>().FirstOrDefault(); if (list.SelectedItem != null && Shown[0].S.Path != chosen) Shown[0].Group.Open = true;
            Txt("SavesNote").Text = !_s.Separate ? "All profiles share these saves for now." : "With this list the game shows the saves of " + NameOf(_s.Active) + "."; Txt("SavesNote").Visibility = Look.Show(rows.Count > 0 && (!_s.Separate || OnCustom)); Details(); Marks();
        }

        static string Number(string v, string format) { double d; return double.TryParse(v.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out d) ? d.ToString(format, CultureInfo.CurrentCulture) : v == "" ? "?" : v; }
        static string Short(string v) { return System.Text.RegularExpressions.Regex.Replace(v, @"^(\w\d+\.\d+\.\d+)\.\d+$", "$1"); }

        void Details()
        {
            var row = Shown.FirstOrDefault(); Get<Border>("SaveCard").Visibility = Look.Show(row != null); Get<Border>("NoSaves").Visibility = Look.Show(row == null); Txt("NoSavesText").Text = "This profile has no saves yet."; if (row == null) return;
            var s = row.S; var p = Sel; bool read = s.Mods.Count > 0;
            Txt("SaveWho").Text = s.Character == "" ? s.Name : s.Character; Txt("SaveWhere").Text = read ? "Level " + s.Level + "  ·  Day " + s.Day : "The details of this save can't be read";
            Btn("CopySave").Visibility = Look.Show(_s.Separate && _s.All.Count > 1); Btn("CopySave").IsEnabled = Btn("DeleteSave").IsEnabled = _s.Busy == null && !_s.Unfinished;
            Btn("DeleteSave").ToolTip = _s.Busy == null ? null : _s.Busy + ". Close it first."; ToolTipService.SetShowOnDisabled(Btn("DeleteSave"), true);
            Get<ItemsControl>("SaveTiles").ItemsSource = new[] { F("Gold", Number(s.Gold, "N0")), F("Troops", Number(s.Troops, "N0")), F("Influence", Number(s.Influence, "N0")), F("Fiefs", Number(s.Fiefs, "N0")) }; Get<ItemsControl>("SaveTiles").Visibility = Look.Show(read);
            var file = new[] { F("Saved", s.Written.ToString("d MMM, h:mm tt")), F("File", s.Name), F("Size", (s.Size / 1048576.0).ToString("0.0") + " MB"), F("Game version", Short(s.GameVersion)) };
            Get<ItemsControl>("SaveFacts").ItemsSource = !read ? file.Take(3).ToArray() : new[] { F("Wounded", Number(s.Wounded, "N0")), file[0], F("Prisoners", Number(s.Prisoners, "N0")), file[1], F("Food", Number(s.Food, "0.#")), file[2], F("Health", Number(s.Health, "0") + "%"), file[3] };

            // the mods it was made with, beside the profile's; the game's own are left out, as some kinds of campaign don't list them
            var official = new HashSet<string>(new[] { "Native", "Multiplayer", "SandBoxCore", "Sandbox", "CustomBattle", "StoryMode", "NavalDLC", "BirthAndDeath", "FastMode" }.Concat(_s.Installed.Values.Where(i => i.Official).Select(i => i.Id)));
            var on = (OnCustom ? p.Mods : _s.Saved[p.Key]).Where(m => m.On).ToDictionary(m => m.Id); var made = new HashSet<string>(s.Mods); var gold = Look.Brush("Gold"); var other = new List<Fact>();
            foreach (var m in s.Mods.Where(m => !official.Contains(m) && !on.ContainsKey(m))) other.Add(new Fact { Key = m, Value = "Now off or gone", Colour = gold });
            foreach (var m in on.Keys.Where(m => !official.Contains(m) && !made.Contains(m))) other.Add(new Fact { Key = m, Value = "Added since", Colour = gold });
            foreach (var m in s.Mods.Where(m => !official.Contains(m) && on.ContainsKey(m)))
            {
                string then; ModInfo i; List<ModVersion> v; _s.Installed.TryGetValue(m, out i); var now = _s.Choices.TryGetValue(m, out v) ? VersionUsed(on[m], v) : i != null ? i.Version : on[m].Version;
                if (s.Versions.TryGetValue(m, out then) && then != "" && now != "" && Engine.Compare(then, now) != 0) other.Add(new Fact { Key = m, Value = "Was " + then + ", now " + now, Colour = gold });
            }
            var changed = new HashSet<string>(other.Select(o => o.Key)); bool open = Get<ToggleButton>("SaveMods").IsChecked == true, same = other.Count == 0;
            Txt("SaveModsText").Text = same ? "Mods match this " + (OnCustom ? "list" : "profile") : Count(other.Count, "mod") + (other.Count == 1 ? " differs" : " differ") + " from this " + (OnCustom ? "list" : "profile"); Txt("SaveModsText").Foreground = Look.Brush(same ? "Green" : "Gold"); Get<System.Windows.Shapes.Path>("SaveModsTick").Visibility = Look.Show(same); Txt("SaveModsCount").Text = Count(s.Mods.Count, "mod");
            Get<System.Windows.Shapes.Path>("SaveModsArrow").RenderTransformOrigin = new Point(0.5, 0.5); Get<System.Windows.Shapes.Path>("SaveModsArrow").RenderTransform = new ScaleTransform(1, open ? -1 : 1); Lst("SaveModList").Visibility = Look.Show(open && read); Get<ToggleButton>("SaveMods").Visibility = Look.Show(read);
            string w; Lst("SaveModList").ItemsSource = other.Concat(s.Mods.Where(m => !changed.Contains(m)).Select(m => new Fact { Key = m, Value = s.Versions.TryGetValue(m, out w) ? Short(w) : "", Colour = Look.Brush("Soft") })).ToList();
        }
        static Fact F(string k, string v) { return new Fact { Key = k, Value = v }; }

        void DeleteSaves(List<SaveRow> l, bool campaign = false)
        {
            if (l.Count == 0) return; bool one = l.Count == 1; var s = l[0].S;
            var text = (one ? (s.Character == "" ? "Saved " : s.Character + ", day " + s.Day + ", saved ") + l[0].When + ".\n\n" : "") + "The program's backups of " + (one ? "it" : "them") + " are deleted too. The " + (one ? "save goes" : "saves go") + " to the Recycle Bin, in case you change your mind." + (_s.Separate ? "" : " All profiles share " + (one ? "this save." : "these saves."));
            if (campaign && s.Character != "") text = "This deletes " + (one ? "the only save" : l.Count == 2 ? "both saves" : "all " + l.Count + " saves") + " of this campaign in " + (OnCustom ? NameOf(_s.Active) : Sel.Name) + ".\n\n" + text.Substring(text.IndexOf("The program's"));
            StackPanel names = null; if (!one) { names = new StackPanel { Margin = new Thickness(0, 0, 14, 0) }; foreach (var r in l) { var d = new DockPanel { Margin = new Thickness(0, 0, 0, 5) }; var when = new TextBlock { Text = r.When, Foreground = Look.Brush("Soft"), FontSize = 13 }; DockPanel.SetDock(when, Dock.Right); d.Children.Add(when); d.Children.Add(new TextBlock { Text = r.Name + (r.S.Character == "" ? "" : "  ·  " + r.S.Character + ", day " + r.S.Day), FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis }); names.Children.Add(d); } }
            var box = names == null ? null : new Border { Background = Look.Brush("Side"), CornerRadius = new CornerRadius(8), Padding = new Thickness(14, 11, 0, 6), Child = new ScrollViewer { Content = names, MaxHeight = 190, Focusable = false, VerticalScrollBarVisibility = ScrollBarVisibility.Auto } };
            if (new Dialog(this, true, campaign && s.Character != "" ? "Delete " + s.Character + "'s campaign?" : one ? "Delete " + s.Name + "?" : "Delete these " + l.Count + " saves?", text, box, one ? "Delete" : "Delete " + l.Count + " saves", "Cancel").Run() != 0) return;
            var files = l.Select(r => r.S.Path).ToList(); Work("Deleting...", () => { _e.DeleteSaves(files); return 0; }, r => { _note = (one ? s.Name : files.Count + " saves") + " moved to the Recycle Bin"; _noteUntil = DateTime.Now.AddSeconds(8); });
        }

        void CopySaves(List<SaveRow> l)
        {
            if (l.Count == 0) return; var from = OnCustom ? _s.Active : _selected; var others = _s.All.Where(p => p.Key != from).ToList(); var box = new ComboBox { ItemsSource = others.Select(p => p.Name).ToList(), SelectedIndex = 0 }; var what = l.Count == 1 ? l[0].Name : l.Count + " saves";
            if (new Dialog(this, "Copy " + what + " to another profile", "The original stays here.", box, "Copy", "Cancel").Run() != 0) return; var to = others[box.SelectedIndex];
            Work("Copying...", () => l.Select(r => _e.CopySave(r.S.Path, to.Key)).ToList(), n => Dialog.Say(this, n.Count == 1 ? "Save copied" : "Saves copied", (n.Count == 1 ? "It is in " + to.Name + " as " + n[0] : "They are in " + to.Name + " as " + string.Join(", ", n)) + "."));
        }
    }
}
