// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Text;

namespace AllControls.Pages;

/// <summary>TextBox (every mode, AutoComplete over thousands of names), MaskedTextBox, and a RichTextBox with a long formatted document.</summary>
public sealed class TextPage : DemoPage
{
    private readonly TextBox _autoComplete = new() { Name = "AutoCompleteBox", PlaceholderText = "Type a name or a city (AutoComplete)", AutoCompleteMode = AutoCompleteMode.SuggestAppend, AutoCompleteSource = AutoCompleteSource.CustomSource };
    private readonly TextBox _multiline = new() { Name = "NotesBox", Multiline = true, ScrollBars = ScrollBars.Both, WordWrap = false, AcceptsReturn = true, AcceptsTab = true, Dock = DockStyle.Fill };
    private readonly MaskedTextBox _phone = new("(999) 000-0000") { Name = "PhoneMask" };
    private readonly MaskedTextBox _date = new("00/00/0000") { Name = "DateMask", ValidatingType = typeof(DateTime) };
    private readonly MaskedTextBox _code = new(">LL-0000-aa") { Name = "CodeMask", PromptChar = '#' };
    private readonly RichTextBox _rich = new() { Name = "Document", Dock = DockStyle.Fill, ShowToolbar = true, HideSelection = false, DetectUrls = true };
    private readonly TextBox _find = new() { Name = "FindBox", Width = 140, PlaceholderText = "Find" };
    private readonly Label _maskStatus = new() { AutoSize = true, Name = "MaskStatus" };
    private int _lastFind = -1;

    public TextPage(DemoContext context) : base(context)
    {
        SplitContainer split = new() { Dock = DockStyle.Fill, Orientation = Orientation.Vertical, Name = "TextSplit" };
        split.Panel1.Controls.Add(CreateBoxes());
        split.Panel2.Controls.Add(CreateDocument());
        Controls.Add(split);
        SplitAt(split, 0.36, panel1MinSize: 260);
        LoadDocument();
    }

    public override string Counts => $"Document: {_rich.TextLength:N0} characters, {_rich.Lines.Length:N0} lines — AutoComplete: {_autoComplete.AutoCompleteCustomSource.Count:N0} entries";

    private Control CreateBoxes()
    {
        TableLayoutPanel table = new() { Dock = DockStyle.Fill, ColumnCount = 2, AutoScroll = true, Name = "TextBoxes", Padding = new Padding(0, 0, 4, 0) };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        // AutoComplete: every first and last name combination plus the cities (thousands of entries).
        AutoCompleteStringCollection source = [];
        int limit = Context.Count(DemoData.FirstNames.Length * DemoData.LastNames.Length, 200);
        source.AddRange([.. DemoData.FirstNames.SelectMany(f => DemoData.LastNames.Select(l => f + " " + l)).Take(limit)]);
        source.AddRange([.. DemoData.Cities.Select(c => c.Name + ", " + c.Country)]);
        _autoComplete.AutoCompleteCustomSource = source;

        AddRow(table, "AutoComplete:", _autoComplete);
        AddRow(table, "Placeholder:", new TextBox { PlaceholderText = "Search the docs" });
        AddRow(table, "Password (system):", new TextBox { UseSystemPasswordChar = true, Text = "secret" });
        AddRow(table, "Password (*):", new TextBox { PasswordChar = '*', Text = "hunter2" });
        AddRow(table, "Upper case:", new TextBox { CharacterCasing = CharacterCasing.Upper, Text = "always upper" });
        AddRow(table, "Max 10 chars:", new TextBox { MaxLength = 10, Text = "0123456789" });
        AddRow(table, "Read only:", new TextBox { ReadOnly = true, Text = "Read-only text can be selected" });
        AddRow(table, "Right aligned:", new TextBox { TextAlign = HorizontalAlignment.Right, Text = "1,234.50" });
        AddRow(table, "Phone mask:", _phone);
        AddRow(table, "Date mask:", _date);
        AddRow(table, "Code mask (>LL-0000-aa):", _code);
        _maskStatus.Text = "Type in a mask: rejected characters are reported here";
        foreach (MaskedTextBox mask in new[] { _phone, _date, _code })
        {
            mask.MaskInputRejected += (s, e) => _maskStatus.Text = $"{mask.Name}: rejected at {e.Position} ({e.RejectionHint})";
            mask.TextChanged += (s, e) => _maskStatus.Text = $"{mask.Name}: \"{mask.Text}\" complete: {mask.MaskCompleted}";
        }

        _date.TypeValidationCompleted += (s, e) => Context.Log($"Date mask: {(e.IsValidInput ? "valid " + e.ReturnValue : e.Message)}");
        int row = table.RowCount++;
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        table.Controls.Add(_maskStatus, 0, row);
        table.SetColumnSpan(_maskStatus, 2);

        // A multiline box with tabs and returns; word wrap toggles.
        CheckBox wrap = new() { Text = "Word wrap", AutoSize = true };
        wrap.CheckedChanged += (s, e) => _multiline.WordWrap = wrap.Checked;
        _multiline.Text = string.Join(Environment.NewLine, Enumerable.Range(1, Context.Count(200, 10)).Select(i => $"{i,4}\t{DemoData.Sentence(new Random(i), 8, 24)}"));
        _multiline.MinimumSize = new Size(100, 120);
        row = table.RowCount++;
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        table.Controls.Add(wrap, 0, row);
        row = table.RowCount++;
        table.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        table.Controls.Add(_multiline, 0, row);
        table.SetColumnSpan(_multiline, 2);
        return table;
    }

    private Control CreateDocument()
    {
        Panel panel = new() { Dock = DockStyle.Fill };
        Button findNext = Command("Find next", (s, e) => FindNext(), "FindNext");
        Button bold = Command("Bold", (s, e) => ToggleBold(), "BoldSelection");
        Button color = Command("Red", (s, e) => _rich.SelectionColor = Color.Firebrick);
        Button undo = Command("Undo", (s, e) => _rich.Undo());
        Button redo = Command("Redo", (s, e) => _rich.Redo());
        Button reload = Command("Reload", (s, e) => LoadDocument(), "ReloadDocument");
        Button clear = Command("Clear", (s, e) => { _rich.Clear(); NotifyCounts(); }, "ClearDocument");
        CheckBox wrap = new() { Text = "Word wrap", Checked = true, AutoSize = true, Margin = new Padding(6, 6, 2, 2) };
        wrap.CheckedChanged += (s, e) => _rich.WordWrap = wrap.Checked;
        CheckBox toolbar = new() { Text = "Toolbar", Checked = true, AutoSize = true, Margin = new Padding(6, 6, 2, 2) };
        toolbar.CheckedChanged += (s, e) => _rich.ShowToolbar = toolbar.Checked;
        NumericUpDown zoom = new() { Minimum = 50, Maximum = 300, Increment = 10, Value = 100, Width = 60, Margin = new Padding(2, 4, 2, 2) };
        zoom.ValueChanged += (s, e) => _rich.ZoomFactor = (float)zoom.Value / 100f;
        _find.KeyDown += (s, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                FindNext();
                e.SuppressKeyPress = true;
            }
        };
        _find.TextChanged += (s, e) => _lastFind = -1;
        _rich.TextChanged += (s, e) => NotifyCounts();
        _rich.LinkClicked += (s, e) => Context.Log("Link: " + e.LinkText);
        panel.Controls.Add(_rich);
        panel.Controls.Add(CommandBar(_find, findNext, bold, color, undo, redo, reload, clear, wrap, toolbar, Caption("Zoom %:"), zoom));
        return panel;
    }

    /// <summary>A long document: headings, paragraphs with bold, italic, underlined and colored runs, bullet lists and links.</summary>
    private void LoadDocument()
    {
        Random random = new(11);
        StringBuilder rtf = new(@"{\rtf1\ansi\deff0{\fonttbl{\f0 Arial;}{\f1 Georgia;}{\f2 Courier New;}}{\colortbl;\red0\green90\blue170;\red190\green40\blue40;\red20\green130\blue60;}\fs20 ");
        rtf.Append(@"\pard\f1\fs40\b WinForms-NT rich text\b0\par\fs20\f0 ");
        rtf.Append(@"\i A generated document with headings, lists, colors and links. Visit https://github.com/iceteagroup/WinForms-NT for the sources.\i0\par\par ");
        int chapters = Context.Count(60, 4);
        for (int c = 1; c <= chapters; c++)
        {
            rtf.Append(@"\pard\f1\fs30\b\cf1 ").Append(c).Append(". ").Append(Escape(DemoData.Sentence(random, 2, 5).TrimEnd('.'))).Append(@"\cf0\b0\fs20\f0\par ");
            for (int p = 0; p < 3; p++)
            {
                rtf.Append(@"\pard\sa120 ");
                foreach (string word in DemoData.Sentence(random, 40, 80).Split(' '))
                {
                    switch (random.Next(30))
                    {
                        case 0: rtf.Append(@"\b ").Append(Escape(word)).Append(@"\b0 "); break;
                        case 1: rtf.Append(@"\i ").Append(Escape(word)).Append(@"\i0 "); break;
                        case 2: rtf.Append(@"\ul ").Append(Escape(word)).Append(@"\ulnone "); break;
                        case 3: rtf.Append(@"\cf2 ").Append(Escape(word)).Append(@"\cf0 "); break;
                        case 4: rtf.Append(@"\f2\cf3 ").Append(Escape(word)).Append(@"\cf0\f0 "); break;
                        default: rtf.Append(Escape(word)).Append(' '); break;
                    }
                }

                rtf.Append(@"\par ");
            }

            rtf.Append(@"\pard\fi-240\li480 ");
            for (int b = 0; b < 3; b++)
            {
                rtf.Append(@"\bullet\tab ").Append(Escape(DemoData.Sentence(random, 4, 9))).Append(@"\par ");
            }

            rtf.Append(@"\pard\par ");
        }

        rtf.Append('}');
        _rich.Rtf = rtf.ToString();
        _rich.Select(0, 0);
        _lastFind = -1;
        NotifyCounts();
    }

    private static string Escape(string text) => text.Replace(@"\", @"\\", StringComparison.Ordinal).Replace("{", @"\{", StringComparison.Ordinal).Replace("}", @"\}", StringComparison.Ordinal);

    /// <summary>Finds the next occurrence of the find box text (wrapping), selects it and scrolls to it.</summary>
    public int FindNext()
    {
        if (_find.Text.Length == 0)
        {
            return -1;
        }

        int start = _lastFind < 0 ? 0 : _lastFind + 1;
        int found = start < _rich.TextLength ? _rich.Find(_find.Text, start, RichTextBoxFinds.None) : -1;
        if (found < 0 && start > 0)
        {
            found = _rich.Find(_find.Text, 0, RichTextBoxFinds.None);
        }

        _lastFind = found;
        Context.Log(found < 0 ? $"\"{_find.Text}\" not found" : $"\"{_find.Text}\" found at {found}");
        if (found >= 0)
        {
            _rich.ScrollToCaret();
        }

        return found;
    }

    private void ToggleBold()
    {
        Font font = _rich.SelectionFont ?? _rich.Font;
        _rich.SelectionFont = new Font(font, font.Style ^ FontStyle.Bold);
    }

    private static void AddRow(TableLayoutPanel table, string text, Control control)
    {
        int row = table.RowCount++;
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        table.Controls.Add(new Label { Text = text, AutoSize = true, Anchor = AnchorStyles.Left }, 0, row);
        control.Dock = DockStyle.Fill;
        table.Controls.Add(control, 1, row);
    }

    public override void RunSmoke(Smoke smoke)
    {
        smoke.Step("the document is long and formatted", () =>
        {
            Smoke.Check(_rich.TextLength > 1000, $"document length {_rich.TextLength}");
            Smoke.Check(_rich.Rtf!.Contains(@"\b", StringComparison.Ordinal), "the RTF has bold runs");
        });
        smoke.Step("find, bold, undo", () =>
        {
            _find.Text = "lorem";
            int first = FindNext();
            Smoke.Check(first >= 0, "found");
            int second = FindNext();
            Smoke.Check(second != first, "find next moves on");
            Smoke.Equal(5, _rich.SelectionLength, "selection length");
            ToggleBold();
            Smoke.Check(_rich.SelectionFont!.Bold, "the selection is bold");
            _rich.Undo();
        });
        smoke.Step("clear and reload", () =>
        {
            _rich.Clear();
            Smoke.Equal(0, _rich.TextLength, "cleared");
            LoadDocument();
            Smoke.Check(_rich.TextLength > 1000, "reloaded");
        });
        smoke.Step("masks", () =>
        {
            _phone.Text = "5551234567";
            Smoke.Check(_phone.MaskCompleted, "phone complete");
            Smoke.Equal("(555) 123-4567", _phone.Text, "phone text");
            _code.Text = "ab1234cd";
            Smoke.Equal("AB-1234-CD", _code.Text, "code text (> converts to upper case)");
            _date.Text = "03092026";
            Smoke.Check(_date.MaskCompleted, "date complete");
        });
        smoke.Step("autocomplete source", () =>
        {
            Smoke.Check(_autoComplete.AutoCompleteCustomSource.Count >= 200, "the source has many entries");
            _autoComplete.Text = "Ada Lov";
            Smoke.Equal("Ada Lov", _autoComplete.Text, "typed text");
        });
        smoke.Step("multiline word wrap", () =>
        {
            _multiline.WordWrap = true;
            _multiline.AppendText(Environment.NewLine + "The end.");
            Smoke.Check(_multiline.Text.EndsWith("The end.", StringComparison.Ordinal), "appended");
            _multiline.WordWrap = false;
        });
    }
}
