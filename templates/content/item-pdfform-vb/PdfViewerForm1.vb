Imports WinFormsNT.PdfViewer

''' <summary>A form with the PDF viewer: <c>Call New PdfViewerForm1("document.pdf").Show()</c></summary>
Public Class PdfViewerForm1
    Inherits Form

    Private ReadOnly _viewer As New PdfViewer With {.Dock = DockStyle.Fill}

    Public Sub New(Optional path As String = Nothing)
        Text = "PdfViewerForm1"
        ClientSize = New Size(1024, 768)
        StartPosition = FormStartPosition.CenterParent
        Controls.Add(_viewer)
        If path IsNot Nothing Then
            AddHandler Shown, Sub(sender, e) _viewer.Open(path)     ' asks for the password of encrypted files
        End If
    End Sub

    ''' <summary>The viewer: Open(path), Open(stream), ShowOpenDialog(), Close().</summary>
    Public ReadOnly Property Viewer As PdfViewer
        Get
            Return _viewer
        End Get
    End Property
End Class
