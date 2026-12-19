// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Text.Json.Nodes;
using System.Windows.Forms.Automation;
using System.Windows.Forms.Mcp;

namespace System.Windows.Forms.Tests;

/// <summary>AccessibilityAudit and the MCP audit tool (docs/MCP.md).</summary>
public class AccessibilityAuditTests : HeadlessTest
{
    private static Form CreateForm(out Button iconButton, out Label faint, out TextBox unnamed, out Button tiny, out PictureBox picture)
    {
        Form form = new() { Name = "MainForm", ClientSize = new Size(400, 300), StartPosition = FormStartPosition.Manual, Location = new Point(20, 20), BackColor = Color.White };
        Label nameLabel = new() { Name = "nameLabel", Text = "Name", TabIndex = 0, Bounds = new Rectangle(10, 10, 80, 20) };
        TextBox named = new() { Name = "nameBox", TabIndex = 1, Bounds = new Rectangle(100, 10, 200, 24) };
        iconButton = new Button { Name = "iconButton", Text = string.Empty, TabIndex = 2, Bounds = new Rectangle(10, 50, 40, 40) };
        faint = new Label { Name = "faint", Text = "Low contrast", ForeColor = Color.FromArgb(0xBB, 0xBB, 0xBB), TabIndex = 3, Bounds = new Rectangle(10, 100, 120, 20) };
        unnamed = new TextBox { Name = "unnamed", TabIndex = 20, Bounds = new Rectangle(10, 130, 200, 24) };
        tiny = new Button { Name = "tiny", Text = "x", TabIndex = 5, Bounds = new Rectangle(212, 130, 16, 16) };
        Button good = new() { Name = "good", Text = "Save", TabIndex = 6, Bounds = new Rectangle(10, 200, 100, 30) };
        picture = new PictureBox { Name = "logo", Image = new Bitmap(10, 10), Bounds = new Rectangle(300, 200, 40, 40) };
        form.Controls.AddRange([nameLabel, named, iconButton, faint, unnamed, tiny, good, picture]);
        return form;
    }

    [Fact]
    public void FindsEachKindOfProblem()
    {
        using Form form = CreateForm(out Button iconButton, out Label faint, out TextBox unnamed, out Button tiny, out PictureBox picture);
        form.Show();
        DoEvents();

        IReadOnlyList<AccessibilityIssue> issues = AccessibilityAudit.Run(form);

        Assert.Contains(issues, i => i.Rule == AccessibilityRule.MissingName && i.Element == iconButton && i.Severity == AccessibilitySeverity.Error);
        Assert.Contains(issues, i => i.Rule == AccessibilityRule.LowContrast && i.Element == faint);
        Assert.Contains(issues, i => i.Rule == AccessibilityRule.SmallTarget && i.Element == tiny);
        Assert.Contains(issues, i => i.Rule == AccessibilityRule.ImageWithoutText && i.Element == picture);
        Assert.DoesNotContain(issues, i => i.Path.EndsWith("/nameBox", StringComparison.Ordinal));
        Assert.DoesNotContain(issues, i => i.Path.EndsWith("/good", StringComparison.Ordinal));
        Assert.Equal("MainForm/faint", issues.First(i => i.Element == faint).Path);
    }

    [Fact]
    public void FixesClearTheIssuesAndRulesFilter()
    {
        using Form form = CreateForm(out Button iconButton, out Label faint, out TextBox unnamed, out Button tiny, out PictureBox picture);
        form.Show();
        DoEvents();
        iconButton.AccessibleName = "Settings";
        faint.ForeColor = Color.FromArgb(0x59, 0x59, 0x59);
        picture.AccessibleName = "Company logo";
        unnamed.AccessibleName = "Notes";
        tiny.Size = new Size(24, 24);
        tiny.Location = new Point(260, 130);

        IReadOnlyList<AccessibilityIssue> issues = AccessibilityAudit.Run(form);
        Assert.Empty(issues);

        faint.ForeColor = Color.FromArgb(0xCC, 0xCC, 0xCC);
        tiny.TabStop = false;
        IReadOnlyList<AccessibilityIssue> onlyKeyboard = AccessibilityAudit.Run(form, new AccessibilityAuditOptions { Rules = new HashSet<AccessibilityRule> { AccessibilityRule.NotKeyboardReachable } });
        AccessibilityIssue single = Assert.Single(onlyKeyboard);
        Assert.Same(tiny, single.Element);
    }

    [Fact]
    public void ContrastRatioFollowsWcag()
    {
        Assert.Equal(21, AccessibilityAudit.ContrastRatio(Color.Black, Color.White), 2);
        Assert.Equal(4.54, AccessibilityAudit.ContrastRatio(Color.FromArgb(0x76, 0x76, 0x76), Color.White), 2);
    }

    [Fact]
    public void McpAuditToolReportsIssues()
    {
        using Form form = CreateForm(out _, out _, out _, out _, out _);
        form.Show();
        DoEvents();

        JsonObject result = McpTools.Run("audit", (JsonObject)JsonNode.Parse("""{"target": "MainForm"}""")!);
        Assert.True(result["errors"]!.GetValue<int>() >= 2);
        JsonArray issues = result["issues"]!.AsArray();
        Assert.Contains(issues, i => i!["rule"]!.GetValue<string>() == "missing_name" && i["path"]!.GetValue<string>() == "MainForm/iconButton");
        Assert.Contains(issues, i => i!["rule"]!.GetValue<string>() == "low_contrast" && i["severity"]!.GetValue<string>() == "error");

        JsonObject filtered = McpTools.Run("audit", (JsonObject)JsonNode.Parse("""{"target": "MainForm", "rules": ["small_target"]}""")!);
        Assert.All(filtered["issues"]!.AsArray(), i => Assert.Equal("small_target", i!["rule"]!.GetValue<string>()));
    }
}
