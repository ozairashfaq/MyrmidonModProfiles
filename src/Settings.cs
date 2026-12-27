using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;

namespace ModProfiles
{
    /// <summary>The settings page: where the game and its saves are, and where this program keeps its own files.</summary>
    partial class MainWindow
    {
        int _look; string _okGame, _okDocs;
        bool InSettings { get { return Get<Grid>("SettingsPage").Visibility == Visibility.Visible; } }
        TextBox Box(string n) { return Get<TextBox>(n); }

        void WireSettings()
        {
            Btn("Settings").Click += (s, a) => ShowSettings(!InSettings); Btn("SettingsDone").Click += (s, a) => ShowSettings(false);
            PreviewKeyDown += (s, a) => { if (a.Key == Key.Escape && InSettings && Layer.Visibility != Visibility.Visible) { a.Handled = true; ShowSettings(false); } };
            Box("GameFolder").TextChanged += (s, a) => CheckFolders(); Box("DocsFolder").TextChanged += (s, a) => CheckFolders();
            Btn("GameBrowse").Click += (s, a) => Browse("GameFolder", "Choose the folder Bannerlord is installed in"); Btn("DocsBrowse").Click += (s, a) => Browse("DocsFolder", "Choose the \"Mount and Blade II Bannerlord\" folder in Documents");
            Btn("Detect").Click += async (s, a) =>
            {
                Btn("Detect").IsEnabled = false; string game = null, docs = null; try { await Task.Run(() => { game = _where.FoundGame; docs = _where.FoundDocs; }); } catch (Exception) { } Btn("Detect").IsEnabled = true;
                if (game != null) Box("GameFolder").Text = game; if (docs != null && Folders.AsDocs(docs) != null) Box("DocsFolder").Text = docs;
                if (game == null) Dialog.Say(this, "The game was not found", "Steam doesn't say where Bannerlord is. If you have it from another store, press Browse and choose its folder.");
            };
            Btn("UseFolders").Click += (s, a) => UseFolders(); Txt("AppVersion").Text = "Version " + typeof(MainWindow).Assembly.GetName().Version.ToString(3);
        }

        void ShowSettings(bool on)
        {
            if (on == InSettings) return; Get<Grid>("SettingsPage").Visibility = Look.Show(on); Get<Image>("March").Visibility = Look.Show(!on); if (!on) return;
            Box("GameFolder").Text = _where.GameAsSet ?? ""; Box("DocsFolder").Text = _where.Docs ?? ""; CheckFolders(); FillPlaces(); Btn("SettingsDone").Focus();
        }

        /// <summary>Checks the two folders as they are typed, away from the window's thread: a network folder can take a while.</summary>
        async void CheckFolders()
        {
            int me = ++_look; string g = Box("GameFolder").Text, d = Box("DocsFolder").Text; Btn("UseFolders").IsEnabled = false; await Task.Delay(150); if (me != _look) return;
            string game = null, docs = null, gameSays = null, docsSays = null; var e = _e;
            await Task.Run(() =>
            {
                try
                {
                    game = Folders.AsGame(g); docs = Folders.AsDocs(d);
                    if (game != null) { var all = new Engine(docs ?? "x", e.Data, () => null, game).Installed(); ModInfo native; gameSays = "Bannerlord " + (all.TryGetValue("Native", out native) ? native.Version + ", " : "") + Count(all.Count, "mod") + " installed"; }
                    if (docs != null) { var saves = Path.Combine(docs, "Game Saves"); docsSays = "Mod list found, " + Count(Directory.Exists(saves) ? Directory.GetFiles(saves, "*.sav").Length : 0, "save") + " in use"; }
                }
                catch (Exception) { }
            });
            if (me != _look) return; _okGame = game; _okDocs = docs;
            Says("GameSays", gameSays, g.Trim() == "" ? "Not found. Choose the folder that has \"Modules\" in it." : "Bannerlord isn't in this folder. Choose the one that has \"Modules\" in it.");
            Says("DocsSays", docsSays, "There is no mod list in this folder. It is usually \"Mount and Blade II Bannerlord\" in Documents. If you just installed the game, open its launcher once first.");
            bool same = Folders.Same(game, _e.Game) && Folders.Same(docs, Path.GetDirectoryName(_e.LiveSaves)); Btn("UseFolders").IsEnabled = (game != null || g.Trim() == "") && docs != null && !same; Btn("UseFolders").Visibility = Look.Show(!same);
            Txt("FoldersNote").Text = same ? "These are the folders in use." : "Nothing is moved. The program only looks in the new place.";
        }
        void Says(string box, string good, string bad) { Txt(box).Text = good ?? bad; Txt(box).Foreground = Look.Brush(good == null ? "Gold" : "Green"); }

        void Browse(string box, string title) { var p = FolderPicker.Ask(this, title, Box(box).Text); if (p != null) Box(box).Text = (box == "GameFolder" ? Folders.AsGame(p) : Folders.AsDocs(p)) ?? p; }

        void UseFolders()
        {
            string game = _okGame, docs = _okDocs; int left = 0; try { left = _e.VersionsLeftBehind(game); } catch (Exception) { }
            if (left > 0 && Dialog.Choose(this, "Leave " + Count(left, "mod version") + " behind?", (left == 1 ? "It is" : "They are") + " in\n" + _e.VersionsDir + "\n\nTo keep using " + (left == 1 ? "it" : "them") + ", move that folder into the new game folder first.", "Change anyway", "Cancel") != 0) return;
            Work("Changing folders...", () => { _e = _e.ChangeFolders(_where, docs, game); return 0; }, r => { ForgetUndo(); Box("GameFolder").Text = _e.Game ?? ""; Box("DocsFolder").Text = docs; CheckFolders(); FillPlaces(); Btn("SettingsDone").Focus(); _note = "The folders were changed"; _noteUntil = DateTime.Now.AddSeconds(6); });
        }

        void FillPlaces()
        {
            var at = Get<StackPanel>("Places"); at.Children.Clear();
            Place(at, "Profiles and settings", _e.Data, null); Place(at, "Backups from the latest switch", _e.BackupsDir, "Made at your first switch");
            Place(at, "Saves of the profile in use", _e.LiveSaves, "Made when you first save in the game"); Place(at, "Saves of the other profiles", _e.ParkedSaves, "Made when each profile has its own saves");
            if (_e.Game != null) Place(at, "Mod versions not in use", _e.VersionsDir, "Made when you add a second version of a mod");
        }
        void Place(Panel at, string what, string folder, string later)
        {
            bool there = Directory.Exists(folder); var row = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            var open = new Button { Content = "Open", Padding = new Thickness(14, 6, 14, 6), FontSize = 13, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Visibility = Look.Show(there) }; DockPanel.SetDock(open, Dock.Right); row.Children.Add(open);
            open.Click += (s, a) => { try { Process.Start("explorer.exe", "\"" + folder + "\""); } catch (Exception x) { Dialog.Say(this, "The folder could not be opened", x.Message); } };
            var words = new StackPanel(); words.Children.Add(new TextBlock { Text = what }); words.Children.Add(new TextBlock { Text = there ? folder : later ?? folder, ToolTip = folder, Foreground = Look.Brush("Soft"), FontSize = 12.5, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 1, 0, 0) });
            row.Children.Add(words); at.Children.Add(row);
        }
    }

    /// <summary>Windows' own folder window. .NET Framework has only the old tree for WPF programs.</summary>
    static class FolderPicker
    {
        [ComImport, Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7")] class OpenDialog { }
        [ComImport, Guid("42f85136-db7e-439c-85f1-e4075d135fc8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFileDialog
        {
            [PreserveSig] int Show(IntPtr owner); void SetFileTypes(uint n, IntPtr types); void SetFileTypeIndex(uint i); void GetFileTypeIndex(out uint i); void Advise(IntPtr events, out uint cookie); void Unadvise(uint cookie);
            void SetOptions(uint o); void GetOptions(out uint o); void SetDefaultFolder(IShellItem i); void SetFolder(IShellItem i); void GetFolder(out IShellItem i); void GetCurrentSelection(out IShellItem i);
            void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string n); void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string n); void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string t); void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string t); void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string t); void GetResult(out IShellItem i);
        }
        [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItem { void BindToHandler(IntPtr c, ref Guid h, ref Guid r, out IntPtr o); void GetParent(out IShellItem i); void GetDisplayName(uint kind, [MarshalAs(UnmanagedType.LPWStr)] out string name); }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)] static extern void SHCreateItemFromParsingName(string path, IntPtr context, ref Guid kind, out IShellItem item);

        public static string Ask(Window owner, string title, string start)
        {
            var d = (IFileDialog)new OpenDialog();
            try
            {
                uint o; d.GetOptions(out o); d.SetOptions(o | 0x20 | 0x40 | 0x800); d.SetTitle(title); // folders only, on the disk, that exist
                try { if (Directory.Exists(start)) { var kind = typeof(IShellItem).GUID; IShellItem at; SHCreateItemFromParsingName(Path.GetFullPath(start), IntPtr.Zero, ref kind, out at); d.SetFolder(at); } } catch (Exception) { } // then it opens where it likes
                if (d.Show(new WindowInteropHelper(owner).Handle) != 0) return null; IShellItem r; d.GetResult(out r); string p; r.GetDisplayName(0x80058000, out p); return p;
            }
            finally { Marshal.ReleaseComObject(d); }
        }
    }
}
