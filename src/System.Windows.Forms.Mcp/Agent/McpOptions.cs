// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms;

/// <summary>
///  WinForms-NT: how an application takes part in MCP (<c>Application.EnableMcp(McpOptions)</c>, docs/MCP.md):
///  its name, what an agent may do, and the hooks that see every call. The restrictions add to those of the switches
///  and environment variables (WINFORMS_NT_MCP_READONLY...): whichever asks for one, it holds.
/// </summary>
public sealed class McpOptions
{
    /// <summary>The name the application registers under (default: the name of the entry assembly).</summary>
    public string? Name { get; init; }

    /// <summary>The agent may only read: no props_set, invoke, mouse, keyboard, display or run.</summary>
    public bool ReadOnly { get; init; }

    /// <summary>
    ///  invoke runs only the controls' actions, those the application published ([AutomationAction],
    ///  IAutomationActions) and input, not any other public method of a control.
    /// </summary>
    public bool PublishedActionsOnly { get; init; }

    /// <summary>
    ///  Called before every MCP call, on the UI thread (docs/MCP.md, "Hooks"): it may change the arguments, refuse the
    ///  call (<see cref="McpCall.Refuse"/>) or answer it itself (<see cref="McpCall.Handled"/>).
    ///  While it runs no other call starts, so it may ask the user. If it throws, the call is refused.
    /// </summary>
    public Action<McpCall>? BeforeCall { get; init; }

    /// <summary>
    ///  Called after every MCP call, also one that was refused or handled, on the UI thread (docs/MCP.md, "Hooks"): to
    ///  audit it, and to replace its answer (<see cref="McpCallResult.Result"/>, <see cref="McpCallResult.Error"/>).
    ///  If it throws, the call fails.
    /// </summary>
    public Action<McpCallResult>? AfterCall { get; init; }
}
