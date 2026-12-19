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
        Application.Run(new MainForm());
    }
}
