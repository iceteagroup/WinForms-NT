// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Globalization;
using System.Net;
using System.Text;

namespace System.Windows.Forms.Platform.Headless;

/// <summary>
///  A node of the tiny DOM of <see cref="HeadlessWebView"/>: elements (upper-case <see cref="TagName"/>) and text nodes
///  (<see cref="TagName"/> = "#text"). Enough HTML for tests: tags, attributes, text, comments are dropped.
/// </summary>
public sealed class HeadlessDomNode
{
    private static readonly HashSet<string> s_voidElements = new(StringComparer.OrdinalIgnoreCase)
    {
        "AREA", "BASE", "BR", "COL", "EMBED", "HR", "IMG", "INPUT", "LINK", "META", "PARAM", "SOURCE", "TRACK", "WBR",
    };

    private static readonly HashSet<string> s_headElements = new(StringComparer.OrdinalIgnoreCase)
    {
        "TITLE", "META", "LINK", "STYLE", "SCRIPT", "BASE",
    };

    internal HeadlessDomNode(int handle, string tagName, string? text = null)
    {
        Handle = handle;
        TagName = tagName;
        Text = text ?? string.Empty;
    }

    /// <summary>The handle of the node in the WinForms-NT DOM protocol.</summary>
    public int Handle { get; }

    public string TagName { get; }

    public bool IsText => TagName == "#text";

    /// <summary>The text of a text node.</summary>
    public string Text { get; set; }

    public List<KeyValuePair<string, string>> Attributes { get; } = [];

    public List<HeadlessDomNode> Children { get; } = [];

    public HeadlessDomNode? Parent { get; internal set; }

    /// <summary>Script properties without an attribute (scrollTop, value...).</summary>
    public Dictionary<string, object?> Properties { get; } = new(StringComparer.Ordinal);

    public IEnumerable<HeadlessDomNode> ElementChildren => Children.Where(c => !c.IsText);

    public string? GetAttribute(string name)
    {
        foreach (KeyValuePair<string, string> attribute in Attributes)
        {
            if (string.Equals(attribute.Key, name, StringComparison.OrdinalIgnoreCase))
            {
                return attribute.Value;
            }
        }

        return null;
    }

    public void SetAttribute(string name, string? value)
    {
        int index = Attributes.FindIndex(a => string.Equals(a.Key, name, StringComparison.OrdinalIgnoreCase));
        if (value is null)
        {
            if (index >= 0)
            {
                Attributes.RemoveAt(index);
            }

            return;
        }

        name = name.ToLowerInvariant();
        if (index >= 0)
        {
            Attributes[index] = new(name, value);
        }
        else
        {
            Attributes.Add(new(name, value));
        }
    }

    public void AppendChild(HeadlessDomNode child) => InsertChild(Children.Count, child);

    public void InsertChild(int index, HeadlessDomNode child)
    {
        child.Parent?.Children.Remove(child);
        child.Parent = this;
        Children.Insert(Math.Clamp(index, 0, Children.Count), child);
    }

    public void Remove()
    {
        Parent?.Children.Remove(this);
        Parent = null;
    }

    /// <summary>The element and all its descendant elements, in document order.</summary>
    public IEnumerable<HeadlessDomNode> DescendantsAndSelf()
    {
        yield return this;
        foreach (HeadlessDomNode child in Children)
        {
            foreach (HeadlessDomNode node in child.DescendantsAndSelf())
            {
                yield return node;
            }
        }
    }

    public IEnumerable<HeadlessDomNode> DescendantElements() => DescendantsAndSelf().Skip(1).Where(n => !n.IsText);

    public string InnerText
    {
        get
        {
            if (IsText)
            {
                return Text;
            }

            StringBuilder builder = new();
            foreach (HeadlessDomNode node in DescendantsAndSelf())
            {
                if (node.IsText && node.Parent is { } parent && parent.TagName is not ("SCRIPT" or "STYLE"))
                {
                    builder.Append(node.Text);
                }
            }

            return builder.ToString();
        }
    }

    public string InnerHtml
    {
        get
        {
            StringBuilder builder = new();
            foreach (HeadlessDomNode child in Children)
            {
                child.Serialize(builder);
            }

            return builder.ToString();
        }
    }

    public string OuterHtml
    {
        get
        {
            StringBuilder builder = new();
            Serialize(builder);
            return builder.ToString();
        }
    }

    private void Serialize(StringBuilder builder)
    {
        if (IsText)
        {
            bool raw = Parent?.TagName is "SCRIPT" or "STYLE";
            builder.Append(raw ? Text : Text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;"));
            return;
        }

        string tag = TagName.ToLowerInvariant();
        builder.Append('<').Append(tag);
        foreach (KeyValuePair<string, string> attribute in Attributes)
        {
            builder.Append(' ').Append(attribute.Key).Append("=\"").Append(attribute.Value.Replace("&", "&amp;").Replace("\"", "&quot;")).Append('"');
        }

        builder.Append('>');
        if (s_voidElements.Contains(TagName))
        {
            return;
        }

        foreach (HeadlessDomNode child in Children)
        {
            child.Serialize(builder);
        }

        builder.Append("</").Append(tag).Append('>');
    }

    public override string ToString() => IsText ? Text : $"<{TagName}> #{Handle}";

    // -----------------------------------------------------------------------------------------------------------
    // Parsing
    // -----------------------------------------------------------------------------------------------------------

    internal static List<HeadlessDomNode> ParseFragment(string html, Func<string, string?, HeadlessDomNode> create)
    {
        HeadlessDomNode root = create("#fragment", null);
        HeadlessDomNode current = root;
        int i = 0;
        while (i < html.Length)
        {
            if (html[i] == '<')
            {
                if (string.CompareOrdinal(html, i, "<!--", 0, 4) == 0)
                {
                    int end = html.IndexOf("-->", i + 4, StringComparison.Ordinal);
                    i = end < 0 ? html.Length : end + 3;
                    continue;
                }

                if (i + 1 < html.Length && (html[i + 1] == '!' || html[i + 1] == '?'))
                {
                    int end = html.IndexOf('>', i);
                    i = end < 0 ? html.Length : end + 1;
                    continue;
                }

                if (i + 1 < html.Length && html[i + 1] == '/')
                {
                    int end = html.IndexOf('>', i);
                    string name = html[(i + 2)..(end < 0 ? html.Length : end)].Trim().ToUpperInvariant();
                    i = end < 0 ? html.Length : end + 1;
                    for (HeadlessDomNode? n = current; n is not null && n != root; n = n.Parent)
                    {
                        if (n.TagName == name)
                        {
                            current = n.Parent ?? root;
                            break;
                        }
                    }

                    continue;
                }

                if (i + 1 < html.Length && char.IsAsciiLetter(html[i + 1]))
                {
                    i = ParseStartTag(html, i + 1, create, ref current);
                    continue;
                }
            }

            int next = html.IndexOf('<', i + 1);
            if (next < 0)
            {
                next = html.Length;
            }

            string text = html[i..next];
            current.AppendChild(create("#text", WebUtility.HtmlDecode(text)));
            i = next;
        }

        List<HeadlessDomNode> nodes = [.. root.Children];
        foreach (HeadlessDomNode node in nodes)
        {
            node.Parent = null;
        }

        return nodes;
    }

    private static int ParseStartTag(string html, int i, Func<string, string?, HeadlessDomNode> create, ref HeadlessDomNode current)
    {
        int start = i;
        while (i < html.Length && (char.IsAsciiLetterOrDigit(html[i]) || html[i] == '-'))
        {
            i++;
        }

        HeadlessDomNode element = create(html[start..i].ToUpperInvariant(), null);
        bool selfClosing = false;
        while (i < html.Length && html[i] != '>')
        {
            char c = html[i];
            if (char.IsWhiteSpace(c))
            {
                i++;
                continue;
            }

            if (c == '/')
            {
                selfClosing = true;
                i++;
                continue;
            }

            int nameStart = i;
            while (i < html.Length && !char.IsWhiteSpace(html[i]) && html[i] is not ('=' or '>' or '/'))
            {
                i++;
            }

            string name = html[nameStart..i];
            string value = string.Empty;
            while (i < html.Length && char.IsWhiteSpace(html[i]))
            {
                i++;
            }

            if (i < html.Length && html[i] == '=')
            {
                i++;
                while (i < html.Length && char.IsWhiteSpace(html[i]))
                {
                    i++;
                }

                if (i < html.Length && html[i] is '"' or '\'')
                {
                    char quote = html[i];
                    int end = html.IndexOf(quote, i + 1);
                    if (end < 0)
                    {
                        end = html.Length;
                    }

                    value = html[(i + 1)..end];
                    i = Math.Min(html.Length, end + 1);
                }
                else
                {
                    int valueStart = i;
                    while (i < html.Length && !char.IsWhiteSpace(html[i]) && html[i] != '>')
                    {
                        i++;
                    }

                    value = html[valueStart..i];
                }
            }

            if (name.Length > 0)
            {
                element.SetAttribute(name, WebUtility.HtmlDecode(value));
            }
        }

        i = Math.Min(html.Length, i + 1);
        current.AppendChild(element);
        if (element.TagName is "SCRIPT" or "STYLE" or "TITLE" or "TEXTAREA")
        {
            // Raw text up to the end tag.
            string endTag = "</" + element.TagName;
            int end = html.IndexOf(endTag, i, StringComparison.OrdinalIgnoreCase);
            if (end < 0)
            {
                end = html.Length;
            }

            string text = html[i..end];
            if (text.Length > 0)
            {
                element.AppendChild(create("#text", element.TagName is "TITLE" or "TEXTAREA" ? WebUtility.HtmlDecode(text) : text));
            }

            int close = html.IndexOf('>', end);
            return close < 0 ? html.Length : close + 1;
        }

        if (!selfClosing && !s_voidElements.Contains(element.TagName))
        {
            current = element;
        }

        return i;
    }

    /// <summary>Parses a document: the result is the HTML element with a HEAD and a BODY, as browsers build it.</summary>
    internal static HeadlessDomNode ParseDocument(string html, Func<string, string?, HeadlessDomNode> create, out string? doctype)
    {
        doctype = null;
        int doctypeIndex = html.IndexOf("<!DOCTYPE", StringComparison.OrdinalIgnoreCase);
        if (doctypeIndex >= 0 && html[..doctypeIndex].Trim().Length == 0)
        {
            int end = html.IndexOf('>', doctypeIndex);
            doctype = html[(doctypeIndex + 9)..(end < 0 ? html.Length : end)].Trim();
        }

        List<HeadlessDomNode> nodes = ParseFragment(html, create);
        HeadlessDomNode? root = nodes.FirstOrDefault(n => n.TagName == "HTML");
        if (root is null)
        {
            root = create("HTML", null);
            foreach (HeadlessDomNode node in nodes)
            {
                if (!(node.IsText && string.IsNullOrWhiteSpace(node.Text)))
                {
                    root.AppendChild(node);
                }
            }
        }

        HeadlessDomNode? head = root.Children.FirstOrDefault(n => n.TagName == "HEAD");
        HeadlessDomNode? body = root.Children.FirstOrDefault(n => n.TagName == "BODY");
        if (head is null || body is null)
        {
            List<HeadlessDomNode> loose = [.. root.Children.Where(n => n != head && n != body)];
            if (head is null)
            {
                head = create("HEAD", null);
                root.InsertChild(0, head);
            }

            if (body is null)
            {
                body = create("BODY", null);
                root.AppendChild(body);
            }

            foreach (HeadlessDomNode node in loose)
            {
                if (s_headElements.Contains(node.TagName) && body.Children.Count == 0)
                {
                    head.AppendChild(node);
                }
                else if (!(node.IsText && string.IsNullOrWhiteSpace(node.Text)))
                {
                    body.AppendChild(node);
                }
                else
                {
                    node.Remove();
                }
            }
        }

        return root;
    }

    internal static string Format(double value) => value.ToString(CultureInfo.InvariantCulture);
}
