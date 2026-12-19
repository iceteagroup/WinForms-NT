// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Drawing2D;

namespace System.Windows.Forms;

/// <summary>The commands of the system's text edit menu (<see cref="INTTextEditMenu"/>).</summary>
[Flags]
internal enum NTEditActions
{
    None = 0,
    Cut = 1,
    Copy = 2,
    Paste = 4,
    SelectAll = 8,
}

/// <summary>
///  The system's floating edit menu of text, implemented by a platform that has one (Android's text toolbar, iOS's edit
///  menu), for <see cref="NTTouchSelection"/>. Called on the UI thread.
/// </summary>
internal interface INTTextEditMenu
{
    /// <summary>
    ///  Shows (or moves) the menu next to <paramref name="selection"/> (screen coordinates) with
    ///  <paramref name="actions"/>; <paramref name="chosen"/> runs on the UI thread with the command picked. A platform
    ///  whose menu acts on the text box by itself (iOS's, through the text input) ignores both.
    /// </summary>
    void ShowEditMenu(Rectangle selection, NTEditActions actions, Action<NTEditActions> chosen);

    /// <summary>Removes the menu.</summary>
    void HideEditMenu();
}

/// <summary>
///  Text selection by touch on Android and iOS (<see cref="NativeUI.TextSelection"/>): after a long press in a text box
///  the word under the finger is selected and two handles hang under the selection's ends, dragged with the finger to
///  change it; the system's edit menu (<see cref="INTTextEditMenu"/>) shows next to the selection and acts on the text
///  box. The handles and the menu go when the text box loses the focus, is tapped or typed in, or the menu acted. In a
///  password box there are no handles: the menu offers Paste and Select all.
/// </summary>
internal static class NTTouchSelection
{
    private static TextBoxBase? s_box;
    private static Handle? s_start;
    private static Handle? s_end;
    private static bool s_dragging;

    /// <summary>Gets the text box whose selection UI is shown, if any.</summary>
    internal static TextBoxBase? Box => s_box;

    private static INTTextEditMenu? Menu => NTPlatform.IsInitialized ? NTPlatform.Current as INTTextEditMenu : null;

    /// <summary>
    ///  A long press at <paramref name="client"/> in <paramref name="box"/>: focuses it, selects the word there (or puts
    ///  the caret there in empty text) and shows the handles and the edit menu.
    /// </summary>
    internal static void BeginAt(TextBoxBase box, Point client)
    {
        if (box.CanFocus && !box.Focused)
        {
            box.Focus();
        }

        NTTextEngine engine = box.NTEngine;
        if (!engine.IsPassword)
        {
            int index = Math.Clamp(engine.GetIndexFromPosition(client), 0, engine.TextLength);
            (int start, int end) = WordAt(box.Text, index);
            box.Select(start, end - start);
        }

        Show(box);
    }

    /// <summary>Shows the handles (for a selection) and the edit menu for the selection of <paramref name="box"/>.</summary>
    internal static void Show(TextBoxBase box)
    {
        if (!ReferenceEquals(s_box, box))
        {
            Hide();
            s_box = box;
            box.LostFocus += OnBoxChanged;
            box.MouseDown += OnBoxMouseDown;
            box.KeyDown += OnBoxChanged;
            box.TextChanged += OnBoxChanged;
            box.Resize += OnBoxChanged;
            box.Move += OnBoxChanged;
            box.VisibleChanged += OnBoxChanged;
            box.HandleDestroyed += OnBoxChanged;
        }

        UpdateUi(menu: true);
    }

    /// <summary>Removes the handles and the edit menu.</summary>
    internal static void Hide()
    {
        if (s_box is { } box)
        {
            box.LostFocus -= OnBoxChanged;
            box.MouseDown -= OnBoxMouseDown;
            box.KeyDown -= OnBoxChanged;
            box.TextChanged -= OnBoxChanged;
            box.Resize -= OnBoxChanged;
            box.Move -= OnBoxChanged;
            box.VisibleChanged -= OnBoxChanged;
            box.HandleDestroyed -= OnBoxChanged;
            s_box = null;
            Menu?.HideEditMenu();
        }

        s_dragging = false;
        s_start?.Dispose();
        s_end?.Dispose();
        s_start = s_end = null;
    }

    private static void OnBoxChanged(object? sender, EventArgs e) => Hide();

    // A tap in the text box (not a handle's drag): the selection UI goes.
    private static void OnBoxMouseDown(object? sender, MouseEventArgs e)
    {
        if (!s_dragging)
        {
            Hide();
        }
    }

    /// <summary>The word around <paramref name="index"/> (letters and digits), or the index itself.</summary>
    internal static (int Start, int End) WordAt(string text, int index)
    {
        index = Math.Clamp(index, 0, text.Length);
        int start = index, end = index;
        while (start > 0 && char.IsLetterOrDigit(text[start - 1]))
        {
            start--;
        }

        while (end < text.Length && char.IsLetterOrDigit(text[end]))
        {
            end++;
        }

        // A finger just after a word (before a space) means that word.
        if (start == end && index > 0 && char.IsLetterOrDigit(text[index - 1]))
        {
            return WordAt(text, index - 1);
        }

        return (start, end);
    }

    // The screen point under the selection edge at a text index (the bottom of its line) and its line's height.
    private static (Point Bottom, int LineHeight) Edge(TextBoxBase box, int index)
    {
        NTTextEngine engine = box.NTEngine;
        int height = Math.Max(1, engine.LineHeightAt(index));
        Point position = engine.GetPositionFromIndex(Math.Clamp(index, 0, engine.TextLength));
        return (box.PointToScreen(new Point(position.X, position.Y + height)), height);
    }

    // Places the handles under the selection's ends and the menu next to it.
    private static void UpdateUi(bool menu)
    {
        if (s_box is not { IsHandleCreated: true, Visible: true } box)
        {
            Hide();
            return;
        }

        NTTextEngine engine = box.NTEngine;
        int start = engine.SelectionStart;
        int end = engine.SelectionEnd;
        bool handles = !engine.IsPassword && end > start;
        (Point a, int lineA) = Edge(box, start);
        (Point b, int lineB) = Edge(box, end);
        Rectangle visible = box.RectangleToScreen(box.ClientRectangle);
        if (handles)
        {
            Place(ref s_start, box, a, start: true, visible);
            Place(ref s_end, box, b, start: false, visible);
        }
        else
        {
            s_start?.Dispose();
            s_end?.Dispose();
            s_start = s_end = null;
        }

        if (!menu || Menu is not { } systemMenu)
        {
            return;
        }

        Rectangle selection = engine.IsPassword
            ? visible
            : Rectangle.FromLTRB(Math.Min(a.X, b.X), Math.Min(a.Y - lineA, b.Y - lineB), Math.Max(a.X, b.X) + 1, Math.Max(a.Y, b.Y));

        // The handles hang under the selection: a menu below it leaves them uncovered.
        if (handles)
        {
            selection.Height += Handle.Extent;
        }

        bool canCopy = end > start && !engine.IsPassword;
        bool editable = !box.ReadOnly;
        NTEditActions actions = (canCopy && editable ? NTEditActions.Cut : 0)
            | (canCopy ? NTEditActions.Copy : 0)
            | (editable && Clipboard.ContainsText() ? NTEditActions.Paste : 0)
            | (engine.TextLength > 0 && end - start < engine.TextLength ? NTEditActions.SelectAll : 0);
        if (actions == NTEditActions.None)
        {
            systemMenu.HideEditMenu();
            return;
        }

        systemMenu.ShowEditMenu(selection, actions, Execute);
    }

    private static void Place(ref Handle? handle, TextBoxBase box, Point anchor, bool start, Rectangle visible)
    {
        // A handle whose end is scrolled out of the text box is not shown.
        if (anchor.X < visible.Left - 1 || anchor.X > visible.Right + 1 || anchor.Y < visible.Top || anchor.Y > visible.Bottom + 2)
        {
            handle?.Dispose();
            handle = null;
            return;
        }

        handle ??= new Handle(start);
        int x = start ? anchor.X - Handle.Extent : anchor.X;
        handle.NTShowPopup(box, new Rectangle(x, anchor.Y, Handle.Extent, Handle.Extent), new NTPopupOptions { AutoClose = false });
    }

    // A command of the edit menu, on the UI thread.
    private static void Execute(NTEditActions action)
    {
        if (s_box is not { } box)
        {
            return;
        }

        switch (action)
        {
            case NTEditActions.Cut:
                box.Cut();
                Hide();
                break;
            case NTEditActions.Copy:
                box.Copy();

                // As Android: the selection collapses at its end after a copy.
                box.Select(box.SelectionStart + box.SelectionLength, 0);
                Hide();
                break;
            case NTEditActions.Paste:
                box.Paste();
                Hide();
                break;
            case NTEditActions.SelectAll:
                box.SelectAll();
                UpdateUi(menu: true);
                break;
        }
    }

    // A handle was dragged to a screen point (its anchor, where the selection edge goes).
    private static void DragTo(bool start, Point anchor)
    {
        if (s_box is not { } box)
        {
            return;
        }

        NTTextEngine engine = box.NTEngine;
        int line = Math.Max(1, engine.LineHeightAt(start ? engine.SelectionStart : engine.SelectionEnd));
        Point client = box.PointToClient(new Point(anchor.X, anchor.Y - (line / 2)));
        int index = Math.Clamp(engine.GetIndexFromPosition(client), 0, engine.TextLength);
        int selectionStart = engine.SelectionStart;
        int selectionEnd = engine.SelectionEnd;
        if (start)
        {
            selectionStart = Math.Min(index, selectionEnd - 1);
        }
        else
        {
            selectionEnd = Math.Max(index, selectionStart + 1);
        }

        selectionStart = Math.Clamp(selectionStart, 0, engine.TextLength);
        selectionEnd = Math.Clamp(selectionEnd, selectionStart, engine.TextLength);
        if (selectionStart != engine.SelectionStart || selectionEnd != engine.SelectionEnd)
        {
            box.Select(selectionStart, selectionEnd - selectionStart);
            UpdateUi(menu: false);
        }
    }

    /// <summary>A selection handle: a teardrop in the highlight color under a selection end, dragged with a finger.</summary>
    private sealed class Handle : Control
    {
        internal const int Extent = 22;

        private readonly bool _start;
        private Point _grab; // the finger's offset from the anchor

        internal Handle(bool start)
        {
            _start = start;
            SetStyle(ControlStyles.Selectable, false);
            SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
        }

        internal override bool NTIsTransparentSurface => true;

        // The anchor: the top corner the teardrop points to (the selection's start: top right; its end: top left).
        private Point Tip => _start ? new Point(Right, Top) : new Point(Left, Top);

        protected override void OnPaintBackground(PaintEventArgs e) => e.Graphics.Clear(Color.Transparent);

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using SolidBrush brush = new(NTTheme.Resolve(SystemColors.Highlight));
            float r = Extent / 2f;
            g.FillEllipse(brush, 0, 0, Extent, Extent);
            g.FillRectangle(brush, _start ? r : 0, 0, r, r);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left)
            {
                return;
            }

            Point screen = PointToScreen(e.Location);
            _grab = new Point(screen.X - Tip.X, screen.Y - Tip.Y);
            s_dragging = true;
            Capture = true;
            Menu?.HideEditMenu();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!s_dragging || !Capture)
            {
                return;
            }

            Point screen = PointToScreen(e.Location);
            DragTo(_start, new Point(screen.X - _grab.X, screen.Y - _grab.Y));
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (!s_dragging)
            {
                return;
            }

            s_dragging = false;
            Capture = false;
            UpdateUi(menu: true);
        }
    }
}
