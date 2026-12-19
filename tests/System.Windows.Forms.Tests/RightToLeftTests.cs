// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing.Text;
using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms.Tests;

/// <summary>Right-to-left support: RightToLeft (reading order, alignment, scroll bar side) and RightToLeftLayout (mirroring).</summary>
public partial class RightToLeftTests : HeadlessTest
{
    private const int WS_EX_LAYOUTRTL = 0x00400000;

    /// <summary>A borderless 300x200 form (client = bounds) at (100, 100).</summary>
    private static Form CreateForm(bool layout = true, RightToLeft rightToLeft = RightToLeft.Yes, int width = 300)
        => new()
        {
            FormBorderStyle = FormBorderStyle.None,
            StartPosition = FormStartPosition.Manual,
            Bounds = new Rectangle(100, 100, width, 200),
            BackColor = Color.White,
            RightToLeft = rightToLeft,
            RightToLeftLayout = layout,
        };

    /// <summary>A control mirrored through its CreateParams (WS_EX_LAYOUTRTL), like the upstream test control.</summary>
    private sealed class MirroredControl : Control
    {
        public List<Point> MouseDowns { get; } = [];

        public Action<Graphics>? Painting { get; set; }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= WS_EX_LAYOUTRTL;
                return cp;
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            MouseDowns.Add(e.Location);
            base.OnMouseDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Painting?.Invoke(e.Graphics);
            base.OnPaint(e);
        }
    }

    private sealed class RecordingControl : Control
    {
        public List<Point> MouseDowns { get; } = [];

        protected override void OnMouseDown(MouseEventArgs e)
        {
            MouseDowns.Add(e.Location);
            base.OnMouseDown(e);
        }
    }

    private static bool IsColor(Color actual, Color expected) =>
        Math.Abs(actual.R - expected.R) < 8 && Math.Abs(actual.G - expected.G) < 8 && Math.Abs(actual.B - expected.B) < 8;

    /// <summary>The columns of <paramref name="area"/> that have dark (text) pixels.</summary>
    private static (int Left, int Right) InkColumns(Bitmap bitmap, Rectangle area)
    {
        int left = int.MaxValue;
        int right = int.MinValue;
        for (int x = area.Left; x < area.Right; x++)
        {
            for (int y = area.Top; y < area.Bottom; y++)
            {
                if (bitmap.GetPixel(x, y).GetBrightness() < 0.5f)
                {
                    left = Math.Min(left, x);
                    right = Math.Max(right, x);
                    break;
                }
            }
        }

        return (left, right);
    }

    // ---------------------------------------------------------------------------------------------------------
    // IsMirrored and the extended styles
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void IsMirrored_FollowsRightToLeftLayout()
    {
        using Form form = CreateForm(layout: false);
        Button button = new();
        form.Controls.Add(button);
        Assert.False(form.IsMirrored);

        form.RightToLeftLayout = true;
        Assert.True(form.IsMirrored);

        // Mirroring is not inherited (WS_EX_NOINHERITLAYOUT).
        Assert.False(button.IsMirrored);

        form.Show();
        Assert.True(form.IsMirrored);
        Assert.False(button.IsMirrored);

        form.RightToLeft = RightToLeft.No;
        Assert.False(form.IsMirrored);
        form.RightToLeft = RightToLeft.Yes;
        Assert.True(form.IsMirrored);
    }

    [Fact]
    public void IsMirrored_RightToLeftLayoutControls()
    {
        using Form form = CreateForm(layout: false);
        Control[] controls =
        [
            new TabControl { RightToLeftLayout = true },
            new TreeView { RightToLeftLayout = true },
            new ListView { RightToLeftLayout = true },
            new MonthCalendar { RightToLeftLayout = true },
            new DateTimePicker { RightToLeftLayout = true },
            new ProgressBar { RightToLeftLayout = true },
            new TrackBar { RightToLeftLayout = true },
        ];

        form.Controls.AddRange(controls);
        form.Show();
        foreach (Control control in controls)
        {
            Assert.True(control.IsMirrored, control.GetType().Name);
        }

        // RightToLeftLayout needs RightToLeft.Yes.
        form.RightToLeft = RightToLeft.No;
        foreach (Control control in controls)
        {
            Assert.False(control.IsMirrored, control.GetType().Name);
        }
    }

    [Fact]
    public void IsMirrored_CreateParams()
    {
        using MirroredControl control = new();
        Assert.True(control.IsMirrored);
        Assert.NotEqual(IntPtr.Zero, control.Handle);
        Assert.True(control.IsMirrored);
    }

    [Fact]
    public void IsMirrored_MdiClientOfAMirroredForm()
    {
        using Form form = new()
        {
            IsMdiContainer = true,
            StartPosition = FormStartPosition.Manual,
            Bounds = new Rectangle(100, 100, 500, 400),
            RightToLeft = RightToLeft.Yes,
            RightToLeftLayout = true,
        };

        Form child = new() { MdiParent = form, StartPosition = FormStartPosition.Manual, Location = new Point(10, 10), Size = new Size(200, 150) };
        form.Show();
        child.Show();
        DoEvents();
        MdiClient client = form.Controls.OfType<MdiClient>().Single();
        Assert.True(client.IsMirrored);

        // The MDI child is placed from the right edge of the MDI client.
        Rectangle childScreen = child.RectangleToScreen(new Rectangle(Point.Empty, child.ClientSize));
        Rectangle clientScreen = client.RectangleToScreen(client.ClientRectangle);
        Assert.True(childScreen.Right > clientScreen.Right - 30, $"{childScreen} in {clientScreen}");
    }

    [Fact]
    public void LeftScrollBar_RightToLeftYesWithoutMirroring()
    {
        using Form form = CreateForm(layout: false);
        ListBox list = new() { Bounds = new Rectangle(10, 10, 120, 60), IntegralHeight = false };
        for (int i = 0; i < 20; i++)
        {
            list.Items.Add("Item " + i);
        }

        TextBox text = new() { Bounds = new Rectangle(140, 10, 120, 60), Multiline = true, ScrollBars = ScrollBars.Vertical };
        form.Controls.AddRange([list, text]);
        form.Show();
        DoEvents();

        int bar = SystemInformation.VerticalScrollBarWidth;
        Assert.True(list.NTLeftScrollBar);
        Assert.True(list.NTNonClientPadding.Left >= bar);
        Assert.True(text.NTNonClientPadding.Left >= bar);

        // The client area is right of the bar.
        Point client = list.PointToScreen(Point.Empty);
        Point window = form.PointToScreen(list.Location);
        Assert.True(client.X - window.X >= bar);

        // Mirrored (RightToLeftLayout) controls do not use WS_EX_LEFTSCROLLBAR: the mirror puts the bar on the left.
        TreeView tree = new() { RightToLeftLayout = true };
        form.Controls.Add(tree);
        Assert.False(tree.NTLeftScrollBar);
        Assert.True(tree.IsMirrored);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Mirrored coordinates
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void MirroredForm_ChildPaintsFromTheRight()
    {
        using Form form = CreateForm();
        Panel child = new() { Bounds = new Rectangle(10, 10, 50, 30), BackColor = Color.Red };
        form.Controls.Add(child);
        form.Show();
        Bitmap surface = Snapshot(form, "rtl-mirrored-child");

        // Location.X is measured from the right edge of the client area: x in [300 - 10 - 50, 300 - 10).
        Assert.True(IsColor(surface.GetPixel(240, 20), Color.Red));
        Assert.True(IsColor(surface.GetPixel(289, 39), Color.Red));
        Assert.True(IsColor(surface.GetPixel(239, 20), Color.White));
        Assert.True(IsColor(surface.GetPixel(290, 20), Color.White));
        Assert.True(IsColor(surface.GetPixel(20, 20), Color.White));
    }

    [Theory]
    [InlineData(2f)]
    [InlineData(1.5f)]
    public void MirroredForm_HiDpi(float scale)
    {
        Platform.WindowScale = scale;
        using Form form = CreateForm();
        Panel child = new() { Bounds = new Rectangle(10, 10, 50, 30), BackColor = Color.Red };
        MirroredControl mirrored = new() { Bounds = new Rectangle(100, 60, 100, 40), BackColor = Color.White };
        mirrored.Painting = g => g.FillRectangle(Brushes.Blue, 0, 0, 10, 40);
        form.Controls.AddRange([child, mirrored]);
        form.Show();
        Bitmap surface = Snapshot(form, $"rtl-mirrored-hidpi-{scale}");
        int S(float logical) => (int)(logical * scale);
        Assert.True(IsColor(surface.GetPixel(S(241), S(20)), Color.Red));
        Assert.True(IsColor(surface.GetPixel(S(288), S(38)), Color.Red));
        Assert.True(IsColor(surface.GetPixel(S(238), S(20)), Color.White));
        Assert.True(IsColor(surface.GetPixel(S(291), S(20)), Color.White));

        // The mirrored control (physical x in [300 - 100 - 100, 300 - 100)) paints its logical left on its right.
        Assert.True(IsColor(surface.GetPixel(S(198), S(80)), Color.Blue));
        Assert.True(IsColor(surface.GetPixel(S(191), S(80)), Color.Blue));
        Assert.True(IsColor(surface.GetPixel(S(188), S(80)), Color.White));
    }

    [Fact]
    public void MirroredForm_PointToScreenAndBack()
    {
        using Form form = CreateForm();
        Panel child = new() { Bounds = new Rectangle(10, 10, 50, 30) };
        form.Controls.Add(child);
        form.Show();

        // The client (0, 0) of a mirrored window is its top-right pixel.
        Assert.Equal(new Point(100 + 299, 100), form.PointToScreen(Point.Empty));
        Assert.Equal(new Point(100 + 289, 105), form.PointToScreen(new Point(10, 5)));
        Assert.Equal(new Point(10, 5), form.PointToClient(new Point(100 + 289, 105)));

        // The child is not mirrored: its (0, 0) is its top-left pixel, at 300 - 10 - 50.
        Assert.Equal(new Point(100 + 240, 110), child.PointToScreen(Point.Empty));
        Assert.Equal(new Point(3, 4), child.PointToClient(new Point(100 + 243, 114)));

        // Rectangles keep a positive width: the left and right edges swap.
        Assert.Equal(new Rectangle(100 + 290, 100, 10, 10), form.RectangleToScreen(new Rectangle(0, 0, 10, 10)));
        Assert.Equal(new Rectangle(0, 0, 10, 10), form.RectangleToClient(new Rectangle(100 + 290, 100, 10, 10)));
        Assert.Equal(new Rectangle(100 + 240, 110, 50, 30), child.RectangleToScreen(child.ClientRectangle));
        Assert.Equal(child.Bounds, form.RectangleToClient(child.RectangleToScreen(child.ClientRectangle)));
    }

    [Fact]
    public void MirroredForm_MouseEventsUseLogicalCoordinates()
    {
        using Form form = CreateForm();
        RecordingControl child = new() { Bounds = new Rectangle(10, 10, 50, 30) };
        form.Controls.Add(child);
        List<Point> formDowns = [];
        form.MouseDown += (_, e) => formDowns.Add(e.Location);
        form.Show();
        DoEvents();
        HeadlessWindow window = WindowOf(form);

        // A click at the physical (245, 15) hits the child at its client (5, 5).
        window.Click(245, 15);
        Assert.Equal([new Point(5, 5)], child.MouseDowns);

        // The physical (20, 100) is the form's client (279, 100).
        window.Click(20, 100);
        Assert.Equal([new Point(279, 100)], formDowns);

        // The physical (15, 15) is the logical (284, 15): no child there.
        window.Click(15, 15);
        Assert.Single(child.MouseDowns);
        Assert.Equal(2, formDowns.Count);
    }

    [Fact]
    public void MirroredControl_MouseAndPainting()
    {
        using Form form = CreateForm(layout: false, rightToLeft: RightToLeft.No);
        MirroredControl control = new() { Bounds = new Rectangle(20, 20, 100, 40), BackColor = Color.White };
        control.Painting = g => g.FillRectangle(Brushes.Blue, 0, 0, 10, 40);
        form.Controls.Add(control);
        form.Show();
        Bitmap surface = Snapshot(form, "rtl-mirrored-control");

        // Painted at the logical left = the physical right of the control.
        Assert.True(IsColor(surface.GetPixel(20 + 99, 30), Color.Blue));
        Assert.True(IsColor(surface.GetPixel(20 + 90, 30), Color.Blue));
        Assert.True(IsColor(surface.GetPixel(20 + 89, 30), Color.White));
        Assert.True(IsColor(surface.GetPixel(20, 30), Color.White));

        WindowOf(form).Click(20 + 97, 25);
        Assert.Equal([new Point(2, 5)], control.MouseDowns);
    }

    [Fact]
    public void MirroredControl_StrokesArePixelExact()
    {
        using Form form = CreateForm(layout: false, rightToLeft: RightToLeft.No);
        MirroredControl control = new() { Bounds = new Rectangle(20, 20, 100, 40), BackColor = Color.White };

        // A one-pixel border and a line at the logical x = 0 (the physical right edge).
        control.Painting = g =>
        {
            g.DrawRectangle(Pens.Black, 0, 0, 99, 39);
            g.DrawLine(Pens.Red, 3, 5, 3, 30);
        };

        form.Controls.Add(control);
        form.Show();
        Bitmap surface = Snapshot(form, "rtl-mirrored-strokes");
        Assert.True(IsColor(surface.GetPixel(20, 30), Color.Black));
        Assert.True(IsColor(surface.GetPixel(20 + 99, 30), Color.Black));
        Assert.True(IsColor(surface.GetPixel(20 + 96, 10 + 20), Color.Red));
        Assert.True(IsColor(surface.GetPixel(20 + 95, 30), Color.White));
        Assert.True(IsColor(surface.GetPixel(20 + 97, 30), Color.White));
    }

    [Fact]
    public void MirroredControl_TextIsNotReversed()
    {
        using Font font = new("DejaVu Sans", 14);
        const string Text = "Fb7";

        // The reference: the text drawn left to right.
        using Bitmap reference = new(100, 40);
        using (Graphics g = Graphics.FromImage(reference))
        {
            g.Clear(Color.White);
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            TextRenderer.DrawText(g, Text, font, new Point(0, 0), Color.Black, TextFormatFlags.NoPadding);
        }

        (int refLeft, int refRight) = InkColumns(reference, new Rectangle(0, 0, 100, 40));

        using Form form = CreateForm(layout: false, rightToLeft: RightToLeft.No);
        MirroredControl control = new() { Bounds = new Rectangle(20, 20, 200, 40), BackColor = Color.White };
        control.Painting = g => TextRenderer.DrawText(g, Text, font, new Point(0, 0), Color.Black, TextFormatFlags.NoPadding);
        form.Controls.Add(control);
        form.Show();
        Bitmap surface = Snapshot(form, "rtl-mirrored-text");
        (int left, int right) = InkColumns(surface, new Rectangle(20, 20, 200, 40));

        // The text starts at the logical left = the physical right, and extends to the left.
        Assert.True(right > 20 + 180, $"ink ends at {right}");
        // Within a pixel: the ink of the mirrored text can land on a different subpixel phase (macOS has no DejaVu Sans,
        // and the fallback font antialiases one column wider or narrower).
        Assert.InRange(right - left, refRight - refLeft - 1, refRight - refLeft + 1);

        // Same glyphs in the same order (not mirrored): compare the columns with the reference and its mirror.
        int same = 0;
        int mirrored = 0;
        for (int dx = 0; dx <= refRight - refLeft; dx++)
        {
            for (int y = 0; y < 40; y++)
            {
                bool ink = surface.GetPixel(left + dx, 20 + y).GetBrightness() < 0.5f;
                same += ink == reference.GetPixel(refLeft + dx, y).GetBrightness() < 0.5f ? 1 : 0;
                mirrored += ink == reference.GetPixel(refRight - dx, y).GetBrightness() < 0.5f ? 1 : 0;
            }
        }

        Assert.True(same > mirrored + 20, $"same {same}, mirrored {mirrored}");
    }

    [Fact]
    public void MirroredForm_Chrome_CaptionButtonsOnTheLeft()
    {
        using Form form = new()
        {
            StartPosition = FormStartPosition.Manual,
            Bounds = new Rectangle(100, 100, 400, 300),
            Text = "Title",
            RightToLeft = RightToLeft.Yes,
            RightToLeftLayout = true,
        };

        bool closed = false;
        form.FormClosed += (_, _) => closed = true;
        form.Show();
        DoEvents();
        HeadlessWindow window = WindowOf(form);

        // Resize edges keep their physical meaning.
        Assert.Equal(PlatformHitTest.Left, window.Sink.HitTest(new Point(2, 150)));
        Assert.Equal(PlatformHitTest.Right, window.Sink.HitTest(new Point(397, 150)));
        Assert.Equal(PlatformHitTest.Caption, window.Sink.HitTest(new Point(200, 15)));

        // The close button is at the physical top-left corner.
        Bitmap surface = Snapshot(form, "rtl-chrome");
        window.MouseMove(30, 15);
        window.Click(30, 15);
        DoEvents();
        Assert.True(closed);
        _ = surface;
    }

    // ---------------------------------------------------------------------------------------------------------
    // Alignment and reading order (RightToLeft.Yes)
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void RightToLeft_LabelTextIsRightAligned()
    {
        using Form form = CreateForm(layout: false);
        Label label = new() { Bounds = new Rectangle(10, 10, 200, 20), Text = "abc", TextAlign = ContentAlignment.MiddleLeft, BackColor = Color.White };
        form.Controls.Add(label);
        form.Show();
        Bitmap surface = Snapshot(form, "rtl-label");
        (int left, int right) = InkColumns(surface, new Rectangle(10, 10, 200, 20));
        Assert.True(left > 150, $"ink at {left}..{right}");
    }

    [Fact]
    public void TextRenderer_RightToLeftKeepsGdiAlignment()
    {
        // DT_RTLREADING changes the reading order, not the side: a left-aligned RTL text stays on the left.
        using Bitmap bitmap = new(200, 30);
        using Graphics g = Graphics.FromImage(bitmap);
        g.Clear(Color.White);
        TextRenderer.DrawText(g, "abc " + Hebrew, SystemFonts.DefaultFont, new Rectangle(0, 0, 200, 30), Color.Black, TextFormatFlags.RightToLeft | TextFormatFlags.Left);
        Assert.True(InkColumns(bitmap, new Rectangle(0, 0, 200, 30)).Left < 20);

        g.Clear(Color.White);
        TextRenderer.DrawText(g, "abc " + Hebrew, SystemFonts.DefaultFont, new Rectangle(0, 0, 200, 30), Color.Black, TextFormatFlags.RightToLeft | TextFormatFlags.Right);
        Assert.True(InkColumns(bitmap, new Rectangle(0, 0, 200, 30)).Right > 180);
    }

    [Fact]
    public void Bidi_HebrewAndArabicReadRightToLeft()
    {
        using Font font = new("DejaVu Sans", 16);
        using Bitmap bitmap = new(300, 40);
        using Graphics g = Graphics.FromImage(bitmap);
        g.TextRenderingHint = TextRenderingHint.AntiAlias;

        // The first logical character of a Hebrew word is the rightmost one: measured with character ranges.
        foreach (string word in new[] { Hebrew, Arabic })
        {
            using StringFormat format = new();
            format.SetMeasurableCharacterRanges([new CharacterRange(0, 1), new CharacterRange(word.Length - 1, 1)]);
            Region[] regions = g.MeasureCharacterRanges(word, font, new RectangleF(0, 0, 300, 40), format);
            RectangleF first = regions[0].GetBounds(g);
            RectangleF last = regions[1].GetBounds(g);
            Assert.True(first.Left > last.Left, $"{word}: first {first}, last {last}");
        }

        // A mixed string in a left-to-right paragraph: Latin, then the Hebrew word reversed, then Latin.
        string mixed = "abc " + Hebrew + " def";
        using StringFormat ranges = new();
        ranges.SetMeasurableCharacterRanges([new CharacterRange(0, 1), new CharacterRange(4, 1), new CharacterRange(mixed.Length - 1, 1)]);
        Region[] r = g.MeasureCharacterRanges(mixed, font, new RectangleF(0, 0, 300, 40), ranges);
        float a = r[0].GetBounds(g).Left;
        float hebrewFirst = r[1].GetBounds(g).Left;
        float f = r[2].GetBounds(g).Left;
        Assert.True(a < hebrewFirst && hebrewFirst < f);
    }

    // ---------------------------------------------------------------------------------------------------------
    // TextBox: bidirectional text editing
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void TextBox_RightToLeft_CaretFollowsTheReadingOrder()
    {
        using Form form = CreateForm(layout: false);
        TextBox box = new() { Bounds = new Rectangle(10, 10, 200, 23), Text = Hebrew };
        form.Controls.Add(box);
        form.Show();
        box.Focus();
        DoEvents();

        // Right-aligned: the text ends at the right; the first character is the rightmost one.
        int start = box.GetPositionFromCharIndex(0).X;
        int second = box.GetPositionFromCharIndex(1).X;
        Assert.True(start > 150, $"index 0 at {start}");
        Assert.True(second < start);

        // Left moves forward in a right-to-left box, Right moves back.
        box.Select(0, 0);
        HeadlessWindow window = WindowOf(form);
        window.KeyPress(Keys.Left);
        Assert.Equal(1, box.SelectionStart);
        window.KeyPress(Keys.Left);
        Assert.Equal(2, box.SelectionStart);
        window.KeyPress(Keys.Right);
        Assert.Equal(1, box.SelectionStart);

        // Clicking near the right end puts the caret before the first character.
        Point origin = box.PointToScreen(Point.Empty);
        Point formOrigin = form.PointToScreen(Point.Empty);
        window.Click(origin.X - formOrigin.X + start - 1, origin.Y - formOrigin.Y + 10);
        Assert.Equal(0, box.SelectionStart);
        _ = Snapshot(form, "rtl-textbox");
    }

    [Fact]
    public void TextBox_LeftToRight_MixedText()
    {
        using Form form = CreateForm(layout: false, rightToLeft: RightToLeft.No);
        string text = "ab " + Hebrew + " cd";
        TextBox box = new() { Bounds = new Rectangle(10, 10, 250, 23), Text = text };
        form.Controls.Add(box);
        form.Show();
        DoEvents();

        // Latin text left to right; the Hebrew word in between reads right to left.
        int a = box.GetPositionFromCharIndex(0).X;
        int hebrewFirst = box.GetPositionFromCharIndex(3).X;
        int hebrewSecond = box.GetPositionFromCharIndex(4).X;
        int c = box.GetPositionFromCharIndex(text.Length - 2).X;
        Assert.True(a < hebrewSecond && hebrewSecond < hebrewFirst && hebrewFirst < c, $"{a} {hebrewFirst} {hebrewSecond} {c}");

        // Selecting the Hebrew word paints its selection over its characters.
        box.Focus();
        box.Select(3, 4);
        Bitmap surface = Snapshot(form, "ltr-textbox-mixed-selection");
        Point origin = box.PointToScreen(Point.Empty);
        Point formOrigin = form.PointToScreen(Point.Empty);
        int y = origin.Y - formOrigin.Y + 10;
        int x = origin.X - formOrigin.X + (hebrewFirst + hebrewSecond) / 2 - 10;
        bool highlighted = false;
        for (int dx = 0; dx < 20 && !highlighted; dx++)
        {
            highlighted = IsColor(surface.GetPixel(x + dx, y), NTTheme.Resolve(SystemColors.Highlight));
        }

        Assert.True(highlighted);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Popups
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void Menus_OpenFromTheRightAndSubmenusToTheLeft()
    {
        using Form form = new()
        {
            StartPosition = FormStartPosition.Manual,
            Bounds = new Rectangle(300, 100, 500, 300),
            RightToLeft = RightToLeft.Yes,
            RightToLeftLayout = true,
        };

        MenuStrip menu = new();
        ToolStripMenuItem file = new("File");
        ToolStripMenuItem recent = new("Recent");
        recent.DropDownItems.Add("One");
        file.DropDownItems.Add(recent);
        file.DropDownItems.Add("Exit");
        menu.Items.Add(file);
        form.Controls.Add(menu);
        form.Show();
        DoEvents();

        // The first item is at the right of the menu bar.
        Rectangle fileBounds = menu.RectangleToScreen(file.Bounds);
        Assert.True(fileBounds.Right > form.Right - 30);

        file.ShowDropDown();
        DoEvents();
        Rectangle dropDown = file.DropDown.Bounds;
        Assert.Equal(fileBounds.Right, dropDown.Right);
        Assert.True(dropDown.Left < fileBounds.Left);

        recent.ShowDropDown();
        DoEvents();
        Assert.True(recent.DropDown.Bounds.Right <= dropDown.Left + 4, $"{recent.DropDown.Bounds} vs {dropDown}");
        file.DropDown.Close();
    }

    [Fact]
    public void DateTimePicker_CalendarOpensFromTheRightEdge()
    {
        using Form form = CreateForm();
        DateTimePicker picker = new() { Location = new Point(10, 10), Width = 200, RightToLeftLayout = true };
        form.Controls.Add(picker);
        form.Show();
        picker.NTDropDown();
        DoEvents();
        Rectangle anchor = picker.RectangleToScreen(picker.ClientRectangle);
        MonthCalendar calendar = picker.NTMonthCalendar!;
        Assert.True(anchor.Right == calendar.Bounds.Right, $"{anchor} {calendar.Bounds}");
        Assert.True(calendar.IsMirrored);
        picker.NTCloseUp();
    }

    [Fact]
    public void ComboBox_RightToLeft_ButtonOnTheLeftAndTextOnTheRight()
    {
        using Form form = CreateForm(layout: false);
        ComboBox combo = new() { Location = new Point(10, 10), Width = 200, DropDownStyle = ComboBoxStyle.DropDown, Text = "abc" };
        form.Controls.Add(combo);
        form.Show();
        DoEvents();
        Assert.True(combo.NTButtonRectangle.X < 10);
        Assert.Equal(HorizontalAlignment.Right, combo.NTEditor.Alignment);
        Assert.True(combo.NTEditor.RightToLeft);
    }

    // ---------------------------------------------------------------------------------------------------------
    // RightToLeftLayout controls paint mirrored
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void ProgressBar_RightToLeftLayout_FillsFromTheRight()
    {
        using Form form = CreateForm(layout: false);
        ProgressBar bar = new() { Bounds = new Rectangle(10, 10, 200, 20), Value = 30, RightToLeftLayout = true };
        form.Controls.Add(bar);
        form.Show();
        Bitmap surface = Snapshot(form, "rtl-progressbar");
        Color right = surface.GetPixel(10 + 190, 20);
        Color left = surface.GetPixel(10 + 10, 20);
        Assert.NotEqual(left, right);
        Assert.True(right.G > right.R, $"fill {right}");
    }

    [Fact]
    public void TabControl_RightToLeftLayout_FirstTabOnTheRight()
    {
        using Form form = CreateForm(layout: false);
        TabControl tabs = new() { Bounds = new Rectangle(10, 10, 260, 150), RightToLeftLayout = true };
        tabs.TabPages.Add(new TabPage("One"));
        tabs.TabPages.Add(new TabPage("Two"));
        form.Controls.Add(tabs);
        form.Show();
        DoEvents();

        // GetTabRect is logical (from the left); on screen the first tab is at the right.
        Rectangle first = tabs.GetTabRect(0);
        Assert.True(first.X < 10);
        Rectangle screen = tabs.RectangleToScreen(first);
        Rectangle tabsScreen = tabs.RectangleToScreen(tabs.ClientRectangle);
        Assert.True(screen.Right > tabsScreen.Right - 10);

        // A click there selects it.
        tabs.SelectedIndex = 1;
        Point formOrigin = form.PointToScreen(Point.Empty);
        WindowOf(form).Click(screen.X + screen.Width / 2 - formOrigin.X, screen.Y + screen.Height / 2 - formOrigin.Y);
        Assert.Equal(0, tabs.SelectedIndex);
    }

    [Fact]
    public void TreeView_RightToLeftLayout_NodesFromTheRight()
    {
        using Form form = CreateForm(layout: false);
        TreeView tree = new() { Bounds = new Rectangle(10, 10, 200, 120), RightToLeftLayout = true };
        tree.Nodes.Add("Root").Nodes.Add("Child");
        tree.ExpandAll();
        form.Controls.Add(tree);
        form.Show();
        DoEvents();

        TreeNode child = tree.Nodes[0].Nodes[0];
        Rectangle bounds = tree.RectangleToScreen(child.Bounds);
        Rectangle treeScreen = tree.RectangleToScreen(tree.ClientRectangle);
        Assert.True(bounds.Right > treeScreen.Right - 60, $"{bounds} in {treeScreen}");

        Point formOrigin = form.PointToScreen(Point.Empty);
        WindowOf(form).Click(bounds.X + bounds.Width / 2 - formOrigin.X, bounds.Y + bounds.Height / 2 - formOrigin.Y);
        Assert.Same(child, tree.SelectedNode);

        // The arrows follow the screen (comctl32 swaps them for a mirrored control): Left goes into the children,
        // which are on the left, and Right collapses.
        tree.SelectedNode = tree.Nodes[0];
        tree.Focus();
        WindowOf(form).KeyPress(Keys.Right);
        Assert.False(tree.Nodes[0].IsExpanded);
        WindowOf(form).KeyPress(Keys.Left);
        Assert.True(tree.Nodes[0].IsExpanded);
    }
}
