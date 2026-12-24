// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Globalization;
using System.Windows.Forms.Animation;
using System.Windows.Forms.Layout;

namespace System.Windows.Forms.ButtonInternal;

/// <summary>
///  <see cref="Appearance.ToggleSwitch"/> for a <see cref="CheckBox"/> or a <see cref="RadioButton"/>, drawn by the
///  theme: the track is the part <c>TOGGLESWITCH/1</c>, the thumb <c>TOGGLESWITCH/2</c>, in the states of a radio
///  button (1 to 4 off: normal, hot, pressed, disabled; 5 to 8 on). The track's <c>size</c> is the size of the switch
///  for the default font (a larger font scales it, as upstream), its <c>contentMargins</c> the area the thumb slides in,
///  the thumb's <c>size</c> its size in each state. The layout is upstream's (the .NET 11 AnimatedToggleSwitchRenderer):
///  the switch on the left, or on the right for the right values of <c>CheckAlign</c>, centered vertically, the text
///  next to it (metric <c>ToggleSwitch.TextGap</c>); the thumb slides when the state changes (metric
///  <c>ToggleSwitch.Duration</c>, in milliseconds), the colors following it.
/// </summary>
internal sealed class NTToggleSwitchAdapter : ButtonBaseAdapter
{
    internal const string ClassName = "TOGGLESWITCH";
    internal const int TrackPart = 1;
    internal const int ThumbPart = 2;
    internal const string TextGapMetric = "ToggleSwitch.TextGap";
    internal const string DurationMetric = "ToggleSwitch.Duration";

    private static readonly Size s_defaultTrackSize = new(26, 13);

    private double _position;
    private AnimationHandle? _transition;

    internal NTToggleSwitchAdapter(ButtonBase control) : base(control) => _position = IsOn ? 1 : 0;

    /// <summary>Where the thumb is: 0 off, 1 on; in between while it slides.</summary>
    internal double Position => _position;

    /// <summary>Whether the control shows a toggle switch: <see cref="Appearance.ToggleSwitch"/> with visual styles.</summary>
    internal static bool AppliesTo(ButtonBase control, Appearance appearance)
        => appearance == Appearance.ToggleSwitch
            && Application.RenderWithVisualStyles
            && control.EffectiveVisualStylesModeInternal != VisualStylesMode.Disabled;

    /// <summary>The theme state of a part: 1 to 4 off (normal, hot, pressed, disabled), 5 to 8 on.</summary>
    internal static int GetState(bool on, bool enabled, bool hot, bool pressed)
        => (on ? 4 : 0) + (!enabled ? 4 : pressed ? 3 : hot ? 2 : 1);

    private bool IsOn => Control switch
    {
        CheckBox checkBox => checkBox.Checked,
        RadioButton radioButton => radioButton.Checked,
        _ => false,
    };

    private ContentAlignment CheckAlign => Control.RtlTranslateContent(Control switch
    {
        CheckBox checkBox => checkBox.CheckAlign,
        RadioButton radioButton => radioButton.CheckAlign,
        _ => ContentAlignment.MiddleLeft,
    });

    /// <summary>
    ///  Moves the thumb to the state of the control: it slides when the control is on screen and the theme
    ///  animations are on (reduced motion completes it at once), else it jumps.
    /// </summary>
    internal void MoveToState()
    {
        double target = IsOn ? 1 : 0;
        if (_position == target && _transition is null)
        {
            return;
        }

        int duration = NTTheme.GetMetric(DurationMetric, 150);
        if (!Control.IsHandleCreated || !Control.Visible || !AnimationSettings.ThemeAnimationsEnabled || duration <= 0)
        {
            _transition?.Cancel();
            _transition = null;
            _position = target;
            Control.Invalidate();
            return;
        }

        AnimationHandle handle = Control.AnimateTo(
            () => _position,
            value =>
            {
                _position = value;
                Control.Invalidate();
            },
            target,
            TimeSpan.FromMilliseconds(duration),
            ControlAnimationExtensions.LerpDouble,
            Easing.EaseOut,
            key: "NT.ToggleSwitch");
        _transition = handle;
        handle.Completed += (_, _) => Settle(handle);
        if (!handle.IsActive)
        {
            Settle(handle);
        }
    }

    /// <summary>
    ///  The end of a slide. A slide replaced by the next one goes on from where it was; one canceled otherwise
    ///  (<see cref="ControlAnimationExtensions.StopAnimations(Control)"/>) puts the thumb where the state says.
    /// </summary>
    private void Settle(AnimationHandle handle)
    {
        if (_transition != handle)
        {
            return;
        }

        _transition = null;
        double target = IsOn ? 1 : 0;
        if (_position != target)
        {
            _position = target;
            Control.Invalidate();
        }
    }

    internal override void PaintUp(PaintEventArgs e, CheckState state) => PaintSwitch(e, hot: false, pressed: false);

    internal override void PaintOver(PaintEventArgs e, CheckState state) => PaintSwitch(e, hot: true, pressed: false);

    internal override void PaintDown(PaintEventArgs e, CheckState state) => PaintSwitch(e, hot: true, pressed: true);

    /// <summary>The layout of the content next to the switch.</summary>
    protected override LayoutOptions Layout(PaintEventArgs e) => GetContentLayout(GetLayout(GetMetrics()).Text);

    private LayoutOptions GetContentLayout(Rectangle content)
    {
        LayoutOptions options = CommonLayout();
        options.Client = content;
        options.GrowBorderBy1PxWhenDefault = false;
        options.BorderSize = 0;
        options.TextImageInset = 0;
        return options;
    }

    internal override Size GetPreferredSizeCore(Size proposedSize)
    {
        Metrics metrics = GetMetrics();
        Size content = MeasureText();
        if (Control.Image is { } image)
        {
            content = Control.TextImageRelation switch
            {
                TextImageRelation.ImageBeforeText or TextImageRelation.TextBeforeImage
                    => new Size(content.Width + image.Width, Math.Max(content.Height, image.Height)),
                TextImageRelation.ImageAboveText or TextImageRelation.TextAboveImage
                    => new Size(Math.Max(content.Width, image.Width), content.Height + image.Height),
                _ => LayoutUtils.UnionSizes(content, image.Size),
            };
        }

        int width = content.Width > 0
            ? metrics.Track.Width + metrics.TextGap + content.Width
            : metrics.Track.Width + (2 * metrics.Edge);
        return new Size(width, Math.Max(metrics.Track.Height, content.Height));
    }

    /// <summary>The size of the switch, its thumb area and the text gap, for the theme and the font of the control.</summary>
    internal Metrics GetMetrics()
    {
        float scale = FontScale;
        NTPartStyle track = NTVisualStyles.GetStyle(ClassName, TrackPart, 1);
        Size size = Scale(track.Size ?? s_defaultTrackSize, scale);
        Padding margins = track.ContentMargins ?? new Padding(2);
        margins = new Padding(Scale(margins.Left, scale), Scale(margins.Top, scale), Scale(margins.Right, scale), Scale(margins.Bottom, scale));
        return new Metrics(size, margins, Scale(NTTheme.GetMetric(TextGapMetric, 4), scale), Control.LogicalToDeviceUnits(1), scale);
    }

    /// <summary>The bounds of the switch and of the text, in the client area less the padding.</summary>
    internal (Rectangle Switch, Rectangle Text) GetLayout(Metrics metrics)
    {
        Rectangle content = LayoutUtils.DeflateRect(Control.ClientRectangle, Control.Padding);
        bool right = (CheckAlign & LayoutUtils.AnyRight) != 0;
        int maxX = Math.Max(content.Left, content.Right - metrics.Track.Width);
        int x = Math.Clamp(right ? content.Right - metrics.Edge - metrics.Track.Width : content.Left + metrics.Edge, content.Left, maxX);
        Rectangle track = new(x, content.Top + ((content.Height - metrics.Track.Height) / 2), metrics.Track.Width, metrics.Track.Height);
        int gap = Math.Max(0, metrics.TextGap - metrics.Edge);
        Rectangle text = right
            ? Rectangle.FromLTRB(content.Left, content.Top, Math.Max(content.Left, track.Left - gap), content.Bottom)
            : Rectangle.FromLTRB(Math.Min(content.Right, track.Right + gap), content.Top, content.Right, content.Bottom);
        return (track, text);
    }

    private void PaintSwitch(PaintEventArgs e, bool hot, bool pressed)
    {
        ColorData colors = PaintRender(e.GraphicsInternal).Calculate();
        PaintButtonBackground(e, Control.ClientRectangle, null);

        Metrics metrics = GetMetrics();
        (Rectangle track, Rectangle text) = GetLayout(metrics);
        DrawSwitch(e.GraphicsInternal, track, metrics, hot, pressed);

        if (Control.Image is not null)
        {
            // The image and the text share the space next to the switch, as next to the glyph of a check box.
            LayoutOptions options = CommonLayout();
            options.Client = text;
            options.GrowBorderBy1PxWhenDefault = false;
            options.BorderSize = 0;
            options.TextImageInset = 0;
            options.ClipImagesToClient = true;
            options.DotNetOneButtonCompat = false;
            LayoutData content = options.Layout();
            PaintImage(e, content);
            text = content.TextBounds;
        }

        LayoutData layout = new(CommonLayout())
        {
            TextBounds = text,
            Focus = FocusBounds(track, text),
        };

        PaintField(e, layout, colors, colors.WindowText, drawFocus: true);
    }

    /// <summary>
    ///  The track, then the thumb at <see cref="Position"/>: the thumb box (as wide as the thumb area is high, or as
    ///  the thumb is wide) slides across the thumb area and the thumb is drawn at its size, centered in it. While the
    ///  thumb slides, the colors and the thumb size go from those of the off state to those of the on state.
    /// </summary>
    private void DrawSwitch(Graphics g, Rectangle bounds, Metrics metrics, bool hot, bool pressed)
    {
        NTThemeDefinition theme = NTTheme.Current;
        bool enabled = Control.Enabled;
        int offState = GetState(on: false, enabled, hot, pressed);
        int onState = GetState(on: true, enabled, hot, pressed);
        double position = Math.Clamp(_position, 0, 1);

        NTThemePainter.Draw(g, theme, GetStyle(theme, TrackPart, offState, onState, position, metrics.Scale, fixedSize: false), bounds);

        Rectangle area = LayoutUtils.DeflateRect(bounds, metrics.ThumbArea);
        if (area.Width <= 0 || area.Height <= 0)
        {
            return;
        }

        NTPartStyle thumb = GetStyle(theme, ThumbPart, offState, onState, position, metrics.Scale, fixedSize: true);
        int thumbWidth = theme.GetPart(ClassName, ThumbPart, 1).Size is { } normal ? Scale(normal.Width, metrics.Scale) : 0;
        int boxWidth = Math.Min(area.Width, Math.Max(area.Height, thumbWidth));
        int x = area.X + (int)Math.Round((area.Width - boxWidth) * position);
        NTThemePainter.Draw(g, theme, thumb, new Rectangle(x, area.Y, boxWidth, area.Height));
    }

    /// <summary>
    ///  The style of a part at the position of the thumb: the off or the on state, or a mix of the two (colors and
    ///  size) while the thumb slides; sizes scaled with the font.
    /// </summary>
    private NTPartStyle GetStyle(NTThemeDefinition theme, int part, int offState, int onState, double position, float scale, bool fixedSize)
    {
        NTPartStyle off = theme.GetPart(ClassName, part, offState);
        NTPartStyle on = theme.GetPart(ClassName, part, onState);
        NTPartStyle style = position < 0.5 ? off : on;
        bool mixed = position > 0 && position < 1;

        Size? size = null;
        if (fixedSize && style.Size is { } own)
        {
            size = mixed && off.Size is { } a && on.Size is { } b
                ? new Size(Control.LogicalToDeviceUnits(Lerp(a.Width, b.Width, position, scale)), Control.LogicalToDeviceUnits(Lerp(a.Height, b.Height, position, scale)))
                : Scale(own, scale);
        }

        if (!mixed && size is null && scale == 1)
        {
            return style;
        }

        return style.MergeWith(new NTPartStyle
        {
            Size = size,
            FixedSize = fixedSize ? true : null,
            Fill = mixed ? Mix(theme, off.Fill, on.Fill, position) : null,
            Border = mixed ? Mix(theme, off.Border, on.Border, position) : null,
            Radius = scale != 1 && style.Radius is { } radius ? Scale(radius, scale) : null,
        });
    }

    /// <summary>The mix of two theme colors (a missing one is the other one, transparent), as a color value.</summary>
    private static string? Mix(NTThemeDefinition theme, string? from, string? to, double amount)
    {
        Color? a = theme.ParseColor(from);
        Color? b = theme.ParseColor(to);
        if (a is null && b is null)
        {
            return null;
        }

        Color start = a ?? Color.FromArgb(0, b!.Value);
        Color end = b ?? Color.FromArgb(0, start);
        int Channel(int x, int y) => (int)Math.Round(x + ((y - x) * amount));
        Color mixed = Color.FromArgb(Channel(start.A, end.A), Channel(start.R, end.R), Channel(start.G, end.G), Channel(start.B, end.B));
        return string.Create(CultureInfo.InvariantCulture, $"#{mixed.A:X2}{mixed.R:X2}{mixed.G:X2}{mixed.B:X2}");
    }

    /// <summary>The focus rectangle: around the text, or around the switch without text.</summary>
    private Rectangle FocusBounds(Rectangle track, Rectangle text)
    {
        Rectangle client = Control.ClientRectangle;
        if (string.IsNullOrEmpty(Control.Text) || text.Width <= 0)
        {
            return Rectangle.Intersect(Rectangle.Inflate(track, 2, 2), client);
        }

        Rectangle focus = LayoutUtils.Align(MeasureText(), text, Control.TextAlign);
        focus.Intersect(text);
        focus.Inflate(1, 0);
        return Rectangle.Intersect(focus, client);
    }

    private Size MeasureText()
        => string.IsNullOrEmpty(Control.Text)
            ? Size.Empty
            : TextRenderer.MeasureText(Control.Text, Control.Font, new Size(int.MaxValue, int.MaxValue), CreateTextFormatFlags() & ~TextFormatFlags.WordBreak);

    /// <summary>The font size over the default font size: a larger font makes a larger switch (never smaller).</summary>
    private float FontScale
    {
        get
        {
            int reference = Control.LogicalToDeviceUnits(System.Windows.Forms.Control.DefaultFont.Height);
            return reference > 0 ? Math.Max(1f, Control.Font.Height / (float)reference) : 1f;
        }
    }

    private int Scale(int value, float scale) => Control.LogicalToDeviceUnits((int)Math.Round(value * scale));

    private Size Scale(Size value, float scale) => new(Scale(value.Width, scale), Scale(value.Height, scale));

    private static int Lerp(int from, int to, double amount, float scale) => (int)Math.Round((from + ((to - from) * amount)) * scale);

    /// <summary>The geometry of the switch in device pixels.</summary>
    internal readonly record struct Metrics(Size Track, Padding ThumbArea, int TextGap, int Edge, float Scale);
}
