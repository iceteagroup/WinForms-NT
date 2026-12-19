Public Class Component1

    Public Sub New()
        InitializeComponent()
    End Sub

    Public Sub New(container As System.ComponentModel.IContainer)
        container.Add(Me)

        InitializeComponent()
    End Sub

End Class
