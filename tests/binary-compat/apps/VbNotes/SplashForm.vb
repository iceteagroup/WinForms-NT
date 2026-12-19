Public Class SplashForm
    Inherits Form

    Friend WithEvents TitleLabel As Label

    Public Sub New()
        Me.TitleLabel = New Label()
        Me.SuspendLayout()
        Me.TitleLabel.Dock = DockStyle.Fill
        Me.TitleLabel.Font = New Font("Segoe UI", 18.0!, FontStyle.Bold)
        Me.TitleLabel.ForeColor = Color.White
        Me.TitleLabel.Name = "TitleLabel"
        Me.TitleLabel.Text = "VbNotes"
        Me.TitleLabel.TextAlign = ContentAlignment.MiddleCenter
        Me.BackColor = Color.SteelBlue
        Me.ClientSize = New Size(320, 140)
        Me.Controls.Add(Me.TitleLabel)
        Me.FormBorderStyle = FormBorderStyle.None
        Me.Name = "SplashForm"
        Me.ShowInTaskbar = False
        Me.StartPosition = FormStartPosition.CenterScreen
        Me.ResumeLayout(False)
    End Sub

    Private Sub SplashForm_Load(sender As Object, e As EventArgs) Handles MyBase.Load
        StartupLog.Add("Splash shown")
    End Sub
End Class
