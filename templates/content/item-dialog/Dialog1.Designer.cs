using System.Drawing;
using System.Windows.Forms;

namespace Company.Namespace;

partial class Dialog1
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
#if (modernCode)
        okButton = new();
        cancelButton = new();
        SuspendLayout();
        //
        // okButton
        //
        okButton.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
        okButton.DialogResult = DialogResult.OK;
        okButton.Location = new(212, 126);
        okButton.Name = "okButton";
        okButton.Size = new(90, 30);
        okButton.TabIndex = 0;
        okButton.Text = "OK";
        okButton.UseVisualStyleBackColor = true;
        //
        // cancelButton
        //
        cancelButton.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
        cancelButton.DialogResult = DialogResult.Cancel;
        cancelButton.Location = new(308, 126);
        cancelButton.Name = "cancelButton";
        cancelButton.Size = new(90, 30);
        cancelButton.TabIndex = 1;
        cancelButton.Text = "Cancel";
        cancelButton.UseVisualStyleBackColor = true;
        //
        // Dialog1
        //
        AcceptButton = okButton;
        AutoScaleDimensions = new(7F, 15F);
        AutoScaleMode = AutoScaleMode.Font;
        CancelButton = cancelButton;
        ClientSize = new(410, 168);
        Controls.Add(cancelButton);
        Controls.Add(okButton);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        Name = "Dialog1";
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        Text = "Dialog1";
        ResumeLayout(false);
#else
        okButton = new Button();
        cancelButton = new Button();
        SuspendLayout();
        //
        // okButton
        //
        okButton.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
        okButton.DialogResult = DialogResult.OK;
        okButton.Location = new Point(212, 126);
        okButton.Name = "okButton";
        okButton.Size = new Size(90, 30);
        okButton.TabIndex = 0;
        okButton.Text = "OK";
        okButton.UseVisualStyleBackColor = true;
        //
        // cancelButton
        //
        cancelButton.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
        cancelButton.DialogResult = DialogResult.Cancel;
        cancelButton.Location = new Point(308, 126);
        cancelButton.Name = "cancelButton";
        cancelButton.Size = new Size(90, 30);
        cancelButton.TabIndex = 1;
        cancelButton.Text = "Cancel";
        cancelButton.UseVisualStyleBackColor = true;
        //
        // Dialog1
        //
        AcceptButton = okButton;
        AutoScaleDimensions = new SizeF(7F, 15F);
        AutoScaleMode = AutoScaleMode.Font;
        CancelButton = cancelButton;
        ClientSize = new Size(410, 168);
        Controls.Add(cancelButton);
        Controls.Add(okButton);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        Name = "Dialog1";
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        Text = "Dialog1";
        ResumeLayout(false);
#endif
    }

    #endregion

    private Button okButton;
    private Button cancelButton;
}
