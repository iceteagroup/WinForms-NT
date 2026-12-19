Imports System.IO

Public Class NotesForm
    Inherits Form

    Private components As System.ComponentModel.IContainer

    Friend WithEvents MenuStrip1 As MenuStrip
    Friend WithEvents FileMenu As ToolStripMenuItem
    Friend WithEvents SaveMenuItem As ToolStripMenuItem
    Friend WithEvents ExitMenuItem As ToolStripMenuItem
    Friend WithEvents HelpMenu As ToolStripMenuItem
    Friend WithEvents AboutMenuItem As ToolStripMenuItem
    Friend WithEvents NotesList As ListBox
    Friend WithEvents NoteBox As TextBox
    Friend WithEvents AddButton As Button
    Friend WithEvents DeleteButton As Button
    Friend WithEvents CopyButton As Button
    Friend WithEvents InfoLabel As Label
    Friend WithEvents StatusStrip1 As StatusStrip
    Friend WithEvents StatusLabel As ToolStripStatusLabel

    Public Sub New()
        InitializeComponent()
    End Sub

    Protected Overrides Sub Dispose(disposing As Boolean)
        Try
            If disposing AndAlso components IsNot Nothing Then
                components.Dispose()
            End If
        Finally
            MyBase.Dispose(disposing)
        End Try
    End Sub

    <System.Diagnostics.DebuggerStepThrough()>
    Private Sub InitializeComponent()
        Me.components = New System.ComponentModel.Container()
        Me.MenuStrip1 = New System.Windows.Forms.MenuStrip()
        Me.FileMenu = New System.Windows.Forms.ToolStripMenuItem()
        Me.SaveMenuItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.ExitMenuItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.HelpMenu = New System.Windows.Forms.ToolStripMenuItem()
        Me.AboutMenuItem = New System.Windows.Forms.ToolStripMenuItem()
        Me.NotesList = New System.Windows.Forms.ListBox()
        Me.NoteBox = New System.Windows.Forms.TextBox()
        Me.AddButton = New System.Windows.Forms.Button()
        Me.DeleteButton = New System.Windows.Forms.Button()
        Me.CopyButton = New System.Windows.Forms.Button()
        Me.InfoLabel = New System.Windows.Forms.Label()
        Me.StatusStrip1 = New System.Windows.Forms.StatusStrip()
        Me.StatusLabel = New System.Windows.Forms.ToolStripStatusLabel()
        Me.MenuStrip1.SuspendLayout()
        Me.StatusStrip1.SuspendLayout()
        Me.SuspendLayout()
        '
        'MenuStrip1
        '
        Me.MenuStrip1.Items.AddRange(New System.Windows.Forms.ToolStripItem() {Me.FileMenu, Me.HelpMenu})
        Me.MenuStrip1.Location = New System.Drawing.Point(0, 0)
        Me.MenuStrip1.Name = "MenuStrip1"
        Me.MenuStrip1.Size = New System.Drawing.Size(624, 24)
        Me.MenuStrip1.TabIndex = 0
        '
        'FileMenu
        '
        Me.FileMenu.DropDownItems.AddRange(New System.Windows.Forms.ToolStripItem() {Me.SaveMenuItem, Me.ExitMenuItem})
        Me.FileMenu.Name = "FileMenu"
        Me.FileMenu.Text = "&File"
        '
        'SaveMenuItem
        '
        Me.SaveMenuItem.Name = "SaveMenuItem"
        Me.SaveMenuItem.ShortcutKeys = CType((System.Windows.Forms.Keys.Control Or System.Windows.Forms.Keys.S), System.Windows.Forms.Keys)
        Me.SaveMenuItem.Text = "&Save notes"
        '
        'ExitMenuItem
        '
        Me.ExitMenuItem.Name = "ExitMenuItem"
        Me.ExitMenuItem.Text = "E&xit"
        '
        'HelpMenu
        '
        Me.HelpMenu.DropDownItems.AddRange(New System.Windows.Forms.ToolStripItem() {Me.AboutMenuItem})
        Me.HelpMenu.Name = "HelpMenu"
        Me.HelpMenu.Text = "&Help"
        '
        'AboutMenuItem
        '
        Me.AboutMenuItem.Name = "AboutMenuItem"
        Me.AboutMenuItem.Text = "&About"
        '
        'NotesList
        '
        Me.NotesList.Anchor = CType(((System.Windows.Forms.AnchorStyles.Top Or System.Windows.Forms.AnchorStyles.Bottom) Or System.Windows.Forms.AnchorStyles.Left), System.Windows.Forms.AnchorStyles)
        Me.NotesList.FormattingEnabled = True
        Me.NotesList.IntegralHeight = False
        Me.NotesList.ItemHeight = 14
        Me.NotesList.Location = New System.Drawing.Point(12, 36)
        Me.NotesList.Name = "NotesList"
        Me.NotesList.Size = New System.Drawing.Size(200, 250)
        Me.NotesList.TabIndex = 1
        '
        'NoteBox
        '
        Me.NoteBox.Anchor = CType((((System.Windows.Forms.AnchorStyles.Top Or System.Windows.Forms.AnchorStyles.Bottom) Or System.Windows.Forms.AnchorStyles.Left) Or System.Windows.Forms.AnchorStyles.Right), System.Windows.Forms.AnchorStyles)
        Me.NoteBox.Location = New System.Drawing.Point(222, 36)
        Me.NoteBox.Multiline = True
        Me.NoteBox.Name = "NoteBox"
        Me.NoteBox.Size = New System.Drawing.Size(390, 150)
        Me.NoteBox.TabIndex = 2
        '
        'AddButton
        '
        Me.AddButton.Location = New System.Drawing.Point(222, 196)
        Me.AddButton.Name = "AddButton"
        Me.AddButton.Size = New System.Drawing.Size(90, 27)
        Me.AddButton.TabIndex = 3
        Me.AddButton.Text = "&Add note..."
        Me.AddButton.UseVisualStyleBackColor = True
        '
        'DeleteButton
        '
        Me.DeleteButton.Location = New System.Drawing.Point(318, 196)
        Me.DeleteButton.Name = "DeleteButton"
        Me.DeleteButton.Size = New System.Drawing.Size(90, 27)
        Me.DeleteButton.TabIndex = 4
        Me.DeleteButton.Text = "&Delete"
        Me.DeleteButton.UseVisualStyleBackColor = True
        '
        'CopyButton
        '
        Me.CopyButton.Location = New System.Drawing.Point(414, 196)
        Me.CopyButton.Name = "CopyButton"
        Me.CopyButton.Size = New System.Drawing.Size(90, 27)
        Me.CopyButton.TabIndex = 5
        Me.CopyButton.Text = "&Copy"
        Me.CopyButton.UseVisualStyleBackColor = True
        '
        'InfoLabel
        '
        Me.InfoLabel.Anchor = CType(((System.Windows.Forms.AnchorStyles.Bottom Or System.Windows.Forms.AnchorStyles.Left) Or System.Windows.Forms.AnchorStyles.Right), System.Windows.Forms.AnchorStyles)
        Me.InfoLabel.Location = New System.Drawing.Point(222, 232)
        Me.InfoLabel.Name = "InfoLabel"
        Me.InfoLabel.Size = New System.Drawing.Size(390, 56)
        Me.InfoLabel.TabIndex = 6
        '
        'StatusStrip1
        '
        Me.StatusStrip1.Items.AddRange(New System.Windows.Forms.ToolStripItem() {Me.StatusLabel})
        Me.StatusStrip1.Location = New System.Drawing.Point(0, 299)
        Me.StatusStrip1.Name = "StatusStrip1"
        Me.StatusStrip1.Size = New System.Drawing.Size(624, 22)
        Me.StatusStrip1.TabIndex = 7
        '
        'StatusLabel
        '
        Me.StatusLabel.Name = "StatusLabel"
        Me.StatusLabel.Text = "Ready"
        '
        'NotesForm
        '
        Me.AutoScaleDimensions = New System.Drawing.SizeF(7.0!, 14.0!)
        Me.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font
        Me.ClientSize = New System.Drawing.Size(624, 321)
        Me.Controls.Add(Me.InfoLabel)
        Me.Controls.Add(Me.CopyButton)
        Me.Controls.Add(Me.DeleteButton)
        Me.Controls.Add(Me.AddButton)
        Me.Controls.Add(Me.NoteBox)
        Me.Controls.Add(Me.NotesList)
        Me.Controls.Add(Me.StatusStrip1)
        Me.Controls.Add(Me.MenuStrip1)
        Me.MainMenuStrip = Me.MenuStrip1
        Me.Name = "NotesForm"
        Me.StartPosition = System.Windows.Forms.FormStartPosition.CenterScreen
        Me.Text = "VbNotes"
        Me.MenuStrip1.ResumeLayout(False)
        Me.MenuStrip1.PerformLayout()
        Me.StatusStrip1.ResumeLayout(False)
        Me.StatusStrip1.PerformLayout()
        Me.ResumeLayout(False)
        Me.PerformLayout()
    End Sub

    Private ReadOnly _notes As New List(Of String) From {"Buy milk", "Call the bank", "Port the application to Linux"}

    Private Sub NotesForm_Load(sender As Object, e As EventArgs) Handles MyBase.Load
        NoteBox.BackColor = My.Settings.NoteColor
        RefreshList()
        NotesList.SelectedIndex = 0

        ' The My namespace: application, computer, user.
        Dim lines As New List(Of String) From {
            My.Application.Info.ProductName & " " & My.Application.Info.Version.ToString() & " by " & My.Application.Info.CompanyName,
            "User " & My.User.Name & " on " & My.Computer.Name & " (" & My.Computer.Info.OSPlatform & ")",
            "Screen " & My.Computer.Screen.Bounds.Width & "x" & My.Computer.Screen.Bounds.Height & ", culture " & My.Application.Culture.Name,
            "Open forms: " & My.Application.OpenForms.Count & "; " & String.Join("; ", StartupLog.Entries)
        }
        InfoLabel.Text = String.Join(Environment.NewLine, lines)
        StatusLabel.Text = "Author: " & My.Settings.Author & " - font " & Me.Font.Name
    End Sub

    Private Sub RefreshList()
        NotesList.BeginUpdate()
        NotesList.Items.Clear()
        For Each note As String In _notes
            NotesList.Items.Add(note)
        Next
        NotesList.EndUpdate()
        Me.Text = "VbNotes - " & _notes.Count & " notes"
    End Sub

    Private Sub NotesList_SelectedIndexChanged(sender As Object, e As EventArgs) Handles NotesList.SelectedIndexChanged
        If NotesList.SelectedIndex >= 0 Then
            NoteBox.Text = _notes(NotesList.SelectedIndex)
        End If
    End Sub

    Private Sub NoteBox_TextChanged(sender As Object, e As EventArgs) Handles NoteBox.TextChanged
        Dim index As Integer = NotesList.SelectedIndex
        If index >= 0 AndAlso _notes(index) <> NoteBox.Text Then
            _notes(index) = NoteBox.Text
            NotesList.Items(index) = NoteBox.Text
        End If
    End Sub

    Private Sub AddButton_Click(sender As Object, e As EventArgs) Handles AddButton.Click
        Dim text As String = InputBox("Text of the new note:", "New note", "A new note")
        If text.Length > 0 Then
            _notes.Add(text)
            RefreshList()
            NotesList.SelectedIndex = _notes.Count - 1
        End If
    End Sub

    Private Sub DeleteButton_Click(sender As Object, e As EventArgs) Handles DeleteButton.Click
        Dim index As Integer = NotesList.SelectedIndex
        If index < 0 Then
            Return
        End If

        If MsgBox("Delete the note """ & _notes(index) & """?", MsgBoxStyle.YesNo Or MsgBoxStyle.Question, "VbNotes") = MsgBoxResult.Yes Then
            _notes.RemoveAt(index)
            RefreshList()
            NotesList.SelectedIndex = Math.Min(index, _notes.Count - 1)
        End If
    End Sub

    Private Sub CopyButton_Click(sender As Object, e As EventArgs) Handles CopyButton.Click
        My.Computer.Clipboard.SetText(NoteBox.Text)
        StatusLabel.Text = "Copied: " & My.Computer.Clipboard.GetText()
    End Sub

    Private Sub SaveMenuItem_Click(sender As Object, e As EventArgs) Handles SaveMenuItem.Click
        Dim file As String = My.Computer.FileSystem.CombinePath(My.Computer.FileSystem.SpecialDirectories.Temp, "vbnotes.txt")
        My.Computer.FileSystem.WriteAllText(file, String.Join(vbCrLf, _notes), False)
        My.Application.Log.WriteEntry("Saved " & _notes.Count & " notes")
        StatusLabel.Text = "Saved " & Split(My.Computer.FileSystem.ReadAllText(file), vbCrLf).Length & " notes to " & Path.GetFileName(file)
    End Sub

    Private Sub AboutMenuItem_Click(sender As Object, e As EventArgs) Handles AboutMenuItem.Click
        MsgBox(My.Application.Info.ProductName & " " & My.Application.Info.Version.ToString() & vbCrLf & "A Visual Basic application.", MsgBoxStyle.Information, "About VbNotes")
    End Sub

    Private Sub ExitMenuItem_Click(sender As Object, e As EventArgs) Handles ExitMenuItem.Click
        Me.Close()
    End Sub
End Class
