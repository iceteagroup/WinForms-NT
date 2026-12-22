namespace Company.WinFormsApp1;

partial class MainForm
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
        titleLabel = new();
        clickButton = new();
        statusLabel = new();
        SuspendLayout();
        //
        // titleLabel
        //
        titleLabel.AutoSize = true;
        titleLabel.Font = new("Segoe UI", 18F, FontStyle.Bold);
        titleLabel.Location = new(16, 16);
        titleLabel.Name = "titleLabel";
        titleLabel.Size = new(260, 32);
        titleLabel.TabIndex = 0;
        titleLabel.Text = "Hello, WinForms NT";
        //
        // clickButton
        //
        clickButton.AutoSize = true;
        clickButton.Location = new(16, 68);
        clickButton.Name = "clickButton";
        clickButton.Size = new(100, 30);
        clickButton.TabIndex = 1;
        clickButton.Text = "Click me";
        clickButton.UseVisualStyleBackColor = true;
        clickButton.Click += clickButton_Click;
        //
        // statusLabel
        //
        statusLabel.AutoSize = true;
        statusLabel.Location = new(130, 74);
        statusLabel.Name = "statusLabel";
        statusLabel.Size = new(100, 20);
        statusLabel.TabIndex = 2;
        statusLabel.Text = "Not clicked yet";
        //
        // MainForm
        //
        AutoScaleDimensions = new(7F, 15F);
        AutoScaleMode = AutoScaleMode.Font;
        ClientSize = new(640, 400);
        Controls.Add(statusLabel);
        Controls.Add(clickButton);
        Controls.Add(titleLabel);
        Name = "MainForm";
        StartPosition = FormStartPosition.CenterScreen;
        Text = "Company.WinFormsApp1";
        ResumeLayout(false);
        PerformLayout();
#else
        titleLabel = new Label();
        clickButton = new Button();
        statusLabel = new Label();
        SuspendLayout();
        //
        // titleLabel
        //
        titleLabel.AutoSize = true;
        titleLabel.Font = new Font("Segoe UI", 18F, FontStyle.Bold);
        titleLabel.Location = new Point(16, 16);
        titleLabel.Name = "titleLabel";
        titleLabel.Size = new Size(260, 32);
        titleLabel.TabIndex = 0;
        titleLabel.Text = "Hello, WinForms NT";
        //
        // clickButton
        //
        clickButton.AutoSize = true;
        clickButton.Location = new Point(16, 68);
        clickButton.Name = "clickButton";
        clickButton.Size = new Size(100, 30);
        clickButton.TabIndex = 1;
        clickButton.Text = "Click me";
        clickButton.UseVisualStyleBackColor = true;
        clickButton.Click += clickButton_Click;
        //
        // statusLabel
        //
        statusLabel.AutoSize = true;
        statusLabel.Location = new Point(130, 74);
        statusLabel.Name = "statusLabel";
        statusLabel.Size = new Size(100, 20);
        statusLabel.TabIndex = 2;
        statusLabel.Text = "Not clicked yet";
        //
        // MainForm
        //
        AutoScaleDimensions = new SizeF(7F, 15F);
        AutoScaleMode = AutoScaleMode.Font;
        ClientSize = new Size(640, 400);
        Controls.Add(statusLabel);
        Controls.Add(clickButton);
        Controls.Add(titleLabel);
        Name = "MainForm";
        StartPosition = FormStartPosition.CenterScreen;
        Text = "Company.WinFormsApp1";
        ResumeLayout(false);
        PerformLayout();
#endif
    }

    #endregion

    private Label titleLabel;
    private Button clickButton;
    private Label statusLabel;
}
