<Global.Microsoft.VisualBasic.CompilerServices.DesignerGenerated()>
Partial Class MainForm
    Inherits System.Windows.Forms.Form

    'Form overrides dispose to clean up the component list.
    <System.Diagnostics.DebuggerNonUserCode()>
    Protected Overrides Sub Dispose(disposing As Boolean)
        Try
            If disposing AndAlso components IsNot Nothing Then
                components.Dispose()
            End If
        Finally
            MyBase.Dispose(disposing)
        End Try
    End Sub

    'Required by the WinForms-NT Designer
    Private components As System.ComponentModel.IContainer

    'NOTE: The following procedure is required by the WinForms-NT Designer
    'It can be modified using the WinForms-NT Designer.
    'Do not modify it using the code editor.
    <System.Diagnostics.DebuggerStepThrough()>
    Private Sub InitializeComponent()
        titleLabel = New Label()
        clickButton = New Button()
        statusLabel = New Label()
        SuspendLayout()
        '
        'titleLabel
        '
        titleLabel.AutoSize = True
        titleLabel.Font = New Font("Segoe UI", 18.0F, FontStyle.Bold)
        titleLabel.Location = New Point(16, 16)
        titleLabel.Name = "titleLabel"
        titleLabel.Size = New Size(260, 32)
        titleLabel.TabIndex = 0
        titleLabel.Text = "Hello, WinForms NT"
        '
        'clickButton
        '
        clickButton.AutoSize = True
        clickButton.Location = New Point(16, 68)
        clickButton.Name = "clickButton"
        clickButton.Size = New Size(100, 30)
        clickButton.TabIndex = 1
        clickButton.Text = "Click me"
        clickButton.UseVisualStyleBackColor = True
        '
        'statusLabel
        '
        statusLabel.AutoSize = True
        statusLabel.Location = New Point(130, 74)
        statusLabel.Name = "statusLabel"
        statusLabel.Size = New Size(100, 20)
        statusLabel.TabIndex = 2
        statusLabel.Text = "Not clicked yet"
        '
        'MainForm
        '
        AutoScaleDimensions = New SizeF(7.0F, 15.0F)
        AutoScaleMode = AutoScaleMode.Font
        ClientSize = New Size(640, 400)
        Controls.Add(statusLabel)
        Controls.Add(clickButton)
        Controls.Add(titleLabel)
        Name = "MainForm"
        StartPosition = FormStartPosition.CenterScreen
        Text = "Company.WinFormsApp1"
        ResumeLayout(False)
        PerformLayout()
    End Sub

    Friend WithEvents titleLabel As Label
    Friend WithEvents clickButton As Button
    Friend WithEvents statusLabel As Label
End Class
