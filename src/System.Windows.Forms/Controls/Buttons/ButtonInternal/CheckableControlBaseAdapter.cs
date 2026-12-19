// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Drawing;

namespace System.Windows.Forms.ButtonInternal;

/// <summary>
///  Common class for <see cref="RadioButtonBaseAdapter"/> and <see cref="CheckBoxBaseAdapter"/>.
/// </summary>
internal abstract class CheckableControlBaseAdapter : ButtonBaseAdapter
{
    private const int StandardCheckSize = 13;
    private ButtonBaseAdapter? _buttonAdapter;

    internal CheckableControlBaseAdapter(ButtonBase control) : base(control)
    {
    }

    protected ButtonBaseAdapter ButtonAdapter => _buttonAdapter ??= CreateButtonAdapter();

    /// <summary>
    ///  NT: whether a <see cref="FlatStyle.Flat"/> or <see cref="FlatStyle.Popup"/> check box or radio button is drawn
    ///  with the theme (<see cref="DrawThemedFlatCheck"/>): with visual styles, unless the application set the
    ///  <see cref="Control.ForeColor"/>, which colors the check of the classic flat drawing.
    /// </summary>
    internal bool UsesThemedFlatCheck
        => Application.RenderWithVisualStyles
            && !SystemInformation.HighContrast
            && Control.ForeColor == SystemColors.ControlText;

    /// <summary>
    ///  NT: the check box (<c>BUTTON/3</c>) or radio button (<c>BUTTON/2</c>) of the theme in its state, at the size of
    ///  the flat check (its glyph and corners scaled with it, so the layout of upstream is kept). Without
    ///  <paramref name="themeEdge"/> a 3D edge of the theme (classic) is drawn flat, in the frame color when enabled:
    ///  Flat always, Popup until the mouse is over it.
    /// </summary>
    internal void DrawThemedFlatCheck(Graphics g, Rectangle bounds, bool hot, bool pressed, bool themeEdge)
    {
        (int part, int checkedStates) = Control switch
        {
            CheckBox checkBox => (3, checkBox.CheckState switch { CheckState.Checked => 4, CheckState.Indeterminate => 8, _ => 0 }),
            RadioButton radioButton => (2, radioButton.Checked ? 4 : 0),
            _ => (3, 0),
        };

        int state = checkedStates + (!Control.Enabled ? 4 : pressed ? 3 : hot ? 2 : 1);
        NTPartStyle style = NTVisualStyles.GetStyle("BUTTON", part, state);
        int size = Math.Min(bounds.Width, bounds.Height);
        float scale = style.Size is { Width: > 0 } themeSize ? size / (float)themeSize.Width : 1f;
        bool flatten = !themeEdge && style.EdgeStyle is not (null or NTEdgeStyle.Flat);
        style = style.MergeWith(new NTPartStyle
        {
            Size = new Size(size, size),
            FixedSize = true,
            GlyphSize = style.GlyphSize is > 0 and int glyphSize ? Math.Max(1, (int)Math.Round(glyphSize * scale)) : null,
            Radius = style.Radius is > 0 and int radius ? Math.Max(1, (int)Math.Round(radius * scale)) : null,
            EdgeStyle = flatten ? NTEdgeStyle.Flat : null,
            Border = flatten && Control.Enabled ? "@WindowFrame" : null,
        });

        NTThemePainter.Draw(g, NTTheme.Current, style, bounds);
    }

    internal override Size GetPreferredSizeCore(Size proposedSize)
    {
        if (Appearance == Appearance.Button)
        {
            return ButtonAdapter.GetPreferredSizeCore(proposedSize);
        }

        LayoutOptions? options = default;
        using (var screen = ButtonGdiCache.GetScreenHdc())
        using (PaintEventArgs pe = new(screen, clipRect: default))
        {
            options = Layout(pe);
        }

        return options.GetPreferredSizeCore(proposedSize);
    }

    protected abstract ButtonBaseAdapter CreateButtonAdapter();

    private Appearance Appearance
    {
        get
        {
            if (Control is CheckBox checkBox)
            {
                return checkBox.Appearance;
            }

            if (Control is RadioButton radioButton)
            {
                return radioButton.Appearance;
            }

            Debug.Fail($"Unexpected control type '{Control.GetType().FullName}'");
            return Appearance.Normal;
        }
    }

    internal override LayoutOptions CommonLayout()
    {
        LayoutOptions layout = base.CommonLayout();
        layout.GrowBorderBy1PxWhenDefault = false;
        layout.BorderSize = 0;
        layout.PaddingSize = 0;
        layout.MaxFocus = false;
        layout.FocusOddEvenFixup = true;
        layout.CheckSize = StandardCheckSize;
        return layout;
    }

    internal double GetDpiScaleRatio() => GetDpiScaleRatio(Control);

    internal static double GetDpiScaleRatio(Control? control) =>

        (control is not null && control.IsHandleCreated ? control.DeviceDpi : ScaleHelper.InitialSystemDpi)
            / (double)ScaleHelper.OneHundredPercentLogicalDpi;
}
