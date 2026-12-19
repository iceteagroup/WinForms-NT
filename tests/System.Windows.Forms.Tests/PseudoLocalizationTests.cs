// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel.Design;
using System.Drawing.Design;
using System.Drawing.Printing;
using System.Globalization;
using System.Reflection;
using System.Resources;
using System.Windows.Forms.Design;

namespace System.Windows.Forms.Tests;

/// <summary>
///  Pseudo-localization: every resource string of System.Windows.Forms is wrapped in ⟦ ⟧ (a resource manager put in
///  place of SR's), the built-in dialogs and menus are opened, and every visible text of them must be wrapped. A text
///  that is not is a hard-coded English string left behind (docs/LOCALIZATION.md).
/// </summary>
public class PseudoLocalizationTests : HeadlessTest
{
    private const string Open = "⟦";
    private const string Close = "⟧";

    /// <summary>Texts the dialogs show that are data, not user interface strings (printer and paper names...).</summary>
    private static readonly HashSet<string> s_data = new(StringComparer.Ordinal)
    {
        NTPrintingBackend.PdfPrinterName, NTPrintingBackend.ImagePrinterName,
    };

    private static readonly FieldInfo s_resourceManager = typeof(SR).GetField("s_resourceManager", BindingFlags.NonPublic | BindingFlags.Static)!;

    private sealed class PseudoResourceManager(ResourceManager inner) : ResourceManager
    {
        public override string? GetString(string name) => GetString(name, null);

        public override string? GetString(string name, CultureInfo? culture)
            => inner.GetString(name, culture) is { } text ? Open + text + Close : null;
    }

    private static IDisposable PseudoLocalize()
    {
        ResourceManager original = SR.ResourceManager;
        s_resourceManager.SetValue(null, new PseudoResourceManager(original));
        return new Restore(() => s_resourceManager.SetValue(null, original));
    }

    private sealed class Restore(Action action) : IDisposable
    {
        public void Dispose() => action();
    }

    /// <summary>The visible user interface texts of <paramref name="control"/> and its children.</summary>
    private static IEnumerable<string> Texts(Control control)
    {
        if (!control.Visible)
        {
            yield break;
        }

        if (control is Form or Label or ButtonBase or GroupBox or TabPage)
        {
            yield return control.Text;
        }

        if (!string.IsNullOrEmpty(control.AccessibleName))
        {
            yield return control.AccessibleName;
        }

        switch (control)
        {
            case ToolStrip strip:
                foreach (string text in Texts(strip.Items))
                {
                    yield return text;
                }

                break;
            case ListView list:
                foreach (ColumnHeader column in list.Columns)
                {
                    yield return column.Text;
                }

                break;
            case TreeView tree:
                // The top-level nodes (places, This PC); their children are folders of the disk.
                foreach (TreeNode node in tree.Nodes)
                {
                    yield return node.Text;
                }

                break;
        }

        foreach (Control child in control.Controls)
        {
            foreach (string text in Texts(child))
            {
                yield return text;
            }
        }
    }

    private static IEnumerable<string> Texts(ToolStripItemCollection items)
    {
        foreach (ToolStripItem item in items)
        {
            if (item is ToolStripSeparator or ToolStripControlHost)
            {
                continue;
            }

            yield return item.Text ?? string.Empty;
            if (!string.IsNullOrEmpty(item.ToolTipText) && item.ToolTipText != item.Text)
            {
                yield return item.ToolTipText;
            }

            if (item is ToolStripDropDownItem { HasDropDownItems: true } dropDown)
            {
                foreach (string text in Texts(dropDown.DropDownItems))
                {
                    yield return text;
                }
            }
        }
    }

    /// <summary>The texts with letters that are not (entirely) resource strings.</summary>
    private static List<string> Unwrapped(IEnumerable<string> texts)
        => [.. texts.Where(t => t.Any(char.IsLetter) && !t.Contains(Open, StringComparison.Ordinal) && !s_data.Contains(t) && !IsFontName(t)).Distinct()];

    /// <summary>Font names (the font list of the RichTextBox toolbar) are data.</summary>
    private static bool IsFontName(string text)
        => Drawing.FontFamily.Families.Any(f => f.Name == text)
            || text is "Selawik" or "Arial" or "Calibri" or "Cambria" or "Courier New" or "Georgia" or "Segoe UI" or "Tahoma" or "Times New Roman" or "Trebuchet MS" or "Verdana";

    /// <summary>Shows <paramref name="show"/>'s modal dialog, collects its texts once shown, and cancels it.</summary>
    private static List<string> FromModal(Action show)
    {
        List<string> texts = [];
        void Collect(Form form) => form.Shown += (s, e) => form.BeginInvoke(() =>
        {
            DoEvents();
            texts.AddRange(Texts(form));
            texts.Add(form.Text);
            form.DialogResult = DialogResult.Cancel;
        });

        void OnCommon(object? sender, Form form) => Collect(form);
        void OnMessageBox(object? sender, NTMessageBoxForm form) => Collect(form);
        void OnTaskDialog(object? sender, TaskDialog dialog) => Collect(dialog.NTForm!);
        CommonDialog.NTShowing += OnCommon;
        MessageBox.NTShowing += OnMessageBox;
        TaskDialog.NTShowing += OnTaskDialog;
        try
        {
            show();
        }
        finally
        {
            CommonDialog.NTShowing -= OnCommon;
            MessageBox.NTShowing -= OnMessageBox;
            TaskDialog.NTShowing -= OnTaskDialog;
        }

        Assert.NotEmpty(texts);
        return texts;
    }

    private static List<string> FromForm(Form form)
    {
        form.Show();
        DoEvents();
        List<string> texts = [.. Texts(form)];
        form.Close();
        return texts;
    }

    private static Form CreateOwner()
    {
        Form owner = new() { Text = Open + "Owner" + Close, ClientSize = new Size(600, 400) };
        owner.Show();
        DoEvents();
        return owner;
    }

    [Fact]
    public void BuiltInDialogs_ShowOnlyResourceStrings()
    {
        using Form owner = CreateOwner();
        using IDisposable pseudo = PseudoLocalize();
        PrintingBackend.Register(new NTPrintingBackend());
        Dictionary<string, List<string>> unwrapped = [];
        void Check(string name, IEnumerable<string> texts) => unwrapped[name] = Unwrapped(texts);

        string message = Open + "Message" + Close;
        foreach (MessageBoxButtons buttons in Enum.GetValues<MessageBoxButtons>())
        {
            Check($"MessageBox {buttons}", FromModal(() => MessageBox.Show(message, message, buttons, MessageBoxIcon.Information, MessageBoxDefaultButton.Button1, 0, displayHelpButton: true)));
        }

        Check("TaskDialog", FromModal(() => TaskDialog.ShowDialog(owner, new TaskDialogPage
        {
            Caption = message,
            Heading = message,
            Text = message,
            Buttons = { TaskDialogButton.OK, TaskDialogButton.Cancel, TaskDialogButton.Close, TaskDialogButton.Help, TaskDialogButton.Yes, TaskDialogButton.No },
            Expander = new TaskDialogExpander(message),
        })));

        using (OpenFileDialog open = new() { ShowReadOnly = true, ShowHelp = true, Filter = Open + "Text" + Close + "|*.txt" })
        {
            Check("OpenFileDialog", FromModal(() => open.ShowDialog(owner)));
        }

        using (SaveFileDialog save = new())
        {
            Check("SaveFileDialog", FromModal(() => save.ShowDialog(owner)));
        }

        using (FolderBrowserDialog folder = new() { ShowNewFolderButton = true })
        {
            Check("FolderBrowserDialog", FromModal(() => folder.ShowDialog(owner)));
        }

        using (FontDialog font = new() { ShowApply = true, ShowHelp = true, ShowColor = true, ShowEffects = true })
        {
            Check("FontDialog", FromModal(() => font.ShowDialog(owner)));
        }

        using (ColorDialog color = new() { FullOpen = true, ShowHelp = true })
        {
            Check("ColorDialog", FromModal(() => color.ShowDialog(owner)));
        }

        using PrintDocument document = new();
        document.PrintPage += (s, e) => e.HasMorePages = false;
        using (PrintDialog print = new() { Document = document, AllowSomePages = true, AllowSelection = true, AllowCurrentPage = true, ShowHelp = true, UseEXDialog = true })
        {
            Check("PrintDialog", FromModal(() => print.ShowDialog(owner)));
        }

        using (PageSetupDialog setup = new() { Document = document, ShowHelp = true })
        {
            Check("PageSetupDialog", FromModal(() => setup.ShowDialog(owner)));
        }

        using (PrintPreviewDialog preview = new() { Document = document })
        {
            Check("PrintPreviewDialog", FromForm(preview));
        }

        using (ThreadExceptionDialog exception = new(new InvalidOperationException(message)))
        {
            Check("ThreadExceptionDialog", FromForm(exception));
        }

        using (MdiWindowDialog windows = new())
        {
            windows.SetItems(owner, [owner]);
            Check("MdiWindowDialog", FromForm(windows));
        }

        using (CollectionEditor.CollectionForm collection = new(new CollectionEditor(typeof(List<string>)), [message], message))
        {
            Check("CollectionEditor", FromForm(collection));
        }

        using (StringCollectionEditor.StringsForm strings = new([message], null))
        {
            Check("StringCollectionEditor", FromForm(strings));
        }

        // The dialogs and the drop-downs of the property editors (docs/design-editors.md).
        using (LinkAreaDialog linkArea = new(message, new LinkArea(0, 2)))
        {
            Check("LinkAreaEditor", FromForm(linkArea));
        }

        using (LinkAreaDialog linkArea = new(null, new LinkArea(0, 2)))
        {
            Check("LinkAreaEditor without a text", FromForm(linkArea));
        }

        using (MaskDialog mask = new("("))
        {
            Check("MaskPropertyEditor", FromForm(mask));
            Check("MaskPropertyEditor masks", MaskDialog.Masks.Select(entry => entry.Description));
        }

        using (CellStyleDialog cellStyle = new(new DataGridViewCellStyle()))
        {
            // The property grid names its selected property (the name of a member, not a text of the dialog).
            Check("DataGridViewCellStyleEditor", FromForm(cellStyle).Where(text => text != nameof(DataGridViewCellStyle.Alignment)));
        }

        using (TreeView nodes = new())
        using (TreeNodeDialog treeNodes = new(nodes.Nodes, nodes))
        {
            Check("TreeNodeCollectionEditor", FromForm(treeNodes));
        }

        using (ImageCollectionDialog images = new([]))
        {
            Check("ImageCollectionEditor", FromForm(images));
        }

        using (BinaryDialog binary = new([1, 2, 3]))
        {
            Check("BinaryEditor", FromForm(binary));
        }

        Control[] dropDowns =
        [
            new MultilineStringEditor.MultilineUI(message, null),
            new BorderSidesEditor.BorderSidesUI(ToolStripStatusLabelBorderSides.Top, null),
            new ShortcutKeysEditor.ShortcutDropDown(Keys.A, null, menuShortcut: true),
            new ContentAlignmentEditor.AlignmentUI(ContentAlignment.TopLeft, null),
            new MaskedTextBoxTextEditor.MaskedTextUI(null, "", null),
            new NTPickerList(null, ImageIndexEditor.NTItems(null, null, byKey: false), 0),
            new NTPickerList(null, new DataMemberFieldEditor().NTItems(null), 0),
        ];
        foreach (Control dropDown in dropDowns)
        {
            using (dropDown)
            {
                owner.Controls.Add(dropDown);
                DoEvents();
                // The name of a key (the shortcut drop-down shows "A", which is no shortcut, with what it lacks) is data.
                Check(dropDown.GetType().FullName!, Texts(dropDown).Where(text => text != "A").Concat(dropDown is NTPickerList list ? list.Items.Cast<NTPickerList.Item>().Select(item => item.Text) : []));
                owner.Controls.Remove(dropDown);
            }
        }

        Assert.True(NTSystemMenu.Show(owner));
        Check("System menu", Texts(NTSystemMenu.OpenMenu!.Items));
        NTSystemMenu.OpenMenu!.Close();

        using (RichTextBox rich = new() { ShowToolbar = true, Size = new Size(500, 200) })
        {
            owner.Controls.Add(rich);
            DoEvents();
            Check("RichTextBox toolbar", Texts(rich));
        }

        // The property grid: its toolbar (categorized, alphabetical, property pages) and its accessible names.
        using (PropertyGrid grid = new() { Size = new Size(300, 300), SelectedObject = new Button() })
        {
            owner.Controls.Add(grid);
            DoEvents();
            Check("PropertyGrid toolbar", grid.Controls.OfType<ToolStrip>().SelectMany(strip => Texts(strip.Items)));
        }

        using (MonthCalendar calendar = new())
        {
            owner.Controls.Add(calendar);
            DoEvents();
            Check("MonthCalendar", [MonthCalendar.NTTodayLabel(CultureInfo.CurrentUICulture)]);
        }

        Assert.All(unwrapped, pair => Assert.True(pair.Value.Count == 0, $"{pair.Key}: not localized: {string.Join(" | ", pair.Value)}"));
    }

    [Fact]
    public void ModernControlTexts_AreResourceStrings()
    {
        using IDisposable pseudo = PseudoLocalize();
        Assert.StartsWith(Open, ControlText.Get("SchedulerViewDefaultTodayText", null), StringComparison.Ordinal);
        Assert.StartsWith(Open, VisualText.Get("EmptyStateDefaultEmptyTitle", null), StringComparison.Ordinal);
        Assert.Equal("custom", ControlText.Get("SchedulerViewDefaultTodayText", "custom"));
    }
}
