using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace ModProfiles
{
    /// <summary>
    /// The search box above the mod list. It looks through every mod of the profile, on or off, by id and by name. The found mods keep
    /// their numbers from the full list and can be ticked, but not moved, as their neighbours are hidden.
    /// </summary>
    partial class MainWindow
    {
        string _picked; TextBox SearchText { get { return Get<TextBox>("Search"); } }
        bool Searching { get { return Plain(SearchText.Text) != ""; } }

        void WireSearch()
        {
            _mods.Open = Reveal; Btn("SearchClear").Click += (s, a) => EndSearch();
            SearchText.TextChanged += (s, a) => { bool any = SearchText.Text != ""; Txt("SearchHint").Visibility = Look.Show(!any); Btn("SearchClear").Visibility = Look.Show(any); _picked = null; Fill(false); };
            SearchText.PreviewKeyDown += (s, a) => { if (a.Key == Key.Escape && SearchText.Text != "") { a.Handled = true; EndSearch(); } else if ((a.Key == Key.Enter || a.Key == Key.Down) && Searching) { a.Handled = true; _mods.First(); } };
            PreviewKeyDown += (s, a) =>
            {
                if (Layer.Visibility == Visibility.Visible || _busy || Get<Grid>("SettingsPage").Visibility == Visibility.Visible) return;
                if (a.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control) { a.Handled = true; Get<RadioButton>("TabMods").IsChecked = true; SearchText.Focus(); SearchText.SelectAll(); }
                else if (a.Key == Key.Escape && Searching && _mods.IsKeyboardFocusWithin && !_mods.Dragging) { a.Handled = true; EndSearch(); }
            };
        }

        /// <summary>Only letters and digits, so "rts camera" finds RTSCamera.</summary>
        static string Plain(string s) { return new string((s ?? "").Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant(); }

        /// <summary>Whether every word of the search is in the text.</summary>
        static bool Found(string search, string text) { var t = Plain(text); return t.Contains(Plain(search)) || search.Split(' ').Select(Plain).All(t.Contains); }

        /// <summary>Ends the search. The mod that was last picked in it is brought into view, when the full list shows it.</summary>
        void EndSearch() { var id = _mods.Focused ?? _picked; SearchText.Text = ""; if (id != null) _mods.GoTo(id); else SearchText.Focus(); }

        /// <summary>Shows a found mod at its place in the full list, also when that hides the mods that are off.</summary>
        void Reveal(string id)
        {
            var m = Sel == null ? null : Sel.Mods.FirstOrDefault(x => x.Id == id); if (m == null) return; SearchText.Text = ""; _mods.GoTo(id); if (_mods.Focused == id) return;
            Get<CheckBox>("OnlyOn").IsChecked = false; Fill(false); _mods.GoTo(id);
        }
    }
}
