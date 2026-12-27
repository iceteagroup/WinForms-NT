namespace FirstApp;

public partial class MainForm : Form
{
    public MainForm()
    {
        InitializeComponent();
        drinkComboBox.SelectedIndex = 0;
    }

    private async void orderButton_Click(object sender, EventArgs e)
    {
        string name = nameTextBox.Text.Trim();
        if (name.Length == 0)
        {
            await MessageBox.ShowAsync(this, "Please enter your name.", "Coffee order");
            nameTextBox.Focus();
            return;
        }

        string size = smallRadioButton.Checked ? "small" : largeRadioButton.Checked ? "large" : "medium";
        string milk = milkCheckBox.Checked ? "with milk" : "without milk";

        // ShowDialogAsync works on every target. ShowDialog does not work in the browsers of the iPhone.
        using SummaryForm summary = new($"{name}, your {size} {drinkComboBox.Text} {milk} is on its way.");
        await summary.ShowDialogAsync(this);
    }
}
