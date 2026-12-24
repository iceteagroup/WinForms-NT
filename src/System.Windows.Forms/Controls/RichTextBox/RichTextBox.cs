// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.
// Public API from Windows Forms (Licensed to the .NET Foundation under the MIT license).

using System.ComponentModel;
using System.Drawing;
using System.Text;

namespace System.Windows.Forms;

/// <summary>
///  Represents a Windows rich text box control.
/// </summary>
/// <remarks>
///  <para>
///   WinForms-NT: the rich text engine is managed (<see cref="NTRichTextEditor"/> over an <see cref="NTRichDocument"/>):
///   character and paragraph formatting, lists, tables, pictures and links, read and written as RTF and HTML, with
///   RichEdit's text conventions (a paragraph ends with "\n"). An optional formatting toolbar and the
///   <see cref="Html"/> property come from the Wisej.NET RichTextBox (see docs/RICHTEXTBOX.md). OLE objects other than
///   PNG and JPEG pictures are not supported.
///  </para>
/// </remarks>
[Docking(DockingBehavior.Ask)]
[Designer($"System.Windows.Forms.Design.RichTextBoxDesigner, {Assemblies.SystemDesign}")]
[SRDescription(nameof(SR.DescriptionRichTextBox))]
[ToolboxItem(true)]
public partial class RichTextBox : TextBoxBase
{
    private static readonly object s_hscrollEvent = new();
    private static readonly object s_linkActivateEvent = new();
    private static readonly object s_imeChangeEvent = new();
    private static readonly object s_protectedEvent = new();
    private static readonly object s_requestSizeEvent = new();
    private static readonly object s_selectionChangeEvent = new();
    private static readonly object s_vscrollEvent = new();

    private bool _allowDrop;
    private bool _autoWordSelection;
    private int _bulletIndent;
    private bool _detectUrls = true;
    private bool _enableAutoDragDrop;
    private RichTextBoxLanguageOptions _languageOption = RichTextBoxLanguageOptions.AutoFont | RichTextBoxLanguageOptions.DualFont;
    private bool _richTextShortcutsEnabled = true;
    private int _rightMargin;
    private RichTextBoxScrollBars _scrollBars = RichTextBoxScrollBars.Both;
    private bool _showSelectionMargin;
    private float _zoomFactor = 1.0f;

    /// <summary>
    ///  Constructs a new RichTextBox.
    /// </summary>
    public RichTextBox()
    {
        MaxLength = int.MaxValue;
        Multiline = true;
        AutoSize = false;
    }

    [Browsable(false)]
    public override bool AllowDrop
    {
        get => _allowDrop;
        set => _allowDrop = value;
    }

    [DefaultValue(false)]
    [RefreshProperties(RefreshProperties.Repaint)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
    public override bool AutoSize
    {
        get => base.AutoSize;
        set => base.AutoSize = value;
    }

    /// <summary>
    ///  Controls whether whether mouse selection snaps to whole words.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(false)]
    [SRDescription(nameof(SR.RichTextBoxAutoWordSelection))]
    public bool AutoWordSelection
    {
        get => _autoWordSelection;
        set
        {
            _autoWordSelection = value;
            NTRich.AutoWordSelection = value;
        }
    }

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public override Image? BackgroundImage
    {
        get => base.BackgroundImage;
        set => base.BackgroundImage = value;
    }

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public new event EventHandler? BackgroundImageChanged
    {
        add => base.BackgroundImageChanged += value;
        remove => base.BackgroundImageChanged -= value;
    }

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public override ImageLayout BackgroundImageLayout
    {
        get => base.BackgroundImageLayout;
        set => base.BackgroundImageLayout = value;
    }

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public new event EventHandler? BackgroundImageLayoutChanged
    {
        add => base.BackgroundImageLayoutChanged += value;
        remove => base.BackgroundImageLayoutChanged -= value;
    }

    /// <summary>
    ///  Returns the amount of indent used in a RichTextBox control when
    ///  SelectionBullet is set to true.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(0)]
    [Localizable(true)]
    [SRDescription(nameof(SR.RichTextBoxBulletIndent))]
    public int BulletIndent
    {
        get => _bulletIndent;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            _bulletIndent = value;
            NTRich.BulletIndent = value;
        }
    }

    /// <summary>
    ///  Whether or not there are actions that can be Redone on the RichTextBox control.
    /// </summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.RichTextBoxCanRedoDescr))]
    public bool CanRedo => IsHandleCreated && NTRich.CanRedo;

    /// <summary>Not used: kept for source compatibility (no RichEdit window).</summary>
    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    protected override CreateParams CreateParams => base.CreateParams;

    /// <summary>
    ///  Controls whether or not the rich edit control will automatically highlight URLs.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(true)]
    [SRDescription(nameof(SR.RichTextBoxDetectURLs))]
    public bool DetectUrls
    {
        get => _detectUrls;
        set
        {
            _detectUrls = value;
            NTRich.DetectUrls = value;
        }
    }

    protected override Size DefaultSize => new(100, 96);

    /// <summary>
    ///  Gets or sets a value indicating whether automatic drag drop is enabled.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(false)]
    [SRDescription(nameof(SR.RichTextBoxEnableAutoDragDrop))]
    public bool EnableAutoDragDrop
    {
        get => _enableAutoDragDrop;
        set => _enableAutoDragDrop = value;
    }

    public override Color ForeColor
    {
        get => base.ForeColor;
        set => base.ForeColor = value;
    }

    [AllowNull]
    public override Font Font
    {
        get => base.Font;
        set => base.Font = value;
    }

    /// <summary>
    ///  Sets or gets the rich text box control' language option.
    /// </summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public RichTextBoxLanguageOptions LanguageOption
    {
        get => _languageOption;
        set => _languageOption = value;
    }

    [DefaultValue(int.MaxValue)]
    public override int MaxLength
    {
        get => base.MaxLength;
        set => base.MaxLength = value;
    }

    [DefaultValue(true)]
    public override bool Multiline
    {
        get => base.Multiline;
        set => base.Multiline = value;
    }

    /// <summary>
    ///  Returns the name of the action that will be performed if the user Redo's their last Undone operation.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.RichTextBoxRedoActionNameDescr))]
    public string RedoActionName => CanRedo ? NTUndoNames.Localize(NTRich.RedoName) : string.Empty;

    [DefaultValue(true)]
    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public bool RichTextShortcutsEnabled
    {
        get => _richTextShortcutsEnabled;
        set
        {
            _richTextShortcutsEnabled = value;
            NTRich.RichShortcutsEnabled = value;
        }
    }

    /// <summary>
    ///  The right margin of a RichTextBox control.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(0)]
    [Localizable(true)]
    [SRDescription(nameof(SR.RichTextBoxRightMargin))]
    public int RightMargin
    {
        get => _rightMargin;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            if (_rightMargin != value)
            {
                _rightMargin = value;
                NTRich.RightMargin = value;
                NTUpdateScrollBarVisibility();
            }
        }
    }

    /// <summary>
    ///  The text of a RichTextBox control, including all Rtf codes.
    /// </summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.RichTextBoxRTF))]
    [RefreshProperties(RefreshProperties.All)]
    public string? Rtf
    {
        get
        {
            if (!IsHandleCreated)
            {
                if (NTRich.TextLength == 0 && !IsDisposed)
                {
                    // Without a handle and without text: the value assigned (RichTextBox._textRtf, null by default).
                    return _ntRtf;
                }

                if (!NTForceHandle())
                {
                    return _ntRtf;
                }
            }

            return NTRich.GetRtf();
        }

        set
        {
            value ??= string.Empty;
            if (!NTForceHandle())
            {
                _ntRtf = value;
                return;
            }

            if (value.Length > 0 && !value.StartsWith("{\\rtf", StringComparison.Ordinal))
            {
                throw new ArgumentException(SR.InvalidFileFormat);
            }

            NTSetDocument(value.Length == 0 ? new NTRichDocument(NTRich.BaseFormat) : RichTextConverter.RtfToDocument(value, NTRich.BaseFormat));
        }
    }

    /// <summary>
    ///  The current scrollbar settings for a multi-line rich edit control.
    /// </summary>
    [SRCategory(nameof(SR.CatAppearance))]
    [DefaultValue(RichTextBoxScrollBars.Both)]
    [Localizable(true)]
    [SRDescription(nameof(SR.RichTextBoxScrollBars))]
    public RichTextBoxScrollBars ScrollBars
    {
        get => _scrollBars;
        set
        {
            SourceGenerated.EnumValidator.Validate(value);
            if (_scrollBars != value)
            {
                _scrollBars = value;
                NTUpdateScrollBarVisibility();
            }
        }
    }

    /// <summary>
    ///  The alignment of the paragraphs in a RichTextBox control.
    /// </summary>
    [DefaultValue(HorizontalAlignment.Left)]
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.RichTextBoxSelAlignment))]
    public HorizontalAlignment SelectionAlignment
    {
        get
        {
            if (!NTForceHandle())
            {
                return HorizontalAlignment.Left;
            }

            // Mixed alignments (and justified paragraphs) read as Left, like RichEdit's PARAFORMAT without PFM_ALIGNMENT.
            return NTCommonParagraph(f => f.Alignment) switch
            {
                (true, NTRichAlignment.Center) => HorizontalAlignment.Center,
                (true, NTRichAlignment.Right) => HorizontalAlignment.Right,
                _ => HorizontalAlignment.Left,
            };
        }
        set
        {
            SourceGenerated.EnumValidator.Validate(value);
            if (!NTForceHandle())
            {
                return;
            }

            NTRichAlignment alignment = value switch
            {
                HorizontalAlignment.Center => NTRichAlignment.Center,
                HorizontalAlignment.Right => NTRichAlignment.Right,
                _ => NTRichAlignment.Left,
            };

            NTRich.FormatSelectionParagraphs(f => f with { Alignment = alignment });
        }
    }

    /// <summary>
    ///  Determines if a paragraph in the RichTextBox control contains the current selection or insertion point
    ///  has the bullet style.
    /// </summary>
    [DefaultValue(false)]
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.RichTextBoxSelBullet))]
    public bool SelectionBullet
    {
        get => NTForceHandle() && NTCommonParagraph(f => f.Numbering) is (true, NTRichNumbering.Bullet);
        set
        {
            if (!NTForceHandle())
            {
                return;
            }

            // RichEdit: PFN_BULLET with dxOffset = BulletIndent, or no numbering and no offset.
            int indent = _bulletIndent;
            NTRich.FormatSelectionParagraphs(f => value
                ? f with { Numbering = NTRichNumbering.Bullet, LeftIndent = f.StartIndent + indent, FirstLineIndent = -indent }
                : f with { Numbering = NTRichNumbering.None, LeftIndent = f.StartIndent, FirstLineIndent = 0 });
        }
    }

    /// <summary>
    ///  Determines whether text in the RichTextBox control appears on the baseline (normal), as a superscript above
    ///  the baseline, or as a subscript below the baseline.
    /// </summary>
    [DefaultValue(0)]
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.RichTextBoxSelCharOffset))]
    public int SelectionCharOffset
    {
        get => NTForceHandle() && NTCommonChar(f => f.Offset) is (true, int offset) ? offset : 0;
        set
        {
            if (value is > 2000 or < -2000)
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, string.Format(SR.InvalidBoundArgument, nameof(SelectionCharOffset), value, -2000, 2000));
            }

            if (NTForceHandle())
            {
                NTRich.FormatSelection(f => f with { Offset = value });
            }
        }
    }

    /// <summary>
    ///  The color of the currently selected text in the RichTextBox control.
    /// </summary>
    /// <remarks>
    ///  <para><see cref="Color.Empty"/> when the selection has several colors.</para>
    /// </remarks>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.RichTextBoxSelColor))]
    public Color SelectionColor
    {
        get => NTForceHandle() && NTCommonChar(f => f.ForeColor) is (true, Color color) ? NTPublicColor(color.IsEmpty ? ForeColor : color) : Color.Empty;
        set
        {
            if (NTForceHandle())
            {
                NTRich.FormatSelection(f => f with { ForeColor = value });
            }
        }
    }

    /// <summary>
    ///  Background color of the currently selected text in the RichTextBox control.
    /// </summary>
    /// <remarks>
    ///  <para><see cref="Color.Empty"/> when the selection has several background colors.</para>
    /// </remarks>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.RichTextBoxSelBackColor))]
    public Color SelectionBackColor
    {
        get
        {
            if (!IsHandleCreated)
            {
                return _ntSelectionBackColor;
            }

            return NTCommonChar(f => f.BackColor) is (true, Color color) ? color.IsEmpty ? BackColor : NTPublicColor(color) : Color.Empty;
        }

        set
        {
            _ntSelectionBackColor = value;
            if (IsHandleCreated)
            {
                NTRich.FormatSelection(f => f with { BackColor = value == BackColor ? Color.Empty : value });
            }
        }
    }

    /// <summary>
    ///  The font used to display the currently selected text or the characters(s) immediately following the
    ///  insertion point in the RichTextBox control.
    /// </summary>
    /// <remarks>
    ///  <para><see langword="null"/> when the selection has several font names or sizes.</para>
    /// </remarks>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.RichTextBoxSelFont))]
    [DisallowNull]
    public Font? SelectionFont
    {
        get
        {
            if (!NTForceHandle() || NTCommonChar(f => f.FontFamily) is not (true, string family) || NTCommonChar(f => f.Size) is not (true, float size))
            {
                return null;
            }

            // Style bits that differ in the selection are left out (RichEdit's CHARFORMAT mask).
            FontStyle style = FontStyle.Regular;
            foreach (FontStyle bit in (ReadOnlySpan<FontStyle>)[FontStyle.Bold, FontStyle.Italic, FontStyle.Underline, FontStyle.Strikeout])
            {
                if (NTCommonChar(f => (f.Style & bit) != 0) is (true, true))
                {
                    style |= bit;
                }
            }

            return NTRichTextEditor.CreateFont(family, size, style);
        }
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (!NTForceHandle())
            {
                return;
            }

            NTRichTextEditor.RegisterFamily(value);
            NTRich.FormatSelection(f => f.WithFont(value));
        }
    }

    /// <summary>
    ///  The distance (in pixels) between the left edge of the first line of text in the selected paragraph(s)
    ///  (as specified by the SelectionIndent property) and the left edge of subsequent lines of text in the
    ///  same paragraph(s).
    /// </summary>
    [DefaultValue(0)]
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.RichTextBoxSelHangingIndent))]
    public int SelectionHangingIndent
    {
        get => NTForceHandle() && NTCommonParagraph(f => f.HangingIndent) is (true, int value) ? value : 0;
        set
        {
            if (NTForceHandle())
            {
                int hanging = NTTwipsRange(value);
                NTRich.FormatSelectionParagraphs(f => f with { LeftIndent = f.StartIndent + hanging, FirstLineIndent = -hanging });
            }
        }
    }

    /// <summary>
    ///  The distance (in pixels) between the left edge of the RichTextBox control and the left edge of the text
    ///  that is selected or added at the current insertion point.
    /// </summary>
    [DefaultValue(0)]
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.RichTextBoxSelIndent))]
    public int SelectionIndent
    {
        get => NTForceHandle() && NTCommonParagraph(f => f.StartIndent) is (true, int value) ? value : 0;
        set
        {
            if (NTForceHandle())
            {
                int indent = NTTwipsRange(value);
                NTRich.FormatSelectionParagraphs(f => f with { LeftIndent = indent + f.HangingIndent });
            }
        }
    }

    /// <summary>
    ///  Gets or sets the number of characters selected in the text box.
    /// </summary>
    [SRCategory(nameof(SR.CatAppearance))]
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.TextBoxSelectionLengthDescr))]
    public override int SelectionLength
    {
        get => base.SelectionLength;
        set => base.SelectionLength = value;
    }

    /// <summary>
    ///  true if the current selection prevents any changes to its contents.
    /// </summary>
    [DefaultValue(false)]
    [SRDescription(nameof(SR.RichTextBoxSelProtected))]
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool SelectionProtected
    {
        get => NTForceHandle() && NTCommonChar(f => f.Protected) is (true, true);
        set
        {
            if (NTForceHandle())
            {
                NTRich.FormatSelection(f => f with { Protected = value });
            }
        }
    }

    /// <summary>
    ///  The currently selected text of a RichTextBox control, including all Rtf codes.
    /// </summary>
    [DefaultValue("")]
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.RichTextBoxSelRTF))]
    [AllowNull]
    public string SelectedRtf
    {
        get => NTForceHandle() && SelectionLength > 0 ? NTRich.GetSelectedRtf() : string.Empty;
        set
        {
            if (!NTForceHandle())
            {
                return;
            }

            value ??= string.Empty;
            NTRichTextEditor editor = NTRich;
            if (value.StartsWith("{\\rtf", StringComparison.Ordinal))
            {
                editor.ReplaceRich(editor.SelectionStart, editor.SelectionEnd, RichTextConverter.RtfToDocument(value, editor.BaseFormat), canUndo: true);
            }
            else
            {
                editor.Replace(editor.SelectionStart, editor.SelectionLength, NTNormalizeLineBreaks(value));
            }
        }
    }

    /// <summary>
    ///  The distance (in pixels) between the right edge of the RichTextBox control and the right edge of the text
    ///  that is selected or added at the current insertion point.
    /// </summary>
    [DefaultValue(0)]
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.RichTextBoxSelRightIndent))]
    public int SelectionRightIndent
    {
        get => NTForceHandle() && NTCommonParagraph(f => f.RightIndent) is (true, int value) ? value : 0;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            if (!NTForceHandle())
            {
                return;
            }

            int right = NTTwipsRange(value);
            NTRich.FormatSelectionParagraphs(f => f with { RightIndent = right });
        }
    }

    /// <summary>
    ///  The absolute tab positions (in pixels) of text in a RichTextBox control.
    /// </summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.RichTextBoxSelTabs))]
    [AllowNull]
    public int[] SelectionTabs
    {
        get
        {
            if (!NTForceHandle())
            {
                return [];
            }

            NTRichTextEditor editor = NTRich;
            (int first, int last) = editor.SelectionParagraphs();
            int[] tabs = editor.Document.Paragraphs[first].Format.Tabs;
            for (int p = first + 1; p <= last; p++)
            {
                if (!editor.Document.Paragraphs[p].Format.Tabs.AsSpan().SequenceEqual(tabs))
                {
                    return [];
                }
            }

            return (int[])tabs.Clone();
        }
        set
        {
            value ??= [];
            if (value.Length > 32)
            {
                throw new ArgumentOutOfRangeException(nameof(value), SR.SelTabCountRange);
            }

            int[] tabs = [.. value];
            if (!NTForceHandle() || tabs.Any(t => t < 0 || t > int.MaxValue / 15))
            {
                return;
            }

            NTRich.FormatSelectionParagraphs(f => f with { Tabs = tabs });
        }
    }

    /// <summary>
    ///  The currently selected text of a RichTextBox control; consists of a zero length string if no characters
    ///  are selected.
    /// </summary>
    [DefaultValue("")]
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.RichTextBoxSelText))]
    [AllowNull]
    public override string SelectedText
    {
        get
        {
            NTForceHandle();
            return base.SelectedText;
        }

        set => base.SelectedText = NTNormalizeLineBreaks(value);
    }

    /// <summary>
    ///  The type of the current selection. The returned value is one of the values enumerated in
    ///  RichTextBoxSelectionType.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.RichTextBoxSelTypeDescr))]
    public RichTextBoxSelectionTypes SelectionType
    {
        get
        {
            int length = SelectionLength;
            if (length == 0)
            {
                return RichTextBoxSelectionTypes.Empty;
            }

            string selected = NTRich.Text.Substring(SelectionStart, length);
            int objects = selected.Count(c => c == NTRichRun.ObjectChar);
            int characters = selected.Length - objects;
            RichTextBoxSelectionTypes type = RichTextBoxSelectionTypes.Empty;
            if (characters > 0)
            {
                type |= RichTextBoxSelectionTypes.Text;
            }

            if (characters > 1)
            {
                type |= RichTextBoxSelectionTypes.MultiChar;
            }

            if (objects > 0)
            {
                type |= RichTextBoxSelectionTypes.Object;
            }

            if (objects > 1)
            {
                type |= RichTextBoxSelectionTypes.MultiObject;
            }

            return type;
        }
    }

    /// <summary>
    ///  Whether or not the left edge of the control will have a "selection margin" which can be used to select
    ///  entire lines.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(false)]
    [SRDescription(nameof(SR.RichTextBoxSelMargin))]
    public bool ShowSelectionMargin
    {
        get => _showSelectionMargin;
        set
        {
            if (_showSelectionMargin != value)
            {
                _showSelectionMargin = value;
                NTLayoutEditor();
                Invalidate();
            }
        }
    }

    [Localizable(true)]
    [RefreshProperties(RefreshProperties.All)]
    [AllowNull]
    [Design.DesignerActionList]
    public override string Text
    {
        get => base.Text;
        set => base.Text = NTNormalizeLineBreaks(value);
    }

    [Browsable(false)]
    public override int TextLength
    {
        get
        {
            NTForceHandle();
            return base.TextLength;
        }
    }

    /// <summary>
    ///  Returns the name of the action that will be undone if the user Undo's their last operation.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.RichTextBoxUndoActionNameDescr))]
    public string UndoActionName => CanUndo ? NTUndoNames.Localize(NTRich.UndoName) : string.Empty;

    /// <summary>
    ///  The current zoom level for the RichTextBox control. This may be between 1/64 and 64.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(1.0f)]
    [Localizable(true)]
    [SRDescription(nameof(SR.RichTextBoxZoomFactor))]
    public float ZoomFactor
    {
        get => _zoomFactor;
        set
        {
            if (!float.IsNaN(value))
            {
                ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(value, 0.015625f);
                ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(value, 64.0f);
            }

            if (float.IsNaN(value))
            {
                value = 1;
            }
            else if (IsHandleCreated)
            {
                value = (float)(Math.Round(value * 1000) / 1000);
            }

            if (_zoomFactor != value)
            {
                _zoomFactor = value;
                NTRich.Zoom = float.IsNaN(value) ? 1 : value;
                NTUpdateScrollBarVisibility();
            }
        }
    }

    [SRCategory(nameof(SR.CatBehavior))]
    [SRDescription(nameof(SR.RichTextBoxContentsResized))]
    public event ContentsResizedEventHandler? ContentsResized
    {
        add => Events.AddHandler(s_requestSizeEvent, value);
        remove => Events.RemoveHandler(s_requestSizeEvent, value);
    }

    [Browsable(false)]
    public new event DragEventHandler? DragDrop
    {
        add => base.DragDrop += value;
        remove => base.DragDrop -= value;
    }

    [Browsable(false)]
    public new event DragEventHandler? DragEnter
    {
        add => base.DragEnter += value;
        remove => base.DragEnter -= value;
    }

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public new event EventHandler? DragLeave
    {
        add => base.DragLeave += value;
        remove => base.DragLeave -= value;
    }

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public new event DragEventHandler? DragOver
    {
        add => base.DragOver += value;
        remove => base.DragOver -= value;
    }

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public new event GiveFeedbackEventHandler? GiveFeedback
    {
        add => base.GiveFeedback += value;
        remove => base.GiveFeedback -= value;
    }

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public new event QueryContinueDragEventHandler? QueryContinueDrag
    {
        add => base.QueryContinueDrag += value;
        remove => base.QueryContinueDrag -= value;
    }

    [SRCategory(nameof(SR.CatBehavior))]
    [SRDescription(nameof(SR.RichTextBoxHScroll))]
    public event EventHandler? HScroll
    {
        add => Events.AddHandler(s_hscrollEvent, value);
        remove => Events.RemoveHandler(s_hscrollEvent, value);
    }

    [SRCategory(nameof(SR.CatBehavior))]
    [SRDescription(nameof(SR.RichTextBoxLinkClick))]
    public event LinkClickedEventHandler? LinkClicked
    {
        add => Events.AddHandler(s_linkActivateEvent, value);
        remove => Events.RemoveHandler(s_linkActivateEvent, value);
    }

    [SRCategory(nameof(SR.CatBehavior))]
    [SRDescription(nameof(SR.RichTextBoxIMEChange))]
    public event EventHandler? ImeChange
    {
        add => Events.AddHandler(s_imeChangeEvent, value);
        remove => Events.RemoveHandler(s_imeChangeEvent, value);
    }

    [SRCategory(nameof(SR.CatBehavior))]
    [SRDescription(nameof(SR.RichTextBoxProtected))]
    public event EventHandler? Protected
    {
        add => Events.AddHandler(s_protectedEvent, value);
        remove => Events.RemoveHandler(s_protectedEvent, value);
    }

    [SRCategory(nameof(SR.CatBehavior))]
    [SRDescription(nameof(SR.RichTextBoxSelChange))]
    public event EventHandler? SelectionChanged
    {
        add => Events.AddHandler(s_selectionChangeEvent, value);
        remove => Events.RemoveHandler(s_selectionChangeEvent, value);
    }

    [SRCategory(nameof(SR.CatBehavior))]
    [SRDescription(nameof(SR.RichTextBoxVScroll))]
    public event EventHandler? VScroll
    {
        add => Events.AddHandler(s_vscrollEvent, value);
        remove => Events.RemoveHandler(s_vscrollEvent, value);
    }

    /// <summary>
    ///  Returns a boolean indicating whether the RichTextBoxConstants control can paste the given clipboard format.
    /// </summary>
    public bool CanPaste(DataFormats.Format clipFormat)
    {
        ArgumentNullException.ThrowIfNull(clipFormat);
        if (ReadOnly || clipFormat.Name is null)
        {
            return false;
        }

        string name = clipFormat.Name;
        if (name == DataFormats.Text || name == DataFormats.UnicodeText || name == DataFormats.StringFormat || name == DataFormats.OemText)
        {
            return Clipboard.ContainsText();
        }

        if (name == DataFormats.Bitmap || name == DataFormats.Dib)
        {
            return Clipboard.ContainsImage();
        }

        return Clipboard.ContainsData(name);
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    public new void DrawToBitmap(Bitmap bitmap, Rectangle targetBounds) => base.DrawToBitmap(bitmap, targetBounds);

    /// <summary>
    ///  Searches the text in a RichTextBox control for a given string.
    /// </summary>
    public int Find(string str) => Find(str, 0, 0, RichTextBoxFinds.None);

    /// <summary>
    ///  Searches the text in a RichTextBox control for a given string.
    /// </summary>
    public int Find(string str, RichTextBoxFinds options) => Find(str, 0, 0, options);

    /// <summary>
    ///  Searches the text in a RichTextBox control for a given string.
    /// </summary>
    public int Find(string str, int start, RichTextBoxFinds options) => Find(str, start, -1, options);

    /// <summary>
    ///  Searches the text in a RichTextBox control for a given string, between <paramref name="start"/> and
    ///  <paramref name="end"/> (-1: the end of the text). The text found is selected unless
    ///  <see cref="RichTextBoxFinds.NoHighlight"/> is set.
    /// </summary>
    public int Find(string str, int start, int end, RichTextBoxFinds options)
    {
        ArgumentNullException.ThrowIfNull(str);
        NTForceHandle();
        int textLength = TextLength;
        ArgumentOutOfRangeException.ThrowIfNegative(start);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(start, textLength);
        ArgumentOutOfRangeException.ThrowIfLessThan(end, -1);

        if (end == -1 || end > textLength)
        {
            end = textLength;
        }

        if (end == 0 && start == 0)
        {
            end = textLength;
        }

        if (end < start)
        {
            throw new ArgumentException(SR.RichTextFindEndInvalid, nameof(end));
        }

        if (str.Length == 0)
        {
            return -1;
        }

        string text = Text;
        int[]? map = null;
        if (text.Contains('\u0640') && !str.Contains('\u0640'))
        {
            // Search the text without its kashidas, then map the indexes back.
            List<int> positions = [];
            Text.StringBuilder stripped = new(text.Length);
            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] != '\u0640')
                {
                    positions.Add(i);
                    stripped.Append(text[i]);
                }
            }

            positions.Add(text.Length);
            map = [.. positions];
            text = stripped.ToString();
            int Unmap(int original)
            {
                int k = Array.BinarySearch(map, original);
                return k >= 0 ? k : ~k;
            }

            start = Unmap(start);
            end = Unmap(end);
        }

        StringComparison comparison = (options & RichTextBoxFinds.MatchCase) != 0 ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        bool reverse = (options & RichTextBoxFinds.Reverse) != 0;
        bool wholeWord = (options & RichTextBoxFinds.WholeWord) != 0;
        int index = -1;
        int from = start;
        int to = end;
        while (to - from >= str.Length)
        {
            int found = reverse
                ? text.LastIndexOf(str, to - 1, to - from, comparison)
                : text.IndexOf(str, from, to - from, comparison);
            if (found < 0)
            {
                break;
            }

            if (!wholeWord || IsWholeWord(text, found, str.Length))
            {
                index = found;
                break;
            }

            if (reverse)
            {
                to = found + str.Length - 1;
            }
            else
            {
                from = found + 1;
            }
        }

        int length = str.Length;
        if (index >= 0 && map is not null)
        {
            length = map[index + str.Length - 1] + 1 - map[index];
            index = map[index];
        }

        if (index >= 0 && (options & RichTextBoxFinds.NoHighlight) == 0)
        {
            Select(index, length);
        }

        return index;

        static bool IsWholeWord(string text, int index, int length)
        {
            bool startOk = index == 0 || !char.IsLetterOrDigit(text[index - 1]);
            int after = index + length;
            bool endOk = after >= text.Length || !char.IsLetterOrDigit(text[after]);
            return startOk && endOk;
        }
    }

    /// <summary>
    ///  Searches a RichTextBox control for the given characters.
    /// </summary>
    public int Find(char[] characterSet) => Find(characterSet, 0, -1);

    /// <summary>
    ///  Searches a RichTextBox control for the given characters, starting at <paramref name="start"/>.
    /// </summary>
    public int Find(char[] characterSet, int start) => Find(characterSet, start, -1);

    /// <summary>
    ///  Searches a RichTextBox control for the given characters, between <paramref name="start"/> and
    ///  <paramref name="end"/> (-1: the end of the text; <paramref name="end"/> lower than
    ///  <paramref name="start"/> searches backward).
    /// </summary>
    public int Find(char[] characterSet, int start, int end)
    {
        ArgumentNullException.ThrowIfNull(characterSet);
        NTForceHandle();
        int textLength = TextLength;
        ArgumentOutOfRangeException.ThrowIfNegative(start);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(start, textLength);
        ArgumentOutOfRangeException.ThrowIfLessThan(end, -1);

        string text = Text;
        if (end == -1 || (end == 0 && start == 0) || end > textLength)
        {
            end = textLength;
        }

        if (end < start)
        {
            throw new ArgumentOutOfRangeException(nameof(end), end, SR.RichTextFindEndInvalid);
        }

        int index = text.AsSpan(start, end - start).IndexOfAny(characterSet);
        return index < 0 ? -1 : start + index;
    }

    public override int GetCharIndexFromPosition(Point pt) => base.GetCharIndexFromPosition(pt);

    public override int GetLineFromCharIndex(int index)
    {
        NTForceHandle();
        return base.GetLineFromCharIndex(index);
    }

    /// <summary>
    ///  Returns the location of the character at <paramref name="index"/>; the end of the text (TextLength) has one too
    ///  (RichEdit's EM_POSFROMCHAR).
    /// </summary>
    public override Point GetPositionFromCharIndex(int index)
    {
        if (index < 0 || index > TextLength)
        {
            return Point.Empty;
        }

        return NTRich.GetPositionFromIndex(index);
    }

    /// <summary>
    ///  Loads the contents of the given RTF or text file into a RichTextBox control.
    /// </summary>
    public void LoadFile(string path) => LoadFile(path, RichTextBoxStreamType.RichText);

    /// <summary>
    ///  Loads the contents of a RTF or text into a RichTextBox control.
    /// </summary>
    public void LoadFile(string path, RichTextBoxStreamType fileType)
    {
        SourceGenerated.EnumValidator.Validate(fileType, nameof(fileType));
        using FileStream file = new(Path.GetFullPath(path), FileMode.Open, FileAccess.Read, FileShare.Read);
        LoadFile(file, fileType);
    }

    /// <summary>
    ///  Loads the contents of a RTF or text into a RichTextBox control.
    /// </summary>
    public void LoadFile(Stream data, RichTextBoxStreamType fileType)
    {
        ArgumentNullException.ThrowIfNull(data);
        SourceGenerated.EnumValidator.Validate(fileType, nameof(fileType));
        NTForceHandle();

        switch (fileType)
        {
            case RichTextBoxStreamType.RichText:
            case RichTextBoxStreamType.RichNoOleObjs:
                {
                    // The bytes of the file: 8-bit characters are in the document's code page.
                    using StreamReader reader = new(data, Encoding.Latin1, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
                    string content = reader.ReadToEnd();
                    if (!content.StartsWith("{\\rtf", StringComparison.Ordinal))
                    {
                        throw new ArgumentException(SR.InvalidFileFormat);
                    }

                    NTSetDocument(RichTextConverter.RtfToDocument(content, NTRich.BaseFormat, bytes: true));
                    break;
                }

            case RichTextBoxStreamType.UnicodePlainText:
                {
                    using StreamReader reader = new(data, Encoding.Unicode, detectEncodingFromByteOrderMarks: true, leaveOpen: true);
                    Text = reader.ReadToEnd();
                    break;
                }

            default:
                {
                    using StreamReader reader = new(data, Encoding.Default, detectEncodingFromByteOrderMarks: true, leaveOpen: true);
                    Text = reader.ReadToEnd();
                    break;
                }
        }
    }

    protected override void OnBackColorChanged(EventArgs e) => base.OnBackColorChanged(e);

    protected override void OnRightToLeftChanged(EventArgs e)
    {
        base.OnRightToLeftChanged(e);

        // The reading order of the engine (WS_EX_RTLREADING), as RecreateHandle applied it.
        NTOnStyleChanged();
    }

    /// <summary>
    ///  Fires an event when the user changes the control's contents are either smaller or larger than the
    ///  control's window size.
    /// </summary>
    protected virtual void OnContentsResized(ContentsResizedEventArgs e)
    {
        ((ContentsResizedEventHandler?)Events[s_requestSizeEvent])?.Invoke(this, e);
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);

        // As upstream: the text is announced through the parent's accessible object.
        if (Parent?.IsAccessibilityObjectCreated == true)
        {
            Parent.AccessibilityObject.InternalRaiseAutomationNotification(
                Automation.AutomationNotificationKind.Other,
                Automation.AutomationNotificationProcessing.MostRecent,
                Text);
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        NTUpdateScrollBarVisibility();
    }

    protected override void OnHandleDestroyed(EventArgs e) => base.OnHandleDestroyed(e);

    /// <summary>
    ///  Fires an event when the user clicks a RichTextBox control's horizontal scroll bar.
    /// </summary>
    protected virtual void OnHScroll(EventArgs e)
    {
        ((EventHandler?)Events[s_hscrollEvent])?.Invoke(this, e);
    }

    /// <summary>
    ///  Fires an event when the user clicks on a link in a rich-edit control.
    /// </summary>
    protected virtual void OnLinkClicked(LinkClickedEventArgs e)
    {
        ((LinkClickedEventHandler?)Events[s_linkActivateEvent])?.Invoke(this, e);
    }

    /// <summary>
    ///  Fires an event when the user changes the control's IME conversion status.
    /// </summary>
    protected virtual void OnImeChange(EventArgs e)
    {
        ((EventHandler?)Events[s_imeChangeEvent])?.Invoke(this, e);
    }

    /// <summary>
    ///  Fires an event when the user is taking an action that would change a protected range of text in the
    ///  RichTextBox control.
    /// </summary>
    protected virtual void OnProtected(EventArgs e)
    {
        ((EventHandler?)Events[s_protectedEvent])?.Invoke(this, e);
    }

    /// <summary>
    ///  Fires an event when the current selection of text in the RichTextBox control has changed or the
    ///  insertion point has moved.
    /// </summary>
    protected virtual void OnSelectionChanged(EventArgs e)
    {
        ((EventHandler?)Events[s_selectionChangeEvent])?.Invoke(this, e);
    }

    /// <summary>
    ///  Fires an event when the user clicks a RichTextBox control's vertical scroll bar.
    /// </summary>
    protected virtual void OnVScroll(EventArgs e)
    {
        ((EventHandler?)Events[s_vscrollEvent])?.Invoke(this, e);
    }

    /// <summary>
    ///  Pastes the contents of the clipboard in the given clipboard format.
    /// </summary>
    public void Paste(DataFormats.Format clipFormat)
    {
        ArgumentNullException.ThrowIfNull(clipFormat);
        if (ReadOnly)
        {
            return;
        }

        NTRich.PasteFormat(clipFormat.Name == DataFormats.Dib ? DataFormats.Bitmap : clipFormat.Name);
    }

    protected override bool ProcessCmdKey(ref Message m, Keys keyData)
    {
        if (!RichTextShortcutsEnabled
            && keyData is (Keys.Control | Keys.L) or (Keys.Control | Keys.R) or (Keys.Control | Keys.E) or (Keys.Control | Keys.J)
                or (Keys.Control | Keys.D1) or (Keys.Control | Keys.D2) or (Keys.Control | Keys.D5) or (Keys.Control | Keys.Shift | Keys.L))
        {
            return true;
        }

        return base.ProcessCmdKey(ref m, keyData);
    }

    /// <summary>
    ///  Redoes the last undone editing operation.
    /// </summary>
    public void Redo()
    {
        NTForceHandle();
        if (!ReadOnly)
        {
            NTRich.Redo();
        }
    }

    /// <summary>
    ///  Saves the contents of a RichTextBox control to a file.
    /// </summary>
    public void SaveFile(string path) => SaveFile(path, RichTextBoxStreamType.RichText);

    /// <summary>
    ///  Saves the contents of a RichTextBox control to a file.
    /// </summary>
    public void SaveFile(string path, RichTextBoxStreamType fileType)
    {
        SourceGenerated.EnumValidator.Validate(fileType, nameof(fileType));
        using FileStream file = File.Create(Path.GetFullPath(path));
        SaveFile(file, fileType);
    }

    /// <summary>
    ///  Saves the contents of a RichTextBox control to a file.
    /// </summary>
    public void SaveFile(Stream data, RichTextBoxStreamType fileType)
    {
        SourceGenerated.EnumValidator.Validate(fileType, nameof(fileType));
        NTForceHandle();
        if (data is null)
        {
            // RichEdit streams out to nothing.
            return;
        }

        // Plain text: RichEdit writes paragraphs with CR LF, pictures as spaces (or nothing without OLE objects).
        string text = NTRich.Document.PlainText().Replace("\n", "\r\n").Replace(NTRichRun.LineBreakChar.ToString(), "\r\n");
        (string content, Encoding encoding) = fileType switch
        {
            RichTextBoxStreamType.RichText or RichTextBoxStreamType.RichNoOleObjs => (Rtf ?? string.Empty, Encoding.Latin1),
            RichTextBoxStreamType.UnicodePlainText => (text.Replace(NTRichRun.ObjectChar.ToString(), string.Empty), new UnicodeEncoding(bigEndian: false, byteOrderMark: false)),
            RichTextBoxStreamType.TextTextOleObjs => (text.Replace(NTRichRun.ObjectChar, ' '), Encoding.Default),
            _ => (text.Replace(NTRichRun.ObjectChar.ToString(), string.Empty), Encoding.Default),
        };

        using StreamWriter writer = new(data, encoding, bufferSize: 1024, leaveOpen: true);
        writer.Write(content);
    }

    /// <summary>NT-TODO(RichTextBox): IRichEditOleCallback. Returns a placeholder object.</summary>
    protected virtual object CreateRichEditOleCallback() => new object();

    // NT-TODO(Accessibility): RichTextBox accessibility (UI Automation text provider).
    protected override AccessibleObject CreateAccessibilityInstance() => new ControlAccessibleObject(this);

    /// <summary>Not used: kept for source compatibility (no RichEdit window).</summary>
    [EditorBrowsable(EditorBrowsableState.Advanced)]
    [Obsolete(NTObsoletions.Message, DiagnosticId = NTObsoletions.DiagnosticId)]
    protected override void WndProc(ref Message m) => base.WndProc(ref m);
}
