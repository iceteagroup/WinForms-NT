// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Globalization;
using System.Windows.Forms.Automation;

namespace System.Windows.Forms;

// WinForms-NT: what assistive technology and automation see of a formatted text (docs/MCP.md): its text, its links and copy
// buttons as parts, the controls of the application as themselves.
public abstract partial class MarkupControl
{
    /// <summary>A part of the content for assistive technology. The bounds are those of the content.</summary>
    internal sealed record AccessiblePart(AccessibleRole Role, string? Name, Rectangle Bounds)
    {
        internal string? Description { get; init; }

        internal string? Value { get; init; }

        internal AccessibleStates State { get; init; }

        internal Action? Invoke { get; init; }

        internal string? ActionName { get; init; }

        internal Control? Control { get; init; }

        internal IReadOnlyList<AccessiblePart> Children { get; init; } = [];
    }

    internal virtual AccessibleRole ContentRole => AccessibleRole.Document;

    internal virtual string? ContentName => null;

    internal virtual string? ContentValue => null;

    internal abstract IReadOnlyList<AccessiblePart> GetAccessibleParts();

    /// <summary>A link or a button as assistive technology sees it, or null for the other lines of a link.</summary>
    internal virtual AccessiblePart? DescribePart(WorkflowParts.Part part)
    {
        if (part.Key is not TextPart key)
        {
            return null;
        }

        if (key.Kind == "copy")
        {
            return PartOf(part, AccessibleRole.PushButton, ControlText.Get("MarkupCopyCode", null));
        }

        if (key.Line > 0)
        {
            return null;
        }

        MarkupText.LinkArea link = key.Text.Links[key.Index];
        return PartOf(part, AccessibleRole.Link, link.Text) with { Description = string.IsNullOrEmpty(link.Title) ? link.Url : link.Title, Value = link.Url };
    }

    private protected AccessiblePart PartOf(WorkflowParts.Part part, AccessibleRole role, string? name) => new(role, name, part.Bounds)
    {
        Invoke = part.Enabled ? part.Activate : null,
        ActionName = SR.AccessibleActionClick,
        State = (part.Enabled ? AccessibleStates.Focusable : AccessibleStates.Unavailable) | (_parts.IsFocused(part.Key) ? AccessibleStates.Focused : 0),
    };

    private protected IEnumerable<AccessiblePart> HostedParts(IEnumerable<Control> hosted)
        => hosted.Select(c => new AccessiblePart(AccessibleRole.Client, c.AccessibleName, c.Bounds) { Control = c });

    /// <inheritdoc/>
    protected override AccessibleObject CreateAccessibilityInstance() => new MarkupAccessibleObject(this);

    private sealed class MarkupAccessibleObject(MarkupControl owner) : ControlAccessibleObject(owner)
    {
        private IReadOnlyList<AccessiblePart> Parts => owner.IsHandleCreated ? owner.GetAccessibleParts() : [];

        public override AccessibleRole Role => owner.AccessibleRole is not AccessibleRole.Default and var role ? role : owner.ContentRole;

        public override string? Name { get => owner.AccessibleName ?? owner.ContentName ?? base.Name; set => base.Name = value; }

        public override string? Value { get => owner.ContentValue ?? base.Value; set => base.Value = value; }

        public override int GetChildCount() => Parts.Count;

        public override AccessibleObject? GetChild(int index) => Child(owner, this, Parts, index);

        internal static AccessibleObject? Child(MarkupControl owner, AccessibleObject parent, IReadOnlyList<AccessiblePart> parts, int index)
            => index < 0 || index >= parts.Count ? null : parts[index].Control is { } control ? control.AccessibilityObject : new PartAccessibleObject(owner, parent, parts[index]);
    }

    private sealed class PartAccessibleObject(MarkupControl owner, AccessibleObject parent, AccessiblePart part) : AccessibleObject
    {
        public override AccessibleObject? Parent => parent;

        public override AccessibleRole Role => part.Role;

        public override string? Name { get => part.Name; set { } }

        public override string? Description => part.Description;

        public override string? Value { get => part.Value; set { } }

        public override AccessibleStates State => part.State | (Rectangle.Intersect(owner.ToClient(part.Bounds), owner.ClientRectangle).IsEmpty ? AccessibleStates.Offscreen : 0);

        public override Rectangle Bounds => owner.IsHandleCreated ? owner.RectangleToScreen(owner.ToClient(part.Bounds)) : Rectangle.Empty;

        public override string? DefaultAction => part.Invoke is null ? null : part.ActionName;

        public override void DoDefaultAction() => part.Invoke?.Invoke();

        public override int GetChildCount() => part.Children.Count;

        public override AccessibleObject? GetChild(int index) => MarkupAccessibleObject.Child(owner, this, part.Children, index);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Automation
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>The link an automation client means: its index, its text or its address.</summary>
    internal static MarkupText.LinkArea FindLink(MarkupText text, object what, out int index)
    {
        string? wanted = Convert.ToString(what, CultureInfo.InvariantCulture);
        index = NTAutomation.ItemIndex(text.Links.Count, i => string.Equals(text.Links[i].Url, wanted, StringComparison.OrdinalIgnoreCase) ? wanted : text.Links[i].Text, what);
        return text.Links[index];
    }

    /// <summary>A real click on a link, scrolled into view first.</summary>
    internal Dictionary<string, object?> ClickLink(MarkupText text, object what)
    {
        EnsureLayout();
        MarkupText.LinkArea link = FindLink(text, what, out int index);
        return new(ClickPart(new TextPart(text, "link", index, 0), "the link " + link.Text)) { ["url"] = link.Url };
    }

    internal IReadOnlyDictionary<string, object?> ClickPart(object key, string what)
    {
        EnsureLayout();
        return NTAutomation.ClickListPart(this, _parts, _scrollBar, key, what);
    }
}

public abstract partial class MarkupView : IAutomationActions, IAutomationData
{
    private static readonly NTAutomationActions s_markupActions = new(
        NTAutomationActions.Action<MarkupView>("click_link", "A real click on a link of the text (LinkClick; the application decides what opens).",
            [NTAutomation.Parameter("link", typeof(object), "The link: its index, its text or its address.")], (v, a) =>
        {
            v.EnsureLayout();
            return v.ClickLink(v._content, NTAutomation.Required(a, "link"));
        }),
        NTAutomationActions.Action<MarkupView>("select_text", "Selects a text (its first occurrence) and scrolls it into view; without a text, everything.",
            [NTAutomation.Parameter("text", typeof(string), "The text to select, as it is shown.", required: false)], (v, a) =>
        {
            if (!v.IsTextSelectionEnabled)
            {
                throw new NTAutomationException("text cannot be selected (IsTextSelectionEnabled is off)");
            }

            if (NTAutomation.Text(a, "text") is { Length: > 0 } text)
            {
                int start = v.PlainText.IndexOf(text, StringComparison.OrdinalIgnoreCase);
                if (start < 0)
                {
                    throw new NTAutomationException($"the text does not contain '{text}'");
                }

                v.Select(start, text.Length);
                foreach (Rectangle line in v._content.BoundsOf(start, text.Length).Take(1))
                {
                    Rectangle bounds = line;
                    bounds.Offset(v.Origin);
                    v._scrollBar.EnsureVisible(bounds);
                }
            }
            else
            {
                v.SelectAll();
            }

            return new Dictionary<string, object?> { ["selected"] = v.SelectedText };
        }));

    IEnumerable<AutomationActionInfo> IAutomationActions.GetActions() => s_markupActions.Infos;

    object? IAutomationActions.Invoke(string action, IReadOnlyDictionary<string, object?> arguments) => s_markupActions.Invoke(this, action, arguments);

    AutomationDataPage IAutomationData.GetData(int offset, int limit) => ((IAutomationData)this).GetData(offset, limit, new AutomationDataOptions());

    AutomationDataPage IAutomationData.GetData(int offset, int limit, AutomationDataOptions options)
    {
        List<object?[]> lines = [.. PlainText.Split('\n').Select(line => new object?[] { line })];
        return NTAutomation.ValuesPage("formatted_text", ["Text"], lines, lines, offset, limit, options, new Dictionary<string, object?>
        {
            ["links"] = _content.Links.Select(l => new Dictionary<string, object?> { ["text"] = l.Text, ["url"] = l.Url }).ToArray(),
            ["selected"] = SelectedText,
        });
    }

    internal override string? ContentValue => PlainText;

    // Screen readers read the paragraphs, and the links and buttons after the paragraph they are in.
    internal override IReadOnlyList<AccessiblePart> GetAccessibleParts()
    {
        EnsureLayout();
        List<AccessiblePart> parts = [];
        List<AccessiblePart> others = [.. _parts.Parts.Select(DescribePart).OfType<AccessiblePart>(), .. HostedParts(Hosted)];
        int start = 0;
        foreach (string line in _content.Text.Split('\n'))
        {
            if (!string.IsNullOrWhiteSpace(line))
            {
                Rectangle bounds = Rectangle.Empty;
                foreach (Rectangle r in _content.BoundsOf(start, line.Length))
                {
                    bounds = bounds.IsEmpty ? r : Rectangle.Union(bounds, r);
                }

                if (!bounds.IsEmpty)
                {
                    bounds.Offset(Origin);
                }

                parts.Add(new AccessiblePart(AccessibleRole.StaticText, line.Replace('\t', ' '), bounds) { State = AccessibleStates.ReadOnly });
                if (!bounds.IsEmpty)
                {
                    parts.AddRange(others.Where(p => p.Bounds.Y < bounds.Bottom));
                    others.RemoveAll(p => p.Bounds.Y < bounds.Bottom);
                }
            }

            start += line.Length + 1;
        }

        parts.AddRange(others);
        return parts;
    }
}
