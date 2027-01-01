// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System.Drawing;
using System.Drawing.Markup;
using System.Net;

namespace System.Windows.Forms;

/// <summary>What the source of a <see cref="MarkupText"/> is.</summary>
internal enum MarkupTextFormat
{
    Markdown,
    Html,
    PlainText,
}

/// <summary>
/// One formatted text a <see cref="MarkupControl"/> shows: a document of System.Drawing.Markup with its links, its code
/// blocks and the controls hosted in it. All coordinates are those of the text; the control places it.
/// </summary>
internal sealed class MarkupText
{
    private readonly MarkupControl _owner;
    private readonly List<HostedBlock> _hosted = new();
    private MarkupDocument _document;
    private MarkupLook _look;
    private string _source = string.Empty;
    private string _loaded;
    private bool _growing;
    private int _layoutWidth = -1;
    private bool _shrink;
    private bool _mirrored;
    private bool _dirty = true;
    private string _text;
    private string _caretText;
    private IReadOnlyList<LinkArea> _links;
    private IReadOnlyList<CodeArea> _code;

    internal MarkupText(MarkupControl owner, MarkupTextFormat format)
    {
        _owner = owner;
        Format = format;
    }

    /// <summary>A link and the rectangles of its text.</summary>
    internal sealed record LinkArea(string Url, string Title, string Text, IReadOnlyList<Rectangle> Bounds);

    /// <summary>A code block: its text and the place of its copy button.</summary>
    internal sealed record CodeArea(string Code, Rectangle Button);

    private sealed class HostedBlock
    {
        internal MarkupObject Target { get; init; }

        internal MarkupBlock Block { get; init; }

        internal Control Element { get; set; }

        internal int Width { get; set; }
    }

    internal MarkupTextFormat Format { get; }

    /// <summary>An object of the control this text belongs to (a message part).</summary>
    internal object Tag { get; init; }

    internal Size Size { get; private set; }

    internal string Source => _source;

    /// <summary>Sets the source. A Markdown source that only got longer adds to the document instead of starting over.</summary>
    internal bool SetSource(string source)
    {
        source ??= string.Empty;
        if (source == _source)
        {
            return false;
        }

        _growing = _source.Length > 0 && source.StartsWith(_source, StringComparison.Ordinal);
        _source = source;
        _dirty = true;
        return true;
    }

    // ---------------------------------------------------------------------------------------------------------
    // Layout
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Lays the text out in a width; <paramref name="shrink"/> makes it as narrow as its lines when it is only
    /// paragraphs (a message bubble).
    /// </summary>
    internal Size Layout(int width, MarkupLook look, bool shrink = false)
    {
        width = Math.Max(1, width);
        bool changed = Update(look);
        changed |= MeasureHosted(width);
        if (!changed && !_dirty && width == _layoutWidth && shrink == _shrink)
        {
            return Size;
        }

        _dirty = false;
        _mirrored = look.RightToLeft;
        _layoutWidth = width;
        _shrink = shrink;
        SizeF size = _document.Layout(width);

        // A control inside a list or a quote has less room than the text.
        if (FitHosted())
        {
            size = _document.Layout(width);
        }

        if (shrink && _document.Objects.Count == 0 && IsParagraphs() && Extent() is int extent && extent < width - 1)
        {
            SizeF narrow = _document.Layout(extent);
            size = narrow.Height <= size.Height + 0.5F ? narrow : _document.Layout(width);
        }

        Size = new Size((int)Math.Ceiling(size.Width), (int)Math.Ceiling(size.Height));
        _links = null;
        _code = null;
        return Size;
    }

    // Makes, continues or restyles the document. Returns whether it has to be laid out again.
    private bool Update(MarkupLook look)
    {
        bool changed = false;
        if (_document is null || (_source != _loaded && !(_growing && Format == MarkupTextFormat.Markdown)))
        {
            MarkupStyle style = look.ToStyle(_owner.ResolveImage);
            _document = Format switch
            {
                MarkupTextFormat.Markdown => MarkupDocument.FromMarkdown(_source, look.Font, style),
                MarkupTextFormat.Html => MarkupDocument.FromHtml(_source, look.Font, style),
                _ => MarkupDocument.FromHtml(
                    "<div style=\"white-space:pre-wrap;overflow-wrap:break-word;line-height:1.5\">" + WebUtility.HtmlEncode(_source) + "</div>", look.Font, style),
            };
            _owner.OnDocumentReplaced(this);
            changed = true;
        }
        else
        {
            if (_source != _loaded)
            {
                _document.Append(_source.Substring(_loaded.Length));
                changed = true;
            }

            if (look != _look)
            {
                _document.Restyle(look.Font, look.ToStyle(_owner.ResolveImage));
                changed = true;
            }
        }

        _loaded = _source;
        _look = look;
        if (changed)
        {
            _text = _caretText = null;
            SyncHosted();
        }

        return changed;
    }

    /// <summary>The colors changed without a layout pass (a theme's resources): styles the document in its last width.</summary>
    internal void Restyle(MarkupLook look)
    {
        if (_document is not null && look != _look && _layoutWidth >= 0)
        {
            Layout(_layoutWidth, look, _shrink);
        }
    }

    // Text made only of paragraphs can be drawn narrower; tables, code, quotes and rules take the width they are given.
    private bool IsParagraphs()
    {
        if (Format == MarkupTextFormat.PlainText)
        {
            return true;
        }

        if (Format == MarkupTextFormat.Html || _source.Contains('|') || _source.Contains("```") || _source.Contains("~~~"))
        {
            return false;
        }

        foreach (ReadOnlySpan<char> line in _source.AsSpan().EnumerateLines())
        {
            ReadOnlySpan<char> text = line.TrimStart();
            if (text.StartsWith(">") || text.StartsWith("---") || text.StartsWith("***") || text.StartsWith("___") || line.StartsWith("    ") || line.StartsWith("\t"))
            {
                return false;
            }
        }

        return true;
    }

    // How wide the widest line is.
    private int? Extent()
    {
        // Line by line: a left-to-right text in a right-to-left layout starts at the other side.
        float extent = 0, left = 0, right = 0, bottom = float.MinValue;
        foreach (RectangleF part in _document.GetTextBounds(0, _document.TextLength))
        {
            if (part.Top + (part.Height / 2) > bottom)
            {
                (left, right, bottom) = (part.Left, part.Right, part.Bottom);
            }
            else
            {
                (left, right, bottom) = (Math.Min(left, part.Left), Math.Max(right, part.Right), Math.Max(bottom, part.Bottom));
            }

            extent = Math.Max(extent, right - left);
        }

        return extent > 0 ? (int)Math.Ceiling(extent + 0.5f) : null;
    }

    internal void SetImage(string source, Image image)
    {
        if (_document is not null)
        {
            _document.SetImage(source, image);
            _dirty = true;
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Hosted controls (BlockTemplates)
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>The templates changed: the controls are made again.</summary>
    internal void ResetHosted()
    {
        foreach (HostedBlock hosted in _hosted)
        {
            Remove(hosted);
        }

        _hosted.Clear();
        _loaded = null;
        _document = null;
        _dirty = true;
    }

    private void Remove(HostedBlock hosted)
    {
        if (hosted.Element is not null)
        {
            _owner.Unhost(hosted.Element);
            hosted.Element = null;
        }
    }

    private void SyncHosted()
    {
        if (_document.Objects.Count == 0 && _hosted.Count == 0)
        {
            return;
        }

        var previous = new List<HostedBlock>(_hosted);
        _hosted.Clear();
        foreach (MarkupObject target in _document.Objects)
        {
            // The control stays while its block does: the same object of a growing text, or the same block of a new one.
            HostedBlock same = previous.Find(h => ReferenceEquals(h.Target, target))
                ?? previous.Find(h => h.Block.Name == target.Name && h.Block.Info == target.Info && h.Block.Text == target.Text && Equals(h.Block.Data, target.Tag));
            if (same is not null)
            {
                previous.Remove(same);
            }

            HostedBlock hosted = ReferenceEquals(same?.Target, target) ? same : new HostedBlock
            {
                Target = target,
                Block = same?.Block ?? new MarkupBlock(target.Name) { Data = target.Tag },
                Element = same?.Element,
            };
            hosted.Block.Update(target.Info, target.Text);
            _hosted.Add(hosted);

            // While the block still arrives only its room is there: a template never sees half of its text.
            if (hosted.Element is null && (target.IsComplete || !_growing))
            {
                hosted.Element = _owner.BlockTemplates.Create(hosted.Block);
                if (hosted.Element is not null)
                {
                    _owner.Host(hosted.Element);
                }
            }
        }

        foreach (HostedBlock hosted in previous)
        {
            Remove(hosted);
        }
    }

    private bool MeasureHosted(int width)
    {
        bool changed = false;
        foreach (HostedBlock hosted in _hosted)
        {
            if (hosted.Width <= 0 || width != _layoutWidth)
            {
                hosted.Width = width;
            }

            changed |= Measure(hosted);
        }

        return changed;
    }

    private bool FitHosted()
    {
        bool changed = false;
        foreach (HostedBlock hosted in _hosted)
        {
            int room = (int)hosted.Target.Bounds.Width;
            if (hosted.Element is not null && IsStretched(hosted.Element) && room > 0 && room != hosted.Width)
            {
                hosted.Width = room;
                changed |= Measure(hosted);
            }
        }

        return changed;
    }

    private bool Measure(HostedBlock hosted)
    {
        SizeF before = hosted.Target.Size;
        if (hosted.Element is null && !before.IsEmpty && _owner.TagHandlers[hosted.Target.Name] is not null)
        {
            // The size is that of the function.
        }
        else if (hosted.Element is null)
        {
            hosted.Target.Size = new SizeF(0, 40);
        }
        else
        {
            Size size = MarkupControl.MeasureHosted(hosted.Element, hosted.Width);
            hosted.Target.Size = new SizeF(IsStretched(hosted.Element) ? 0 : size.Width, size.Height);
        }

        return hosted.Target.Size != before;
    }

    private static bool IsStretched(Control element) => MarkupControl.IsStretched(element);

    internal IEnumerable<SizeF> ObjectSizes => _document.Objects.Select(o => o.Size);

    internal bool HasHosted => _hosted.Count > 0;

    internal IEnumerable<Control> HostedControls => _hosted.Select(h => h.Element).OfType<Control>();

    internal void ArrangeHosted(Point origin)
    {
        foreach (HostedBlock hosted in _hosted)
        {
            if (hosted.Element is not null)
            {
                // The place is between two pixels at times; the size is the one that was measured.
                Rectangle bounds = Rectangle.Round(hosted.Target.Bounds);
                bounds.Offset(origin);
                _owner.ArrangeHosted(hosted.Element, bounds);
            }
        }
    }

    /// <summary>Removes the controls of a text that is no longer shown.</summary>
    internal void Release()
    {
        foreach (HostedBlock hosted in _hosted)
        {
            Remove(hosted);
        }

        _hosted.Clear();
        _document = null;
        _loaded = null;
        _dirty = true;
    }

    // ---------------------------------------------------------------------------------------------------------
    // Drawing
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>Draws the text; what is outside the clip of <paramref name="g"/> costs nothing.</summary>
    internal void Render(Graphics g, Point origin, Color placeholder)
    {
        if (_document is null || Size.Width <= 0 || Size.Height <= 0)
        {
            return;
        }

        NTTextRendering.Apply(g, _look.Font);
        _document.Draw(g, origin);
        foreach (HostedBlock hosted in _hosted)
        {
            if (hosted.Element is null)
            {
                Rectangle bounds = ToRectangle(hosted.Target.Bounds);
                bounds.Offset(origin);
                WorkflowDraw.Border(g, placeholder, bounds, 6, 1);
            }
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Text, selection, links and code
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>The shown text, without the markup.</summary>
    internal string Text => _document is null ? string.Empty : _text ??= _document.GetText();

    /// <summary>
    /// The text by position: <see cref="Text"/> leaves the controls out and has the whole text of an image, and here each
    /// is one character, as in the selection.
    /// </summary>
    internal string CaretText
    {
        get
        {
            if (_caretText is null)
            {
                _caretText = Text;
                if (_document is not null && (_document.Objects.Count > 0 || _caretText.Length != Length))
                {
                    var text = new char[Length];
                    for (int i = 0; i < text.Length; i++)
                    {
                        text[i] = _document.GetText(i, 1) is [char c] ? c : '\uFFFC';
                    }

                    _caretText = new string(text);
                }
            }

            return _caretText;
        }
    }

    internal int Length => _document?.TextLength ?? 0;

    internal int SelectionStart => _document?.SelectionStart ?? 0;

    internal int SelectionLength => _document?.SelectionLength ?? 0;

    internal string GetText(int start, int length) => _document is null ? string.Empty : _document.GetText(start, length);

    internal int PositionAt(Point point) => _document is null ? 0 : _document.GetPositionAt(point);

    internal (int Start, int Length) WordAt(int position)
    {
        if (_document is null)
        {
            return (0, 0);
        }

        _document.GetWordAt(Math.Clamp(position, 0, Length), out int start, out int length);
        return (start, length);
    }

    internal Rectangle[] BoundsOf(int start, int length) => _document is null ? Array.Empty<Rectangle>() : Array.ConvertAll(_document.GetTextBounds(start, length), ToRectangle);

    internal void Select(int start, int length)
    {
        if (_document is null)
        {
            return;
        }

        start = Math.Clamp(start, 0, Length);
        _document.Select(start, Math.Clamp(length, 0, Length - start));
    }

    internal IReadOnlyList<LinkArea> Links
    {
        get
        {
            if (_links is null)
            {
                var links = new List<LinkArea>();
                if (_document is not null)
                {
                    foreach (MarkupLink link in _document.Links)
                    {
                        links.Add(new LinkArea(link.Url, link.Title, _document.GetText(link.Start, link.Length), BoundsOf(link.Start, link.Length)));
                    }
                }

                _links = links;
            }

            return _links;
        }
    }

    /// <summary>The code blocks of Markdown.</summary>
    internal IReadOnlyList<CodeArea> CodeBlocks
    {
        get
        {
            if (_code is null)
            {
                var areas = new List<CodeArea>();
                if (Format == MarkupTextFormat.Markdown && _document is not null)
                {
                    string text = CaretText;
                    int from = 0;
                    foreach ((string name, string code) in MarkdownFences.Read(_source))
                    {
                        if (code.Length == 0 || _look.ObjectNames.Split('\n').Contains(name, StringComparer.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        int at = text.IndexOf(code, from, StringComparison.Ordinal);
                        if (at < 0)
                        {
                            continue;
                        }

                        from = at + code.Length;
                        Rectangle line = BoundsOf(at, Math.Max(1, code.AsSpan().IndexOf('\n') is int end and > 0 ? end : code.Length)).FirstOrDefault();
                        if (!line.IsEmpty)
                        {
                            areas.Add(new CodeArea(code, new Rectangle(_mirrored ? 5 : Size.Width - MarkupControl.CopyButtonSize - 5, line.Top - 6, MarkupControl.CopyButtonSize, MarkupControl.CopyButtonSize)));
                        }
                    }
                }

                _code = areas;
            }

            return _code;
        }
    }

    private static Rectangle ToRectangle(RectangleF r)
    {
        int left = (int)Math.Floor(r.X), top = (int)Math.Floor(r.Y);
        return new Rectangle(left, top, Math.Max(0, (int)Math.Ceiling(r.Right) - left), Math.Max(0, (int)Math.Ceiling(r.Bottom) - top));
    }
}

/// <summary>Reads the fenced code blocks of a Markdown text, for their copy buttons.</summary>
internal static class MarkdownFences
{
    internal static IEnumerable<(string Name, string Code)> Read(string source)
    {
        if (!source.Contains("```", StringComparison.Ordinal) && !source.Contains("~~~", StringComparison.Ordinal))
        {
            yield break;
        }

        string[] lines = source.ReplaceLineEndings("\n").Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            if (Opening(lines[i]) is not { } fence)
            {
                continue;
            }

            var code = new List<string>();
            for (i++; i < lines.Length && !IsClosing(lines[i], fence); i++)
            {
                // The fence's own indentation, and that of the list or quote around it, is not part of the code.
                string line = lines[i];
                int cut = 0;
                while (cut < fence.Indent && cut < line.Length && line[cut] is ' ' or '>')
                {
                    cut++;
                }

                code.Add(line.Substring(cut));
            }

            yield return (fence.Name, string.Join('\n', code).TrimEnd('\n'));
        }
    }

    private readonly record struct Fence(char Mark, int Count, int Indent, string Name);

    private static Fence? Opening(string line)
    {
        int indent = 0;
        while (indent < line.Length && line[indent] is ' ' or '>')
        {
            indent++;
        }

        // A fence can start on the line of its list item.
        if (indent + 1 < line.Length && line[indent] is '-' or '*' or '+' && line[indent + 1] == ' ')
        {
            indent += 2;
            while (indent < line.Length && line[indent] == ' ')
            {
                indent++;
            }
        }

        if (indent >= line.Length || line[indent] is not ('`' or '~'))
        {
            return null;
        }

        char mark = line[indent];
        int count = 0;
        while (indent + count < line.Length && line[indent + count] == mark)
        {
            count++;
        }

        string info = line.Substring(indent + count).Trim();
        return count < 3 || (mark == '`' && info.Contains('`')) ? null : new Fence(mark, count, indent, info.Split(' ', 2)[0]);
    }

    private static bool IsClosing(string line, Fence fence)
    {
        string text = line.TrimStart(' ', '>').TrimEnd();
        return text.Length >= fence.Count && text.All(c => c == fence.Mark);
    }
}
