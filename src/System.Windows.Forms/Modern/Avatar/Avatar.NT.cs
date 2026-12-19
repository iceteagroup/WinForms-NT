// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing.Drawing2D;
using System.Globalization;
using System.Text;
using System.Drawing;

namespace System.Windows.Forms;

// Painting and input of Avatar (wisej.web.Avatar.js and Avatar.mixin.theme): a circular, rounded or square portrait
// showing the image or up to two initials on a color derived from the name, a presence dot, and optional labels.
public partial class Avatar
{
    private const int LabelGap = 10;

    /// <summary>Initials shown instead of the ones derived from Text (the "+N" overflow portrait of AvatarGroup).</summary>
    internal string? InitialsOverride
    {
        get => _initialsOverride;
        set
        {
            _initialsOverride = value;
            Invalidate();
        }
    }

    private string? _initialsOverride;

    private void InitializeNT()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor | ControlStyles.Selectable, true);
        SetStyle(ControlStyles.StandardClick | ControlStyles.StandardDoubleClick, false);
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
    }

    /// <summary>
    ///  Derives up to two initials (Unicode text elements) from a name: the first two of a single word, or the first of
    ///  the first and last words. Empty names give a neutral placeholder.
    /// </summary>
    internal static string GetInitials(string? text)
    {
        string[] words = (text ?? "").Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0)
        {
            return "•";
        }

        static string[] Graphemes(string word)
        {
            List<string> result = [];
            TextElementEnumerator e = StringInfo.GetTextElementEnumerator(word);
            while (e.MoveNext())
            {
                result.Add(e.GetTextElement());
            }

            return [.. result];
        }

        string[] first = Graphemes(words[0]);
        string initials = words.Length == 1 ? string.Concat(first.Take(2)) : first[0] + Graphemes(words[^1])[0];
        return initials.ToUpper(CultureInfo.CurrentCulture);
    }

    /// <summary>A stable palette index (0-5) from the name: FNV-1a over the code points of the trimmed, NFC, upper-case text.</summary>
    internal static int GetColorIndex(string? text)
    {
        uint hash = 2166136261;
        string normalized = (text ?? "").Trim().Normalize(NormalizationForm.FormC).ToUpperInvariant();
        foreach (Rune rune in normalized.EnumerateRunes())
        {
            hash = unchecked((hash ^ (uint)rune.Value) * 16777619);
        }

        return (int)(hash % 6);
    }

    internal static (Color Back, Color Fore) PaletteColors(int index) => index switch
    {
        0 => (ModernTheme.Get("Avatar.Back0", "#DDE4FF", "#2E3366"), ModernTheme.Get("Avatar.Fore0", "#424BDB", "#AEB4FF")),
        1 => (ModernTheme.Get("Avatar.Back1", "#D7F2ED", "#1C3D3A"), ModernTheme.Get("Avatar.Fore1", "#008C92", "#5FD3CF")),
        2 => (ModernTheme.Get("Avatar.Back2", "#FFEAD2", "#47331F"), ModernTheme.Get("Avatar.Fore2", "#B76320", "#F2B37A")),
        3 => (ModernTheme.Get("Avatar.Back3", "#F3DFF2", "#43263F"), ModernTheme.Get("Avatar.Fore3", "#9F4099", "#E39ADB")),
        4 => (ModernTheme.Get("Avatar.Back4", "#E5EDCD", "#33401F"), ModernTheme.Get("Avatar.Fore4", "#628125", "#B5D66E")),
        5 => (ModernTheme.Get("Avatar.Back5", "#DCEAF6", "#1F3448"), ModernTheme.Get("Avatar.Fore5", "#28678D", "#8CC3EA")),
        _ => (ModernTheme.Get("Avatar.Background", "#E5E8EF", "#3A4152"), ModernTheme.Get("Avatar.Foreground", "#58627A", "#C3CBDA")),
    };

    internal static Color PresenceColor(AvatarPresence presence) => presence switch
    {
        AvatarPresence.Online => ModernTheme.Get("Avatar.Online", "#00B56A", "#22C77F"),
        AvatarPresence.Away => ModernTheme.Get("Avatar.Away", "#F49A26", "#F5A83F"),
        AvatarPresence.Busy => ModernTheme.Get("Avatar.Busy", "#EF4454", "#F25C6A"),
        _ => ModernTheme.Get("Avatar.Offline", "#9AA4B5", "#7C8597"),
    };

    /// <summary>The bounds of the portrait in client coordinates.</summary>
    internal Rectangle PortraitBounds
    {
        get
        {
            int size = AvatarSize;
            int x = RightToLeft == RightToLeft.Yes ? Width - size : 0;
            return new Rectangle(x, (Height - size) / 2, size, size);
        }
    }

    /// <summary>The localized presence text ("online"...), or empty.</summary>
    internal string PresenceText => Presence switch
    {
        AvatarPresence.Online => VisualText.Get("AvatarDefaultOnlineText", OnlineText),
        AvatarPresence.Away => VisualText.Get("AvatarDefaultAwayText", AwayText),
        AvatarPresence.Busy => VisualText.Get("AvatarDefaultBusyText", BusyText),
        AvatarPresence.Offline => VisualText.Get("AvatarDefaultOfflineText", OfflineText),
        _ => "",
    };

    public override Size GetPreferredSize(Size proposedSize)
    {
        int width = AvatarSize, height = AvatarSize;
        if (Label.Length > 0 || SubLabel.Length > 0)
        {
            Size label = VisualPaint.Measure(Label, Font), sub = VisualPaint.Measure(SubLabel, Font);
            width += LabelGap + Math.Max(label.Width, sub.Width);
            height = Math.Max(height, label.Height + sub.Height + 2);
        }

        return new Size(width, height);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        VisualPaint.WithOpacity(e.Graphics, ClientSize, Enabled ? 1 : 0.5, PaintAvatar);
    }

    private void PaintAvatar(Graphics g)
    {
        VisualPaint.Smooth(g);
        Rectangle portrait = PortraitBounds;
        PaintPortrait(g, portrait, model, AvatarSize, InitialsOverride, VisualPaint.ShowFocus(this), RingColor(this));

        if (Label.Length == 0 && SubLabel.Length == 0)
        {
            return;
        }

        bool rtl = RightToLeft == RightToLeft.Yes;
        Rectangle labels = rtl
            ? Rectangle.FromLTRB(0, 0, Math.Max(0, portrait.Left - LabelGap), Height)
            : Rectangle.FromLTRB(portrait.Right + LabelGap, 0, Width, Height);
        Size label = VisualPaint.Measure(Label, Font), sub = VisualPaint.Measure(SubLabel, Font);
        int total = (Label.Length > 0 ? label.Height : 0) + (SubLabel.Length > 0 ? sub.Height : 0) + (Label.Length > 0 && SubLabel.Length > 0 ? 2 : 0);
        int y = (Height - total) / 2;
        HorizontalAlignment align = rtl ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        if (Label.Length > 0)
        {
            VisualPaint.Text(g, Label, Font, new Rectangle(labels.X, y, labels.Width, label.Height), ModernTheme.Get("Avatar.Label", "#14213A", "#E6EAF2"), align, rtl);
            y += label.Height + 2;
        }

        if (SubLabel.Length > 0)
        {
            VisualPaint.Text(g, SubLabel, Font, new Rectangle(labels.X, y, labels.Width, sub.Height), ModernTheme.Get("Avatar.SubLabel", "#8290A8", "#8D99AE"), align, rtl);
        }
    }

    /// <summary>The ring around the presence dot: the color of the surface below the avatar.</summary>
    internal static Color RingColor(Control control)
    {
        for (Control? c = control.Parent; c is not null; c = c.Parent)
        {
            if (c.BackColor.A == 255)
            {
                return ModernTheme.Get("Avatar.Ring", NTThemeResolve(c.BackColor), NTThemeResolve(c.BackColor));
            }
        }

        return ModernTheme.Get("Avatar.Ring", Color.White, ModernTheme.System(KnownColor.Control));
    }

    private static Color NTThemeResolve(Color color) => NTTheme.Resolve(color);

    /// <summary>Paints a portrait (face, image or initials, focus border and presence dot) into <paramref name="bounds"/>.</summary>
    internal static void PaintPortrait(Graphics g, Rectangle bounds, AvatarItem item, int size, string? initialsOverride, bool focused, Color ring)
    {
        RectangleF face = bounds;
        float radius = item.Shape switch { AvatarShape.Circle => size / 2f, AvatarShape.Rounded => size * 0.25f, _ => 0 };
        int colorIndex = item.AutoColor && item.Text.Length > 0 && initialsOverride is null ? GetColorIndex(item.Text) : -1;
        (Color back, Color fore) = PaletteColors(colorIndex);

        using GraphicsPath shape = VisualPaint.RoundRect(face, radius);
        using (SolidBrush brush = new(back))
        {
            g.FillPath(brush, shape);
        }

        Image? image = item.Image;
        if (image is not null)
        {
            GraphicsState state = g.Save();
            g.SetClip(shape, CombineMode.Intersect);
            VisualPaint.DrawImage(g, image, face, cover: true);
            g.Restore(state);
        }
        else
        {
            string initials = initialsOverride ?? GetInitials(item.Text);
            Font font = VisualPaint.UIFont(Math.Max(10, (float)Math.Round(size * 0.32)), FontStyle.Bold);
            TextRenderer.DrawText(g, initials, font, Rectangle.Round(face), fore,
                TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.NoClipping | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        if (focused)
        {
            using GraphicsPath border = VisualPaint.RoundRect(RectangleF.Inflate(face, -1, -1), Math.Max(0, radius - 1));
            using Pen pen = new(ModernTheme.Get("Avatar.Focus", "#4F46E5", "#8B85FF"), 2);
            g.DrawPath(pen, border);
        }

        if (item.Presence != AvatarPresence.None)
        {
            float dot = Math.Max(8, (float)Math.Round(size * 0.28));
            RectangleF r = new(bounds.Right - dot, bounds.Bottom - dot, dot, dot);
            VisualPaint.FillEllipse(g, ring, r);
            r.Inflate(-2, -2);
            VisualPaint.FillEllipse(g, PresenceColor(item.Presence), r);
        }
    }

    private void Activate()
    {
        if (Enabled && !IsDisposed)
        {
            OnClick(EventArgs.Empty);
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left && Enabled && CanFocus)
        {
            Focus();
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Left && ClientRectangle.Contains(e.Location))
        {
            Activate();
            if (!IsDisposed)
            {
                OnMouseClick(e);
            }
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!e.Handled && e.Modifiers == Keys.None && e.KeyCode is Keys.Enter or Keys.Space)
        {
            e.Handled = true;
            Activate();
        }
    }

    protected override bool IsInputKey(Keys keyData) => (keyData & Keys.KeyCode) is Keys.Enter or Keys.Space || base.IsInputKey(keyData);

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        Invalidate();
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        Invalidate();
    }
}
