using System.Drawing;
using System.Windows.Forms;
using WinFormsNT.PdfViewer;

namespace Company.Namespace;

/// <summary>A form with the PDF viewer: <c>new PdfViewerForm1("document.pdf").Show();</c></summary>
public class PdfViewerForm1 : Form
{
    private readonly PdfViewer _viewer = new() { Dock = DockStyle.Fill };

    public PdfViewerForm1(string? path = null)
    {
        Text = "PdfViewerForm1";
        ClientSize = new Size(1024, 768);
        StartPosition = FormStartPosition.CenterParent;
        Controls.Add(_viewer);
        if (path is not null)
            Shown += (_, _) => _viewer.Open(path);     // asks for the password of encrypted files
    }

    /// <summary>The viewer: Open(path), Open(stream), ShowOpenDialog(), Close().</summary>
    public PdfViewer Viewer => _viewer;
}
