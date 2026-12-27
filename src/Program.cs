using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;
using Microsoft.Win32;

namespace ModProfiles
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            bool first;
            using (new Mutex(true, "MyrmidonsModProfiles", out first))
            {
                if (!first) { MessageBox.Show("Myrmidon's Mod Profiles is already open.", "Myrmidon's Mod Profiles"); return; }
                // ModProfiles.exe "documents" "data" "game" works on copies of the game's folders instead of the real ones
                var docs = args.Length > 0 ? args[0] : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Personal), "Mount and Blade II Bannerlord");
                var data = args.Length > 1 ? args[1] : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data");
                if (args.Length == 0) { var no = CannotWork(data); if (no != null) { MessageBox.Show(no, "Myrmidon's Mod Profiles", MessageBoxButton.OK, MessageBoxImage.Information); return; } }
                try
                {
                    var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
                    app.Resources = Look.Load<ResourceDictionary>("Theme.xaml");
                    var where = new Folders(data, () => docs, () => args.Length > 0 ? args.Skip(2).FirstOrDefault() : Folders.FindGame());
                    app.Run(new MainWindow(new Engine(where.Docs, data, null, where.Game), where, args.Length > 0));
                }
                catch (Exception e) { MessageBox.Show(e.Message, "Myrmidon's Mod Profiles", MessageBoxButton.OK, MessageBoxImage.Error); }
            }
        }

        /// <summary>Why the program can't be used from where it is, or null: it keeps its profiles beside itself, so it has to be unpacked to a folder it may write in.</summary>
        static string CannotWork(string data)
        {
            var here = AppDomain.CurrentDomain.BaseDirectory;
            if (here.StartsWith(Path.GetTempPath(), StringComparison.OrdinalIgnoreCase)) return "Please unpack the zip first.\n\nRight-click it, choose \"Extract All\", and pick a folder that can stay, such as C:\\Games\\ModProfiles. Then open ModProfiles.exe there.";
            try { Directory.CreateDirectory(data); using (new FileStream(Path.Combine(data, Guid.NewGuid().ToString("N") + ".tmp"), FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.DeleteOnClose)) { } return null; }
            catch (Exception) { return "This program keeps your profiles in its own folder, but Windows doesn't let it write here:\n" + here + "\n\nMove the whole folder somewhere else, such as C:\\Games\\ModProfiles, and open it again. Program Files, Documents and the desktop can be protected."; }
        }
    }

    public static class Look
    {
        public static T Load<T>(string name) { using (var s = typeof(Look).Assembly.GetManifestResourceStream(name)) return (T)XamlReader.Load(s); }
        /// <summary>One of the program's own pictures, drawn by art\art.py.</summary>
        public static BitmapSource Picture(string name) { using (var s = typeof(Look).Assembly.GetManifestResourceStream(name)) { var f = BitmapFrame.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad); f.Freeze(); return f; } }
        public static Brush Brush(string key) { return (Brush)Application.Current.Resources[key]; }
        public static Visibility Show(bool b) { return b ? Visibility.Visible : Visibility.Collapsed; }

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr w, int what, ref int value, int size);

        [DllImport("user32.dll")] static extern int GetSystemMetrics(int what);

        /// <summary>Colours and font, and our own title bar in place of the Windows one. The window still snaps, resizes and moves as usual.</summary>
        public static void Dress(Window w, FrameworkElement root)
        {
            w.Background = Brush("Back"); w.Foreground = Brush("Text"); w.FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"); w.FontSize = 14;
            w.UseLayoutRounding = true; TextOptions.SetTextFormattingMode(w, TextFormattingMode.Display);
            WindowChrome.SetWindowChrome(w, new WindowChrome { CaptionHeight = 38, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(0, 0, 0, 1), CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false });
            using (var s = typeof(Look).Assembly.GetManifestResourceStream("app.ico")) w.Icon = BitmapDecoder.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames.OrderByDescending(f => f.PixelWidth).First();
            w.SourceInitialized += (o, e) =>
            {
                try { var h = new WindowInteropHelper(w).Handle; int dark = 1, round = 2, edge = 0x003C434A; DwmSetWindowAttribute(h, 20, ref dark, 4); DwmSetWindowAttribute(h, 33, ref round, 4); DwmSetWindowAttribute(h, 34, ref edge, 4); }
                catch (Exception) { } // older Windows: square corners, normal edge
            };
            // a maximized window reaches past the edges of the screen by the width of its frame
            Action fit = () => { double d = VisualTreeHelper.GetDpi(w).PixelsPerDip, m = w.WindowState == WindowState.Maximized ? (GetSystemMetrics(32) + GetSystemMetrics(92)) / d : 0; root.Margin = new Thickness(m); };
            w.StateChanged += (o, e) => fit(); w.Loaded += (o, e) => fit();
        }
    }

    class ProfileRow { public Profile P; public bool Custom { get; set; } public Visibility Unsaved { get; set; } public Visibility Star { get; set; } public string Tip { get { return Custom ? null : "Right-click to rename, copy or delete"; } } public string Name { get; set; } public string About { get; set; } public Visibility InUse { get; set; } public bool Pinned { get { return P.Pinned; } set { P.Pinned = value; } } public string PinTip { get { return Pinned ? "Unpin (Ctrl+P)" : "Pin to the top (Ctrl+P)"; } } }
    /// <summary>Everything the window shows, read away from the window's own thread so it never waits for the disk.</summary>
    class Snapshot
    {
        public List<Profile> All = new List<Profile>(); public List<Mod> Current = new List<Mod>(); public string Problem, Busy; public string Active; public bool Separate, Unfinished, CanUndo;
        public Dictionary<string, List<string>> Missing = new Dictionary<string, List<string>>(); public Dictionary<string, List<SaveInfo>> Saves = new Dictionary<string, List<SaveInfo>>();
        /// <summary>The lists as they are on disk. All holds them with the unsaved changes on top.</summary>
        /// <summary>By profile: the installed mods to point out in it, which no profile has seen yet. One that another profile knows is in the list too, turned off, but no news.</summary>
        public Dictionary<string, List<string>> New = new Dictionary<string, List<string>>();
        public Dictionary<string, List<Mod>> Saved = new Dictionary<string, List<Mod>>();
        public Dictionary<string, ModInfo> Installed = new Dictionary<string, ModInfo>(); public Dictionary<string, List<ModVersion>> Choices = new Dictionary<string, List<ModVersion>>();
        public string Mark, Plain;

        public static Snapshot Take(Engine e)
        {
            var s = new Snapshot();
            try { s.Busy = e.Busy(); } catch (Exception) { }
            try { s.Current = e.CurrentList(); } catch (Exception x) { s.Problem = x.Message; }
            try { e.MakeVanilla(); } catch (Exception) { } // tried again at the next reading
            try { s.All = e.Profiles(); } catch (Exception x) { s.Problem = "A profile could not be read: " + x.Message; }
            try { s.Installed = e.Installed(); s.Choices = e.Choices(s.Installed, s.All); } catch (Exception) { }
            var known = new HashSet<string>(s.All.SelectMany(p => p.Mods).Select(m => m.Id)); foreach (var p in s.All) s.New[p.Key] = Engine.AddNew(p.Mods, s.Installed).Where(m => !known.Contains(m)).ToList();
            var plain = s.Plain = e.VanillaKey; if (plain != null && s.New.ContainsKey(plain)) s.New[plain].RemoveAll(m => !s.Installed[m].Official); // the plain game has no use for new mods
            s.Unfinished = e.Unfinished;
            // while saves are shared, the profile in use is simply the one the launcher's list matches
            if (!e.SeparateSaves && s.Problem == null && !s.Unfinished)
            {
                var m = s.All.FirstOrDefault(p => p.Key == e.ActiveKey && Engine.Fits(p.Mods, s.Current, s.Installed)) ?? s.All.FirstOrDefault(p => Engine.Fits(p.Mods, s.Current, s.Installed));
                if (m != null && m.Key != e.ActiveKey) try { e.SetActive(m.Key); } catch (Exception x) { s.Problem = x.Message; }
            }
            s.Active = e.ActiveKey; s.Separate = e.SeparateSaves; s.CanUndo = e.PreviousKey != null;
            foreach (var p in s.All)
            {
                try { s.Missing[p.Key] = s.Problem == null ? e.MissingMods(p) : new List<string>(); } catch (Exception) { s.Missing[p.Key] = new List<string>(); }
                try { s.Saves[p.Key] = e.SavesOf(p.Key); } catch (Exception) { s.Saves[p.Key] = new List<SaveInfo>(); }
            }
            s.Mark = string.Join("|", new[] { s.Problem, s.Busy, s.Active, s.Separate.ToString(), s.Unfinished.ToString(), s.CanUndo.ToString(), string.Join(",", s.Current.Select(m => m.Id + m.On)), string.Join(",", s.Installed.Values.Select(i => i.Id + i.Version)), string.Join(",", s.Choices.Values.SelectMany(c => c).Select(v => v.Folder + v.Version)) }
                .Concat(s.All.Select(p => p.Key + p.Pinned + p.Name + string.Join(",", p.Mods.Select(m => m.Id + m.On + m.Use)) + string.Join(",", s.Missing[p.Key]) + string.Join(",", s.Saves[p.Key].Select(v => v.Name + v.Written.Ticks)))));
            return s;
        }
        /// <summary>The launcher's list, when it belongs to no profile; else null. It is not in All.</summary>
        public Profile Custom;
        public Profile ActiveProfile { get { return All.FirstOrDefault(p => p.Key == Active); } }
        public bool Changed { get { return Problem == null && ActiveProfile != null && !Engine.Fits(Saved[Active], Current, Installed); } }
    }

    partial class MainWindow : Window
    {
        Engine _e; readonly Folders _where; readonly bool _practice; readonly FrameworkElement _root;
        public readonly Grid Layer;
        Snapshot _s; bool _busy, _reading, _filling; string _selected; Action _a, _b; readonly ModBoard _mods = new ModBoard(); readonly ProfileDrag _profiles;
        T Get<T>(string name) where T : class { return (T)_root.FindName(name); }
        Button Btn(string n) { return Get<Button>(n); }
        TextBlock Txt(string n) { return Get<TextBlock>(n); }
        ListBox Lst(string n) { return Get<ListBox>(n); }

        public MainWindow(Engine e, Folders where, bool practice)
        {
            _e = e; _where = where; _practice = practice;
            Title = "Myrmidon's Mod Profiles" + (practice ? " (practice copy)" : ""); Width = 1040; Height = 720; MinWidth = 980; MinHeight = 520; WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Content = _root = Look.Load<FrameworkElement>("Main.xaml"); Look.Dress(this, _root); Layer = Get<Grid>("Layer"); Get<Image>("BigLogo").Source = Icon; Get<Image>("Logo").Source = ((BitmapFrame)Icon).Decoder.Frames.OrderBy(f => Math.Abs(f.PixelWidth - 48)).First(); Decorate(); Txt("AppName").Text = Title;
            Btn("Minimise").Click += (s, a) => WindowState = WindowState.Minimized; Btn("Maximise").Click += (s, a) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized; Btn("CloseWindow").Click += (s, a) => Close();
            StateChanged += (s, a) => { bool big = WindowState == WindowState.Maximized; Get<System.Windows.Shapes.Path>("MaximiseGlyph").Data = Geometry.Parse(big ? "M0.5,2.5 H7.5 V9.5 H0.5 Z M2.5,2.5 V0.5 H9.5 V7.5 H7.5" : "M0.5,0.5 H9.5 V9.5 H0.5 Z"); Btn("Maximise").ToolTip = big ? "Restore" : "Maximize"; };

            Lst("Profiles").SelectionChanged += (s, a) => { if (_filling || Lst("Profiles").SelectedItem == null) return; _selected = ((ProfileRow)Lst("Profiles").SelectedItem).P.Key; ShowSettings(false); Fill(false); };
            var both = (KofiPage != null || practice) && PatreonPage != null; Page("Kofi", KofiPage, practice); Page("Patreon", PatreonPage, false); if (both) Txt("KofiText").Text = "Ko-fi"; Get<StackPanel>("Support").Visibility = Look.Show(KofiPage != null || PatreonPage != null || practice);
            _profiles = new ProfileDrag(Lst("Profiles"), rows =>
            {
                _edits++; string wrong = null; _s.All = rows.Where(r => !r.Custom).Select(r => r.P).ToList(); try { _e.SetOrder(_s.All); } catch (Exception x) { wrong = x.Message; }
                Fill(true); if (wrong != null) Dispatcher.BeginInvoke(new Action(() => Dialog.Say(this, "The new order was not saved", wrong)));
            });
            Get<RadioButton>("TabMods").Checked += (s, a) => Fill(false); Get<RadioButton>("TabSaves").Checked += (s, a) => Fill(false); Get<CheckBox>("OnlyOn").Click += (s, a) => Fill(false);
            Btn("New").Click += (s, a) => NewProfile(); WireMenu(); Btn("Separate").Click += (s, a) => Separate();
            Get<Border>("ModsPlace").Child = _mods; WireMods(); WireSearch(); WireUnsaved(); WireSaves(); WireSettings(); if (!practice) Loaded += (s, a) => Task.Run(() => FreshIcon.Show(e.Data));
            Btn("Undo").Click += (s, a) => { if (CanUndoChange) UndoChange(); else Work("Switching back...", () => _e.Undo(), r => { _selected = _e.ActiveKey; Tell(r); }); }; Btn("Switch").Click += (s, a) => SwitchNow(null); Btn("Go").Click += (s, a) => SwitchNow(Play); Btn("OpenLauncher").Click += (s, a) => SwitchNow(Launch);
            Btn("NoticeA").Click += (s, a) => { if (_a != null) _a(); }; Btn("NoticeB").Click += (s, a) => { if (_b != null) _b(); };

            var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(3) }; timer.Tick += (s, a) => Read();
            Activated += (s, a) => Read(); StateChanged += (s, a) => timer.IsEnabled = WindowState != WindowState.Minimized;
            ContentRendered += (s, a) => { if (_e.Unfinished) Work("Putting the last switch right...", () => _e.Recover(), m => { if (m != null) Dialog.Say(this, "The last switch was cut off", m); }); else Read(); timer.Start(); };
        }

        /// <summary>The pictures behind the lists. The camp fades out as the list of profiles comes down over it, so the names stay easy to read.</summary>
        void Decorate()
        {
            Get<Image>("Camp").Source = Look.Picture("camp.png"); Get<Image>("March").Source = Look.Picture("march.png"); Get<Image>("Shield").Source = Look.Picture("shield.png"); Get<ImageBrush>("Tavern").ImageSource = Look.Picture("tavern.jpg");
            var list = Lst("Profiles"); list.LayoutUpdated += (s, a) =>
            {
                var last = list.Items.Count == 0 ? null : list.ItemContainerGenerator.ContainerFromIndex(list.Items.Count - 1) as FrameworkElement; double free = list.ActualHeight;
                if (last != null && last.IsDescendantOf(list)) free -= last.TranslatePoint(new Point(0, last.ActualHeight), list).Y;
                double see = Math.Max(0.18, Math.Min(1, (free - 60) / 190)); if (Math.Abs(Get<Image>("Camp").Opacity - see) > 0.01) Get<Image>("Camp").Opacity = see;
            };
        }

        /// <summary>Where the two support buttons lead; null hides the button.</summary>
        static readonly string KofiPage = "https://ko-fi.com/myrmidon97", PatreonPage = null;
        void Page(string button, string page, bool show)
        {
            Btn(button).Visibility = Look.Show(page != null || show); if (page == null) return;
            Btn(button).Click += (s, a) => { try { Process.Start(new ProcessStartInfo(page) { UseShellExecute = true }); } catch (Exception) { Dialog.Say(this, "The browser could not be opened", "The page is " + page); } };
        }

        Profile Sel { get { return _s == null ? null : OnCustom ? _s.Custom : _s.All.FirstOrDefault(p => p.Key == _selected); } }

        async void Read()
        {
            if (_busy || _reading || _saving || _mods.Dragging || _profiles.Dragging) return; _reading = true; int edits = _edits;
            try { var s = await Task.Run(() => Snapshot.Take(_e)); if (!_busy && edits == _edits && !_mods.Dragging && !_profiles.Dragging && (_s == null || s.Mark != _s.Mark)) { Take(s); Fill(true); } }
            catch (Exception) { } // tried again in a moment
            finally { _reading = false; }
        }

        /// <summary>Does file work off the window's thread, then shows the result or a plain explanation.</summary>
        async void Work<T>(string doing, Func<T> work, Action<T> then)
        {
            if (_busy) return; _busy = true; _root.IsEnabled = false; Txt("Status").Text = doing; Cursor = Cursors.Wait;
            string title = null, text = null; T result = default(T); bool ok = false, blocked = false;
            try { while (_reading || _saving) await Task.Delay(15); result = await Task.Run(work); ok = true; }
            catch (BlockedError) { blocked = true; }
            catch (UserError x) { title = "That didn't work"; text = x.Message + (x.InnerException is UnauthorizedAccessException ? "\n\n" + Allow : ""); }
            catch (UnauthorizedAccessException x) { title = "Windows did not allow this change"; text = x.Message + "\n\n" + Allow; }
            catch (Exception x) { title = "Something went wrong"; text = x.Message; }
            try { Take(await Task.Run(() => Snapshot.Take(_e))); } catch (Exception) { }
            _busy = false; _root.IsEnabled = true; Cursor = null;
            Fill(true); if (ok && then != null) { then(result); Fill(true); }
            if (blocked) Blocked(); else if (!ok) Dialog.Say(this, title, text);
        }

        /// <summary>Says how to let this program through Windows' Controlled folder access.</summary>
        void Blocked()
        {
            var me = System.Reflection.Assembly.GetExecutingAssembly().Location;
            var steps = "Nothing was changed. The game keeps its saves and mod list in Documents, which Windows protects from programs it doesn't know.\n\n1.  Open the Windows page with the button below.\n2.  Choose \"Add an allowed app\", then \"Browse all apps\".\n3.  Paste into \"File name\" and press Enter. That opens this folder, which the button below copies for you:\n" + Path.GetDirectoryName(me) + "\n4.  Pick " + Path.GetFileName(me) + " and press Open.\n5.  Come back here and try again. If it still doesn't work, close and reopen this program.";
            if (Dialog.Choose(this, "Windows is blocking this program", steps, "Open the Windows page", "Close") != 0) return;
            try { Clipboard.SetText(Path.GetDirectoryName(me)); } catch (Exception) { }
            try { Process.Start(new ProcessStartInfo("windowsdefender://allowappthroughfolder/") { UseShellExecute = true }); }
            catch (Exception) { Dialog.Say(this, "The Windows page could not be opened", "Open Windows Security, then Virus & threat protection, Manage ransomware protection, \"Allow an app through Controlled folder access\"."); }
        }
        const string Allow = "If Windows Security shows a \"changes blocked\" message, open Windows Security, then Virus & threat protection, Ransomware protection, \"Allow an app through Controlled folder access\", and add this program. Then try again.";

        void Fill(bool profiles)
        {
            if (_s == null || _filling) return; _filling = true;
            try
            {
                if (_selected == null || Sel == null) _selected = _s.Active != null && _s.ActiveProfile != null ? _s.Active : _s.All.Select(q => q.Key).FirstOrDefault();
                if (profiles)
                {
                    var rows = _s.All.Select(q => new ProfileRow { P = q, Name = q.Name, InUse = Look.Show(q.Key == _s.Active && _s.Custom == null), Unsaved = Look.Show(Unsaved(q.Key)), Star = Look.Show(q.Key == _s.Plain), About = Count(q.OnCount, "mod") + " on" + (_s.Separate ? "  ·  " + Count(_s.Saves[q.Key].Count, "save") : "") }).ToList();
                    if (_s.Custom != null) rows.Insert(0, new ProfileRow { P = _s.Custom, Custom = true, Name = _s.Custom.Name, InUse = Visibility.Visible, Unsaved = Visibility.Collapsed, Star = Visibility.Collapsed, About = Count(_s.Custom.OnCount, "mod") + " on  ·  not saved" });
                    Lst("Profiles").ItemsSource = rows; Lst("Profiles").SelectedItem = rows.FirstOrDefault(r => r.P.Key == _selected);
                }
                var p = Sel; bool mods = Get<RadioButton>("TabMods").IsChecked == true, onlyOn = Get<CheckBox>("OnlyOn").IsChecked == true;
                Get<FrameworkElement>("ModsPane").Visibility = Look.Show(mods); Get<FrameworkElement>("SavesPane").Visibility = Look.Show(!mods && p != null); Btn("AddVersion").Visibility = Get<Grid>("SearchBox").Visibility = Look.Show(mods && p != null);
                Get<Border>("SharedCard").Visibility = Look.Show(!_s.Separate);
                Get<System.Windows.Shapes.Path>("TitleStar").Visibility = Look.Show(p != null && p.Key == _s.Plain);
                if (p == null) { Txt("Title").Text = "No profiles yet"; Txt("Sub").Text = _e.Game == null ? "Bannerlord wasn't found. Press the cog above and choose its folder." : "Press New to save the launcher's current mod list as your first profile."; _mods.Show(null, new List<ModRow>()); FillUnsaved(null); }
                else { Txt("Title").Text = p.Name; if (mods) FillMods(p, onlyOn); else FillSaves(p); }
                Actions(p);
            }
            finally { _filling = false; }
        }
        static string Count(int n, string what) { return n + " " + what + (n == 1 ? "" : "s"); }

        void Actions(Profile p)
        {
            var act = _s.ActiveProfile; bool ok = _s.Busy == null && _s.Problem == null && !_s.Unfinished, here = OnCustom || p != null && act != null && p.Key == act.Key && !_s.Changed;
            Txt("Status").Text = _note != null && DateTime.Now < _noteUntil ? _note : _s.Busy != null ? _s.Busy + ". Close it to switch." : "The game and launcher are closed"; Get<System.Windows.Shapes.Ellipse>("Dot").Fill = Look.Brush(_s.Busy != null ? "Gold" : "Green");
            Btn("Switch").Visibility = Look.Show(!here); Btn("OpenLauncher").Visibility = Look.Show(here && _e.GameExe != null); Btn("Go").Content = _e.GameExe == null ? (here ? "Open launcher" : "Switch and open launcher") : here ? "Play" : "Switch and play"; Btn("Switch").IsEnabled = Btn("Go").IsEnabled = Btn("OpenLauncher").IsEnabled = ok && p != null && !Starting;
            Btn("Undo").Content = CanUndoChange ? "Undo last change" : "Undo last switch"; Btn("Undo").Visibility = Look.Show(CanUndoChange || _s.CanUndo); Btn("Undo").IsEnabled = CanUndoChange ? WhyNot() == null : ok; Btn("Separate").IsEnabled = ok && act != null; Btn("New").IsEnabled = _s.Problem == null && (_s.Custom == null || !_s.Separate || ok);

            string n = null, ta = null, tb = null; _a = _b = null;
            if (_s.Problem != null) { n = _s.Problem; ta = "Settings"; _a = () => ShowSettings(true); }
            else if (_s.Unfinished) n = "The last switch was cut off. Close the game and launcher, then reopen this program to put it right.";
            else if (_s.Changed)
            {
                var other = _s.All.FirstOrDefault(q => Engine.Fits(_s.Saved[q.Key], _s.Current, _s.Installed));
                if (other != null) n = "The launcher's list matches " + other.Name + ", but the saves in use belong to " + act.Name + ". Switch to the one you want before playing.";
            }
            Txt("NoticeText").Text = n ?? ""; Get<Border>("Notice").Visibility = Look.Show(n != null); Btn("NoticeA").Content = ta; Btn("NoticeB").Content = tb; Btn("NoticeA").Visibility = Look.Show(ta != null); Btn("NoticeB").Visibility = Look.Show(tb != null);
        }

        void NewProfile()
        {
            if (_s.Custom != null) { SaveCustom(); return; }
            var cur = _s.Current; var name = Dialog.Ask(this, "New profile", "This saves the launcher's current mod list (" + Count(cur.Count(m => m.On), "mod") + " on)." + (_s.Separate ? " It starts without saves." : ""), "", "Save"); if (name == null) return;
            Work("Saving...", () => { var p = _e.Create(name, cur); if (!_e.SeparateSaves) _e.SetActive(p.Key); return p.Key; }, k => _selected = k);
        }
        void Rename() { var p = Sel; if (p == null) return; var n = Dialog.Ask(this, "Rename profile", null, p.Name, "Rename"); if (n != null) Work("Saving...", () => { _e.Rename(p.Key, n); return 0; }, null); }
        void CopyProfile()
        {
            var p = Sel; if (p == null || OnCustom) return; var name = p.Name + " copy"; for (int i = 2; _s.All.Any(q => string.Equals(q.Name, name, StringComparison.CurrentCultureIgnoreCase)); i++) name = p.Name + " copy " + i;
            int n = _s.Separate ? _s.Saves[p.Key].Count : 0; var too = n == 0 ? null : new CheckBox { Content = "Copy its " + Count(n, "save") + " too", IsEnabled = _s.Busy == null && !_s.Unfinished };
            if (too != null && !too.IsEnabled) { too.Opacity = 0.5; too.Content += _s.Busy != null ? " (close the game and launcher first)" : " (the last switch must be put right first)"; }
            name = Dialog.Ask(this, "Copy " + p.Name, "The copy gets the same mods, order and versions." + (Unsaved(p.Key) ? " Your unsaved changes are not part of it." : "") + (_s.Separate ? too == null ? " It starts without saves." : "" : " All profiles share the same saves."), name, "Copy", too); if (name == null) return;
            bool saves = too != null && too.IsChecked == true; Work("Copying...", () => _e.CopyProfile(p.Key, name, saves).Key, k => _selected = k);
        }
        void Delete()
        {
            var p = Sel; if (p == null || Dialog.Choose(this, "Delete " + p.Name + "?", "Its saves are not deleted, and a copy of its mod list is kept in the backups.", "Delete", "Cancel") != 0) return;
            Work("Deleting...", () => _e.Delete(p.Key), kept => { _selected = null; if (kept != null) Dialog.Say(this, "Profile deleted", "Its saves are still here:\n" + kept); });
        }

        /// <summary>Puts the chosen profile in use if it isn't yet, then does what comes after it: play, open the launcher or nothing.</summary>
        async void SwitchNow(Action then)
        {
            if (Sel == null || _busy) return; if (OnCustom) { if (then != null) then(); return; }
            var to = _selected; if (!await (_s.Custom != null ? Settle(to) : Settle(_s.Active, to))) return; _selected = to; Fill(true);
            var p = Sel; if (p == null) return; var act = _s.ActiveProfile; var cur = _s.Current; string keepAs = null;
            if (act != null && p.Key == act.Key && !_s.Changed) { if (then != null) then(); return; }
            if (_s.Custom != null)
            {
                var a = Dialog.Choose(this, "Save the custom list before you switch?", "The mod list in the launcher isn't saved as a profile" + (act == null ? "." : ". What differs from " + act.Name + ":\n\n" + CustomChanges()), "Save as new profile", "Don't save", "Cancel"); if (a != 0 && a != 1) return;
                if (a == 0 && (keepAs = Dialog.Ask(this, "Save the custom list as a new profile", "It has " + Count(cur.Count(m => m.On), "mod") + " on. Then " + p.Name + " is put in use.", "", "Save")) == null) return;
            }
            var miss = _s.Missing[p.Key];
            if (miss.Count > 0 && Dialog.Choose(this, "Switch without the missing mods?", "These are in " + p.Name + " but not in your launcher any more:\n\n" + string.Join("\n", miss.Take(12)) + (miss.Count > 12 ? "\nand " + (miss.Count - 12) + " more" : ""), "Switch", "Cancel") != 0) return;
            Work("Backing up and switching...", () => { if (keepAs != null) _e.Create(keepAs, cur); return _e.SwitchTo(p.Key); }, r => { _selected = p.Key; Tell(r); if (then != null) then(); });
        }
        /// <summary>Through Steam when the game is in a Steam library, else the launcher in the game's own folder.</summary>
        void Launch()
        {
            if (_practice) return; var own = _e.Game == null || _e.Game.IndexOf("\\steamapps\\", StringComparison.OrdinalIgnoreCase) >= 0 ? null : new[] { @"bin\Win64_Shipping_Client\TaleWorlds.MountAndBlade.Launcher.exe", @"bin\Gaming.Desktop.x64_Shipping_Client\Launcher.Native.exe" }.Select(x => Path.Combine(_e.Game, x)).FirstOrDefault(File.Exists);
            try { Process.Start(own == null ? new ProcessStartInfo("steam://rungameid/261550") { UseShellExecute = true } : new ProcessStartInfo(own) { WorkingDirectory = Path.GetDirectoryName(own) }); }
            catch (Exception x) { Dialog.Say(this, own == null ? "Steam could not be opened" : "The launcher could not be opened", x.Message); }
        }
        void Tell(Engine.Result r) { if (r.Notes2.Count > 0) Dialog.Say(this, "A mod version is gone", string.Join("\n", r.Notes2)); if (r.Notes.Count > 0) Dialog.Say(this, "Check that Steam Cloud is off", "These saves are exact copies of another profile's saves: " + string.Join(", ", r.Notes) + ". Steam Cloud probably brought them back.\n\nCopies of every save from before this switch are in the backups folder."); }

        void Separate()
        {
            var d = new SeparateDialog(this, _s); if (d.Run() != 0) return;
            Work("Backing up and separating...", () => { _e.StartSeparateSaves(d.Owners); return 0; }, r => Dialog.Say(this, "Each profile now has its own saves", "Copies of all your saves are in the backups folder until your next switch."));
        }
    }

    /// <summary>A question or message shown over the window. Run waits for the answer: the number of the button, the last one being cancel.</summary>
    class Dialog
    {
        int _answer; readonly MainWindow _owner; readonly DispatcherFrame _wait = new DispatcherFrame(); protected readonly Border Card; protected readonly StackPanel Body = new StackPanel(); protected Button First; Action _opened;
        public Dialog(MainWindow owner, string title, string text, UIElement extra, params string[] buttons) : this(owner, false, title, text, extra, buttons) { }
        protected readonly bool Danger;
        public Dialog(MainWindow owner, bool danger, string title, string text, UIElement extra, params string[] buttons)
        {
            Danger = danger; _owner = owner; _answer = buttons.Length - 1; 
            Card = new Border { Child = Body, Width = 480, Padding = new Thickness(24, 20, 24, 22), Margin = new Thickness(20), CornerRadius = new CornerRadius(12), Background = Look.Brush("Back"), BorderBrush = Look.Brush("Line"), BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            Body.Children.Add(new TextBlock { Text = title, FontSize = 18, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
            if (text != null) Body.Children.Add(new TextBlock { Text = text, Foreground = Look.Brush("Soft"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) });
            if (extra != null) { ((FrameworkElement)extra).Margin = new Thickness(0, 14, 0, 0); Body.Children.Add(extra); }
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 20, 0, 0) }; Body.Children.Add(row); _opened = () => { if (First.IsEnabled) First.Focus(); else row.Children[0].Focus(); };
            for (int i = buttons.Length - 1; i >= 0; i--)
            {
                int k = i; var b = new Button { Content = buttons[i], Margin = new Thickness(8, 0, 0, 0), IsDefault = i == 0, IsCancel = i == buttons.Length - 1 && i > 0 }; if (i == 0) { b.Style = (Style)Application.Current.Resources[Danger ? "RedButton" : "GoldButton"]; First = b; }
                b.Click += (s, a) => { _answer = k; _wait.Continue = false; }; row.Children.Add(b);
            }
        }
        /// <summary>Whether the first button can be pressed.</summary>
        public void Allow(bool ok) { First.IsEnabled = ok; }
        public void Close(int answer) { _answer = answer; _wait.Continue = false; }
        public int Run()
        {
            CancelEventHandler closing = (s, a) => { _answer = -1; _wait.Continue = false; }; _owner.Closing += closing;
            var before = Keyboard.FocusedElement; _owner.Layer.Children.Add(Card); _owner.Layer.Visibility = Visibility.Visible; Card.Dispatcher.BeginInvoke(DispatcherPriority.Input, _opened);
            Dispatcher.PushFrame(_wait);
            _owner.Closing -= closing; _owner.Layer.Children.Remove(Card); _owner.Layer.Visibility = Look.Show(_owner.Layer.Children.Count > 0); if (before != null) before.Focus(); return _answer;
        }
        public static void Say(MainWindow o, string title, string text) { new Dialog(o, title, text, null, "OK").Run(); }
        public static int Choose(MainWindow o, string title, string text, params string[] buttons) { return new Dialog(o, title, text, null, buttons).Run(); }
        public static string Ask(MainWindow o, string title, string text, string start, string ok, UIElement more = null)
        {
            var b = new TextBox { Text = start }; var box = new StackPanel(); box.Children.Add(b); if (more != null) { ((FrameworkElement)more).Margin = new Thickness(0, 14, 0, 0); box.Children.Add(more); } var d = new Dialog(o, title, text, box, ok, "Cancel"); b.TextChanged += (s, a) => d.First.IsEnabled = b.Text.Trim() != ""; d.First.IsEnabled = start != ""; d._opened = () => { b.Focus(); b.SelectAll(); }; return d.Run() == 0 ? b.Text : null;
        }
    }

    class SeparateDialog : Dialog
    {
        public readonly Dictionary<string, string> Owners = new Dictionary<string, string>();
        public SeparateDialog(MainWindow owner, Snapshot s) : base(owner, "Give each profile its own saves", "The game will then show only the saves of the profile in use.", new StackPanel(), "Separate the saves", "Cancel")
        {
            Card.Width = 600; var box = (StackPanel)Body.Children[2]; Func<string, bool, TextBlock> line = (t, head) => new TextBlock { Text = t, TextWrapping = TextWrapping.Wrap, FontWeight = head ? FontWeights.SemiBold : FontWeights.Normal, Foreground = Look.Brush(head ? "Text" : "Soft"), Margin = new Thickness(0, 0, 0, head ? 3 : 10) };
            box.Children.Add(line("1.  Turn off Steam Cloud for Bannerlord", true)); box.Children.Add(line("In Steam, right-click the game and choose Properties, then General. If it stays on, Steam may bring back other profiles' saves or mix them up.", false));
            var off = new CheckBox { Content = "Steam Cloud is off for Bannerlord", Margin = new Thickness(0, 0, 0, 20) }; box.Children.Add(off);
            box.Children.Add(line("2.  Check which profile each save belongs to", true)); box.Children.Add(line("Suggested from the mods each save was made with.", false));
            var rows = new StackPanel(); box.Children.Add(new ScrollViewer { Content = rows, MaxHeight = 200, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }); var picks = new Dictionary<string, ComboBox>();
            var saves = s.Active != null && s.Saves.ContainsKey(s.Active) ? s.Saves[s.Active] : new List<SaveInfo>(); if (saves.Count == 0) rows.Children.Add(line("There are no saves yet.", false));
            foreach (var v in saves)
            {
                var c = new ComboBox { ItemsSource = s.All.Select(p => p.Name).ToList(), Width = 190, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 14, 0) }; var best = Engine.BestMatch(v, s.All); if (best != null) c.SelectedIndex = s.All.FindIndex(p => p.Key == best.Key);
                var g = new DockPanel { Margin = new Thickness(0, 0, 0, 8) }; DockPanel.SetDock(c, Dock.Right); g.Children.Add(c); var t = new StackPanel(); t.Children.Add(new TextBlock { Text = v.Name, FontWeight = FontWeights.SemiBold }); t.Children.Add(new TextBlock { Text = (v.Character == "" ? "" : v.Character + "  ·  Day " + v.Day + "  ·  ") + v.Written.ToString("d MMM, h:mm tt"), Foreground = Look.Brush("Soft"), FontSize = 12.5 }); g.Children.Add(t); rows.Children.Add(g); picks[v.Name] = c;
            }
            Action check = () => { First.IsEnabled = off.IsChecked == true && picks.Values.All(c => c.SelectedIndex >= 0); foreach (var k in picks) if (k.Value.SelectedIndex >= 0) Owners[k.Key] = s.All[k.Value.SelectedIndex].Key; };
            off.Click += (a, b) => check(); foreach (var c in picks.Values) c.SelectionChanged += (a, b) => check(); check();
        }
    }
}
