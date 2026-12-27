using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace ModProfiles
{
    public class ModRow
    {
        /// <summary>Its number in the list, and its name when a search found it by that and not by its id.</summary>
        public string Place, Name; public string Id, Version; public bool On, Locked, Missing, Workshop, Choice;
        /// <summary>Against the saved list: places moved (up is positive), and what else changed.</summary>
        public int Steps; public string Flag;
        public bool Same(ModRow o) { return o != null && Id == o.Id && Name == o.Name && Version == o.Version && On == o.On && Locked == o.Locked && Missing == o.Missing && Workshop == o.Workshop && Choice == o.Choice && Steps == o.Steps && Flag == o.Flag; }
    }

    /// <summary>
    /// One line of the mod list. The words are laid out once and kept as drawings, so resizing the window only moves them.
    /// (With ordinary text blocks the list took most of the time of every resize step.)
    /// </summary>
    public class ModLine : FrameworkElement
    {
        public const double Tall = 38; const double NameAt = 92, VersionRoom = 215;
        public ModRow Row; public readonly TranslateTransform Slot = new TranslateTransform(), Lean = new TranslateTransform();
        public bool Lifted; string _number = "";
        class Word { public Drawing Picture; public double Width, Height; }
        Word _num, _name, _version, _tag, _flag, _far; double _dip, _nameRoom, _markWide; int _steps;
        static readonly Brush Ring = Fixed("#8A6A30"), Raised = Fixed("#3B301D"), Over = Fixed("#2B2824"), Chip = Fixed("#38342F"), ChipOver = Fixed("#454039"), Edge = Fixed("#7D7466"), Dots = Fixed("#8A8172"), Ink = Fixed("#1D1505"), TagEdge = Fixed("#5A5347");
        static Brush Fixed(string c) { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(c)); b.Freeze(); return b; }

        public ModLine()
        {
            Height = Tall; Focusable = true; FocusVisualStyle = null; RenderTransform = new TransformGroup { Children = { Slot, Lean } };
            IsKeyboardFocusedChanged += (s, e) => InvalidateVisual(); MouseEnter += (s, e) => InvalidateVisual(); MouseLeave += (s, e) => InvalidateVisual();
        }

        public void Set(ModRow r) { if (!r.Same(Row) || _steps != r.Steps) { Row = r; _steps = r.Steps; _num = null; InvalidateVisual(); Describe(); } }
        public string Number { get { return _number; } set { if (_number == value) return; _number = value; _num = null; InvalidateVisual(); Describe(); } }
        /// <summary>Places moved, kept up while the line is being dragged.</summary>
        public int Steps { get { return _steps; } set { if (_steps == value) return; _steps = value; _num = null; InvalidateVisual(); } }
        string Label { get { return Row.Name == null ? Row.Id : Row.Id + "  (" + Row.Name + ")"; } }
        void Describe() { AutomationProperties.SetName(this, Label + (_number == "" ? "" : ", number " + _number) + (Row.On ? ", on" : ", off") + (_steps == 0 ? "" : ", moved " + (_steps > 0 ? "up " : "down ") + Math.Abs(_steps)) + (Row.Flag == null ? "" : ", " + Row.Flag)); }
        protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer() { return new System.Windows.Automation.Peers.FrameworkElementAutomationPeer(this); }

        protected override Size MeasureOverride(Size room) { return new Size(0, 0); }
        protected override void OnDpiChanged(DpiScale a, DpiScale b) { _num = null; InvalidateVisual(); }

        public enum Part { Row, Tick, Version, Mark }
        public Part At(Point p) { return p.X >= 58 && p.X < 86 ? Part.Tick : p.X >= ActualWidth - VersionRoom - 10 && p.X < ActualWidth - VersionRoom + (_version == null ? 0 : _version.Width) + (_tag == null ? 24 : _tag.Width + 26) ? Part.Version : _steps != 0 && p.X >= MarkEnd - StepWide && p.X < MarkEnd ? Part.Mark : Part.Row; }
        double MarkEnd { get { return ActualWidth - VersionRoom - 22; } }
        double StepWide { get { return _far == null ? 0 : _far.Width + 27; } }

        Word Make(string text, double size, Brush brush, double room)
        {
            var t = new FormattedText(text ?? "", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(System.Windows.Documents.TextElement.GetFontFamily(this), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), size, brush, null, TextOptions.GetTextFormattingMode(this), _dip);
            if (t.WidthIncludingTrailingWhitespace > room) { t.MaxTextWidth = room; t.MaxLineCount = 1; t.Trimming = TextTrimming.CharacterEllipsis; }
            var g = new DrawingGroup(); using (var c = g.Open()) c.DrawText(t, new Point()); g.Freeze();
            return new Word { Picture = g, Width = t.WidthIncludingTrailingWhitespace, Height = t.Height };
        }

        void Put(DrawingContext c, Word w, double x)
        {
            c.PushTransform(new TranslateTransform(Math.Round(x * _dip) / _dip, Math.Round((Tall - 2 - w.Height) / 2 * _dip) / _dip)); c.DrawDrawing(w.Picture); c.Pop();
        }

        protected override void OnRender(DrawingContext c)
        {
            if (Row == null) return; double w = ActualWidth; Brush text = Look.Brush("Text"), soft = Look.Brush("Soft"), gold = Look.Brush("Gold");
            if (_num == null)
            {
                _dip = VisualTreeHelper.GetDpi(this).PixelsPerDip; _far = _steps == 0 ? null : Make(Math.Abs(_steps).ToString(), 12.5, gold, 60); _flag = Row.Flag == null ? null : Make(Row.Flag, 12.5, gold, 130); _markWide = StepWide + (_flag == null ? 0 : _flag.Width + 10) + (_far == null && _flag == null ? 0 : 10);
            }
            double nameRoom = Math.Max(20, w - NameAt - VersionRoom - 24 - _markWide);
            if (_num == null)
            {
                _num = Make(_number, 12.5, soft, 999); _name = Make(Label, 14, Row.On ? text : soft, nameRoom); _nameRoom = nameRoom;
                _version = Make(Row.Missing ? "Not installed" : Row.Version, 12.5, Row.Missing ? gold : Row.Choice ? text : soft, 150); _tag = Row.Workshop && !Row.Missing ? Make("Steam Workshop", 12, soft, 999) : null;
            }
            else if (_nameRoom != nameRoom && (_name.Width > nameRoom - 14 || _nameRoom - _name.Width < 14)) _name = Make(Label, 14, Row.On ? text : soft, nameRoom);
            _nameRoom = nameRoom;

            var box = new Rect(0.5, 0.5, Math.Max(0, w - 1), Tall - 3); bool over = IsMouseOver || IsMouseCaptured;
            if (Lifted) for (int i = 4; i > 0; i--) { c.PushOpacity(0.10); c.DrawRoundedRectangle(Brushes.Black, null, new Rect(box.X - i * 0.5, box.Y + 3 + i, box.Width + i, box.Height + i), 8, 8); c.Pop(); } // a soft shadow, far cheaper than a blur
            c.DrawRoundedRectangle(Lifted ? Raised : over ? Over : Brushes.Transparent, Lifted ? new Pen(gold, 1) : IsKeyboardFocused ? new Pen(Ring, 1) : null, box, 7, 7);
            double mid = (Tall - 2) / 2;
            for (int i = 0; i < 6; i++) c.DrawEllipse(Dots, null, new Point(13 + i % 2 * 6, mid - 5 + i / 2 * 5), 1.3, 1.3);
            Put(c, _num, 52 - _num.Width);
            var tick = new Rect(62.5, Math.Round(mid - 9) + 0.5, 17, 17);
            if (Row.Locked) c.PushOpacity(0.5);
            c.DrawRoundedRectangle(Row.On ? gold : Over, new Pen(Row.On ? gold : Edge, 1), tick, 4, 4);
            if (Row.On) { var g = new StreamGeometry(); using (var s = g.Open()) { s.BeginFigure(new Point(tick.X + 3.5, tick.Y + 8.8), false, false); s.LineTo(new Point(tick.X + 7, tick.Y + 12.2), true, true); s.LineTo(new Point(tick.X + 13.5, tick.Y + 5.2), true, true); } g.Freeze(); c.DrawGeometry(null, new Pen(Ink, 2), g); }
            if (Row.Locked) c.Pop();
            Put(c, _name, NameAt);
            double v = w - VersionRoom;
            if (_far != null)
            {
                double x = Math.Round(MarkEnd - StepWide), y = mid; int up = _steps > 0 ? 1 : -1; c.DrawRoundedRectangle(Raised, null, new Rect(x, mid - 11, StepWide, 22), 6, 6);
                var a = new StreamGeometry(); using (var s = a.Open()) { s.BeginFigure(new Point(x + 12, y + 5 * up), false, false); s.LineTo(new Point(x + 12, y - 5 * up), true, false); s.BeginFigure(new Point(x + 8, y - 1 * up), false, false); s.LineTo(new Point(x + 12, y - 5 * up), true, true); s.LineTo(new Point(x + 16, y - 1 * up), true, true); } a.Freeze(); c.DrawGeometry(null, new Pen(gold, 1.5), a); Put(c, _far, x + 20);
            }
            if (_flag != null) Put(c, _flag, MarkEnd - StepWide - (_far == null ? 0 : 10) - _flag.Width);
            if (Row.Choice)
            {
                c.DrawRoundedRectangle(over && At(Mouse.GetPosition(this)) == Part.Version ? ChipOver : Chip, null, new Rect(v - 10, mid - 13, _version.Width + 38, 26), 7, 7);
                var a = new StreamGeometry(); double x = v + _version.Width + 9; using (var s = a.Open()) { s.BeginFigure(new Point(x, mid - 2), false, false); s.LineTo(new Point(x + 4, mid + 2), true, true); s.LineTo(new Point(x + 8, mid - 2), true, true); } a.Freeze(); c.DrawGeometry(null, new Pen(soft, 1.5), a);
            }
            Put(c, _version, v);
            if (_tag != null) { c.DrawRoundedRectangle(null, new Pen(TagEdge, 1), new Rect(Math.Round(v + _version.Width + 9) + 0.5, mid - 10.5, Math.Round(_tag.Width) + 14, 20), 5, 5); Put(c, _tag, v + _version.Width + 16); }
        }
    }

    /// <summary>
    /// The mod list. Drag a line and it clicks from step to step while the others make room; let go and Moved tells where it landed.
    /// It never goes where the game's launcher would move it away from again, and says why.
    /// </summary>
    public class ModBoard : Grid
    {
        readonly ScrollViewer _scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }; readonly Canvas _field = new Canvas { Background = Brushes.Transparent, VerticalAlignment = VerticalAlignment.Top }, _over = new Canvas { IsHitTestVisible = false, ClipToBounds = false };
        readonly Border _tip; readonly TextBlock _tipText = new TextBlock { FontSize = 13, TextWrapping = TextWrapping.Wrap, MaxWidth = 460 };
        readonly Dictionary<string, ModLine> _lines = new Dictionary<string, ModLine>(); List<string> _order = new List<string>(); string _of;
        readonly System.Windows.Threading.DispatcherTimer _hide = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        public Dictionary<string, ModInfo> All = new Dictionary<string, ModInfo>();
        /// <summary>Where each shown mod is in the saved list.</summary>
        public Dictionary<string, int> Was = new Dictionary<string, int>();
        double _foot; /// <summary>Room below the last line, for a bar that lies over the list.</summary>
        public double Foot { get { return _foot; } set { bool more = value > _foot; _foot = value; _field.Height = _order.Count * ModLine.Tall + 8 + _foot; if (!more) return; var l = _lines.Values.FirstOrDefault(x => x.IsKeyboardFocused); if (l != null) { _scroll.UpdateLayout(); See((int)l.Tag); } } } // the line that was just changed stays above the bar
        /// <summary>Why the list can't be changed now, or null.</summary>
        public Func<string> Blocked = () => null;
        /// <summary>The shown list in its new order, and the mod that moved.</summary>
        public Action<List<string>, string> Moved = (l, i) => { }; public Action<string> Ticked = i => { }, Picked = i => { };

        /// <summary>While searching, lines can't be moved, as the ones between them are hidden. Open asks for a line's place in the full list.</summary>
        public bool Searching; public Action<string> Open = i => { }; const string InSearch = "Double-click, or press Enter, to see it in the full list";
        public string Focused { get { return _lines.Where(x => x.Value.IsKeyboardFocused).Select(x => x.Key).FirstOrDefault(); } }
        public void First() { if (_order.Count > 0) GoTo(_order[0]); }

        ModLine _held; List<string> _rest; Rules.Room _room; int _from, _slot; double _startY, _startScroll, _y; bool _went;
        public bool Dragging { get { return _held != null; } }

        public ModBoard()
        {
            _scroll.Content = _field; Children.Add(_scroll); Children.Add(_over);
            _tip = new Border { Child = _tipText, Background = new SolidColorBrush(Color.FromRgb(0x10, 0x0F, 0x0D)), BorderBrush = new SolidColorBrush(Color.FromRgb(0x5A, 0x53, 0x47)), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 7, 12, 8), Visibility = Visibility.Collapsed }; _over.Children.Add(_tip);
            _field.SizeChanged += (s, e) => { foreach (var l in _lines.Values) l.Width = Math.Max(0, _field.ActualWidth - 12); }; _scroll.ScrollChanged += (s, e) => { ShowNear(); if (e.VerticalChange != 0 && !Dragging) HideTip(); };
            _hide.Tick += (s, e) => HideTip(); AutomationProperties.SetName(this, "Mods in load order");
        }

        static bool Animate { get { return SystemParameters.ClientAreaAnimation; } }
        internal static readonly IEasingFunction Snap = Frozen(new BackEase { Amplitude = 0.6, EasingMode = EasingMode.EaseOut }), Glide = Frozen(new CubicEase { EasingMode = EasingMode.EaseOut });
        static IEasingFunction Frozen(EasingFunctionBase e) { e.Freeze(); return e; }
        internal static void To(TranslateTransform t, double y, int ms, IEasingFunction how)
        {
            if (ms == 0 || !Animate) { t.BeginAnimation(TranslateTransform.YProperty, null); t.Y = y; return; }
            t.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(y, TimeSpan.FromMilliseconds(ms)) { EasingFunction = how });
        }

        /// <summary>Shows a list. "of" names whose list it is: changes to the same list glide, another list simply appears.</summary>
        public void Show(string of, List<ModRow> rows)
        {
            if (Dragging) return; bool same = _of == of; _of = of; var ids = new HashSet<string>(rows.Select(r => r.Id));
            foreach (var gone in _lines.Keys.Where(k => !ids.Contains(k)).ToList()) { _field.Children.Remove(_lines[gone]); _lines.Remove(gone); }
            _order = rows.Select(r => r.Id).ToList(); _field.Height = _order.Count * ModLine.Tall + 8 + _foot; if (!same) { _scroll.ScrollToTop(); HideTip(); }
            for (int i = 0; i < rows.Count; i++)
            {
                ModLine l; bool isNew = !_lines.TryGetValue(rows[i].Id, out l); if (isNew) { l = _lines[rows[i].Id] = NewLine(); l.Width = Math.Max(0, _field.ActualWidth - 12); _field.Children.Add(l); }
                l.Set(rows[i]); l.Number = rows[i].Place; l.Tag = i; To(l.Slot, i * ModLine.Tall, same && !isNew ? 170 : 0, Glide);
            }
            ShowNear();
        }

        /// <summary>Lines far outside the view take no part in layout or drawing.</summary>
        void ShowNear()
        {
            double top = _scroll.VerticalOffset - 200, bottom = _scroll.VerticalOffset + Math.Max(_scroll.ViewportHeight, 300) + 200;
            foreach (var l in _lines.Values) { double y = (int)l.Tag * ModLine.Tall; var v = l == _held || l.IsKeyboardFocused || y > top && y < bottom ? Visibility.Visible : Visibility.Collapsed; if (l.Visibility != v) l.Visibility = v; }
        }

        ModLine NewLine()
        {
            var l = new ModLine();
            l.MouseLeftButtonDown += (s, e) => { Press(l, e); e.Handled = true; }; l.MouseMove += (s, e) => { if (_held == l) { _y = e.GetPosition(this).Y; Track(); } else Hover(l, e.GetPosition(l)); };
            l.MouseLeftButtonUp += (s, e) => { if (_held == l) LetGo(true); }; l.LostMouseCapture += (s, e) => { if (_held == l) LetGo(false); }; l.MouseLeave += (s, e) => { if (!Dragging && !_hide.IsEnabled) HideTip(); };
            l.PreviewKeyDown += (s, e) => Key(l, e); l.GotKeyboardFocus += (s, e) => ShowNear();
            return l;
        }

        ModLine.Part _overPart;
        void Hover(ModLine l, Point p)
        {
            var part = l.At(p); l.Cursor = part == ModLine.Part.Tick && !l.Row.Locked || part == ModLine.Part.Version && l.Row.Choice ? Cursors.Hand : part == ModLine.Part.Row && !Searching ? Cursors.SizeNS : Cursors.Arrow;
            if (part != _overPart) { _overPart = part; l.InvalidateVisual(); }
            if (_hide.IsEnabled) return;
            if (part == ModLine.Part.Version && l.Row.Workshop) Tip(l, "You can't have multiple versions of Steam Workshop mods", false, false);
            else if (part == ModLine.Part.Tick && l.Row.Locked) Tip(l, "The game's launcher always turns this one on", false, false);
            else if (part == ModLine.Part.Mark && Was.ContainsKey(l.Row.Id)) Tip(l, "Moved " + (l.Steps > 0 ? "up " : "down ") + Math.Abs(l.Steps) + ". It was number " + (Was[l.Row.Id] + 1) + " in the saved list.", false, false);
            else HideTip();
        }

        /// <summary>Brings a mod's line into the middle of the view and selects it.</summary>
        public void GoTo(string id)
        {
            ModLine l; if (Dragging || !_lines.TryGetValue(id, out l)) return; _scroll.ScrollToVerticalOffset((int)l.Tag * ModLine.Tall - (_scroll.ViewportHeight - ModLine.Tall) / 2); _scroll.UpdateLayout(); l.Visibility = Visibility.Visible; l.Focus();
        }

        /// <summary>Says something beside a mod's line.</summary>
        public void Say(string id, string text) { ModLine l; if (_lines.TryGetValue(id, out l)) Tip(l, text, false, true); }

        void Tip(ModLine l, string text, bool above, bool briefly)
        {
            _hide.Stop(); if (briefly) _hide.Start();
            _tipText.Text = text; _tip.Visibility = Visibility.Visible; _tip.Measure(new Size(ActualWidth, 300)); double y = (int)l.Tag * ModLine.Tall - _scroll.VerticalOffset, h = _tip.DesiredSize.Height;
            if (y + ModLine.Tall + h > ActualHeight) above = true; if (y - h < 0) above = false;
            Canvas.SetLeft(_tip, Math.Max(0, ActualWidth - 22 - _tip.DesiredSize.Width)); Canvas.SetTop(_tip, Math.Max(0, Math.Min(ActualHeight - h, above ? y - h - 3 : y + ModLine.Tall + 2)));
        }
        void HideTip() { _hide.Stop(); _tip.Visibility = Visibility.Collapsed; }

        string Why(string id, bool up) { return up ? (_room.Above == null ? null : id + " loads after " + _room.Above + ", so it stays below it") : (_room.Below == null ? null : _room.Below + " loads after " + id + ", so " + id + " stays above it"); }

        void Press(ModLine l, MouseButtonEventArgs e)
        {
            HideTip(); l.Focus(); var part = l.At(e.GetPosition(l)); var id = l.Row.Id;
            if (part == ModLine.Part.Version && l.Row.Choice) { Picked(id); return; }
            if (Searching && part != ModLine.Part.Tick) { if (e.ClickCount == 2) Open(id); else Tip(l, InSearch, false, true); return; }
            var no = Blocked(); if (no != null) { Tip(l, no, false, true); return; }
            if (part == ModLine.Part.Tick) { if (!l.Row.Locked) Ticked(id); return; }
            if (!l.CaptureMouse()) return;
            _held = l; _from = _slot = (int)l.Tag; _rest = _order.Where(x => x != id).ToList(); _room = Rules.RoomFor(id, _rest, All); _startY = _y = e.GetPosition(this).Y; _startScroll = _scroll.VerticalOffset; _went = false;
            l.Lifted = true; Panel.SetZIndex(l, 5); l.InvalidateVisual(); CompositionTarget.Rendering += Roll;
        }

        /// <summary>Near the top or bottom edge the list rolls along.</summary>
        void Roll(object s, EventArgs e)
        {
            if (!_went) return; double v = _y < 30 ? _y - 30 : _y > ActualHeight - 30 ? _y - ActualHeight + 30 : 0; if (v == 0) return;
            double top = _slot * ModLine.Tall - _scroll.VerticalOffset; if (v > 0 ? top < 12 : top + ModLine.Tall > _scroll.ViewportHeight - 12) return; // a mod that has reached its limit stays in sight
            var was = _scroll.VerticalOffset; _scroll.ScrollToVerticalOffset(was + Math.Max(-12, Math.Min(12, v / 4))); _scroll.UpdateLayout(); if (_scroll.VerticalOffset != was) Track();
        }

        void Track()
        {
            if (Math.Abs(_y - _startY) > 4) _went = true; if (!_went) return;
            double raw = _from + (_y - _startY + _scroll.VerticalOffset - _startScroll) / ModLine.Tall; int slot = _slot;
            if (Math.Abs(raw - slot) > 0.58) slot = (int)Math.Round(raw); // it holds on to a step until the pointer is clearly past the middle
            slot = Math.Max(_room.Lowest, Math.Min(Math.Max(_room.Lowest, _room.Highest), slot)); if (_room.Lowest > _room.Highest) slot = _from;
            if (slot != _slot) Arrange(slot);
            double over = raw - slot; To(_held.Lean, Math.Max(-7, Math.Min(7, over * 9)), 0, null);
            var why = over < -0.7 ? Why(_held.Row.Id, true) : over > 0.7 ? Why(_held.Row.Id, false) : null; if (why != null) Tip(_held, why, over > 0, false); else HideTip();
        }

        void Arrange(int slot)
        {
            _slot = slot; _held.Tag = slot; _held.Number = (slot + 1).ToString(); int was; if (Was.TryGetValue(_held.Row.Id, out was)) _held.Steps = was - slot; To(_held.Slot, slot * ModLine.Tall, 150, Snap);
            for (int i = 0; i < _rest.Count; i++) { int at = i + (i >= slot ? 1 : 0); var l = _lines[_rest[i]]; if ((int)l.Tag == at) continue; l.Tag = at; l.Number = (at + 1).ToString(); To(l.Slot, at * ModLine.Tall, 170, Glide); }
            ShowNear();
        }

        void LetGo(bool keep)
        {
            var l = _held; if (l == null) return; CompositionTarget.Rendering -= Roll; if (!keep && _slot != _from) Arrange(_from); _held = null; l.ReleaseMouseCapture();
            l.Lifted = false; Panel.SetZIndex(l, 0); To(l.Lean, 0, 120, Glide); l.InvalidateVisual(); HideTip();
            if (keep && _slot != _from) Commit(l.Row.Id, _slot); else l.Steps = l.Row.Steps;
        }

        void Commit(string id, int slot) { _rest.Insert(slot, id); _order = _rest; _rest = null; Moved(_order, id); }

        void Key(ModLine l, KeyEventArgs e)
        {
            if (Dragging) { if (e.Key == System.Windows.Input.Key.Escape) { LetGo(false); e.Handled = true; } return; }
            int dir = e.Key == System.Windows.Input.Key.Up ? -1 : e.Key == System.Windows.Input.Key.Down ? 1 : 0, at = (int)l.Tag;
            if (e.Key == System.Windows.Input.Key.Enter && l.Row.Choice) { e.Handled = true; Picked(l.Row.Id); return; }
            if (e.Key == System.Windows.Input.Key.Enter && Searching) { e.Handled = true; Open(l.Row.Id); return; }
            if (dir == 0 && e.Key != System.Windows.Input.Key.Space) return; e.Handled = true; int to = at + dir;
            if (dir != 0 && (to < 0 || to >= _order.Count)) return;
            if (dir != 0 && (Searching || Keyboard.Modifiers == ModifierKeys.Control)) { var n = _lines[_order[to]]; n.Visibility = Visibility.Visible; n.Focus(); See(to); return; }
            var no = Blocked(); if (no != null) { Tip(l, no, false, true); return; }
            if (dir == 0) { if (l.Row.Locked) Tip(l, "The game's launcher always turns this one on", false, true); else Ticked(l.Row.Id); return; }
            _rest = _order.Where(x => x != l.Row.Id).ToList(); _room = Rules.RoomFor(l.Row.Id, _rest, All);
            if (to < _room.Lowest || to > _room.Highest) { var why = Why(l.Row.Id, dir < 0); if (why != null) Tip(l, why, dir > 0, true); return; }
            HideTip(); _held = l; Arrange(to); _held = null; See(to); Commit(l.Row.Id, to);
        }

        void See(int slot) { double y = slot * ModLine.Tall; if (y < _scroll.VerticalOffset) _scroll.ScrollToVerticalOffset(y); else { double low = y + ModLine.Tall + _foot - _scroll.ViewportHeight; if (low > _scroll.VerticalOffset) _scroll.ScrollToVerticalOffset(low); } }
    }
}
