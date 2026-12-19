// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Automation;

/// <summary>
///  WinForms-NT: a control or form whose automation actions are known only at run time (commands that come from a
///  configuration, plugins, actions that depend on the state). Fixed actions are simpler to publish with
///  <see cref="AutomationActionAttribute"/> on public methods. Used by MCP (<c>actions</c>, <c>invoke</c>;
///  docs/MCP.md), scripts and UI tests.
/// </summary>
public interface IAutomationActions
{
    /// <summary>The actions the control offers now.</summary>
    IEnumerable<AutomationActionInfo> GetActions();

    /// <summary>
    ///  Runs an action. <paramref name="arguments"/> holds the arguments by name, already converted to the types the
    ///  action declared; the value returned is the action's result (or <see langword="null"/>).
    /// </summary>
    object? Invoke(string action, IReadOnlyDictionary<string, object?> arguments);
}

/// <summary>WinForms-NT: an action of <see cref="IAutomationActions"/>.</summary>
/// <param name="Name">The name the action is invoked by.</param>
/// <param name="Description">What it does.</param>
/// <param name="Parameters">Its arguments.</param>
public sealed record AutomationActionInfo(string Name, string Description, IReadOnlyList<AutomationActionParameter> Parameters)
{
    /// <summary>An action without arguments.</summary>
    public AutomationActionInfo(string name, string description)
        : this(name, description, [])
    {
    }
}

/// <summary>WinForms-NT: an argument of an <see cref="AutomationActionInfo"/>.</summary>
/// <param name="Name">Its name.</param>
/// <param name="Type">Its type: the value given is converted to it (numbers, booleans, enums, text through the type's TypeConverter).</param>
/// <param name="Description">What it is.</param>
/// <param name="Required">Whether it must be given.</param>
public sealed record AutomationActionParameter(string Name, Type Type, string? Description = null, bool Required = true);
