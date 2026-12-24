// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.ComponentModel;
using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
///  Represents a common dialog box that displays available colors along with controls that allow the user to
///  define custom colors.
/// </summary>
/// <remarks>
///  <para>
///   WinForms-NT: the ChooseColor dialog as a managed form (<see cref="NTColorDialogForm"/>): the 48 basic colors,
///   16 custom colors and, when opened, the hue/saturation spectrum, the luminance bar and the HSL/RGB boxes.
///  </para>
/// </remarks>
[DefaultProperty(nameof(Color))]
[SRDescription(nameof(SR.DescriptionColorDialog))]
public class ColorDialog : CommonDialog
{
    // CHOOSECOLOR flags.
    private const int CC_FULLOPEN = 0x00000002;
    private const int CC_PREVENTFULLOPEN = 0x00000004;
    private const int CC_SHOWHELP = 0x00000008;
    private const int CC_SOLIDCOLOR = 0x00000080;
    private const int CC_ANYCOLOR = 0x00000100;

    private int _options;
    private readonly int[] _customColors = new int[16];
    private Color _color;

    /// <summary>
    ///  Initializes a new instance of the <see cref="ColorDialog"/> class.
    /// </summary>
    public ColorDialog() => Reset();

    /// <summary>
    ///  Gets or sets a value indicating whether the user can use the dialog box to define custom colors.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(true)]
    [SRDescription(nameof(SR.CDallowFullOpenDescr))]
    public virtual bool AllowFullOpen
    {
        get => !GetOption(CC_PREVENTFULLOPEN);
        set => SetOption(CC_PREVENTFULLOPEN, !value);
    }

    /// <summary>
    ///  Gets or sets a value indicating whether the dialog box displays all available colors in the set of basic
    ///  colors.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(false)]
    [SRDescription(nameof(SR.CDanyColorDescr))]
    public virtual bool AnyColor
    {
        get => GetOption(CC_ANYCOLOR);
        set => SetOption(CC_ANYCOLOR, value);
    }

    /// <summary>
    ///  Gets or sets the color selected by the user.
    /// </summary>
    [SRCategory(nameof(SR.CatData))]
    [SRDescription(nameof(SR.CDcolorDescr))]
    [Design.DesignerActionList]
    public Color Color
    {
        get => _color;
        set => _color = !value.IsEmpty ? value : Color.Black;
    }

    /// <summary>
    ///  Gets or sets the set of custom colors shown in the dialog box (COLORREF values, 0x00BBGGRR).
    /// </summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.CDcustomColorsDescr))]
    [AllowNull]
    public int[] CustomColors
    {
        get => (int[])_customColors.Clone();
        set
        {
            Array.Fill(_customColors, 0x00FFFFFF);
            if (value is not null && value.Length > 0)
            {
                Array.Copy(value, _customColors, Math.Min(_customColors.Length, value.Length));
            }
        }
    }

    /// <summary>
    ///  Gets or sets a value indicating whether the controls used to create custom colors are visible when the
    ///  dialog box is opened.
    /// </summary>
    [SRCategory(nameof(SR.CatAppearance))]
    [DefaultValue(false)]
    [SRDescription(nameof(SR.CDfullOpenDescr))]
    public virtual bool FullOpen
    {
        get => GetOption(CC_FULLOPEN);
        set => SetOption(CC_FULLOPEN, value);
    }

    /// <summary>
    ///  Our HINSTANCE from Windows. WinForms-NT: zero.
    /// </summary>
    protected virtual IntPtr Instance => IntPtr.Zero;

    /// <summary>
    ///  Returns our CHOOSECOLOR options.
    /// </summary>
    protected virtual int Options => _options;

    /// <summary>
    ///  Gets or sets a value indicating whether a Help button appears in the color dialog box.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(false)]
    [SRDescription(nameof(SR.CDshowHelpDescr))]
    public virtual bool ShowHelp
    {
        get => GetOption(CC_SHOWHELP);
        set => SetOption(CC_SHOWHELP, value);
    }

    /// <summary>
    ///  Gets or sets a value indicating whether the dialog box will restrict users to selecting solid colors only.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(false)]
    [SRDescription(nameof(SR.CDsolidColorOnlyDescr))]
    public virtual bool SolidColorOnly
    {
        get => GetOption(CC_SOLIDCOLOR);
        set => SetOption(CC_SOLIDCOLOR, value);
    }

    private bool GetOption(int option) => (_options & option) != 0;

    /// <summary>
    ///  Resets all options to their default values, the last selected color to black, and the custom colors to
    ///  their default values.
    /// </summary>
    public override void Reset()
    {
        _options = 0;
        _color = Color.Black;
        CustomColors = null;
    }

    private void ResetColor() => Color = Color.Black;

    /// <summary>
    ///  Shows the managed color dialog.
    /// </summary>
    protected override bool RunDialog(IntPtr hwndOwner) => NTRunSession(hwndOwner);

    private protected override NTDialogSession? NTCreateSession()
    {
        // AllowFullOpen takes precedence over FullOpen (like WinForms, unlike ChooseColor).
        NTColorDialogForm form = new(this, _color, _customColors, AllowFullOpen && FullOpen, AllowFullOpen, ShowHelp);
        return new NTDialogSession(form, ok =>
        {
            if (!ok)
            {
                return false;
            }

            // ChooseColor returns a COLORREF: the color loses its name.
            Color result = form.NTSelectedColor;
            _color = Color.FromArgb(result.R, result.G, result.B);
            form.NTCustomColors.CopyTo(_customColors, 0);
            return true;
        });
    }

    private void SetOption(int option, bool value)
    {
        if (value)
        {
            _options |= option;
        }
        else
        {
            _options &= ~option;
        }
    }

    private bool ShouldSerializeColor() => !Color.Equals(Color.Black);

    /// <summary>
    ///  Provides a string version of this object.
    /// </summary>
    public override string ToString() => $"{base.ToString()},  Color: {Color}";
}
