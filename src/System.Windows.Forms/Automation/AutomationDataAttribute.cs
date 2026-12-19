// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Automation;

/// <summary>
///  WinForms-NT: publishes a public property of a control or form that returns a list (an <see cref="Collections.IEnumerable"/>)
///  as data that automation can read: an AI agent through MCP (<c>data</c>; docs/MCP.md), scripts and UI tests. The rows
///  are the items, the columns their public properties (as a bound list shows them). For data a control draws itself
///  (an owner-drawn list, cards, a chart) that is not in any standard control.
/// </summary>
/// <example>
///  <code>
///  [AutomationData("The reorder suggestions, most urgent first.")]
///  public IEnumerable&lt;ReorderSuggestion&gt; ReorderSuggestions =&gt; ...;
///  </code>
/// </example>
[AttributeUsage(AttributeTargets.Property, AllowMultiple = false, Inherited = true)]
public sealed class AutomationDataAttribute : Attribute
{
    /// <summary>Publishes the property, with a description of what its rows are.</summary>
    public AutomationDataAttribute(string description) => Description = description ?? string.Empty;

    /// <summary>What the rows are.</summary>
    public string Description { get; }

    /// <summary>The name the data is asked for by (default: the property's name).</summary>
    public string? Name { get; set; }
}
