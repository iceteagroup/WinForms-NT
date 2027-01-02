// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.Headless;
using System.Windows.Forms.Platform.Linux;
using System.Windows.Forms.Platform.Linux.DBus;
using static System.Windows.Forms.Platform.PlatformAccessibilityMapping;

namespace System.Windows.Forms.Tests;

/// <summary>
///  The pure parts of the AT-SPI2 bridge of the SDL3 backend (Linux): the D-Bus wire format, the text segments of the
///  Text interface. The bridge itself is driven by tools/linux/atspi-smoke.sh (CI ubuntu).
/// </summary>
public class AtSpiWireTests
{
    [Fact]
    public void Writer_AlignsValues()
    {
        DBusWriter w = new();
        w.WriteByte(7);
        w.WriteInt32(0x01020304);
        w.WriteInt16(-2);
        w.WriteDouble(1.5);
        Assert.Equal(24, w.Length);
        Assert.Equal(new byte[] { 7, 0, 0, 0, 4, 3, 2, 1, 0xFE, 0xFF, 0, 0, 0, 0, 0, 0 }, w.Data[..16].ToArray());
        Assert.Equal(BitConverter.GetBytes(1.5), w.Data[16..].ToArray());
    }

    [Fact]
    public void Writer_StringsAndSignatures()
    {
        DBusWriter w = new();
        w.WriteString("hé");
        w.WriteSignature("a{sv}");
        Assert.Equal(new byte[] { 3, 0, 0, 0, (byte)'h', 0xC3, 0xA9, 0, 5, (byte)'a', (byte)'{', (byte)'s', (byte)'v', (byte)'}', 0 }, w.ToArray());
    }

    [Fact]
    public void Writer_EmptyArrayOfStructs_IsPaddedToTheElementAlignment()
    {
        DBusWriter w = new();
        w.WriteByte(1);
        w.EndArray(w.BeginArray(8));
        Assert.Equal(new byte[] { 1, 0, 0, 0, 0, 0, 0, 0 }, w.ToArray());

        // The length counts the elements, not the padding before the first one.
        DBusWriter x = new();
        DBusWriter.ArrayStart array = x.BeginArray(8);
        x.WriteObjectReference(":1.5", "/a");
        x.EndArray(array);
        Assert.Equal(19, BitConverter.ToInt32(x.Data[..4]));
        Assert.Equal(27, x.Length);
    }

    [Fact]
    public void EventBody_RoundTrips()
    {
        DBusWriter body = AtSpiApplication.EventBody("add", 2, 0, w => w.WriteVariant("(so)", x => x.WriteObjectReference(":1.3", "/org/a11y/atspi/accessible/42")));
        DBusReader reader = new(body.ToArray());
        Assert.Equal("add", reader.ReadString());
        Assert.Equal(2, reader.ReadInt32());
        Assert.Equal(0, reader.ReadInt32());
        object?[] reference = Assert.IsType<object?[]>(reader.ReadVariant());
        Assert.Equal(":1.3", reference[0]);
        Assert.Equal(new DBusObjectPath("/org/a11y/atspi/accessible/42"), reference[1]);
        Assert.Empty(Assert.IsType<List<object?>>(reader.ReadValue("a{sv}")));
        Assert.True(reader.AtEnd);

        DBusReader focus = new(AtSpiApplication.EventBody("focused", 1, 0, null).ToArray());
        Assert.Equal(["focused", 1, 0, 0, new List<object?>()], new object?[] { focus.ReadString(), focus.ReadInt32(), focus.ReadInt32(), focus.ReadVariant(), focus.ReadValue("a{sv}") });
    }

    [Fact]
    public void Reader_ReadsNestedValues()
    {
        DBusWriter w = new();
        DBusWriter.ArrayStart dict = w.BeginArray(8);
        w.BeginStruct();
        w.WriteString("level");
        w.WriteVariantInt32(3);
        w.BeginStruct();
        w.WriteString("name");
        w.WriteVariantString("x");
        w.EndArray(dict);
        w.WriteUInt64(ulong.MaxValue);
        w.WriteBoolean(true);
        DBusReader r = new(w.ToArray());
        List<object?> entries = Assert.IsType<List<object?>>(r.ReadValue("a{sv}"));
        Assert.Equal(2, entries.Count);
        Assert.Equal(new object?[] { "level", 3 }, entries[0]);
        Assert.Equal(new object?[] { "name", "x" }, entries[1]);
        Assert.Equal(ulong.MaxValue, r.ReadUInt64());
        Assert.True(r.ReadBoolean());
    }

    [Fact]
    public void Reader_ReadsBigEndian()
    {
        byte[] data = [0, 0, 0, 5, 0, 0, 0, 2, (byte)'h', (byte)'i', 0];
        DBusReader r = new(data, 0, data.Length, bigEndian: true);
        Assert.Equal(5, r.ReadInt32());
        Assert.Equal("hi", r.ReadString());
    }

    [Fact]
    public void Reader_RejectsTruncatedData()
    {
        DBusReader r = new([5, 0, 0, 0, (byte)'a']);
        Assert.Throws<FormatException>(() => r.ReadString());
    }

    [Fact]
    public void Message_SerializesAndParses()
    {
        DBusWriter body = new();
        body.WriteObjectReference(":1.9", AtSpiApplication.RootPath);
        DBusMessage call = DBusMessage.MethodCall(AtSpiApplication.RegistryName, AtSpiApplication.RootPath, "org.a11y.atspi.Socket", "Embed", "(so)", body);
        byte[] bytes = call.Serialize(7);
        Assert.Equal(new byte[] { (byte)'l', 1, 0, 1 }, bytes[..4]);
        Assert.Equal(bytes.Length, DBusMessage.MessageLength(bytes));

        DBusMessage parsed = DBusMessage.Parse(bytes);
        Assert.Equal(DBusMessageType.MethodCall, parsed.Type);
        Assert.Equal(7u, parsed.Serial);
        Assert.Equal(AtSpiApplication.RegistryName, parsed.Destination);
        Assert.Equal(AtSpiApplication.RootPath, parsed.Path);
        Assert.Equal("org.a11y.atspi.Socket", parsed.Interface);
        Assert.Equal("Embed", parsed.Member);
        Assert.Equal("(so)", parsed.Signature);
        Assert.Equal(body.ToArray(), parsed.Body);

        // A reply goes back to the sender with the serial of the call.
        DBusMessage incoming = DBusMessage.Parse(new DBusMessage
        {
            Type = DBusMessageType.MethodCall,
            Path = "/x",
            Member = "Ping",
            Sender = ":1.2",
        }.Serialize(11));
        DBusMessage reply = DBusMessage.Parse(incoming.Error("org.freedesktop.DBus.Error.Failed", "nope").Serialize(12));
        Assert.Equal(DBusMessageType.Error, reply.Type);
        Assert.Equal(11u, reply.ReplySerial);
        Assert.Equal(":1.2", reply.Destination);
        Assert.Equal("org.freedesktop.DBus.Error.Failed: nope", reply.ErrorText());
    }

    [Fact]
    public void Signature_CompleteTypes()
    {
        Assert.Equal(["s", "i", "i", "v", "a{sv}"], DBusSignature.Split("siiva{sv}"));
        Assert.Equal(["a((so)(so)(so)iiassusau)"], DBusSignature.Split("a((so)(so)(so)iiassusau)"));
        Assert.Equal(8, DBusSignature.Alignment('('));
        Assert.Equal(4, DBusSignature.Alignment('a'));
        Assert.Throws<FormatException>(() => DBusSignature.Split("a{sv"));
    }

    [Fact]
    public void Addresses_AndAuthentication()
    {
        Assert.Equal(["/run/user/1000/bus", "\0/tmp/dbus-x", "/tmp/a b"],
            DBusConnection.ParseUnixAddresses("unix:path=/run/user/1000/bus;unix:abstract=/tmp/dbus-x,guid=12;tcp:host=h,port=1;unix:path=/tmp/a%20b"));
        Assert.Equal("AUTH EXTERNAL 31303030\r\n", DBusConnection.AuthExternalLine(1000));
        Assert.Equal("AUTH EXTERNAL 30\r\n", DBusConnection.AuthExternalLine(0));
    }

    // -------------------------------------------------------------------------------------------------------------
    // Text segments
    // -------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Text_Words()
    {
        const string text = "Ada Lovelace, 1815";
        Assert.Equal(("Lovelace", 4, 12), AtSpiText.StringAtOffset(text, 6, AtSpiText.GranularityWord));
        Assert.Equal(("Ada", 0, 3), AtSpiText.StringAtOffset(text, 0, AtSpiText.GranularityWord));
        Assert.Equal(("1815", 14, 18), AtSpiText.StringAtOffset(text, 12, AtSpiText.GranularityWord));
        Assert.Equal(("Lovelace, ", 4, 14), AtSpiText.TextAtOffset(text, 6, AtSpiText.BoundaryWordStart));
        Assert.Equal((" Lovelace", 3, 12), AtSpiText.TextAtOffset(text, 6, AtSpiText.BoundaryWordEnd));
        Assert.Equal(("Ada ", 0, 4), AtSpiText.TextBeforeOffset(text, 6, AtSpiText.BoundaryWordStart));
        Assert.Equal(("1815", 14, 18), AtSpiText.TextAfterOffset(text, 6, AtSpiText.BoundaryWordStart));
    }

    [Fact]
    public void Text_CharactersAndLines()
    {
        const string text = "First line\nSecond\n";
        Assert.Equal(("S", 11, 12), AtSpiText.TextAtOffset(text, 11, AtSpiText.BoundaryChar));
        Assert.Equal(("", 18, 18), AtSpiText.TextAtOffset(text, 18, AtSpiText.BoundaryChar));
        Assert.Equal(("First line\n", 0, 11), AtSpiText.TextAtOffset(text, 3, AtSpiText.BoundaryLineStart));
        Assert.Equal(("Second\n", 11, 18), AtSpiText.TextAtOffset(text, 13, AtSpiText.BoundaryLineStart));
        Assert.Equal(("\nSecond", 10, 17), AtSpiText.TextAtOffset(text, 13, AtSpiText.BoundaryLineEnd));
        Assert.Equal(("Second", 11, 17), AtSpiText.StringAtOffset(text, 13, AtSpiText.GranularityLine));
        Assert.Equal(("First line", 0, 10), AtSpiText.StringAtOffset("First line\r\nSecond", 2, AtSpiText.GranularityLine));
        Assert.Equal(("First line\n", 0, 11), AtSpiText.TextBeforeOffset(text, 13, AtSpiText.BoundaryLineStart));

        // Wrapped lines given by the text box.
        Assert.Equal(("line\n", 6, 11), AtSpiText.TextAtOffset(text, 8, AtSpiText.BoundaryLineStart, [6, 11]));
    }

    [Fact]
    public void Text_SentencesAndRanges()
    {
        const string text = "One. Two!  Three";
        Assert.Equal(("Two!", 5, 9), AtSpiText.StringAtOffset(text, 6, AtSpiText.GranularitySentence));
        Assert.Equal(("Two!  ", 5, 11), AtSpiText.TextAtOffset(text, 6, AtSpiText.BoundarySentenceStart));
        Assert.Equal("Two", AtSpiText.Substring(text, 5, 8));
        Assert.Equal("Three", AtSpiText.Substring(text, 11, -1));
        Assert.Equal(string.Empty, AtSpiText.Substring(text, 9, 3));
    }

    [Fact]
    public void Text_Difference()
    {
        Assert.Equal((5, "", ","), AtSpiText.Difference("Grace Hopper", "Grace, Hopper"));
        Assert.Equal((0, "Ada Lovelace", "Grace Hopper"), AtSpiText.Difference("Ada Lovelace", "Grace Hopper"));
        Assert.Equal((2, "c", ""), AtSpiText.Difference("abc", "ab"));
        Assert.Equal((2, "", "a"), AtSpiText.Difference("aa", "aaa"));
    }
}

/// <summary>The AT-SPI2 roles, states and actions of the accessibility nodes (PlatformAccessibilityMapping).</summary>
public class AtSpiMappingTests : HeadlessTest
{
    private static PlatformAccessibleNode NodeOf(PlatformAccessibilityTree tree, AccessibleObject obj)
        => tree.Nodes.Single(n => ReferenceEquals(n.Object, obj));

    private static bool Has(ulong states, AtSpiState state) => (states & (1UL << (int)state)) != 0;

    [Fact]
    public void RolesStatesAndActions()
    {
        Button button = new() { Text = "OK", Bounds = new Rectangle(10, 10, 75, 23) };
        Button disabled = new() { Text = "No", Enabled = false, Bounds = new Rectangle(90, 10, 75, 23) };
        CheckBox checkBox = new() { Text = "Remember", Checked = true, Bounds = new Rectangle(10, 40, 100, 20) };
        RadioButton radio = new() { Text = "Small", Bounds = new Rectangle(10, 70, 100, 20) };
        TextBox textBox = new() { Text = "Ada", Bounds = new Rectangle(10, 100, 100, 23) };
        TextBox password = new() { UseSystemPasswordChar = true, Text = "secret", Bounds = new Rectangle(120, 100, 100, 23) };
        TextBox readOnly = new() { ReadOnly = true, Text = "fixed", Bounds = new Rectangle(230, 100, 100, 23) };
        Label label = new() { Text = "Hello", Bounds = new Rectangle(10, 130, 100, 20) };
        TrackBar trackBar = new() { Minimum = 0, Maximum = 10, Value = 3, Bounds = new Rectangle(10, 160, 200, 45) };
        ProgressBar progress = new() { Value = 40, Bounds = new Rectangle(10, 210, 200, 20) };
        ListBox list = new() { Bounds = new Rectangle(220, 10, 100, 80) };
        list.Items.AddRange(["Red", "Green"]);
        using Form form = new() { FormBorderStyle = FormBorderStyle.None, ClientSize = new Size(400, 300), Text = "AT-SPI" };
        form.Controls.AddRange([button, disabled, checkBox, radio, textBox, password, readOnly, label, trackBar, progress, list]);
        form.Show();
        DoEvents();
        PlatformAccessibilityTree tree = WindowOf(form).Accessibility.Activate();
        DoEvents();

        PlatformAccessibleNode root = tree.Root!;
        Assert.Equal(AtSpiRole.Frame, AtSpiWindowRole(root, popup: false, modal: false));
        Assert.Equal(AtSpiRole.Dialog, AtSpiWindowRole(root, popup: false, modal: true));
        Assert.Equal(AtSpiRole.Window, AtSpiWindowRole(root, popup: true, modal: false));
        ulong rootStates = AtSpiStatesOf(root, windowActive: true);
        Assert.True(Has(rootStates, AtSpiState.Active) && Has(rootStates, AtSpiState.Resizable));

        PlatformAccessibleNode buttonNode = NodeOf(tree, button.AccessibilityObject);
        Assert.Equal(AtSpiRole.PushButton, AtSpiRoleOf(buttonNode));
        Assert.Equal(43u, (uint)AtSpiRoleOf(buttonNode));
        Assert.Equal("push button", AtSpiRoleName(AtSpiRoleOf(buttonNode)));
        ulong buttonStates = AtSpiStatesOf(buttonNode);
        foreach (AtSpiState state in new[] { AtSpiState.Enabled, AtSpiState.Sensitive, AtSpiState.Focusable, AtSpiState.Visible, AtSpiState.Showing })
        {
            Assert.True(Has(buttonStates, state), state.ToString());
        }

        Assert.False(Has(buttonStates, AtSpiState.Checkable));
        Assert.Equal("click", AtSpiActions(buttonNode)[0].Name);
        Assert.Equal(PlatformAccessibleAction.Invoke, AtSpiActions(buttonNode)[0].Action);

        ulong disabledStates = AtSpiStatesOf(NodeOf(tree, disabled.AccessibilityObject));
        Assert.False(Has(disabledStates, AtSpiState.Enabled) || Has(disabledStates, AtSpiState.Sensitive));

        PlatformAccessibleNode checkNode = NodeOf(tree, checkBox.AccessibilityObject);
        Assert.Equal(AtSpiRole.CheckBox, AtSpiRoleOf(checkNode));
        ulong checkStates = AtSpiStatesOf(checkNode);
        Assert.True(Has(checkStates, AtSpiState.Checked) && Has(checkStates, AtSpiState.Checkable));
        Assert.Equal([("checked", true)], AtSpiStateChanges(checkNode, AccessibleStates.Checked));
        Assert.NotEmpty(AtSpiActions(checkNode));

        Assert.Equal(AtSpiRole.RadioButton, AtSpiRoleOf(NodeOf(tree, radio.AccessibilityObject)));

        // The space bar held down on a check box or a radio button is not reported: Orca would read the old state first.
        AccessibleStates both = AccessibleStates.Checked | AccessibleStates.Pressed;
        foreach (PlatformAccessibleNode checkable in new[] { checkNode, NodeOf(tree, radio.AccessibilityObject) })
        {
            AccessibleStates before = checkable.States;
            checkable.States |= AccessibleStates.Pressed;
            Assert.False(Has(AtSpiStatesOf(checkable), AtSpiState.Pressed));
            Assert.Empty(AtSpiStateChanges(checkable, AccessibleStates.Pressed));
            Assert.Equal(["checked"], AtSpiStateChanges(checkable, both).Select(change => change.Name));
            checkable.States = before;
        }

        PlatformAccessibleNode textNode = NodeOf(tree, textBox.AccessibilityObject);
        Assert.Equal(AtSpiRole.Text, AtSpiRoleOf(textNode));
        ulong textStates = AtSpiStatesOf(textNode);
        Assert.True(Has(textStates, AtSpiState.Editable) && Has(textStates, AtSpiState.SingleLine) && Has(textStates, AtSpiState.SelectableText));
        Assert.True(Has(AtSpiStatesOf(textNode, multiLine: true), AtSpiState.MultiLine));
        Assert.Equal("Ada", AtSpiWindow.TextOf(textNode));

        PlatformAccessibleNode passwordNode = NodeOf(tree, password.AccessibilityObject);
        Assert.Equal(AtSpiRole.PasswordText, AtSpiRoleOf(passwordNode));
        Assert.DoesNotContain("secret", AtSpiWindow.TextOf(passwordNode));

        ulong readOnlyStates = AtSpiStatesOf(NodeOf(tree, readOnly.AccessibilityObject));
        Assert.True(Has(readOnlyStates, AtSpiState.ReadOnly));
        Assert.False(Has(readOnlyStates, AtSpiState.Editable));

        PlatformAccessibleNode labelNode = NodeOf(tree, label.AccessibilityObject);
        Assert.Equal(AtSpiRole.Label, AtSpiRoleOf(labelNode));
        Assert.Equal("Hello", AtSpiWindow.TextOf(labelNode));

        PlatformAccessibleNode trackNode = NodeOf(tree, trackBar.AccessibilityObject);
        Assert.Equal(AtSpiRole.Slider, AtSpiRoleOf(trackNode));
        Assert.True(Has(AtSpiStatesOf(trackNode), AtSpiState.Horizontal));
        Assert.Equal(AtSpiRole.ProgressBar, AtSpiRoleOf(NodeOf(tree, progress.AccessibilityObject)));

        PlatformAccessibleNode listNode = NodeOf(tree, list.AccessibilityObject);
        Assert.Equal(AtSpiRole.List, AtSpiRoleOf(listNode));
        PlatformAccessibleNode item = listNode.Children[0];
        Assert.Equal(AtSpiRole.ListItem, AtSpiRoleOf(item));
        Assert.True(Has(AtSpiStatesOf(item), AtSpiState.Selectable));
        Assert.Contains(AtSpiActions(item), a => a.Name == "select");
        Assert.Contains("org.a11y.atspi.Selection", AtSpiWindow.Interfaces(listNode));
        Assert.Contains("org.a11y.atspi.EditableText", AtSpiWindow.Interfaces(textNode));
        Assert.Contains("org.a11y.atspi.Value", AtSpiWindow.Interfaces(trackNode));
        Assert.DoesNotContain("org.a11y.atspi.Text", AtSpiWindow.Interfaces(buttonNode));
    }

    [Fact]
    public void EveryRole_HasAName()
    {
        foreach (AtSpiRole role in Enum.GetValues<AtSpiRole>())
        {
            string name = AtSpiRoleName(role);
            Assert.False(string.IsNullOrEmpty(name));
            Assert.True(role == AtSpiRole.Unknown || name != "unknown", role.ToString());
            Assert.Equal(name, name.ToLowerInvariant());
        }
    }

    [Fact]
    public void Roles_OfMenusTreesAndTabs()
    {
        TabControl tabs = new() { Bounds = new Rectangle(0, 0, 200, 100) };
        tabs.TabPages.Add(new TabPage("One"));
        tabs.TabPages.Add(new TabPage("Two"));
        TreeView treeView = new() { Bounds = new Rectangle(0, 110, 200, 100) };
        treeView.Nodes.Add("Root").Nodes.Add("Child");
        MenuStrip menu = new();
        menu.Items.Add(new ToolStripMenuItem("File"));
        using Form form = new() { FormBorderStyle = FormBorderStyle.None, ClientSize = new Size(400, 300) };
        form.Controls.AddRange([tabs, treeView, menu]);
        form.Show();
        DoEvents();
        PlatformAccessibilityTree tree = WindowOf(form).Accessibility.Activate();
        DoEvents();

        HashSet<AtSpiRole> roles = [.. tree.Nodes.Select(AtSpiRoleOf)];
        Assert.Contains(AtSpiRole.PageTabList, roles);
        Assert.Contains(AtSpiRole.PageTab, roles);
        Assert.Contains(AtSpiRole.Tree, roles);
        Assert.Contains(AtSpiRole.TreeItem, roles);
        Assert.Contains(AtSpiRole.MenuBar, roles);
        Assert.Contains(AtSpiRole.MenuItem, roles);
    }
}
