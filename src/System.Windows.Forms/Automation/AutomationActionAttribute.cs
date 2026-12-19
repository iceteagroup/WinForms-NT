// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Automation;

/// <summary>
///  WinForms-NT: publishes a public method of a control or form as an action that automation can list and run: an AI
///  agent through MCP (<c>actions</c>, <c>invoke</c>; docs/MCP.md), scripts and UI tests. The method's parameters are
///  the action's arguments; its return value is the action's result.
/// </summary>
/// <example>
///  <code>
///  [AutomationAction("Marks the order as shipped and notifies the customer.")]
///  public void ShipOrder(int orderNumber, string shipper) { ... }
///  </code>
/// </example>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
public sealed class AutomationActionAttribute : Attribute
{
    /// <summary>Publishes the method, with a description of what it does.</summary>
    public AutomationActionAttribute(string description) => Description = description ?? string.Empty;

    /// <summary>What the action does, for whoever chooses it (a person or an agent).</summary>
    public string Description { get; }

    /// <summary>The name of the action (default: the method's name).</summary>
    public string? Name { get; set; }
}
