// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Mcp;

namespace System.Windows.Forms;

/// <summary>
///  WinForms-NT: <c>Application.EnableMcp</c>, from the MCP agent's assembly (System.Windows.Forms.Mcp, docs/MCP.md). The
///  members extend <see cref="Application"/>: an application calls <c>Application.EnableMcp(...)</c> as before.
/// </summary>
public static class ApplicationMcpExtensions
{
    extension(Application)
    {
        /// <summary>
        ///  Lets an AI agent (or the <c>winforms-nt mcp</c> command line) see and drive this application through the
        ///  Model Context Protocol: its windows, controls and properties, screenshots, mouse and keyboard input, actions,
        ///  exceptions (docs/MCP.md). The application registers itself, under <paramref name="name"/> (default: the name of
        ///  the entry assembly), in a per-user directory and serves the requests on a pipe that only the current user can
        ///  open. Off unless this is called or the environment variable WINFORMS_NT_MCP is set (<c>1</c>, or a name);
        ///  WINFORMS_NT_MCP_READONLY=1 allows reading only. Trimmed away, and the variable ignored, when the feature switch
        ///  System.Windows.Forms.Mcp.IsSupported is false (MSBuild property WinFormsNtMcp=false).
        /// </summary>
        public static void EnableMcp(string? name = null) => McpAgent.Enable(new McpOptions { Name = name });

        /// <summary>
        ///  Enables MCP (as <c>EnableMcp(string)</c>) with <paramref name="options"/>: the name, what an agent may do, and
        ///  the hooks that see every call (<see cref="McpOptions.BeforeCall"/>, <see cref="McpOptions.AfterCall"/>;
        ///  docs/MCP.md, "Hooks"). They also hold when the application is started with WINFORMS_NT_MCP.
        /// </summary>
        public static void EnableMcp(McpOptions options) => McpAgent.Enable(options ?? throw new ArgumentNullException(nameof(options)));
    }
}
