#If (markup)
''' <summary>
'''  The main form, written in fluent markup: the layout, the bindings and the event handlers in one expression.
'''  Build() runs again after a code change under hot reload (dotnet watch). Visual Basic picks a property over an
'''  extension method of the same name, so the properties are set in With { } and the markup methods are chained after it.
''' </summary>
Public Class MainForm
    Inherits Form
    Implements IMarkupView

    Private _clicks As Integer

    Public Sub New()
        Text = "Company.WinFormsApp1"
        ClientSize = New Size(640, 400)
        StartPosition = FormStartPosition.CenterScreen
        Padding = New Padding(16)
        Build()
    End Sub

    Public Sub Build() Implements IMarkupView.Build
        Dim status = New Label With {.Text = "Not clicked yet", .AutoSize = True, .Margin = New Padding(12, 8, 0, 0)}
        Me.Children(
            New TableLayoutPanel() _
                .DockFill() _
                .Columns(Auto, Star) _
                .Rows(Auto, Auto, Star) _
                .Children(
                    New Label With {.Text = "Hello, WinForms NT", .AutoSize = True, .Font = New Font(Font.FontFamily, 18, FontStyle.Bold)}.Cell(0, 0).ColumnSpan(2),
                    New Button With {.Text = "Click me", .AutoSize = True, .Margin = New Padding(0, 16, 0, 0)}.Cell(1, 0) _
                        .OnClick(Sub(b)
                                     _clicks += 1
                                     status.Text = $"Clicked {_clicks} time{If(_clicks = 1, "", "s")}"
                                 End Sub),
                    status.Cell(1, 1).CenterVertical()))
    End Sub
End Class
#Else
Public Class MainForm

    Private _clicks As Integer

    Private Sub clickButton_Click(sender As Object, e As EventArgs) Handles clickButton.Click
        _clicks += 1
        statusLabel.Text = $"Clicked {_clicks} time{If(_clicks = 1, "", "s")}"
    End Sub

End Class
#End If
