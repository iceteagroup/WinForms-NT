using System.Drawing;
using System.Windows.Forms;

namespace Company.Namespace;

partial class UserControl1
{
    /// <summary>
    ///  Required designer variable.
    /// </summary>
    private System.ComponentModel.IContainer components = null;

    /// <summary>
    ///  Clean up any resources being used.
    /// </summary>
    /// <param name="disposing">true if managed resources should be disposed; otherwise, false.</param>
    protected override void Dispose(bool disposing)
    {
        if (disposing && (components != null))
        {
            components.Dispose();
        }
        base.Dispose(disposing);
    }

    #region WinForms-NT Designer generated code

    /// <summary>
    ///  Required method for Designer support - do not modify
    ///  the contents of this method with the code editor.
    /// </summary>
    private void InitializeComponent()
    {
#if (xamlDesign)
        components = XamlLoader.Load(this, typeof(UserControl1));
#elseif (modernCode)
        components = new System.ComponentModel.Container();
        AutoScaleMode = AutoScaleMode.Font;
        Size = new(320, 240);
#else
        components = new System.ComponentModel.Container();
        AutoScaleMode = AutoScaleMode.Font;
        Size = new Size(320, 240);
#endif
    }

    #endregion
}
