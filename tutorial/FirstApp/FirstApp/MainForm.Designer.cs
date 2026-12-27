namespace FirstApp;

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
        layoutPanel = new();
        titleLabel = new();
        nameLabel = new();
        nameTextBox = new();
        drinkLabel = new();
        drinkComboBox = new();
        sizeLabel = new();
        sizePanel = new();
        smallRadioButton = new();
        mediumRadioButton = new();
        largeRadioButton = new();
        milkCheckBox = new();
        orderButton = new();
        layoutPanel.SuspendLayout();
        sizePanel.SuspendLayout();
        SuspendLayout();
        //
        // layoutPanel
        //
        layoutPanel.ColumnCount = 1;
        layoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        layoutPanel.Controls.Add(titleLabel, 0, 0);
        layoutPanel.Controls.Add(nameLabel, 0, 1);
        layoutPanel.Controls.Add(nameTextBox, 0, 2);
        layoutPanel.Controls.Add(drinkLabel, 0, 3);
        layoutPanel.Controls.Add(drinkComboBox, 0, 4);
        layoutPanel.Controls.Add(sizeLabel, 0, 5);
        layoutPanel.Controls.Add(sizePanel, 0, 6);
        layoutPanel.Controls.Add(milkCheckBox, 0, 7);
        layoutPanel.Controls.Add(orderButton, 0, 8);
        layoutPanel.Dock = DockStyle.Fill;
        layoutPanel.Location = new(0, 0);
        layoutPanel.Name = "layoutPanel";
        layoutPanel.Padding = new(16);
        layoutPanel.RowCount = 10;
        layoutPanel.RowStyles.Add(new RowStyle());
        layoutPanel.RowStyles.Add(new RowStyle());
        layoutPanel.RowStyles.Add(new RowStyle());
        layoutPanel.RowStyles.Add(new RowStyle());
        layoutPanel.RowStyles.Add(new RowStyle());
        layoutPanel.RowStyles.Add(new RowStyle());
        layoutPanel.RowStyles.Add(new RowStyle());
        layoutPanel.RowStyles.Add(new RowStyle());
        layoutPanel.RowStyles.Add(new RowStyle());
        layoutPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        layoutPanel.TabIndex = 0;
        //
        // titleLabel
        //
        titleLabel.AutoSize = true;
        titleLabel.Font = new("Segoe UI", 18F, FontStyle.Bold);
        titleLabel.Name = "titleLabel";
        titleLabel.TabIndex = 0;
        titleLabel.Text = "Coffee order";
        //
        // nameLabel
        //
        nameLabel.AutoSize = true;
        nameLabel.Margin = new(3, 12, 3, 0);
        nameLabel.Name = "nameLabel";
        nameLabel.TabIndex = 1;
        nameLabel.Text = "Your name";
        //
        // nameTextBox
        //
        nameTextBox.Dock = DockStyle.Fill;
        nameTextBox.Name = "nameTextBox";
        nameTextBox.TabIndex = 2;
        //
        // drinkLabel
        //
        drinkLabel.AutoSize = true;
        drinkLabel.Margin = new(3, 12, 3, 0);
        drinkLabel.Name = "drinkLabel";
        drinkLabel.TabIndex = 3;
        drinkLabel.Text = "Drink";
        //
        // drinkComboBox
        //
        drinkComboBox.Dock = DockStyle.Fill;
        drinkComboBox.DropDownStyle = ComboBoxStyle.DropDownList;
        drinkComboBox.FormattingEnabled = true;
        drinkComboBox.Items.AddRange(new object[] { "Espresso", "Cappuccino", "Latte", "Filter coffee" });
        drinkComboBox.Name = "drinkComboBox";
        drinkComboBox.TabIndex = 4;
        //
        // sizeLabel
        //
        sizeLabel.AutoSize = true;
        sizeLabel.Margin = new(3, 12, 3, 0);
        sizeLabel.Name = "sizeLabel";
        sizeLabel.TabIndex = 5;
        sizeLabel.Text = "Size";
        //
        // sizePanel
        //
        sizePanel.AutoSize = true;
        sizePanel.Controls.Add(smallRadioButton);
        sizePanel.Controls.Add(mediumRadioButton);
        sizePanel.Controls.Add(largeRadioButton);
        sizePanel.Dock = DockStyle.Fill;
        sizePanel.Margin = new(0);
        sizePanel.Name = "sizePanel";
        sizePanel.TabIndex = 6;
        //
        // smallRadioButton
        //
        smallRadioButton.AutoSize = true;
        smallRadioButton.Margin = new(3, 3, 12, 3);
        smallRadioButton.Name = "smallRadioButton";
        smallRadioButton.TabIndex = 0;
        smallRadioButton.Text = "Small";
        smallRadioButton.UseVisualStyleBackColor = true;
        //
        // mediumRadioButton
        //
        mediumRadioButton.AutoSize = true;
        mediumRadioButton.Checked = true;
        mediumRadioButton.Margin = new(3, 3, 12, 3);
        mediumRadioButton.Name = "mediumRadioButton";
        mediumRadioButton.TabIndex = 1;
        mediumRadioButton.TabStop = true;
        mediumRadioButton.Text = "Medium";
        mediumRadioButton.UseVisualStyleBackColor = true;
        //
        // largeRadioButton
        //
        largeRadioButton.AutoSize = true;
        largeRadioButton.Margin = new(3, 3, 12, 3);
        largeRadioButton.Name = "largeRadioButton";
        largeRadioButton.TabIndex = 2;
        largeRadioButton.Text = "Large";
        largeRadioButton.UseVisualStyleBackColor = true;
        //
        // milkCheckBox
        //
        milkCheckBox.AutoSize = true;
        milkCheckBox.Margin = new(3, 12, 3, 3);
        milkCheckBox.Name = "milkCheckBox";
        milkCheckBox.TabIndex = 7;
        milkCheckBox.Text = "Add milk";
        milkCheckBox.UseVisualStyleBackColor = true;
        //
        // orderButton
        //
        orderButton.AutoSize = true;
        orderButton.Dock = DockStyle.Fill;
        orderButton.Margin = new(3, 16, 3, 3);
        orderButton.MinimumSize = new(0, 36);
        orderButton.Name = "orderButton";
        orderButton.TabIndex = 8;
        orderButton.Text = "Place order";
        orderButton.UseVisualStyleBackColor = true;
        orderButton.Click += orderButton_Click;
        //
        // MainForm
        //
        AcceptButton = orderButton;
        AutoScaleDimensions = new(7F, 15F);
        AutoScaleMode = AutoScaleMode.Font;
        ClientSize = new(380, 420);
        Controls.Add(layoutPanel);
        Name = "MainForm";
        StartPosition = FormStartPosition.CenterScreen;
        Text = "Coffee order";
        sizePanel.ResumeLayout(false);
        sizePanel.PerformLayout();
        layoutPanel.ResumeLayout(false);
        layoutPanel.PerformLayout();
        ResumeLayout(false);
        PerformLayout();
    }

    #endregion

    private TableLayoutPanel layoutPanel;
    private Label titleLabel;
    private Label nameLabel;
    private TextBox nameTextBox;
    private Label drinkLabel;
    private ComboBox drinkComboBox;
    private Label sizeLabel;
    private FlowLayoutPanel sizePanel;
    private RadioButton smallRadioButton;
    private RadioButton mediumRadioButton;
    private RadioButton largeRadioButton;
    private CheckBox milkCheckBox;
    private Button orderButton;
}
