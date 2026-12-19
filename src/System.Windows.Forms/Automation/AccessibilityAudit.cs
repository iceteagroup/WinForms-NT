// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms.Automation;

/// <summary>WinForms-NT: what an <see cref="AccessibilityAudit"/> checks.</summary>
public enum AccessibilityRule
{
    /// <summary>An interactive control has no accessible name (WCAG 4.1.2): a screen reader announces only its role.</summary>
    MissingName,

    /// <summary>Text has less contrast with its background than WCAG 1.4.3 (AA) asks: 4.5:1, or 3:1 for large text.</summary>
    LowContrast,

    /// <summary>A pointer target is smaller than 24 by 24 pixels and too close to another target (WCAG 2.5.8, AA).</summary>
    SmallTarget,

    /// <summary>An enabled interactive control cannot be reached with the Tab key (WCAG 2.1.1).</summary>
    NotKeyboardReachable,

    /// <summary>An image has no text alternative (WCAG 1.1.1): no accessible name or description.</summary>
    ImageWithoutText,
}

/// <summary>WinForms-NT: how serious an <see cref="AccessibilityIssue"/> is.</summary>
public enum AccessibilitySeverity
{
    /// <summary>Fails the WCAG criterion.</summary>
    Error,

    /// <summary>Probably fails it; check by hand (the audit cannot see every exception the criterion allows).</summary>
    Warning,
}

/// <summary>WinForms-NT: a problem an <see cref="AccessibilityAudit"/> found.</summary>
/// <param name="Rule">The rule.</param>
/// <param name="Severity">How serious it is.</param>
/// <param name="Element">The control.</param>
/// <param name="Path">The names of the control and its parents, from the form: <c>MainForm/panelCustomer/btnSave</c>.</param>
/// <param name="Message">What is wrong and how to fix it.</param>
public sealed record AccessibilityIssue(AccessibilityRule Rule, AccessibilitySeverity Severity, object Element, string Path, string Message);

/// <summary>WinForms-NT: the thresholds and rules of an <see cref="AccessibilityAudit"/>.</summary>
public sealed class AccessibilityAuditOptions
{
    /// <summary>The rules to check (default: all).</summary>
    public ISet<AccessibilityRule> Rules { get; init; } = new HashSet<AccessibilityRule>((AccessibilityRule[])Enum.GetValues(typeof(AccessibilityRule)));

    /// <summary>The contrast normal text needs (default 4.5, WCAG AA; 7 for AAA).</summary>
    public float MinimumContrast { get; init; } = 4.5f;

    /// <summary>The contrast large text (18 pt, or 14 pt bold) needs (default 3, WCAG AA; 4.5 for AAA).</summary>
    public float MinimumLargeTextContrast { get; init; } = 3f;

    /// <summary>The smallest pointer target, in pixels at 96 dpi (default 24, WCAG 2.5.8).</summary>
    public int MinimumTargetSize { get; init; } = 24;

    /// <summary>Whether hidden controls are checked too (default: only visible ones).</summary>
    public bool IncludeHidden { get; init; }
}

/// <summary>
///  WinForms-NT: checks a form (or any control and its children) for common accessibility problems: interactive controls
///  without an accessible name, text with too little contrast in the current theme, small pointer targets, controls the
///  keyboard cannot reach and images without a text alternative. The same audit is the <c>audit</c> tool of MCP
///  (docs/MCP.md), and has the same rules on WPF NT and MAUI NT.
/// </summary>
/// <example>
///  <code>
///  IReadOnlyList&lt;AccessibilityIssue&gt; issues = AccessibilityAudit.Run(mainForm);
///  Assert.Empty(issues.Where(i => i.Severity == AccessibilitySeverity.Error));
///  </code>
/// </example>
/// <remarks>
///  Colors are those painted: system colors through the current theme, transparent backgrounds blended over the parent.
///  An audit is a first pass, not a conformance claim: it cannot judge whether a name is meaningful, or text drawn in
///  <c>OnPaint</c>.
/// </remarks>
public static class AccessibilityAudit
{
    /// <summary>Checks <paramref name="root"/> and its children.</summary>
    /// <param name="root">A form or a control.</param>
    /// <param name="options">The rules and thresholds (default: all rules, WCAG 2.2 AA).</param>
    /// <returns>The problems, in tab order of the tree (parents first).</returns>
    public static IReadOnlyList<AccessibilityIssue> Run(Control root, AccessibilityAuditOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(root);
        options ??= new AccessibilityAuditOptions();
        List<AccessibilityIssue> issues = [];
        Visit(root, options, issues);
        return issues;
    }

    private static void Visit(Control control, AccessibilityAuditOptions options, List<AccessibilityIssue> issues)
    {
        if (!options.IncludeHidden && !control.Visible)
            return;

        Check(control, options, issues);
        foreach (Control child in control.Controls.Cast<Control>().OrderBy(c => c.TabIndex))
            Visit(child, options, issues);
    }

    private static void Check(Control control, AccessibilityAuditOptions options, List<AccessibilityIssue> issues)
    {
        bool interactive = IsInteractive(control);
        void Add(AccessibilityRule rule, AccessibilitySeverity severity, string message)
        {
            if (options.Rules.Contains(rule))
                issues.Add(new AccessibilityIssue(rule, severity, control, PathOf(control), message));
        }

        if (interactive && string.IsNullOrWhiteSpace(NameOf(control)))
        {
            Add(AccessibilityRule.MissingName, AccessibilitySeverity.Error,
                $"{control.GetType().Name} has no accessible name: set AccessibleName, give it text, or put a Label with its text just before it in the tab order.");
        }

        if (control is PictureBox { Image: not null } && string.IsNullOrWhiteSpace(control.AccessibleName) && string.IsNullOrWhiteSpace(control.AccessibleDescription))
        {
            Add(AccessibilityRule.ImageWithoutText, AccessibilitySeverity.Warning,
                "The image has no text alternative: set AccessibleName (or AccessibleDescription); for a decorative image set AccessibleRole to None.");
        }

        if (control.Enabled && HasText(control) && options.Rules.Contains(AccessibilityRule.LowContrast))
        {
            Color fore = Opaque(Resolve(control.ForeColor), BackgroundOf(control));
            Color back = BackgroundOf(control);
            float ratio = ContrastRatio(fore, back);
            bool large = control.Font.SizeInPoints >= 18 || (control.Font.Bold && control.Font.SizeInPoints >= 14);
            float needed = large ? options.MinimumLargeTextContrast : options.MinimumContrast;
            if (ratio < needed)
            {
                Add(AccessibilityRule.LowContrast, AccessibilitySeverity.Error,
                    $"Text contrast is {ratio:0.00}:1 (#{fore.R:X2}{fore.G:X2}{fore.B:X2} on #{back.R:X2}{back.G:X2}{back.B:X2}); {(large ? "large " : string.Empty)}text needs {needed:0.#}:1.");
            }
        }

        if (interactive && control.Enabled && control is not (TextBoxBase or ListControl or DataGridView or TreeView or ListView or MonthCalendar or TabControl or UpDownBase or DateTimePicker))
        {
            int min = options.MinimumTargetSize;
            float scale = control.DeviceDpi / 96f;
            Size logical = new((int)Math.Round(control.Width / scale), (int)Math.Round(control.Height / scale));
            if ((logical.Width < min || logical.Height < min) && TooClose(control, min * scale))
            {
                Add(AccessibilityRule.SmallTarget, AccessibilitySeverity.Warning,
                    $"The target is {logical.Width}x{logical.Height} and closer than {min} px to another one: make it at least {min}x{min} or move it apart.");
            }
        }

        if (interactive && control.Enabled && !control.TabStop && control is not (RadioButton or Label))
        {
            Add(AccessibilityRule.NotKeyboardReachable, AccessibilitySeverity.Warning,
                "TabStop is false: the control cannot be reached with the keyboard. Set TabStop, or give it a keyboard shortcut.");
        }
    }

    private static bool IsInteractive(Control control) => control is ButtonBase or TextBoxBase or ListControl or UpDownBase or TrackBar
        or DateTimePicker or TreeView or ListView or DataGridView or LinkLabel or MonthCalendar or TabControl or ScrollBar;

    private static bool HasText(Control control) => control is Label or ButtonBase or TextBoxBase or GroupBox && !string.IsNullOrEmpty(control.Text);

    private static string? NameOf(Control control)
    {
        if (!string.IsNullOrWhiteSpace(control.AccessibleName))
            return control.AccessibleName;

        try
        {
            return control.AccessibilityObject.Name;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return control.Text;
        }
    }

    private static bool TooClose(Control control, float min)
    {
        if (control.Parent is not { } parent)
            return false;

        // WCAG 2.5.8 spacing: a 24 px square centered on the target must not overlap another target.
        Rectangle Spaced(Control c)
        {
            Rectangle r = c.Bounds;
            int growX = (int)Math.Ceiling(Math.Max(0, min - r.Width) / 2), growY = (int)Math.Ceiling(Math.Max(0, min - r.Height) / 2);
            r.Inflate(growX, growY);
            return r;
        }

        Rectangle mine = Spaced(control);
        foreach (Control sibling in parent.Controls)
        {
            if (sibling != control && sibling.Visible && IsInteractive(sibling) && mine.IntersectsWith(sibling.Bounds))
                return true;
        }

        return false;
    }

    private static Color BackgroundOf(Control control)
    {
        Color color = Resolve(control.BackColor);
        if (color.A == 255)
            return color;

        Color under = control.Parent is { } parent ? BackgroundOf(parent) : Color.White;
        return Opaque(color, under);
    }

    private static Color Resolve(Color color) => NTTheme.Resolve(color);

    private static Color Opaque(Color color, Color under)
    {
        if (color.A == 255)
            return color;

        float a = color.A / 255f;
        return Color.FromArgb(
            (int)Math.Round((color.R * a) + (under.R * (1 - a))),
            (int)Math.Round((color.G * a) + (under.G * (1 - a))),
            (int)Math.Round((color.B * a) + (under.B * (1 - a))));
    }

    /// <summary>The WCAG 2 contrast ratio of two opaque colors: 1 to 21.</summary>
    /// <param name="a">The first color.</param>
    /// <param name="b">The second color.</param>
    /// <returns>The ratio.</returns>
    public static float ContrastRatio(Color a, Color b)
    {
        static double Channel(int v)
        {
            double c = v / 255.0;
            return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }

        static double Luminance(Color c) => (0.2126 * Channel(c.R)) + (0.7152 * Channel(c.G)) + (0.0722 * Channel(c.B));
        double la = Luminance(a), lb = Luminance(b);
        return (float)((Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05));
    }

    private static string PathOf(Control control)
    {
        List<string> names = [];
        for (Control? c = control; c is not null; c = c.Parent)
            names.Add(string.IsNullOrEmpty(c.Name) ? c.GetType().Name : c.Name);

        names.Reverse();
        return string.Join("/", names);
    }
}
