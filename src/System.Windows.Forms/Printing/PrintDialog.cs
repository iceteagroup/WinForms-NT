// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.ComponentModel;
using System.Drawing.Printing;

namespace System.Windows.Forms;

/// <summary>
///  Allows users to select a printer and choose which portions of the document to print.
/// </summary>
[DefaultProperty(nameof(Document))]
[SRDescription(nameof(SR.DescriptionPrintDialog))]
[Designer($"System.Windows.Forms.Design.PrintDialogDesigner, {Assemblies.SystemDesign}")]
public sealed class PrintDialog : CommonDialog
{
    // The only event this dialog has is HelpRequested, which isn't very useful

    // If PrintDocument is not null, settings == printDocument.PrinterSettings
    private PrinterSettings? _printerSettings;
    private PrintDocument? _printDocument;

    /// <summary>
    ///  Initializes a new instance of the <see cref="PrintDialog"/> class.
    /// </summary>
    public PrintDialog() => Reset();

    /// <summary>
    ///  Gets or sets a value indicating whether the Current Page option button is enabled.
    /// </summary>
    [DefaultValue(false)]
    [SRDescription(nameof(SR.PDallowCurrentPageDescr))]
    public bool AllowCurrentPage { get; set; }

    /// <summary>
    ///  Gets or sets a value indicating whether the Pages option button is enabled.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(false)]
    [SRDescription(nameof(SR.PDallowPagesDescr))]
    public bool AllowSomePages { get; set; }

    /// <summary>
    ///  Gets or sets a value indicating whether the Print to file check box is enabled.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(true)]
    [SRDescription(nameof(SR.PDallowPrintToFileDescr))]
    public bool AllowPrintToFile { get; set; }

    /// <summary>
    ///  Gets or sets a value indicating whether the <b>Selection</b> option button is enabled.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(false)]
    [SRDescription(nameof(SR.PDallowSelectionDescr))]
    public bool AllowSelection { get; set; }

    /// <summary>
    ///  Gets or sets a value indicating the <see cref="PrintDocument"/> used to obtain
    ///  <see cref="Drawing.Printing.PrinterSettings"/>.
    /// </summary>
    [SRCategory(nameof(SR.CatData))]
    [DefaultValue(null)]
    [SRDescription(nameof(SR.PDdocumentDescr))]
    [Design.DesignerActionList]
    public PrintDocument? Document
    {
        get => _printDocument;
        set
        {
            _printDocument = value;
            _printerSettings = _printDocument is null ? new PrinterSettings() : _printDocument.PrinterSettings;
        }
    }

    private PageSettings PageSettings => Document is null
        ? PrinterSettings.DefaultPageSettings
        : Document.DefaultPageSettings;

    /// <summary>
    ///  Gets or sets the <see cref="Drawing.Printing.PrinterSettings"/> the dialog box will be modifying.
    /// </summary>
    [SRCategory(nameof(SR.CatData))]
    [DefaultValue(null)]
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [SRDescription(nameof(SR.PDprinterSettingsDescr))]
    [AllowNull]
    public PrinterSettings PrinterSettings
    {
        get => _printerSettings ??= new PrinterSettings();
        set
        {
            if (value != PrinterSettings)
            {
                _printerSettings = value;
                _printDocument = null;
            }
        }
    }

    /// <summary>
    ///  Gets or sets a value indicating whether the Print to file check box is checked.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(false)]
    [SRDescription(nameof(SR.PDprintToFileDescr))]
    public bool PrintToFile { get; set; }

    /// <summary>
    ///  Gets or sets a value indicating whether the Help button is displayed.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(false)]
    [SRDescription(nameof(SR.PDshowHelpDescr))]
    public bool ShowHelp { get; set; }

    /// <summary>
    ///  Gets or sets a value indicating whether the Network button is displayed.
    /// </summary>
    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(true)]
    [SRDescription(nameof(SR.PDshowNetworkDescr))]
    public bool ShowNetwork { get; set; }

    /// <summary>
    ///  Gets or sets a value indicating whether the dialog should be shown in the Windows XP style for systems
    ///  running Windows XP Home Edition, Windows XP Professional, Windows Server 2003 or later.
    /// </summary>
    /// <remarks>
    ///  <para>
    ///   When this property is set to true, <see cref="ShowHelp"/> and <see cref="ShowNetwork"/> will be ignored as
    ///   these properties were made obsolete for Windows 2000 and later versions of Windows.
    ///  </para>
    /// </remarks>
    [DefaultValue(false)]
    [SRDescription(nameof(SR.PDuseEXDialog))]
    public bool UseEXDialog { get; set; }

    /// <summary>
    ///  Resets all options, the last selected printer, and the page settings to their default values.
    /// </summary>
    public override void Reset()
    {
        AllowCurrentPage = false;
        AllowSomePages = false;
        AllowPrintToFile = true;
        AllowSelection = false;
        _printDocument = null;
        PrintToFile = false;
        _printerSettings = null;
        ShowHelp = false;
        ShowNetwork = true;
    }

    /// <summary>
    ///  WinForms-NT: shows the managed print dialog (<see cref="NTPrintDialogForm"/>) instead of PrintDlg/PrintDlgEx.
    /// </summary>
    protected override bool RunDialog(IntPtr hwndOwner) => NTRunSession(hwndOwner);

    private protected override NTDialogSession? NTCreateSession()
    {
        // Windows doesn't like it if page numbers are invalid
        if (AllowSomePages)
        {
            if (PrinterSettings.FromPage < PrinterSettings.MinimumPage
                || PrinterSettings.FromPage > PrinterSettings.MaximumPage)
            {
                throw new ArgumentException(string.Format(SR.PDpageOutOfRange, "FromPage"));
            }

            if (PrinterSettings.ToPage < PrinterSettings.MinimumPage
                || PrinterSettings.ToPage > PrinterSettings.MaximumPage)
            {
                throw new ArgumentException(string.Format(SR.PDpageOutOfRange, "ToPage"));
            }

            if (PrinterSettings.ToPage < PrinterSettings.FromPage)
            {
                throw new ArgumentException(string.Format(SR.PDpageOutOfRange, "FromPage"));
            }
        }

        NTPrintDialogForm form = new(this, PrinterSettings, PageSettings, setupOnly: false);
        return new NTDialogSession(form, ok =>
        {
            if (!ok)
            {
                return false;
            }

            form.NTApply(PrinterSettings, PageSettings);
            PrintToFile = PrinterSettings.PrintToFile;
            return true;
        });
    }
}
