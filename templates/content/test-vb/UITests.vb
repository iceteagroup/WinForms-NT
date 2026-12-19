' The headless platform is one per process: run the UI tests one at a time.
<Assembly: CollectionBehavior(DisableTestParallelization:=True)>

Public Class UITests
    <Fact>
    Public Sub ClickUpdatesTheLabel()
        Using app = HeadlessApp.Start()             ' a 1280 x 800 screen, reduced motion, English texts

            ' A form of the app under test goes here (New MainForm()); this one is built in place.
            Dim form As New Form With {.Text = "Under test", .ClientSize = New Size(320, 120)}
            Dim button As New Button With {.Name = "okButton", .Text = "OK", .Location = New Point(16, 16), .AutoSize = True}
            Dim status As New Label With {.Name = "status", .Text = "Waiting", .Location = New Point(16, 64), .AutoSize = True}
            AddHandler button.Click, Sub(sender, e) status.Text = "Clicked"
            form.Controls.AddRange({button, status})

            app.Show(form)
            app.Click("okButton")                   ' mouse down and up at the middle of the control

            Assert.Equal("Clicked", app.Find(Of Label)("status").Text)
            app.Screenshot(form, Path.Combine(AppContext.BaseDirectory, "ui-test.png"))
        End Using
    End Sub
End Class
