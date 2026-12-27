namespace FirstApp;

partial class SummaryForm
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
        layoutPanel = new();
        titleLabel = new();
        summaryLabel = new();
        backButton = new();
        layoutPanel.SuspendLayout();
        SuspendLayout();
        //
        // layoutPanel
        //
        layoutPanel.ColumnCount = 1;
        layoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        layoutPanel.Controls.Add(titleLabel, 0, 0);
        layoutPanel.Controls.Add(summaryLabel, 0, 1);
        layoutPanel.Controls.Add(backButton, 0, 2);
        layoutPanel.Dock = DockStyle.Fill;
        layoutPanel.Location = new(0, 0);
        layoutPanel.Name = "layoutPanel";
        layoutPanel.Padding = new(16);
        layoutPanel.RowCount = 3;
        layoutPanel.RowStyles.Add(new RowStyle());
        layoutPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        layoutPanel.RowStyles.Add(new RowStyle());
        layoutPanel.TabIndex = 0;
        //
        // titleLabel
        //
        titleLabel.AutoSize = true;
        titleLabel.Font = new("Segoe UI", 18F, FontStyle.Bold);
        titleLabel.Name = "titleLabel";
        titleLabel.TabIndex = 0;
        titleLabel.Text = "Thank you!";
        //
        // summaryLabel
        //
        summaryLabel.Dock = DockStyle.Fill;
        summaryLabel.Margin = new(3, 12, 3, 0);
        summaryLabel.Name = "summaryLabel";
        summaryLabel.TabIndex = 1;
        summaryLabel.Text = "Your order";
        //
        // backButton
        //
        backButton.AutoSize = true;
        backButton.DialogResult = DialogResult.OK;
        backButton.Dock = DockStyle.Fill;
        backButton.MinimumSize = new(0, 36);
        backButton.Name = "backButton";
        backButton.TabIndex = 2;
        backButton.Text = "Back";
        backButton.UseVisualStyleBackColor = true;
        //
        // SummaryForm
        //
        AcceptButton = backButton;
        AutoScaleDimensions = new(7F, 15F);
        AutoScaleMode = AutoScaleMode.Font;
        CancelButton = backButton;
        ClientSize = new(320, 240);
        Controls.Add(layoutPanel);
        MaximizeBox = false;
        MinimizeBox = false;
        Name = "SummaryForm";
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        Text = "Your order";
        layoutPanel.ResumeLayout(false);
        layoutPanel.PerformLayout();
        ResumeLayout(false);
        PerformLayout();
    }

    #endregion

    private TableLayoutPanel layoutPanel;
    private Label titleLabel;
    private Label summaryLabel;
    private Button backButton;
}
