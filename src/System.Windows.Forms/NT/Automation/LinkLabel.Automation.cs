// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms.Automation;

namespace System.Windows.Forms;

// WinForms-NT: what automation can do with a link label and read from it (docs/MCP.md, "Actions", "Reading data").
public partial class LinkLabel : IAutomationActions, IAutomationData
{
    private static readonly NTAutomationActions s_linkLabelActions = new(
        NTAutomationActions.Action<LinkLabel>("click_link", "A real click on a link's text (LinkClicked runs, as for the user).",
            [NTAutomation.Parameter("link", typeof(object), "The link: its index, or its text (default: the first).", required: false)], (l, a) =>
        {
            if (l._links.Count == 0)
            {
                throw new NTAutomationException("the label has no link");
            }

            int index = a.TryGetValue("link", out object? given) && given is not null
                ? NTAutomation.ItemIndex(l._links.Count, i => l.NTAutomationLinkText(l._links[i]), given is string text ? l.NTAutomationLinkByText(text) : given)
                : 0;
            Link link = l._links[index];
            if (!l.NTIsLinkEnabled(link) || !l.Enabled)
            {
                throw new NTAutomationException($"the link '{l.NTAutomationLinkText(link)}' is disabled");
            }

            Dictionary<string, object?> clicked = new(NTAutomation.Click(l, l.NTAutomationLinkArea(link), twice: false))
            {
                ["link"] = index,
                ["visited"] = link.Visited,
            };
            return clicked;
        }));

    IEnumerable<AutomationActionInfo> IAutomationActions.GetActions() => s_linkLabelActions.Infos;

    object? IAutomationActions.Invoke(string action, IReadOnlyDictionary<string, object?> arguments) => s_linkLabelActions.Invoke(this, action, arguments);

    /// <summary>The links, one row each: their text, whether they are enabled and visited, their LinkData as text.</summary>
    AutomationDataPage IAutomationData.GetData(int offset, int limit)
    {
        List<object?[]> rows = [.. _links.Select(link => new object?[]
        {
            NTAutomationLinkText(link), link.Name, NTIsLinkEnabled(link), link.Visited,
            link.LinkData is null ? null : Convert.ToString(link.LinkData, CultureInfo.InvariantCulture), link.Start, link.Length,
        })];
        return NTAutomation.RowsPage(["Text", "Name", "Enabled", "Visited", "LinkData", "Start", "Length"], rows, offset, limit,
            new Dictionary<string, object?> { ["kind"] = "LinkLabel", ["text"] = Text, ["behavior"] = LinkBehavior.ToString() });
    }

    /// <summary>The text of a link: the part of the label's text it covers.</summary>
    private string NTAutomationLinkText(Link link)
    {
        string text = Text ?? "";
        int start = Math.Clamp(link.Start, 0, text.Length);
        return text.Substring(start, Math.Clamp(link.Length, 0, text.Length - start));
    }

    /// <summary>A link named by its text: the index of the first whose text matches (exactly, then without the mnemonic or case), else the text itself.</summary>
    private object NTAutomationLinkByText(string text)
    {
        for (int i = 0; i < _links.Count; i++)
        {
            if (NTAutomation.Names(text, NTAutomationLinkText(_links[i]), _links[i].Name))
            {
                return i;
            }
        }

        return text;
    }

    /// <summary>Where a link is drawn: the first rectangle of its region (a link wrapped on several lines has several).</summary>
    private Rectangle NTAutomationLinkArea(Link link)
    {
        using Graphics g = CreateGraphicsInternal();
        EnsureRun(g);
        if (link.VisualRegion is null)
        {
            return Rectangle.Empty;
        }

        using Matrix identity = new();
        RectangleF[] scans = link.VisualRegion.GetRegionScans(identity);
        return scans.Length == 0 ? Rectangle.Empty : Rectangle.Round(scans[0]);
    }
}
