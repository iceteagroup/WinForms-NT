// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
///  The managed replacement of the shell AutoComplete object (SHAutoComplete / IAutoComplete2) that Windows attaches
///  to the edit control of a <see cref="TextBox"/> or a <see cref="ComboBox"/>:
///  <list type="bullet">
///   <item><see cref="AutoCompleteMode.Append"/>: while typing at the end of the text, the rest of the first
///    matching string is appended and selected;</item>
///   <item><see cref="AutoCompleteMode.Suggest"/>: a dropdown (<see cref="NTListPopup"/>) lists the matching
///    strings below the control; Up/Down/PageUp/PageDown choose one (its text goes in the edit), Enter or a click
///    accepts it, Escape closes the list and restores the typed text;</item>
///   <item><see cref="AutoCompleteMode.SuggestAppend"/>: both.</item>
///  </list>
///  Matching is a case-insensitive prefix match, the suggestions are sorted.
/// </summary>
/// <remarks>
///  <para>
///   The sources are <see cref="AutoCompleteSource.CustomSource"/>, <see cref="AutoCompleteSource.ListItems"/>
///   (combo box items), <see cref="AutoCompleteSource.FileSystem"/> and
///   <see cref="AutoCompleteSource.FileSystemDirectories"/> (the entries of the typed directory), and the lists of
///   <see cref="AutoCompleteHistory"/> for <see cref="AutoCompleteSource.HistoryList"/>,
///   <see cref="AutoCompleteSource.RecentlyUsedList"/>, <see cref="AutoCompleteSource.AllUrl"/> and
///   <see cref="AutoCompleteSource.AllSystemSources"/> (WinForms-NT keeps them in place of the shell's URL history and
///   most recently used list): a web address also matches without its scheme and "www.", and the text accepted with
///   Enter in such a box is added to them (<see cref="OnTextAccepted"/>).
///  </para>
/// </remarks>
internal sealed class NTAutoComplete : IDisposable
{
    /// <summary>The number of suggestions shown without scrolling.</summary>
    private const int MaxVisibleItems = 12;

    private readonly Control _owner;
    private readonly Func<NTTextEditor> _editor;
    private NTListPopup? _popup;
    private NTListBox? _list;
    private string[] _suggestions = [];
    private string _typedText = string.Empty;
    private string _lastText = string.Empty;
    private bool _updating;

    internal NTAutoComplete(Control owner, Func<NTTextEditor> editor)
    {
        _owner = owner;
        _editor = editor;
    }

    internal AutoCompleteMode Mode { get; set; }

    internal AutoCompleteSource Source { get; set; }

    /// <summary>The strings of <see cref="AutoCompleteSource.CustomSource"/> and <see cref="AutoCompleteSource.ListItems"/>.</summary>
    internal Func<IEnumerable<string?>>? Strings { get; set; }

    /// <summary>Whether the suggestion list is shown.</summary>
    internal bool IsOpen => _popup is { } popup && popup.NTIsPopupOpen;

    /// <summary>The suggestion list (for tests).</summary>
    internal NTListBox? List => _list;

    /// <summary>The popup (for tests).</summary>
    internal NTListPopup? Popup => _popup;

    /// <summary>A suggestion was accepted with Enter or a click (the owner may notify, like the combo box does).</summary>
    internal event Action? Accepted;

    /// <summary>Whether the edit text is being changed by the AutoComplete object itself.</summary>
    internal bool IsUpdating => _updating;

    /// <summary>The owner's text changed (by the user or by code): resynchronizes the remembered text.</summary>
    internal void Reset()
    {
        _lastText = _editor().Text;
        _typedText = _lastText;
        Close();
    }

    /// <summary>The user changed the edit text: completes and suggests.</summary>
    internal void OnUserTextChanged()
    {
        if (_updating || Mode == AutoCompleteMode.None)
        {
            return;
        }

        NTTextEditor editor = _editor();
        string text = editor.Text;
        // Append only when characters were added at the end (not after a deletion of the completion).
        bool typedAtEnd = text.Length > _typedText.Length
            && editor.SelectionLength == 0
            && editor.CaretIndex == text.Length;
        _lastText = text;
        _typedText = text;

        if (text.Length == 0)
        {
            Close();
            return;
        }

        string[] matches = GetMatches(text);
        if (Mode is AutoCompleteMode.Append or AutoCompleteMode.SuggestAppend && typedAtEnd)
        {
            // Only a string that starts with the text can be completed (a web address may match after its scheme).
            string? match = matches.FirstOrDefault(m => m.StartsWith(text, StringComparison.CurrentCultureIgnoreCase));
            if (match is not null && match.Length > text.Length)
            {
                SetEditText(text + match[text.Length..], text.Length, match.Length - text.Length);
            }
        }

        if (Mode is AutoCompleteMode.Suggest or AutoCompleteMode.SuggestAppend)
        {
            if (matches.Length == 0 || (matches.Length == 1 && string.Equals(matches[0], text, StringComparison.CurrentCultureIgnoreCase)))
            {
                Close();
            }
            else
            {
                Show(matches);
            }
        }
    }

    /// <summary>
    ///  A key went down in the owner: navigation and Enter/Escape go to the suggestion list while it is open.
    ///  Returns whether the key was used.
    /// </summary>
    internal bool HandleKeyDown(Keys keyData)
    {
        if (!IsOpen || _list is not { } list)
        {
            return false;
        }

        Keys key = keyData & Keys.KeyCode;
        if ((keyData & (Keys.Alt | Keys.Control)) != 0)
        {
            return false;
        }

        switch (key)
        {
            case Keys.Up:
            case Keys.Down:
            case Keys.PageUp:
            case Keys.PageDown:
                int current = list.CurrentSelection;
                int page = Math.Max(1, list.PageSize - 1);
                int target = key switch
                {
                    Keys.Up => current < 0 ? list.Count - 1 : current - 1,
                    Keys.Down => current + 1,
                    Keys.PageUp => current < 0 ? 0 : Math.Max(0, current - page),
                    _ => current < 0 ? 0 : Math.Min(list.Count - 1, current + page),
                };

                if (target < 0 || target >= list.Count)
                {
                    // Past either end: back to the typed text, nothing selected.
                    list.SetCurrentSelection(-1);
                    SetEditText(_typedText, _typedText.Length, 0);
                }
                else
                {
                    list.SetCurrentSelection(target);
                    string item = _suggestions[target];
                    SetEditText(item, item.Length, 0);
                }

                return true;
            case Keys.Return:
                Accept(list.CurrentSelection);
                return true;
            case Keys.Escape:
                if (list.CurrentSelection >= 0)
                {
                    SetEditText(_typedText, _typedText.Length, 0);
                }

                Close();
                return true;
        }

        return false;
    }

    /// <summary>Whether a key is used by the open suggestion list (IsInputKey of the owner).</summary>
    internal bool WantsKey(Keys keyData)
        => IsOpen && (keyData & (Keys.Alt | Keys.Control)) == 0
            && (keyData & Keys.KeyCode) is Keys.Return or Keys.Escape or Keys.Up or Keys.Down or Keys.PageUp or Keys.PageDown;

    private void Accept(int index)
    {
        if (index >= 0 && index < _suggestions.Length)
        {
            string item = _suggestions[index];
            SetEditText(item, item.Length, 0);
        }
        else
        {
            NTTextEditor editor = _editor();
            editor.Select(editor.TextLength, editor.TextLength);
        }

        Close();
        Accepted?.Invoke();
    }

    private void SetEditText(string text, int selectionStart, int selectionLength)
    {
        NTTextEditor editor = _editor();
        _updating = true;
        try
        {
            if (editor.Text != text)
            {
                editor.Replace(0, editor.TextLength, text);
            }

            editor.Select(selectionStart, selectionStart + selectionLength);
            _lastText = editor.Text;
        }
        finally
        {
            _updating = false;
        }
    }

    // ------------------------------------------------------------------------------------------------------------
    // Matching
    // ------------------------------------------------------------------------------------------------------------

    internal string[] GetMatches(string prefix)
    {
        SortedSet<string> matches = new(StringComparer.CurrentCultureIgnoreCase);
        foreach (string? s in GetStrings(prefix))
        {
            if (!string.IsNullOrEmpty(s) && s.StartsWith(prefix, StringComparison.CurrentCultureIgnoreCase))
            {
                matches.Add(s);
            }
        }

        if (AutoCompleteHistory.NTUsesLists(Source))
        {
            // Web addresses also match after their scheme and "www." (as the shell's URL lists).
            foreach (string url in AutoCompleteHistory.NTGetStrings(Source))
            {
                if (AutoCompleteHistory.NTMatchesUrl(url, prefix))
                {
                    matches.Add(url);
                }
            }
        }

        return [.. matches];
    }

    private IEnumerable<string?> GetStrings(string prefix)
    {
        AutoCompleteSource source = Source;
        if (source is AutoCompleteSource.CustomSource or AutoCompleteSource.ListItems)
        {
            return Strings?.Invoke() ?? [];
        }

        if (source is AutoCompleteSource.FileSystem or AutoCompleteSource.FileSystemDirectories)
        {
            return GetFileSystemEntries(prefix, directoriesOnly: source == AutoCompleteSource.FileSystemDirectories);
        }

        if (source == AutoCompleteSource.AllSystemSources)
        {
            return GetFileSystemEntries(prefix, directoriesOnly: false).Concat(AutoCompleteHistory.NTGetStrings(source));
        }

        // AllUrl, HistoryList and RecentlyUsedList: the lists WinForms-NT keeps in place of the shell's.
        return AutoCompleteHistory.NTGetStrings(source);
    }

    /// <summary>
    ///  Enter was pressed in the owner with <paramref name="text"/>: a source that reads the URL history or the most
    ///  recently used list records it (see <see cref="AutoCompleteHistory"/>).
    /// </summary>
    internal void OnTextAccepted(string text)
    {
        if (Mode != AutoCompleteMode.None)
        {
            AutoCompleteHistory.NTRecordAccepted(text, Source);
        }
    }

    private static IEnumerable<string> GetFileSystemEntries(string prefix, bool directoriesOnly)
    {
        string? directory;
        try
        {
            directory = prefix.EndsWith(Path.DirectorySeparatorChar) || prefix.EndsWith(Path.AltDirectorySeparatorChar)
                ? prefix
                : Path.GetDirectoryName(prefix);
            if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory))
            {
                return [];
            }

            IEnumerable<string> entries = directoriesOnly
                ? Directory.EnumerateDirectories(directory)
                : Directory.EnumerateFileSystemEntries(directory);
            return entries.Take(1000).ToArray();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return [];
        }
    }

    // ------------------------------------------------------------------------------------------------------------
    // Suggestion list
    // ------------------------------------------------------------------------------------------------------------

    private void Show(string[] matches)
    {
        if (!_owner.IsHandleCreated || !_owner.Visible)
        {
            return;
        }

        _suggestions = matches;
        if (_list is null)
        {
            _list = new NTListBox { VerticalScrollBar = true };
            _popup = new NTListPopup(_list, DrawItem);
            _popup.ItemClicked += Accept;
            _popup.CloseRequested += _ => Close();
        }

        NTListBox list = _list;
        list.ItemHeight = ListBox.NTGetTextMetricHeight(_owner.Font) + 2;
        list.Clear();
        foreach (string match in matches)
        {
            list.Add(match);
        }

        list.SetCurrentSelection(-1);
        list.TopIndex = 0;

        int visible = Math.Min(matches.Length, MaxVisibleItems);
        Rectangle anchor = _owner.RectangleToScreen(new Rectangle(Point.Empty, _owner.Size));
        anchor.Offset(-_owner.NTClientRectangleInWindow.X, -_owner.NTClientRectangleInWindow.Y);
        Size size = NTListPopup.SizeFromListSize(new Size(anchor.Width - 2, visible * list.ItemHeight));
        Rectangle bounds = NTPopupManager.PlaceNear(anchor, size);
        NTListPopup popup = _popup!;
        popup.Font = _owner.Font;
        popup.ListBackColor = SystemColors.Window;
        popup.NTShowPopup(_owner, bounds, new NTPopupOptions
        {
            AutoClose = true,
            TakesKeyboard = false,
            ExcludedScreenArea = anchor,
        });
    }

    private void DrawItem(Graphics g, int index, Rectangle bounds, DrawItemState state)
    {
        if (index < 0 || _list is not { } list)
        {
            return;
        }

        bool selected = (state & DrawItemState.Selected) != 0;
        if (NTFluentMenu.IsEnabled)
        {
            // Windows 11: the subtle rounded highlight (NTFluentMenu), the text keeps its color.
            Color fluentFore = NTFluentMenu.PaintListItem(g, bounds, SystemColors.Window, SystemColors.WindowText, selected, chosen: false, rightToLeft: false);
            TextRenderer.DrawText(
                g,
                list.GetText(index),
                _owner.Font,
                new Rectangle(bounds.X + NTFluentMenu.ListTextIndent, bounds.Y, bounds.Width - NTFluentMenu.ListTextIndent, bounds.Height),
                fluentFore,
                TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            return;
        }

        Color back = selected ? SystemColors.Highlight : SystemColors.Window;
        Color fore = selected ? SystemColors.HighlightText : SystemColors.WindowText;
        if (selected)
        {
            g.FillRectangle(NTThemeBrushes.Brush(back), bounds);
        }

        Rectangle text = new(bounds.X + 3, bounds.Y, bounds.Width - 3, bounds.Height);
        TextRenderer.DrawText(
            g,
            list.GetText(index),
            _owner.Font,
            text,
            fore,
            back,
            TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }

    /// <summary>Closes the suggestion list.</summary>
    internal void Close()
    {
        if (_popup is { } popup && popup.NTIsPopupOpen)
        {
            popup.NTHidePopup();
        }
    }

    public void Dispose()
    {
        _popup?.Dispose();
        _popup = null;
        _list = null;
    }
}
