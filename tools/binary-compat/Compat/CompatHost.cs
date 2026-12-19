using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows.Forms;
using System.Windows.Forms.Mcp;
using System.Windows.Forms.Platform.Headless;

namespace WinFormsNT.Compat;

/// <summary>
///  The part of winforms-nt that uses WinForms-NT: it is loaded into the application's context from the compat
///  directory. Applies --theme and --scale, and hands --shot, --script and --do to the script engine of WinForms-NT
///  (System.Windows.Forms.Mcp.McpScript, shared with the MCP tools), which runs them once the first form is shown.
/// </summary>
public static class CompatHost
{
    public static void Start(Dictionary<string, string> options)
    {
        WindowsFonts.Register(options.ContainsKey("verbose"));

        if (options.TryGetValue("theme", out string? theme))
        {
            Application.SetTheme(theme);
        }

        if (options.TryGetValue("scale", out string? scaleText)
            && float.TryParse(scaleText, CultureInfo.InvariantCulture, out float scale)
            && Application.Platform is HeadlessPlatform headless)
        {
            headless.WindowScale = scale;
        }

        var steps = new List<string>();
        if (options.TryGetValue("script", out string? script))
        {
            steps.AddRange(File.ReadAllLines(script));
        }

        if (options.TryGetValue("do", out string? commands))
        {
            steps.AddRange(commands.Split('\n'));
        }

        if (options.TryGetValue("shot", out string? shot))
        {
            steps.Add("wait 400");
            steps.Add("shot \"" + shot + "\"");
        }

        steps.RemoveAll(s => s.Trim().Length == 0 || s.TrimStart().StartsWith('#'));
        if (steps.Count == 0)
        {
            return;
        }

        // $OUT in a script: the folder given with --out (screenshots).
        string output = options.TryGetValue("out", out string? outDirectory) ? Path.GetFullPath(outDirectory) : Directory.GetCurrentDirectory();
        for (int i = 0; i < steps.Count; i++)
        {
            steps[i] = steps[i].Replace("$OUT", output, StringComparison.Ordinal);
        }

        if (!options.ContainsKey("stay"))
        {
            steps.Add("exit");
        }

        int timeout = options.TryGetValue("timeout", out string? timeoutText) && int.TryParse(timeoutText, out int seconds) ? seconds : 120;

        // The script engine is WinForms-NT's own (the MCP agent's, docs/MCP.md): the same one serves the MCP tools.
        McpScript.StartUnattended(steps, timeout);
    }
}
