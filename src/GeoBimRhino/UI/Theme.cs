// geoBIM.app for Rhino
// © 2026 Christof Lorenz
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System;
using System.Collections.Generic;
using System.Linq;
using Eto.Drawing;
using Eto.Forms;
using GeoBim.Core;

namespace GeoBimRhino.UI
{
    /// <summary>
    /// The look of the plugin's dialogs, the same as geoBIM.app for Revit's (its UI/Theme.cs; colours from the core's
    /// <see cref="UiPalette"/>): a header with icon and title, cards, fields with the label above, choices as cards,
    /// callouts, a footer with the main button, light or dark as Rhino is (<see cref="Dark"/>). Eto only, no
    /// RhinoCommon, so tests/ui_preview can draw the dialogs without Rhino. The controls are drawn here
    /// (<see cref="Box"/>, <see cref="FlatButton"/>, <see cref="Choice"/>, …), so they look the same on every platform.
    /// </summary>
    public static class Theme
    {
        /// <summary>Rhino's dark mode (the plugin sets it before a dialog opens)</summary>
        public static bool Dark { get; set; }

        public enum Kind { Info, Success, Warning, Error }

        internal static UiPalette P => UiPalette.For(Dark);

        public static Color C(string hex) => Color.Parse(hex);

        // ---------------------------------------------------------------- fonts

        static string _family;
        static string _iconFamily;
        static bool _fontsChecked;

        static void CheckFonts()
        {
            if (_fontsChecked) return;
            _fontsChecked = true;
            try
            {
                var names = new HashSet<string>(Fonts.AvailableFontFamilies.Select(f => f.Name), StringComparer.OrdinalIgnoreCase);
                _family = new[] { "Segoe UI Variable Text", "Segoe UI" }.FirstOrDefault(names.Contains);
                _iconFamily = new[] { "Segoe Fluent Icons", "Segoe MDL2 Assets" }.FirstOrDefault(names.Contains);
            }
            catch { /* the system font then, and no glyphs */ }
        }

        /// <summary>The dialogs' font in WPF pixels (13 = body text), as Revit's dialogs give it</summary>
        public static Font Font(double px, bool semibold = false)
        {
            CheckFonts();
            float pt = (float)(px * 0.75);
            if (_family != null)
            {
                try
                {
                    var fam = new FontFamily(_family);
                    if (semibold)
                    {
                        var face = fam.Typefaces.FirstOrDefault(t => t.Name.Replace(" ", "").Equals("Semibold", StringComparison.OrdinalIgnoreCase))
                                   ?? fam.Typefaces.FirstOrDefault(t => t.Bold);
                        if (face != null) return new Font(face, pt);
                    }
                    return new Font(fam, pt, semibold ? FontStyle.Bold : FontStyle.None);
                }
                catch { /* below */ }
            }
            return semibold ? SystemFonts.Bold(pt) : SystemFonts.Default(pt);
        }

        /// <summary>The glyph font (Segoe Fluent Icons / MDL2); null where there is none (glyphs are left out)</summary>
        public static Font IconFont(double px)
        {
            CheckFonts();
            if (_iconFamily == null) return null;
            try { return new Font(_iconFamily, (float)(px * 0.75)); }
            catch { return null; }
        }

        // Segoe Fluent Icons / MDL2 glyphs (as in Revit's Theme)
        public const string GlyphInfo = "\uE946", GlyphWarning = "\uE7BA", GlyphError = "\uEA39", GlyphOk = "\uE930",
            GlyphCheck = "\uE73E", GlyphMap = "\uE707", GlyphPin = "\uE81D", GlyphUpload = "\uE898", GlyphCloud = "\uE753",
            GlyphPerson = "\uE77B", GlyphOpen = "\uE8A7", GlyphFolder = "\uE838", GlyphRing = "\uEA3A", GlyphGlobe = "\uE774",
            GlyphCube = "\uF158", GlyphChevronRight = "\uE76C", GlyphChevronDown = "\uE70D", GlyphKey = "\uE8D7", GlyphCompass = "\uE1D2",
            GlyphRunning = "\uE91F", GlyphTouch = "\uE7C9", GlyphDelete = "\uE74D";

        // ---------------------------------------------------------------- text

        public static Label Text(string text, double px = 13, bool semibold = false, Color? color = null, bool wrap = true) =>
            new Label
            {
                Text = text ?? "", Font = Font(px, semibold), TextColor = color ?? C(P.Text),
                Wrap = wrap ? WrapMode.Word : WrapMode.None, VerticalAlignment = VerticalAlignment.Top,
            };

        public static Label Hint(string text = "") => Text(text, 12, false, C(P.Muted));

        public static Label FieldLabel(string text) => Text(text, 13, true);

        /// <summary>A glyph as a label; an empty label where the glyph font is missing</summary>
        public static Label Glyph(string glyph, double px = 16, Color? color = null)
        {
            var f = IconFont(px);
            return new Label { Text = f == null ? "" : glyph, Font = f ?? Font(px), TextColor = color ?? C(P.Text), VerticalAlignment = VerticalAlignment.Top };
        }

        // ---------------------------------------------------------------- layout helpers

        /// <summary>A control with space around it (Eto has no margins)</summary>
        public static Control Pad(Control c, int left, int top, int right, int bottom) =>
            c == null ? null : new Panel { Content = c, Padding = new Padding(left, top, right, bottom) };

        /// <summary>Children stacked, stretched to the width</summary>
        public static StackLayout Stack(params Control[] children) => Stack(0, children);

        public static StackLayout Stack(int spacing, params Control[] children)
        {
            var s = new StackLayout { Orientation = Orientation.Vertical, HorizontalContentAlignment = HorizontalAlignment.Stretch, Spacing = spacing };
            foreach (var c in children) if (c != null) s.Items.Add(c);
            return s;
        }

        /// <summary>Children in a row, vertically centred; the last one takes the rest when <paramref name="fillLast"/></summary>
        public static StackLayout Row(int spacing, params Control[] children) => Row(spacing, false, children);

        public static StackLayout Row(int spacing, bool fillLast, params Control[] children)
        {
            var s = new StackLayout { Orientation = Orientation.Horizontal, VerticalContentAlignment = VerticalAlignment.Center, Spacing = spacing };
            var list = children.Where(c => c != null).ToList();
            for (int i = 0; i < list.Count; i++) s.Items.Add(new StackLayoutItem(list[i], fillLast && i == list.Count - 1));
            return s;
        }

        /// <summary>Columns of equal width (fields side by side)</summary>
        public static TableLayout Columns(params Control[] children)
        {
            var row = new TableRow();
            foreach (var c in children) row.Cells.Add(new TableCell(c, true));
            return new TableLayout(row) { Spacing = new Size(12, 0) };
        }

        /// <summary>A white (dark: raised) card with an optional heading, the children stacked; 12 px below it</summary>
        public static Control Card(string heading, params Control[] children)
        {
            var stack = Stack(children.Where(c => c != null).ToArray());
            if (!string.IsNullOrEmpty(heading)) stack.Items.Insert(0, Pad(Text(heading, 14, true), 0, 0, 0, 8));
            var box = new Box { Fill = C(P.Card), Stroke = C(P.Border), Radius = 8, Padding = new Padding(16, 14, 16, 14), Content = stack };
            return Pad(box, 0, 0, 0, 12);
        }

        /// <summary>Label above the control, hint below</summary>
        public static Control Field(string label, Control control, Control hint = null, int bottom = 12)
        {
            var s = Stack();
            if (label != null) s.Items.Add(Pad(FieldLabel(label), 0, 0, 0, 5));
            s.Items.Add(control);
            if (hint != null) s.Items.Add(Pad(hint, 0, 5, 0, 0));
            return Pad(s, 0, 0, 0, bottom);
        }

        /// <summary>
        /// A dialog's layout: icon and title on top, the body, a footer with the buttons (the last is the main one;
        /// Enter presses it, Escape the first one). Sets the dialog's content, title, width and colours.
        /// </summary>
        public static void Layout(Window dlg, string icon, string title, string subtitle, Control body, Control footerLeft, params FlatButton[] buttons)
        {
            dlg.Title = "geoBIM.app — " + title;
            dlg.BackgroundColor = C(P.Surface);
            dlg.Resizable = false;
            dlg.Padding = 0;

            var titles = Stack(Text(title, 20, true));
            if (!string.IsNullOrEmpty(subtitle)) titles.Items.Add(Pad(Text(subtitle, 13, false, C(P.Muted)), 0, 2, 0, 0));
            var img = Icon(icon);
            var head = new TableLayout(new TableRow(
                img == null ? null : new TableCell(Pad(new ImageView { Image = img, Size = new Size(32, 32) }, 0, 2, 14, 0)),
                new TableCell(titles, true)));
            var headPad = Pad(head, 24, 20, 24, 6);

            var foot = Footer(footerLeft, buttons);

            // the content has the width, the dialog sizes to it (a width on the dialog would fix its height too)
            var all = Stack(headPad, Pad(body, 24, 10, 24, 0), Pad(foot, 0, 10, 0, 0));
            all.Width = Width;
            all.BackgroundColor = C(P.Surface);
            dlg.Content = all;
            dlg.Shown += (o, e) => Fit(dlg);

            Keyboard = false;
            dlg.KeyDown += (o, e) => { if (e.Key == Keys.Tab && !Keyboard) { Keyboard = true; foreach (var b in buttons) b.Invalidate(); } };
            if (buttons.Length > 0)
            {
                var main = buttons[buttons.Length - 1];
                var cancel = buttons[0];
                dlg.KeyDown += (o, e) =>
                {
                    if (e.Handled) return;
                    if (e.Key == Keys.Enter && main.Enabled && !(dlg is null)) { e.Handled = true; main.PerformClick(); }
                    else if (e.Key == Keys.Escape) { e.Handled = true; cancel.PerformClick(); }
                };
            }
        }

        /// <summary>The footer bar: something on the left (links, a status), the buttons on the right</summary>
        public static Box Footer(Control left, params FlatButton[] buttons)
        {
            var row = new TableLayout(new TableRow(new TableCell(left, true), new TableCell(Row(8, buttons))));
            return new Box { Fill = C(P.Footer), TopLine = C(P.Border), Radius = 0, Padding = new Padding(24, 14, 24, 14), Content = row };
        }

        /// <summary>The dialogs' content width: Revit's windows are 560 wide with their frame</summary>
        public const int Width = 546;

        /// <summary>
        /// Sets the dialog's height to what its content needs. Eto's window sizes itself before wrapped text knows its
        /// width, which cuts off the footer; the theme's controls call this when they show, hide or change text.
        /// </summary>
        public static void Fit(Window dlg)
        {
            if (dlg?.Content == null || !dlg.Loaded) return;
            var pref = dlg.Content.GetPreferredSize(new SizeF(Width, float.PositiveInfinity));
            var size = new Size(Width, (int)Math.Ceiling(pref.Height));
            if (dlg.ClientSize != size) dlg.ClientSize = size;
        }

        /// <summary>Fits the dialog a control is in, once the change is laid out</summary>
        public static void Refit(Control c)
        {
            if (!(c?.ParentWindow is Window d) || !d.Loaded) return;
            Application.Instance.AsyncInvoke(() => Fit(d));
        }

        // ---------------------------------------------------------------- icons

        /// <summary>The header icon from the embedded PNGs (tools/make_icons.py), light or dark; null if missing</summary>
        public static Bitmap Icon(string name)
        {
            if (name == null) return null;
            var res = "GeoBimRhino.icons." + name + (Dark ? "_dark" : "") + "-64.png";
            try
            {
                using (var s = typeof(Theme).Assembly.GetManifestResourceStream(res))
                    return s == null ? null : new Bitmap(s);
            }
            catch { return null; }
        }

        // ---------------------------------------------------------------- controls

        /// <summary>A rounded box with fill and outline (or a line on top), its content inside the padding</summary>
        public class Box : Drawable
        {
            public Color Fill = Colors.Transparent;
            public Color? Stroke;
            public Color? TopLine;
            public float Radius = 6;
            public float StrokeWidth = 1;

            public Box()
            {
                Paint += (o, e) => Draw(e.Graphics);
            }

            protected virtual void Draw(Graphics g)
            {
                var a = Area(this, g);
                var r = new RectangleF(0, 0, a.Width, a.Height);
                g.AntiAlias = true;
                if (Radius <= 0)
                {
                    g.FillRectangle(Fill, r);
                    if (TopLine is Color t) g.FillRectangle(t, 0, 0, a.Width, 1);
                    return;
                }
                float h = StrokeWidth / 2f;
                var inner = new RectangleF(h, h, a.Width - StrokeWidth, a.Height - StrokeWidth);
                using (var path = GraphicsPath.GetRoundRect(inner, Radius))
                {
                    g.FillPath(Fill, path);
                    if (Stroke is Color s) g.DrawPath(new Pen(s, StrokeWidth), path);
                }
                if (TopLine is Color tl) g.FillRectangle(tl, 0, 0, a.Width, 1);
            }
        }

        public enum ButtonKind { Secondary, Primary, Link }

        /// <summary>A button drawn in the theme: secondary (outlined), primary (teal) or link (teal text, optional glyph)</summary>
        public class FlatButton : Drawable
        {
            string _text;
            readonly string _glyph;
            readonly ButtonKind _kind;
            bool _hover, _pressed, _focused;
            readonly Font _font;
            readonly Font _glyphFont;

            public event EventHandler<EventArgs> Click;

            public FlatButton(string text, ButtonKind kind, string glyph = null, int minWidth = 0)
            {
                _text = text;
                _kind = kind;
                _glyph = glyph;
                _font = Font(13, kind == ButtonKind.Primary);
                _glyphFont = glyph != null ? IconFont(13) : null;
                MinWidth = minWidth;
                CanFocus = true;
                Cursor = Cursors.Pointer;
                Resize();
                Paint += (o, e) => Draw(e.Graphics);
                MouseEnter += (o, e) => { _hover = true; Invalidate(); };
                MouseLeave += (o, e) => { _hover = false; _pressed = false; Invalidate(); };
                MouseDown += (o, e) => { if (Enabled && e.Buttons == MouseButtons.Primary) { _pressed = true; Invalidate(); e.Handled = true; } };
                MouseUp += (o, e) =>
                {
                    bool was = _pressed;
                    _pressed = false;
                    Invalidate();
                    if (was && Enabled && new RectangleF(0, 0, Width, Height).Contains(e.Location)) { e.Handled = true; PerformClick(); }
                };
                GotFocus += (o, e) => { _focused = true; Invalidate(); };
                LostFocus += (o, e) => { _focused = false; Invalidate(); };
                KeyDown += (o, e) => { if (e.Key == Keys.Space || e.Key == Keys.Enter) { e.Handled = true; PerformClick(); } };
                EnabledChanged += (o, e) => Invalidate();
            }

            public int MinWidth { get; }

            public string Label
            {
                get => _text;
                set { _text = value; Resize(); Invalidate(); }
            }

            public void PerformClick()
            {
                if (Enabled) Click?.Invoke(this, EventArgs.Empty);
            }

            void Resize()
            {
                var ts = _font.MeasureString(_text ?? "");
                float glyphW = _glyphFont != null ? _glyphFont.MeasureString(_glyph).Width + 6 : 0;
                int padX = _kind == ButtonKind.Link ? 2 : 16, padY = _kind == ButtonKind.Link ? 4 : 7;
                int w = (int)Math.Ceiling(ts.Width + glyphW) + 2 * padX;
                Size = new Size(Math.Max(w, MinWidth), (int)Math.Ceiling(ts.Height) + 2 * padY + 2);
            }

            void Draw(Graphics g)
            {
                var p = P;
                var a = Area(this, g);
                float Width = a.Width, Height = a.Height;
                g.AntiAlias = true;
                float alpha = Enabled ? 1f : 0.45f;
                Color fg;
                if (_kind == ButtonKind.Link)
                {
                    fg = C(_hover ? p.AccentHover : p.Accent);
                }
                else
                {
                    Color bg = _kind == ButtonKind.Primary
                        ? C(_pressed ? p.AccentPressed : _hover ? p.AccentHover : p.Accent)
                        : C(_pressed ? p.ButtonPressed : _hover ? p.ButtonHover : p.Button);
                    using (var path = GraphicsPath.GetRoundRect(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), 5))
                    {
                        g.FillPath(Fade(bg, alpha), path);
                        if (_kind == ButtonKind.Secondary) g.DrawPath(new Pen(Fade(C(p.InputBorder), alpha), 1), path);
                    }
                    fg = C(_kind == ButtonKind.Primary ? p.OnAccent : p.Text);
                }
                fg = Fade(fg, alpha);
                var ts = _font.MeasureString(_text ?? "");
                float glyphW = _glyphFont != null ? _glyphFont.MeasureString(_glyph).Width + 6 : 0;
                float x = _kind == ButtonKind.Link ? 2 : (Width - ts.Width - glyphW) / 2f;
                float y = (Height - ts.Height) / 2f;
                if (_glyphFont != null)
                {
                    var gs = _glyphFont.MeasureString(_glyph);
                    g.DrawText(_glyphFont, fg, x, (Height - gs.Height) / 2f + 1, _glyph);
                    x += glyphW;
                }
                g.DrawText(_font, fg, x, y, _text ?? "");
                if (_focused && HasFocus && Keyboard)
                    using (var ring = GraphicsPath.GetRoundRect(new RectangleF(1, 1, Width - 2, Height - 2), 5))
                        g.DrawPath(new Pen(C(p.Accent), 2), ring);
            }
        }

        static Color Fade(Color c, float a) => new Color(c, c.A * a);

        /// <summary>The keyboard moved the focus (Tab) since the dialog opened: focus rings show only then, as in WPF</summary>
        internal static bool Keyboard;

        /// <summary>
        /// The area to draw in: the control's size, or less where the native control is smaller (WPF at 175 % scaling
        /// lays out a fraction of a pixel less than Eto reports; whole repaints only, as the theme always does), in
        /// whole pixels with half a pixel to spare
        /// </summary>
        internal static SizeF Area(Control c, Graphics g)
        {
            var cb = g.ClipBounds;
            float w = c.Width, h = c.Height;
            if (cb.X <= 0.01f && cb.Y <= 0.01f && cb.Width > 0 && cb.Height > 0)
            {
                if (cb.Right < w) w = cb.Right;
                if (cb.Bottom < h) h = cb.Bottom;
            }
            // nested controls lose fractions of a pixel to their parents' rounding: keep outlines clear of the edge
            return new SizeF((float)Math.Floor(w - 0.5f), (float)Math.Floor(h - 0.5f));
        }

        public static FlatButton Primary(string text) => new FlatButton(text, ButtonKind.Primary, null, 96);
        public static FlatButton Secondary(string text) => new FlatButton(text, ButtonKind.Secondary, null, 88);
        public static FlatButton Link(string text, string glyph = null) => new FlatButton(text, ButtonKind.Link, glyph);

        /// <summary>A text field in the theme's rounded frame; the accent line shows the focus</summary>
        public class Input : Box
        {
            public TextControl Field { get; }
            bool _focus, _hover;

            public Input(bool password = false)
            {
                var p = P;
                Field = password ? (TextControl)new PasswordBox() : new TextBox { ShowBorder = false };
                Field.BackgroundColor = C(p.Input);
                Field.TextColor = C(p.Text);
                Field.Font = Font(13);
                if (password) NativeNoBorder(Field);
                Fill = C(p.Input);
                Stroke = C(p.InputBorder);
                Radius = 5;
                Padding = new Padding(9, 7, 9, 7);
                Content = Field;
                Field.GotFocus += (o, e) => { _focus = true; Restyle(); };
                Field.LostFocus += (o, e) => { _focus = false; Restyle(); };
                MouseEnter += (o, e) => { _hover = true; Restyle(); };
                MouseLeave += (o, e) => { _hover = false; Restyle(); };
            }

            public string Text
            {
                get => Field.Text ?? "";
                set => Field.Text = value ?? "";
            }

            void Restyle()
            {
                var p = P;
                Stroke = C(_focus ? p.Accent : _hover ? p.Muted : p.InputBorder);
                Invalidate();
            }

            protected override void Draw(Graphics g)
            {
                base.Draw(g);
                var a = Area(this, g);
                if (_focus) g.FillRectangle(C(P.Accent), 3, a.Height - 2, a.Width - 6, 2);
            }
        }

        /// <summary>Takes away a native control's own frame (WPF Border, macOS bezel), where Eto has no setting for it</summary>
        static void NativeNoBorder(Control c)
        {
            try
            {
                var native = c.ControlObject;
                if (native == null) return;
                var t = native.GetType();
                var bt = t.GetProperty("BorderThickness");
                if (bt != null) { bt.SetValue(native, Activator.CreateInstance(bt.PropertyType, 0.0)); return; }
                t.GetProperty("Bordered")?.SetValue(native, false);
                t.GetProperty("Bezeled")?.SetValue(native, false);
                t.GetProperty("FocusRingType")?.SetValue(native, Enum.ToObject(t.GetProperty("FocusRingType").PropertyType, 1));
            }
            catch { /* the native frame stays */ }
        }

        /// <summary>A choice shown as a card: icon, title, description, radio dot; one of a <see cref="ChoiceGroup"/></summary>
        public class Choice : Box
        {
            readonly Label _title, _desc;
            readonly Drawable _dot;
            bool _hover;
            internal ChoiceGroup Group;

            public bool Checked { get; private set; }
            public event EventHandler<EventArgs> CheckedChanged;

            public Choice(string glyph, string title, string description)
            {
                var p = P;
                Radius = 7;
                Padding = new Padding(13, 11, 13, 11);
                Cursor = Cursors.Pointer;
                _title = Text(title, 13, true);
                _desc = Text(description, 12, false, C(p.Muted));
                _desc.Visible = !string.IsNullOrEmpty(description);
                _dot = new Drawable { Size = new Size(20, 20) };
                _dot.Paint += (o, e) => DrawDot(e.Graphics);
                var texts = Stack(_title, Pad(_desc, 0, 2, 0, 0));
                var g = glyph == null ? null : Glyph(glyph, 20, C(p.Accent));
                Content = new TableLayout(new TableRow(
                    g == null ? null : new TableCell(Pad(g, 0, 1, 12, 0)),
                    new TableCell(texts, true),
                    new TableCell(Pad(_dot, 10, 0, 0, 0))));
                Restyle();
                foreach (var c in new Control[] { this, _title, _desc, _dot, g }.Where(x => x != null))
                    c.MouseUp += (o, e) => { if (Enabled && e.Buttons == MouseButtons.Primary) { Select(); e.Handled = true; } };
                MouseEnter += (o, e) => { _hover = true; Restyle(); };
                MouseLeave += (o, e) => { _hover = false; Restyle(); };
                EnabledChanged += (o, e) => Restyle();
            }

            public void Select()
            {
                if (Group != null) Group.Select(this);
                else Set(true);
            }

            internal void Set(bool on)
            {
                if (Checked == on) return;
                Checked = on;
                Restyle();
                CheckedChanged?.Invoke(this, EventArgs.Empty);
            }

            public void SetText(string title, string description = null)
            {
                if (title != null) _title.Text = title;
                if (description != null) { _desc.Text = description; _desc.Visible = description.Length > 0; }
            }

            void Restyle()
            {
                var p = P;
                float a = Enabled ? 1f : 0.45f;
                Fill = Fade(C(Checked ? p.AccentSoft : p.Card), a);
                Stroke = Fade(C(Checked ? p.Accent : _hover ? p.Muted : p.Border), a);
                Invalidate();
                _dot.Invalidate();
            }

            void DrawDot(Graphics g)
            {
                var p = P;
                g.AntiAlias = true;
                var r = new RectangleF(1, 1, 18, 18);
                if (Checked)
                {
                    g.FillEllipse(C(p.Accent), r);
                    g.FillEllipse(C(p.OnAccent), new RectangleF(6, 6, 8, 8));
                }
                else g.DrawEllipse(new Pen(C(p.InputBorder), 1.5f), new RectangleF(1.75f, 1.75f, 16.5f, 16.5f));
            }
        }

        /// <summary>Choices of which one is checked</summary>
        public class ChoiceGroup
        {
            public readonly List<Choice> Items = new List<Choice>();
            public event EventHandler<EventArgs> Changed;

            public ChoiceGroup(params Choice[] items)
            {
                foreach (var c in items) { c.Group = this; Items.Add(c); }
            }

            public int Index => Items.FindIndex(c => c.Checked);

            public void Select(Choice c)
            {
                if (c.Checked) return;
                foreach (var x in Items) if (x != c) x.Set(false);
                c.Set(true);
                Changed?.Invoke(this, EventArgs.Empty);
            }

            public void Select(int index) => Select(Items[index]);

            /// <summary>The choice cards side by side (equal width) or stacked</summary>
            public Control View(bool sideBySide)
            {
                if (sideBySide)
                {
                    var row = new TableRow();
                    foreach (var c in Items) row.Cells.Add(new TableCell(c, true));
                    return new TableLayout(row) { Spacing = new Size(10, 0) };
                }
                return Stack(8, Items.ToArray());
            }
        }

        /// <summary>Small pill-shaped options in a row; one is checked</summary>
        public class Segments : StackLayout
        {
            readonly List<Pill> _pills = new List<Pill>();
            public event EventHandler<EventArgs> Changed;

            public Segments(params string[] labels)
            {
                Orientation = Orientation.Horizontal;
                Spacing = 6;
                foreach (var l in labels)
                {
                    var p = new Pill(this, l);
                    _pills.Add(p);
                    Items.Add(p);
                }
            }

            public int Index
            {
                get => _pills.FindIndex(x => x.On);
                set
                {
                    for (int i = 0; i < _pills.Count; i++) { _pills[i].On = i == value; _pills[i].Invalidate(); }
                }
            }

            public void SetToolTip(int i, string tip) => _pills[i].ToolTip = tip;

            void Click(Pill p)
            {
                int i = _pills.IndexOf(p);
                if (i == Index) return;
                Index = i;
                Changed?.Invoke(this, EventArgs.Empty);
            }

            sealed class Pill : Drawable
            {
                readonly Segments _owner;
                readonly string _text;
                public bool On;
                bool _hover;

                public Pill(Segments owner, string text)
                {
                    _owner = owner;
                    _text = text;
                    CanFocus = true;
                    Cursor = Cursors.Pointer;
                    var ts = Font(13, true).MeasureString(text);
                    Size = new Size((int)Math.Ceiling(ts.Width) + 30, (int)Math.Ceiling(ts.Height) + 12);
                    Paint += (o, e) => Draw(e.Graphics);
                    MouseEnter += (o, e) => { _hover = true; Invalidate(); };
                    MouseLeave += (o, e) => { _hover = false; Invalidate(); };
                    MouseUp += (o, e) => { e.Handled = true; _owner.Click(this); };
                    KeyDown += (o, e) => { if (e.Key == Keys.Space || e.Key == Keys.Enter) { e.Handled = true; _owner.Click(this); } };
                }

                void Draw(Graphics g)
                {
                    var p = P;
                    var a = Area(this, g);
                    float Width = a.Width, Height = a.Height;
                    g.AntiAlias = true;
                    using (var path = GraphicsPath.GetRoundRect(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), (Height - 1) / 2f - 0.5f))
                    {
                        g.FillPath(C(On ? p.Accent : p.Input), path);
                        g.DrawPath(new Pen(C(On ? p.Accent : _hover ? p.Muted : p.InputBorder), 1), path);
                    }
                    var f = Font(13, On);
                    var ts = f.MeasureString(_text);
                    g.DrawText(f, C(On ? p.OnAccent : p.Text), (Width - ts.Width) / 2f, (Height - ts.Height) / 2f, _text);
                }
            }
        }

        /// <summary>A link-like "› text" that shows or hides its content</summary>
        public class Disclosure : StackLayout
        {
            readonly Label _arrow;
            readonly Control _content;
            bool _open;

            public Disclosure(string text, Control content, bool open = false)
            {
                Orientation = Orientation.Vertical;
                HorizontalContentAlignment = HorizontalAlignment.Stretch;
                _content = content;
                _arrow = Glyph(GlyphChevronRight, 10, C(P.Accent));
                var label = Text(text, 13, false, C(P.Accent), wrap: false);
                var head = Row(0, Pad(_arrow, 0, 2, 8, 0), label);
                head.Cursor = Cursors.Pointer;
                foreach (var c in new Control[] { head, _arrow, label })
                    c.MouseUp += (o, e) => { e.Handled = true; Open = !Open; };
                Items.Add(new StackLayoutItem(Pad(head, 0, 3, 0, 3), HorizontalAlignment.Left));
                Items.Add(Pad(content, 18, 8, 0, 0));
                Open = open;
            }

            public bool Open
            {
                get => _open;
                set
                {
                    _open = value;
                    _content.Parent.Visible = value;
                    if (IconFont(10) != null) _arrow.Text = value ? GlyphChevronDown : GlyphChevronRight;
                    Refit(this);
                }
            }
        }

        /// <summary>A coloured note with an icon: info, success, warning, error; hidden while its text is empty</summary>
        public class Callout : Box
        {
            readonly Label _glyph = Glyph(GlyphInfo, 16);
            readonly Label _text = Text("");
            Kind _kind;

            public Callout(Kind kind = Kind.Info, string text = null)
            {
                Radius = 6;
                Padding = new Padding(12, 9, 12, 9);
                Content = new TableLayout(new TableRow(new TableCell(Pad(_glyph, 0, 1, 10, 0)), new TableCell(_text, true)));
                Set(kind, text);
            }

            public Kind Kind { get => _kind; set => Set(value, _text.Text); }

            public string Message { get => _text.Text; set => Set(_kind, value); }

            public void Set(Kind kind, string text)
            {
                _kind = kind;
                var p = P;
                string bg, fg, glyph;
                switch (kind)
                {
                    case Kind.Success: bg = p.OkBg; fg = p.OkFg; glyph = GlyphOk; break;
                    case Kind.Warning: bg = p.WarnBg; fg = p.WarnFg; glyph = GlyphWarning; break;
                    case Kind.Error: bg = p.ErrBg; fg = p.ErrFg; glyph = GlyphError; break;
                    default: bg = p.InfoBg; fg = p.InfoFg; glyph = GlyphInfo; break;
                }
                Fill = C(bg);
                _glyph.TextColor = C(fg);
                if (IconFont(16) != null) _glyph.Text = glyph;
                _text.TextColor = C(Dark ? p.Text : fg);
                _text.Text = text ?? "";
                Visible = !string.IsNullOrEmpty(text);
                if (Parent is Spacer sp) sp.Visible = Visible;
                Invalidate();
                Refit(this);
            }
        }

        /// <summary>Space below a callout or another control; hidden with it</summary>
        public sealed class Spacer : Panel { }

        /// <summary>A control with 12 px below it (as in a stack of cards); a callout hides the space with itself</summary>
        public static Control Spaced(Control c)
        {
            var s = new Spacer { Content = c, Padding = new Padding(0, 0, 0, 12), Visible = c.Visible };
            return s;
        }

        /// <summary>A small status line: coloured dot and text (signed in, connected, …)</summary>
        public class Status : StackLayout
        {
            readonly Drawable _dot = new Drawable { Size = new Size(8, 8) };
            readonly Label _text = Text("");
            Color _color;

            public Status()
            {
                Orientation = Orientation.Horizontal;
                VerticalContentAlignment = VerticalAlignment.Center;
                Spacing = 8;
                _dot.Paint += (o, e) => { e.Graphics.AntiAlias = true; e.Graphics.FillEllipse(_color, 0, 0, 8, 8); };
                Items.Add(_dot);
                Items.Add(new StackLayoutItem(_text, true));
                Visible = false;
            }

            public void Set(Kind kind, string text)
            {
                var p = P;
                _color = C(kind == Kind.Success ? p.DotOk : kind == Kind.Warning ? p.DotWarn : kind == Kind.Error ? p.DotErr : p.Muted);
                _text.Text = text ?? "";
                Visible = !string.IsNullOrEmpty(text);
                _dot.Invalidate();
                Refit(this);
            }
        }

        /// <summary>Steps of a job with their state: waiting, running, done, failed; a detail line under each</summary>
        public class Steps : StackLayout
        {
            public enum State { Waiting, Running, Done, Failed }

            readonly List<(Label Glyph, Label Title, Label Detail)> _rows = new List<(Label, Label, Label)>();

            public Steps(params string[] titles)
            {
                Orientation = Orientation.Vertical;
                HorizontalContentAlignment = HorizontalAlignment.Stretch;
                Spacing = 10;
                foreach (var t in titles)
                {
                    var glyph = Glyph(GlyphRing, 16, C(P.Muted));
                    var title = Text(t, 13, false, C(P.Muted));
                    var detail = Text("", 12, false, C(P.Muted));
                    detail.Visible = false;
                    var row = new TableLayout(new TableRow(
                        new TableCell(new Panel { Content = glyph, Width = 28, Padding = new Padding(0, 1, 0, 0) }),
                        new TableCell(Stack(title, Pad(detail, 0, 2, 0, 0)), true)));
                    Items.Add(row);
                    _rows.Add((glyph, title, detail));
                }
            }

            public void Set(int index, State state, string detail = null)
            {
                var (glyph, title, det) = _rows[index];
                var p = P;
                bool glyphs = IconFont(16) != null;
                switch (state)
                {
                    case State.Waiting: if (glyphs) glyph.Text = GlyphRing; glyph.TextColor = C(p.Muted); title.TextColor = C(p.Muted); title.Font = Font(13); break;
                    case State.Running: if (glyphs) glyph.Text = GlyphRunning; glyph.TextColor = C(p.Accent); title.TextColor = C(p.Text); title.Font = Font(13, true); break;
                    case State.Done: if (glyphs) glyph.Text = GlyphOk; glyph.TextColor = C(p.Accent); title.TextColor = C(p.Text); title.Font = Font(13); break;
                    case State.Failed: if (glyphs) glyph.Text = GlyphError; glyph.TextColor = C(p.DotErr); title.TextColor = C(p.Text); title.Font = Font(13, true); break;
                }
                if (detail != null) det.Text = detail;
                det.Visible = !string.IsNullOrEmpty(det.Text);
                Refit(this);
            }

            /// <summary>The detail line of a step (progress text) without changing its state</summary>
            public void Detail(int index, string detail)
            {
                var det = _rows[index].Detail;
                det.Text = detail ?? "";
                det.Visible = det.Text.Length > 0;
                Refit(this);
            }
        }

        /// <summary>A thin progress bar: a fraction (0…1), or running back and forth while the end is unknown</summary>
        public class Progress : Drawable
        {
            double _value;
            bool _busy;
            float _run;
            UITimer _timer;

            public Progress()
            {
                Height = 6;
                Paint += (o, e) => Draw(e.Graphics);
                UnLoad += (o, e) => _timer?.Stop();
            }

            public double Value
            {
                get => _value;
                set { _value = Math.Max(0, Math.Min(1, value)); Busy = false; Invalidate(); }
            }

            public bool Busy
            {
                get => _busy;
                set
                {
                    if (_busy == value) return;
                    _busy = value;
                    if (value)
                    {
                        _timer = _timer ?? new UITimer { Interval = 0.03 };
                        _timer.Elapsed += Tick;
                        _timer.Start();
                    }
                    else if (_timer != null) { _timer.Stop(); _timer.Elapsed -= Tick; }
                    Invalidate();
                }
            }

            void Tick(object sender, EventArgs e)
            {
                _run += Width / 53f;
                if (_run > Width + 120) _run = 0;
                Invalidate();
            }

            void Draw(Graphics g)
            {
                var p = P;
                var a = Area(this, g);
                float Width = a.Width, Height = a.Height;
                g.AntiAlias = true;
                using (var track = GraphicsPath.GetRoundRect(new RectangleF(0, 0, Width, Height), 3)) g.FillPath(C(p.Border), track);
                float x, w;
                if (_busy) { x = _run - 120; w = 120; }
                else { x = 0; w = (float)(Width * _value); }
                if (w <= 0) return;
                g.SetClip(new RectangleF(0, 0, Width, Height));
                using (var bar = GraphicsPath.GetRoundRect(new RectangleF(x, 0, w, Height), 3)) g.FillPath(C(p.Accent), bar);
                g.ResetClip();
            }
        }
    }
}
