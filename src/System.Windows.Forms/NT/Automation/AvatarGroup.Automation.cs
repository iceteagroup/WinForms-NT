// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Automation;

namespace System.Windows.Forms;

// WinForms-NT: what automation can do with an avatar group and read from it (docs/MCP.md, "Actions", "Reading data"):
// the people (those beyond MaxVisible are behind the "+N" portrait) and real clicks on a portrait.
public partial class AvatarGroup : IAutomationActions, IAutomationData
{
    private static readonly NTAutomationActions s_avatarGroupActions = new(
        NTAutomationActions.Action<AvatarGroup>("click_item", "A real click on a person's portrait: raises ItemClick.",
            [NTAutomation.Parameter("item", typeof(object), "The person: the index, the name (Text) or the label.")], (g, a) =>
        {
            object wanted = NTAutomation.Required(a, "item");
            int index = wanted is string text && g.Items.Select((item, i) => (item, i)).FirstOrDefault(x => x.item.Label == text && x.item.Text != text) is { item: not null } labelled
                ? labelled.i
                : NTAutomation.ListItem(g.Items.Count, i => g.Items[i].Text, wanted, "person");
            if (index >= g.MaxVisible)
            {
                throw new NTAutomationException($"'{g.Items[index].Text}' is behind the \"+{g.Items.Count - g.MaxVisible}\" portrait (MaxVisible is {g.MaxVisible}): use click_overflow");
            }

            return new Dictionary<string, object?>(g.NTAutomationClick(g._portraits.GetValueOrDefault(g.Items[index]), index)) { ["text"] = g.Items[index].Text };
        }),
        NTAutomationActions.Action<AvatarGroup>("click_overflow", "A real click on the \"+N\" portrait of the people beyond MaxVisible: raises OverflowClick.", [], (g, a) =>
        {
            if (g._overflow is null)
            {
                throw new NTAutomationException($"the avatar group '{g.Name}' shows everyone: there is no \"+N\" portrait");
            }

            return g.NTAutomationClick(g._overflow, Math.Min(g.Items.Count, g.MaxVisible));
        }));

    IEnumerable<AutomationActionInfo> IAutomationActions.GetActions() => s_avatarGroupActions.Infos;

    object? IAutomationActions.Invoke(string action, IReadOnlyDictionary<string, object?> arguments) => s_avatarGroupActions.Invoke(this, action, arguments);

    AutomationDataPage IAutomationData.GetData(int offset, int limit)
        => NTAutomation.ListRows(["Text", "Initials", "Label", "SubLabel", "Presence", "Shown"], Items.Count, i =>
        [
            Items[i].Text, Avatar.GetInitials(Items[i].Text), Items[i].Label, Items[i].SubLabel, Items[i].Presence.ToString(), i < MaxVisible,
        ], offset, limit, new Dictionary<string, object?>
        {
            ["kind"] = "avatars",
            ["max_visible"] = MaxVisible,
            ["overflow"] = Math.Max(0, Items.Count - MaxVisible),
        });

    /// <summary>A real click on the part of a portrait that the next one (drawn above it) leaves uncovered.</summary>
    private IReadOnlyDictionary<string, object?> NTAutomationClick(Avatar? avatar, int position)
    {
        if (!Enabled)
        {
            throw new NTAutomationException($"the avatar group '{Name}' is disabled");
        }

        if (avatar is null || !avatar.Visible)
        {
            throw new NTAutomationException("the portrait is not shown");
        }

        int stride = Stride(AvatarSize, Overlap);
        bool last = position >= Math.Min(Items.Count, MaxVisible) + (Items.Count > MaxVisible ? 1 : 0) - 1;
        int width = last ? avatar.Width : Math.Min(avatar.Width, stride);
        Rectangle area = RightToLeft == RightToLeft.Yes
            ? new Rectangle(avatar.Width - width, 0, width, avatar.Height)
            : new Rectangle(0, 0, width, avatar.Height);
        return NTAutomation.Click(avatar, area, twice: false);
    }
}
