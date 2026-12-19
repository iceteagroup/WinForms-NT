<Global.Microsoft.VisualBasic.CompilerServices.DesignerGenerated()>
Partial Class Dialog1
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
        OK_Button = New Button()
        Cancel_Button = New Button()
        SuspendLayout()
        '
        'OK_Button
        '
        OK_Button.Anchor = AnchorStyles.Bottom Or AnchorStyles.Right
        OK_Button.DialogResult = DialogResult.OK
        OK_Button.Location = New Point(212, 126)
        OK_Button.Name = "OK_Button"
        OK_Button.Size = New Size(90, 30)
        OK_Button.TabIndex = 0
        OK_Button.Text = "OK"
        OK_Button.UseVisualStyleBackColor = True
        '
        'Cancel_Button
        '
        Cancel_Button.Anchor = AnchorStyles.Bottom Or AnchorStyles.Right
        Cancel_Button.DialogResult = DialogResult.Cancel
        Cancel_Button.Location = New Point(308, 126)
        Cancel_Button.Name = "Cancel_Button"
        Cancel_Button.Size = New Size(90, 30)
        Cancel_Button.TabIndex = 1
        Cancel_Button.Text = "Cancel"
        Cancel_Button.UseVisualStyleBackColor = True
        '
        'Dialog1
        '
        AcceptButton = OK_Button
        AutoScaleDimensions = New SizeF(7.0F, 15.0F)
        AutoScaleMode = AutoScaleMode.Font
        CancelButton = Cancel_Button
        ClientSize = New Size(410, 168)
        Controls.Add(Cancel_Button)
        Controls.Add(OK_Button)
        FormBorderStyle = FormBorderStyle.FixedDialog
        MaximizeBox = False
        MinimizeBox = False
        Name = "Dialog1"
        ShowInTaskbar = False
        StartPosition = FormStartPosition.CenterParent
        Text = "Dialog1"
        ResumeLayout(False)
    End Sub

    Friend WithEvents OK_Button As Button
    Friend WithEvents Cancel_Button As Button
End Class
