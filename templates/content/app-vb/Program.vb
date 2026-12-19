Friend Module Program

    ''' <summary>
    '''  The main entry point for the application.
    ''' </summary>
    <STAThread>
    Friend Sub Main()
#If (mcp = "debug")
'-:cnd:noEmit
#If DEBUG Then
        ' MCP: an AI agent (winforms-nt mcp) can inspect and drive the running app.
        ApplicationMcpExtensions.EnableMcp()
#End If
'+:cnd:noEmit
#ElseIf (mcp = "always")
        ' MCP: an AI agent (winforms-nt mcp) can inspect and drive the running app.
        ApplicationMcpExtensions.EnableMcp()
#End If
        Application.SetHighDpiMode(HighDpiMode.SystemAware)
        Application.EnableVisualStyles()
        Application.SetCompatibleTextRenderingDefault(False)
#If (hasTheme)
        Application.SetTheme("NT_THEME_NAME")
#End If
        Application.Run(New MainForm())
    End Sub

End Module
