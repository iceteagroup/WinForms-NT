namespace FirstApp;

public partial class SummaryForm : Form
{
    public SummaryForm()
    {
        InitializeComponent();
    }

    public SummaryForm(string summary) : this()
    {
        summaryLabel.Text = summary;
    }
}
