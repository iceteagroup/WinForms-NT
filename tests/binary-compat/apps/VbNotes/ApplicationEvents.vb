Imports Microsoft.VisualBasic.ApplicationServices

Namespace My
    ' The following events are available for MyApplication:
    ' Startup: Raised when the application starts, before the startup form is created.
    ' Shutdown: Raised after all application forms are closed.
    ' UnhandledException: Raised if the application encounters an unhandled exception.
    ' StartupNextInstance: Raised when launching a single-instance application and the application is already active.
    ' ApplyApplicationDefaults: Raised when the application queries default values to be set for the application.
    Partial Friend Class MyApplication

        Private Sub MyApplication_ApplyApplicationDefaults(sender As Object, e As ApplyApplicationDefaultsEventArgs) Handles Me.ApplyApplicationDefaults
            e.Font = New Font("Tahoma", 9.0F)
            e.MinimumSplashScreenDisplayTime = 300
        End Sub

        Private Sub MyApplication_Startup(sender As Object, e As StartupEventArgs) Handles Me.Startup
            StartupLog.Add("Startup: " & e.CommandLine.Count & " argument(s)")
            If e.CommandLine.Contains("/cancel") Then
                e.Cancel = True
            End If
        End Sub

        Private Sub MyApplication_StartupNextInstance(sender As Object, e As StartupNextInstanceEventArgs) Handles Me.StartupNextInstance
            StartupLog.Add("Second instance: " & String.Join(" ", e.CommandLine))
            e.BringToForeground = True
        End Sub

        Private Sub MyApplication_Shutdown(sender As Object, e As EventArgs) Handles Me.Shutdown
            Console.WriteLine("VbNotes: Shutdown event")
        End Sub

        Private Sub MyApplication_UnhandledException(sender As Object, e As UnhandledExceptionEventArgs) Handles Me.UnhandledException
            Console.Error.WriteLine("VbNotes: unhandled exception: " & e.Exception.ToString())
            Environment.ExitCode = 70
            e.ExitApplication = True
        End Sub
    End Class
End Namespace

Friend Module StartupLog
    Public ReadOnly Entries As New List(Of String)

    Public Sub Add(text As String)
        Entries.Add(text)
    End Sub
End Module
