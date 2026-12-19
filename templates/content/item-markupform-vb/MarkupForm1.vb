Imports System.Windows.Forms.Markup
Imports System.Windows.Forms.Markup.GridSize

''' <summary>
'''  A form written in fluent markup. Build() runs again after a code change under hot reload (dotnet watch).
'''  Visual Basic picks a property over an extension method of the same name, so the properties are set in With { }
'''  and the markup methods (layout, cells, events) are chained after it.
''' </summary>
Public Class MarkupForm1
    Inherits Form
    Implements IMarkupView

    Public Sub New()
        Text = "MarkupForm1"
        ClientSize = New Size(640, 400)
        StartPosition = FormStartPosition.CenterParent
        Padding = New Padding(16)
        Build()
    End Sub

    Public Sub Build() Implements IMarkupView.Build
        Me.Children(
            New TableLayoutPanel() _
                .DockFill() _
                .Columns(Auto, Star) _
                .Rows(Auto, Auto, Star) _
                .Children(
                    New Label With {.Text = "Name", .AutoSize = True}.CenterVertical().Cell(0, 0),
                    New TextBox With {.Name = "nameBox"}.FillHorizontal().Cell(0, 1),
                    New Button With {.Text = "OK", .AutoSize = True}.Cell(1, 1).OnClick(Sub(b) Close())))
    End Sub
End Class
