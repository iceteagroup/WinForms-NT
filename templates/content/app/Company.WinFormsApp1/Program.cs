namespace Company.WinFormsApp1;

static class Program
{
    /// <summary>
    ///  The main entry point for the application.
    /// </summary>
    [STAThread]
    static void Main()
    {
#if (mcp == "debug")
//-:cnd:noEmit
#if DEBUG
        // MCP: an AI agent (winforms-nt mcp) can inspect and drive the running app (not in a web page).
        if (!OperatingSystem.IsBrowser())
            Application.EnableMcp();
#endif
//+:cnd:noEmit
#elseif (mcp == "always")
        // MCP: an AI agent (winforms-nt mcp) can inspect and drive the running app (not in a web page).
        if (!OperatingSystem.IsBrowser())
            Application.EnableMcp();
#endif
        // To customize application configuration such as set high DPI settings or default font,
        // see https://aka.ms/applicationconfiguration.
        ApplicationConfiguration.Initialize();
#if (hasTheme)
        Application.SetTheme("NT_THEME_NAME");
#endif
        // As Application.Run on the desktop: it returns when the application exits. In a web page it also starts in the
        // browsers that cannot block (Safari, Firefox, iPhone). Main stays void: an async Main loses [STAThread].
        Application.RunAsync(new MainForm());
    }
}
