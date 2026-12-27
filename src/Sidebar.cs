using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace ModProfiles
{
    /// <summary>
    /// Lets the profiles be dragged into any order, with the same snap as the mod list, and pinned. Pinned profiles stay above the
    /// others, so a profile moves within its own group. Alt+Up and Alt+Down move the chosen one, Ctrl+P pins it.
    /// </summary>
    class ProfileDrag
    {
        readonly ListBox _list; readonly Action<List<ProfileRow>> _changed;
        ListBoxItem _held; bool _went; double _startY, _y, _startScroll, _step; int _from, _slot, _low, _high; ScrollViewer _scroll;
        public bool Dragging { get { return _went; } }

        /// <summary>changed gets the rows in their new order; it stores them and fills the list again.</summary>
        public ProfileDrag(ListBox list, Action<List<ProfileRow>> changed)
        {
            _list = list; _changed = changed;
            list.PreviewMouseLeftButtonDown += Press; list.PreviewMouseMove += Move; list.PreviewMouseLeftButtonUp += (s, e) => { if (_went) e.Handled = true; LetGo(true); }; list.PreviewKeyDown += Key;
            list.LostMouseCapture += (s, e) => { if (_went && e.OriginalSource == _held) LetGo(false); };
        }

        /// <summary>The custom list stands first and stays there.</summary>
        int Fixed { get { return Rows.Count(r => r.Custom); } }
        List<ProfileRow> Rows { get { return _list.Items.Cast<ProfileRow>().ToList(); } }
        ListBoxItem Item(ProfileRow r) { return (ListBoxItem)_list.ItemContainerGenerator.ContainerFromItem(r); }
        static T Above<T>(DependencyObject d, Func<T, bool> ok) where T : DependencyObject { while (d != null) { var t = d as T; if (t != null && ok(t)) return t; d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d); } return null; }
        static T Below<T>(DependencyObject d) where T : DependencyObject { for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++) { var c = VisualTreeHelper.GetChild(d, i); var t = c as T ?? Below<T>(c); if (t != null) return t; } return null; }

        void Press(object s, MouseButtonEventArgs e)
        {
            if (_went) return; _held = null; var from = e.OriginalSource as DependencyObject; var item = Above<ListBoxItem>(from, x => true); if (item == null || ((ProfileRow)item.DataContext).Custom) return;
            if (Above<FrameworkElement>(from, x => (x.Tag as string) == "pin") != null) { e.Handled = true; Pin((ProfileRow)item.DataContext); return; }
            _held = item; _startY = _y = e.GetPosition(_list).Y;
        }

        void Move(object s, MouseEventArgs e)
        {
            if (_held == null) return; if (e.LeftButton != MouseButtonState.Pressed) { LetGo(false); return; }
            _y = e.GetPosition(_list).Y; if (!_went) { if (Math.Abs(_y - _startY) <= 4 || !Begin()) return; }
            Track(); e.Handled = true;
        }

        bool Begin()
        {
            var rows = Rows; var row = _held.DataContext as ProfileRow; _from = _slot = rows.IndexOf(row); if (_from < 0) { _held = null; return false; }
            int first = Fixed, pins = first + rows.Count(r => r.Pinned); _low = row.Pinned ? first : pins; _high = row.Pinned ? pins - 1 : rows.Count - 1;
            _list.SelectedItem = row; // a fast start can have passed over the next profile, which the list then selects
            _went = true; _scroll = Below<ScrollViewer>(_list); _startScroll = _scroll == null ? 0 : _scroll.VerticalOffset; _step = _held.ActualHeight + _held.Margin.Bottom; _held.Tag = "lifted"; Panel.SetZIndex(_held, 5);
            foreach (var r in rows) Item(r).RenderTransform = new TransformGroup { Children = { new TranslateTransform(), new TranslateTransform() } };
            CompositionTarget.Rendering += Roll;
            if (_held.CaptureMouse()) return _went; // last: capturing can send a mouse move straight back here
            LetGo(false); return false;
        }
        static TranslateTransform Part(ListBoxItem i, int n) { return (TranslateTransform)((TransformGroup)i.RenderTransform).Children[n]; }

        void Track()
        {
            double raw = _from + (_y - _startY + (_scroll == null ? 0 : _scroll.VerticalOffset - _startScroll)) / _step; int slot = _slot;
            if (Math.Abs(raw - slot) > 0.58) slot = (int)Math.Round(raw);
            slot = Math.Max(_low, Math.Min(_high, slot));
            if (slot != _slot)
            {
                _slot = slot; ModBoard.To(Part(_held, 0), (slot - _from) * _step, 150, ModBoard.Snap); var rows = Rows;
                for (int i = 0; i < rows.Count; i++) if (i != _from) ModBoard.To(Part(Item(rows[i]), 0), i > _from && i <= slot ? -_step : i < _from && i >= slot ? _step : 0, 170, ModBoard.Glide);
            }
            ModBoard.To(Part(_held, 1), 0 + Math.Max(-7, Math.Min(7, (raw - slot) * 9)), 0, null);
        }

        /// <summary>Near the top or bottom edge the list rolls along, as long as the held profile stays in sight.</summary>
        void Roll(object s, EventArgs e)
        {
            if (!_went || _scroll == null) return; double v = _y < 20 ? _y - 20 : _y > _list.ActualHeight - 20 ? _y - _list.ActualHeight + 20 : 0; if (v == 0) return;
            double top = _slot * _step - _scroll.VerticalOffset; if (v > 0 ? top < 12 : top + _step > _scroll.ViewportHeight - 12) return;
            var was = _scroll.VerticalOffset; _scroll.ScrollToVerticalOffset(was + Math.Max(-10, Math.Min(10, v / 4))); _scroll.UpdateLayout(); if (_scroll.VerticalOffset != was) Track();
        }

        void LetGo(bool keep)
        {
            var item = _held; _held = null; if (!_went) return; _went = false; CompositionTarget.Rendering -= Roll; item.ReleaseMouseCapture(); item.Tag = null; Panel.SetZIndex(item, 0);
            var rows = Rows; var row = item.DataContext as ProfileRow;
            if (keep && _slot != _from && rows.Remove(row)) { rows.Insert(_slot, row); Change(rows); return; }
            foreach (var r in rows) { var i = Item(r); if (i != null && i.RenderTransform is TransformGroup) { ModBoard.To(Part(i, 0), 0, 170, ModBoard.Glide); ModBoard.To(Part(i, 1), 0, 120, ModBoard.Glide); } }
        }

        /// <summary>Pins a profile below the other pinned ones, or puts it back as the first of the rest.</summary>
        void Pin(ProfileRow row)
        {
            var rows = Rows; rows.Remove(row); row.Pinned = !row.Pinned; rows.Insert(rows.Count(r => r.Pinned || r.Custom), row); Change(rows);
        }

        /// <summary>Stores the new order; every line then glides from where it was seen last to its new place.</summary>
        void Change(List<ProfileRow> rows)
        {
            Func<ListBoxItem, double> at = i => i.TransformToAncestor(_list).Transform(new Point()).Y; bool focus = _list.IsKeyboardFocusWithin;
            var scroll = Below<ScrollViewer>(_list); double off = scroll == null ? 0 : scroll.VerticalOffset; var was = new Dictionary<string, double>(); foreach (var r in Rows) { var i = Item(r); if (i != null) was[r.P.Key] = at(i); }
            _changed(rows); _list.UpdateLayout(); if (scroll != null) { scroll.ScrollToVerticalOffset(off); _list.UpdateLayout(); }
            foreach (var r in Rows)
            {
                var i = Item(r); double y; if (i == null || !was.TryGetValue(r.P.Key, out y)) continue; double by = y - at(i); if (Math.Abs(by) < 0.5) continue;
                var t = new TranslateTransform(0, by); i.RenderTransform = t; ModBoard.To(t, 0, 170, ModBoard.Glide);
            }
            if (focus && _list.SelectedItem != null) { var i = Item((ProfileRow)_list.SelectedItem); if (i != null) { i.Focus(); i.BringIntoView(); } }
        }

        /// <summary>Pins the chosen profile, or unpins it.</summary>
        public void PinChosen() { var row = _list.SelectedItem as ProfileRow; if (!_went && row != null && !row.Custom) Pin(row); }

        void Key(object s, KeyEventArgs e)
        {
            if (_went) { if (e.Key == System.Windows.Input.Key.Escape) LetGo(false); e.Handled = true; return; }
            var row = _list.SelectedItem as ProfileRow; if (row == null || row.Custom) return;
            if (e.Key == System.Windows.Input.Key.P && Keyboard.Modifiers == ModifierKeys.Control) { e.Handled = true; Pin(row); return; }
            int dir = e.Key != System.Windows.Input.Key.System || Keyboard.Modifiers != ModifierKeys.Alt ? 0 : e.SystemKey == System.Windows.Input.Key.Up ? -1 : e.SystemKey == System.Windows.Input.Key.Down ? 1 : 0; if (dir == 0) return;
            e.Handled = true; var rows = Rows; int at = rows.IndexOf(row), to = at + dir; if (to < 0 || to >= rows.Count || rows[to].Custom || rows[to].Pinned != row.Pinned) return;
            rows.RemoveAt(at); rows.Insert(to, row); Change(rows);
        }
    }

    partial class MainWindow
    {
        /// <summary>What can be done with a profile: a menu on its row (right-click, or the menu key) and on its name above the page. F2 renames too.</summary>
        void WireMenu()
        {
            var list = Lst("Profiles"); var menu = new ContextMenu(); list.ContextMenu = Txt("Title").ContextMenu = menu;
            Func<string, string, Action, MenuItem> item = (text, keys, act) => { var i = new MenuItem { Header = text, InputGestureText = keys }; i.Click += (s, a) => Dispatcher.BeginInvoke(act); menu.Items.Add(i); return i; }; // after the menu has closed
            item("Rename...", "F2", Rename); item("Copy...", "", CopyProfile); var pin = item("Pin to the top", "Ctrl+P", () => _profiles.PinChosen()); menu.Items.Add(new Separator { Style = (Style)Application.Current.Resources["MenuLine"] }); var delete = item("Delete...", "", Delete);
            ContextMenuEventHandler opening = (s, a) =>
            {
                var from = a.OriginalSource as DependencyObject; bool mouse = a.CursorLeft >= 0; var p = Sel; // the right button has already chosen the row under it
                if (p == null || OnCustom || _busy || _profiles.Dragging || s == list && mouse && ItemsControl.ContainerFromElement(list, from) == null) { a.Handled = true; return; }
                pin.Header = p.Pinned ? "Unpin" : "Pin to the top"; bool used = p.Key == _s.Active; delete.IsEnabled = !used; delete.InputGestureText = used ? "In use" : "";
            };
            list.ContextMenuOpening += opening; Txt("Title").ContextMenuOpening += opening;
            list.PreviewKeyDown += (s, a) => { if (a.Key == Key.F2 && !OnCustom && !_busy && !_profiles.Dragging) { a.Handled = true; Rename(); } };
        }
    }
}
