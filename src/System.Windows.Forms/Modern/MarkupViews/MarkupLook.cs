// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System.Drawing;
using System.Drawing.Markup;
using System.Globalization;

namespace System.Windows.Forms;

/// <summary>
/// What a <see cref="MarkupText"/> looks like: the font and colors of its control. Two looks with the same values are
/// equal, so a text is styled again only when something changed.
/// </summary>
internal sealed record MarkupLook
{
    internal Font Font { get; init; }

    internal FontFamily MonospaceFamily { get; init; }

    internal Color ForeColor { get; init; }

    internal Color LinkColor { get; init; }

    internal Color MutedColor { get; init; }

    internal Color CodeBackColor { get; init; }

    internal Color TableHeaderColor { get; init; }

    internal Color BorderColor { get; init; }

    internal Color AccentColor { get; init; }

    internal Color SelectionColor { get; init; }

    internal string StyleSheet { get; init; }

    /// <summary>The function that colors code, or null.</summary>
    internal Func<string, string, IEnumerable<MarkupHighlight>> CodeHighlighter { get; init; }

    /// <summary>The functions that show tags: the same collection for all looks of a control, which makes its texts again when it changes.</summary>
    internal MarkupTagHandlerCollection TagHandlers { get; init; }

    internal bool RightToLeft { get; init; }

    /// <summary>The names of the fenced blocks shown by a template, joined (part of the equality).</summary>
    internal string ObjectNames { get; init; } = string.Empty;

    internal MarkupStyle ToStyle(Func<string, Image> images)
    {
        var style = new MarkupStyle
        {
            ForeColor = ForeColor,
            LinkColor = LinkColor,
            MutedColor = MutedColor,
            CodeBackColor = CodeBackColor,
            BorderColor = BorderColor,
            AccentColor = AccentColor,
            SelectionColor = SelectionColor,
            MonospaceFontFamily = MonospaceFamily,
            RightToLeft = RightToLeft,
            ImageResolver = images,
            StyleSheet = Css(StyleSheet),
        };
        foreach (string name in ObjectNames.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            style.ObjectNames.Add(name);
        }

        style.CodeHighlighter = CodeHighlighter;
        foreach ((string name, Func<MarkupTag, MarkupTagContent> handler) in TagHandlers)
        {
            style.TagHandlers[name] = handler;
        }

        return style;
    }

    // The headers of Markdown tables have the color of code: the palette has a color for each.
    private string Css(string own) => TableHeaderColor == CodeBackColor
        ? own
        : string.Create(CultureInfo.InvariantCulture, $"th {{ background-color: rgba({TableHeaderColor.R},{TableHeaderColor.G},{TableHeaderColor.B},{TableHeaderColor.A / 255.0:0.###}) }}\n{own}");
}
