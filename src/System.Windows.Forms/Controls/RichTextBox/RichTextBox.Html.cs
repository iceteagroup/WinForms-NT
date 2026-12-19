// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;

namespace System.Windows.Forms;

// WinForms-NT extension from the Wisej.NET RichTextBox: the content as sanitized HTML.
public partial class RichTextBox
{
    private static readonly object s_htmlChangedEvent = new();

    /// <summary>
    ///  WinForms-NT: gets or sets the content as an HTML fragment.
    /// </summary>
    /// <remarks>
    ///  <para>
    ///   The value is sanitized on assignment: only formatting elements (paragraphs, headings, lists, tables, links,
    ///   pictures with data addresses, character formatting), safe addresses and inline styles are kept. Reading it
    ///   writes the fragment from the current content. Assigning it resets <see cref="TextBoxBase.Modified"/>.
    ///  </para>
    /// </remarks>
    [SRCategory(nameof(SR.CatAppearance))]
    [DefaultValue("")]
    [Localizable(true)]
    [Description("WinForms-NT: the content as a sanitized HTML fragment.")]
    [AllowNull]
    public string Html
    {
        get => NTRich.TextLength == 0 && NTRich.Document.Paragraphs.Count == 1 ? string.Empty : NTRich.GetHtml();
        set => NTSetDocument(RichTextConverter.HtmlToDocument(value ?? string.Empty, NTRich.BaseFormat));
    }

    /// <summary>
    ///  WinForms-NT: gets the selection as a sanitized HTML fragment, or replaces the selection with an HTML fragment.
    /// </summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [AllowNull]
    public string SelectedHtml
    {
        get => NTRich.GetSelectedHtml();
        set
        {
            NTRichTextEditor editor = NTRich;
            editor.ReplaceRich(editor.SelectionStart, editor.SelectionEnd, NTHtmlFragment(value), canUndo: true);
        }
    }

    /// <summary>WinForms-NT: occurs when the content changes (its text or its formatting).</summary>
    [SRCategory(nameof(SR.CatPropertyChanged))]
    [Description("WinForms-NT: occurs when the content (text or formatting) changes.")]
    public event EventHandler? HtmlChanged
    {
        add => Events.AddHandler(s_htmlChangedEvent, value);
        remove => Events.RemoveHandler(s_htmlChangedEvent, value);
    }

    /// <summary>Raises <see cref="HtmlChanged"/>.</summary>
    protected virtual void OnHtmlChanged(EventArgs e)
    {
        ((EventHandler?)Events[s_htmlChangedEvent])?.Invoke(this, e);
    }

    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        OnHtmlChanged(EventArgs.Empty);
        NTUpdateToolbarState();
    }

    /// <summary>A fragment read from HTML ends with its last paragraph mark: an insertion does not add it.</summary>
    private static void NTTrimFinalParagraph(NTRichDocument fragment)
    {
        List<NTRichParagraph> paragraphs = fragment.Paragraphs;
        if (paragraphs.Count > 1 && paragraphs[^1].Length == 0 && !paragraphs[^2].IsCell && paragraphs[^1].Format.Numbering == NTRichNumbering.None)
        {
            // HTML blocks always close: "<p>x</p>" is one paragraph, not a paragraph and an empty one.
            paragraphs.RemoveAt(paragraphs.Count - 1);
            fragment.Changed();
        }
    }
}
