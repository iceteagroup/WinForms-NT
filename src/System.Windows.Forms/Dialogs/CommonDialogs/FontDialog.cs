// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.ComponentModel;
using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
///  Represents a common dialog box that displays a list of fonts that are currently installed on the system.
/// </summary>
/// <remarks>
///  <para>
///   WinForms-NT: the ChooseFont dialog as a managed form (<see cref="NTFontDialogForm"/>). The families are the
///   installed ones plus the WinForms-NT families (Selawik, the substitute of Segoe UI). Scripts are not
///   enumerated (the script box shows "Western"); <see cref="AllowVectorFonts"/>, <see cref="AllowVerticalFonts"/>
///   and <see cref="AllowSimulations"/> have no effect.
///  </para>
/// </remarks>
[DefaultEvent(nameof(Apply))]
[DefaultProperty(nameof(Font))]
[SRDescription(nameof(SR.DescriptionFontDialog))]
public class FontDialog : CommonDialog
{
    /// <summary>
    ///  Occurs when the user clicks the Apply button in the font dialog box.
    /// </summary>
    protected static readonly object EventApply = new();

    // CHOOSEFONT flags.
    private const int CF_SCREENFONTS = 0x00000001;
    private const int CF_SHOWHELP = 0x00000004;
    private const int CF_EFFECTS = 0x00000100;
    private const int CF_APPLY = 0x00000200;
    private const int CF_SCRIPTSONLY = 0x00000400;
    private const int CF_NOVECTORFONTS = 0x00000800;
    private const int CF_NOSIMULATIONS = 0x00001000;
    private const int CF_FIXEDPITCHONLY = 0x00004000;
    private const int CF_FORCEFONTEXIST = 0x00010000;
    private const int CF_TTONLY = 0x00040000;
    private const int CF_SELECTSCRIPT = 0x00400000;
    private const int CF_NOVERTFONTS = 0x01000000;

    private const int DefaultMinSize = 0;
    private const int DefaultMaxSize = 0;

    private int _options;
    private Font? _font;
    private Color _color;
    private int _minSize = DefaultMinSize;
    private int _maxSize = DefaultMaxSize;
    private bool _usingDefaultIndirectColor;

    /// <summary>
    ///  Initializes a new instance of the <see cref="FontDialog"/> class.
    /// </summary>
    public FontDialog() => Reset();

    /// <summary>
    ///  Gets or sets a value indicating whether the dialog box allows graphics device interface (GDI) font
    ///  simulations.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(true)]
    [SRDescription(nameof(SR.FnDallowSimulationsDescr))]
    public bool AllowSimulations
    {
        get => !GetOption(CF_NOSIMULATIONS);
        set => SetOption(CF_NOSIMULATIONS, !value);
    }

    /// <summary>
    ///  Gets or sets a value indicating whether the dialog box allows vector font selections.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(true)]
    [SRDescription(nameof(SR.FnDallowVectorFontsDescr))]
    public bool AllowVectorFonts
    {
        get => !GetOption(CF_NOVECTORFONTS);
        set => SetOption(CF_NOVECTORFONTS, !value);
    }

    /// <summary>
    ///  Gets or sets a value indicating whether the dialog box displays both vertical and horizontal fonts or only
    ///  horizontal fonts.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(true)]
    [SRDescription(nameof(SR.FnDallowVerticalFontsDescr))]
    public bool AllowVerticalFonts
    {
        get => !GetOption(CF_NOVERTFONTS);
        set => SetOption(CF_NOVERTFONTS, !value);
    }

    /// <summary>
    ///  Gets or sets a value indicating whether the user can change the character set specified in the Script
    ///  combo box to display a character set other than the one currently displayed.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(true)]
    [SRDescription(nameof(SR.FnDallowScriptChangeDescr))]
    public bool AllowScriptChange
    {
        get => !GetOption(CF_SELECTSCRIPT);
        set => SetOption(CF_SELECTSCRIPT, !value);
    }

    /// <summary>
    ///  Gets or sets a value indicating the selected font color.
    /// </summary>
    [SRCategory(nameof(SR.CatData))]
    [SRDescription(nameof(SR.FnDcolorDescr))]
    [DefaultValue(typeof(Color), "Black")]
    public Color Color
    {
        get => !_usingDefaultIndirectColor ? _color : ColorTranslator.FromWin32(ColorTranslator.ToWin32(_color));
        set
        {
            if (!value.IsEmpty)
            {
                _color = value;
                _usingDefaultIndirectColor = false;
            }
            else
            {
                _color = SystemColors.ControlText;
                _usingDefaultIndirectColor = true;
            }
        }
    }

    /// <summary>
    ///  Gets or sets a value indicating whether the dialog box allows only the selection of fixed-pitch fonts.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(false)]
    [SRDescription(nameof(SR.FnDfixedPitchOnlyDescr))]
    public bool FixedPitchOnly
    {
        get => GetOption(CF_FIXEDPITCHONLY);
        set => SetOption(CF_FIXEDPITCHONLY, value);
    }

    /// <summary>
    ///  Gets or sets a value indicating the selected font.
    /// </summary>
    [SRCategory(nameof(SR.CatData))]
    [SRDescription(nameof(SR.FnDfontDescr))]
    [Design.DesignerActionList]
    public Font Font
    {
        get
        {
            Font? result = _font ?? Control.DefaultFont;
            float actualSize = result.SizeInPoints;

            if (_minSize != DefaultMinSize && actualSize < MinSize)
            {
                result = new Font(result.FontFamily, MinSize, result.Style, GraphicsUnit.Point).CopyTextSettings(result);
            }

            if (_maxSize != DefaultMaxSize && actualSize > MaxSize)
            {
                result = new Font(result.FontFamily, MaxSize, result.Style, GraphicsUnit.Point).CopyTextSettings(result);
            }

            return result;
        }
        set => _font = value;
    }

    /// <summary>
    ///  Gets or sets a value indicating whether the dialog box specifies an error condition if the user attempts
    ///  to select a font or style that does not exist.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(false)]
    [SRDescription(nameof(SR.FnDfontMustExistDescr))]
    public bool FontMustExist
    {
        get => GetOption(CF_FORCEFONTEXIST);
        set => SetOption(CF_FORCEFONTEXIST, value);
    }

    /// <summary>
    ///  Gets or sets the maximum point size a user can select.
    /// </summary>
    [SRCategory(nameof(SR.CatData))]
    [DefaultValue(DefaultMaxSize)]
    [SRDescription(nameof(SR.FnDmaxSizeDescr))]
    public int MaxSize
    {
        get => _maxSize;
        set
        {
            if (value < 0)
            {
                value = 0;
            }

            _maxSize = value;

            if (_maxSize > 0 && _maxSize < _minSize)
            {
                _minSize = _maxSize;
            }
        }
    }

    /// <summary>
    ///  Gets or sets a value indicating the minimum point size a user can select.
    /// </summary>
    [SRCategory(nameof(SR.CatData))]
    [DefaultValue(DefaultMinSize)]
    [SRDescription(nameof(SR.FnDminSizeDescr))]
    public int MinSize
    {
        get => _minSize;
        set
        {
            if (value < 0)
            {
                value = 0;
            }

            _minSize = value;

            if (_maxSize > 0 && _maxSize < _minSize)
            {
                _maxSize = _minSize;
            }
        }
    }

    /// <summary>
    ///  Gets the CHOOSEFONT options.
    /// </summary>
    protected int Options => _options;

    /// <summary>
    ///  Gets or sets a value indicating whether the dialog box allows selection of fonts for all non-OEM and Symbol
    ///  character sets, as well as the ANSI character set.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(false)]
    [SRDescription(nameof(SR.FnDscriptsOnlyDescr))]
    public bool ScriptsOnly
    {
        get => GetOption(CF_SCRIPTSONLY);
        set => SetOption(CF_SCRIPTSONLY, value);
    }

    /// <summary>
    ///  Gets or sets a value indicating whether the dialog box contains an Apply button.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(false)]
    [SRDescription(nameof(SR.FnDshowApplyDescr))]
    public bool ShowApply
    {
        get => GetOption(CF_APPLY);
        set => SetOption(CF_APPLY, value);
    }

    /// <summary>
    ///  Gets or sets a value indicating whether the dialog box displays the color choice.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(false)]
    [SRDescription(nameof(SR.FnDshowColorDescr))]
    public bool ShowColor { get; set; }

    /// <summary>
    ///  Gets or sets a value indicating whether the dialog box contains controls that allow the user to specify
    ///  strikethrough, underline, and text color options.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(true)]
    [SRDescription(nameof(SR.FnDshowEffectsDescr))]
    public bool ShowEffects
    {
        get => GetOption(CF_EFFECTS);
        set => SetOption(CF_EFFECTS, value);
    }

    /// <summary>
    ///  Gets or sets a value indicating whether the dialog box displays a Help button.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(false)]
    [SRDescription(nameof(SR.FnDshowHelpDescr))]
    public bool ShowHelp
    {
        get => GetOption(CF_SHOWHELP);
        set => SetOption(CF_SHOWHELP, value);
    }

    /// <summary>
    ///  Occurs when the user clicks the Apply button in the font dialog box.
    /// </summary>
    [SRDescription(nameof(SR.FnDapplyDescr))]
    public event EventHandler? Apply
    {
        add => Events.AddHandler(EventApply, value);
        remove => Events.RemoveHandler(EventApply, value);
    }

    private bool GetOption(int option) => (_options & option) != 0;

    /// <summary>
    ///  Specifies the common dialog box hook procedure. WinForms-NT: never called.
    /// </summary>
    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    protected override IntPtr HookProc(IntPtr hWnd, int msg, IntPtr wparam, IntPtr lparam) => IntPtr.Zero;

    /// <summary>
    ///  Raises the <see cref="Apply"/> event.
    /// </summary>
    protected virtual void OnApply(EventArgs e) => (Events[EventApply] as EventHandler)?.Invoke(this, e);

    /// <summary>The Apply button: the dialog's current choice becomes the dialog's Font/Color, then Apply.</summary>
    internal void NTApply(Font font, Color color)
    {
        UpdateFont(font);
        UpdateColor(color);
        try
        {
            OnApply(EventArgs.Empty);
        }
        catch (Exception e) when (!e.IsCriticalException())
        {
            Application.OnThreadException(e);
        }
    }

    /// <summary>
    ///  Resets all dialog box options to their default values.
    /// </summary>
    public override void Reset()
    {
        _options = CF_SCREENFONTS | CF_EFFECTS;
        _font = null;
        _color = SystemColors.ControlText;
        _usingDefaultIndirectColor = true;
        ShowColor = false;
        _minSize = DefaultMinSize;
        _maxSize = DefaultMaxSize;
        SetOption(CF_TTONLY, true);
    }

    private void ResetFont() => _font = null;

    /// <summary>
    ///  Shows the managed font dialog.
    /// </summary>
    protected override bool RunDialog(IntPtr hWndOwner) => NTRunSession(hWndOwner);

    private protected override NTDialogSession? NTCreateSession()
    {
        NTFontDialogForm form = new(this, Font, ShowColor || ShowEffects ? Color : SystemColors.ControlText);
        return new NTDialogSession(form, ok =>
        {
            if (!ok)
            {
                return false;
            }

            UpdateFont(form.NTSelectedFont);
            UpdateColor(form.NTSelectedColor);
            return true;
        });
    }

    internal void SetOption(int option, bool value)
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

    private bool ShouldSerializeFont() => !Font.Equals(Control.DefaultFont);

    /// <summary>
    ///  Retrieves a string that includes the name of the current font selected in the dialog box.
    /// </summary>
    public override string ToString() => $"{base.ToString()},  Font: {Font}";

    private void UpdateColor(Color color)
    {
        if (_color != color)
        {
            _color = color;
            _usingDefaultIndirectColor = false;
        }
    }

    private void UpdateFont(Font font) => _font = ControlPaint.FontInPoints(font);
}
