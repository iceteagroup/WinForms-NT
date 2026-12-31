// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Text.Json;
using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.Headless;
using static System.Windows.Forms.Platform.PlatformAccessibilityMapping;

namespace System.Windows.Forms.Tests;

/// <summary>The ARIA elements of a form in a web page, and the differences sent to the page (docs/WASM.md, "Accessibility").</summary>
public class AccessibilityAriaTests : HeadlessTest
{
    private static (Form Form, PlatformAccessibilityTree Tree) Show(params Control[] controls)
    {
        Form form = new() { FormBorderStyle = FormBorderStyle.None, ClientSize = new Size(600, 400), Text = "Page" };
        form.Controls.AddRange(controls);
        form.Show();
        DoEvents();
        HeadlessAccessibility bridge = WindowOf(form).Accessibility;
        PlatformAccessibilityTree tree = bridge.Activate();
        DoEvents();
        return (form, tree);
    }

    private static AriaNode Build(PlatformAccessibilityTree tree) => BuildAria(tree.Root!, "Page", modal: false, []);

    private static IEnumerable<AriaNode> All(AriaNode node) => node.Children.SelectMany(All).Prepend(node);

    private static string? Get(AriaNode node, string name) => node.Attributes.Where(a => a.Key == name).Select(a => a.Value).FirstOrDefault();

    [Fact]
    public void Controls_HaveRolesNamesAndStates()
    {
        (Form form, PlatformAccessibilityTree tree) = Show(
            new CheckBox { Text = "Subscribe", Checked = true, Bounds = new Rectangle(10, 10, 100, 20) },
            new Button { Text = "&Save", Enabled = false, Bounds = new Rectangle(10, 40, 100, 25) },
            new Label { Text = "Ready", Bounds = new Rectangle(10, 70, 100, 20) },
            new TrackBar { AccessibleName = "Volume", Maximum = 100, Value = 40, Bounds = new Rectangle(10, 100, 200, 45) });
        using (form)
        {
            AriaNode root = Build(tree);
            Assert.Equal("region", root.Role);
            Assert.Equal("Page", Get(root, "aria-label"));

            AriaNode check = All(root).Single(n => n.Role == "checkbox");
            Assert.Equal("Subscribe", Get(check, "aria-label"));
            Assert.Equal("true", Get(check, "aria-checked"));
            Assert.Equal((10d, 10d, 100d, 20d), check.Bounds);
            Assert.True(check.Flags.HasFlag(AriaNodeFlags.Focusable | AriaNodeFlags.Clickable));

            AriaNode button = All(root).Single(n => n.Role == "button");
            Assert.Equal("Save", Get(button, "aria-label"));
            Assert.Equal("true", Get(button, "aria-disabled"));
            Assert.False(button.Flags.HasFlag(AriaNodeFlags.Focusable));

            Assert.Equal("Ready", All(root).Single(n => n.Role is null).Text);
            Assert.Equal("40", Get(All(root).Single(n => n.Role == "slider"), "aria-valuenow"));
        }
    }

    [Fact]
    public void Password_IsNotInThePage()
    {
        (Form form, PlatformAccessibilityTree tree) = Show(new TextBox { AccessibleName = "Password", UseSystemPasswordChar = true, Text = "secret" });
        using (form)
        {
            AriaNode root = Build(tree);
            AriaNode box = All(root).Single(n => n.Role == "textbox");
            Assert.True(box.Flags.HasFlag(AriaNodeFlags.TextField | AriaNodeFlags.Password));
            Assert.DoesNotContain("secret", new AriaDocument().Update(root));
        }
    }

    [Fact]
    public void Update_SendsOnlyWhatChanged()
    {
        AriaNode Tree(string label, bool second)
        {
            AriaNode root = new(1) { Role = "region", Bounds = (5, 5, 100, 100) };
            AriaNode first = new(2) { Role = "button", Bounds = (15, 25, 50, 20) };
            first.Set("aria-label", label);
            root.Children.Add(first);
            if (second)
            {
                root.Children.Add(new AriaNode(3) { Text = "\"quoted\"\n" });
            }

            return root;
        }

        AriaDocument document = new();
        using (JsonDocument all = JsonDocument.Parse(document.Update(Tree("One", second: true))!))
        {
            Assert.Equal(3, all.RootElement.GetProperty("n").GetArrayLength());
            JsonElement button = all.RootElement.GetProperty("n")[1];
            // The place is relative to the parent.
            Assert.Equal([10d, 20d, 50d, 20d], button.GetProperty("b").EnumerateArray().Select(v => v.GetDouble()));
            Assert.Equal("\"quoted\"\n", all.RootElement.GetProperty("n")[2].GetProperty("t").GetString());
        }

        Assert.Null(document.Update(Tree("One", second: true)));
        using (JsonDocument renamed = JsonDocument.Parse(document.Update(Tree("Two", second: true))!))
        {
            Assert.Equal(2, Assert.Single(renamed.RootElement.GetProperty("n").EnumerateArray()).GetProperty("i").GetInt32());
        }

        using JsonDocument removed = JsonDocument.Parse(document.Update(Tree("Two", second: false))!);
        Assert.Equal(3, Assert.Single(removed.RootElement.GetProperty("g").EnumerateArray()).GetInt32());
        // The parent has other children now.
        Assert.Equal(1, Assert.Single(removed.RootElement.GetProperty("n").EnumerateArray()).GetProperty("i").GetInt32());
        Assert.False(document.Contains(3));
    }
}
