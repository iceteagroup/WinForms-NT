using System.ComponentModel;
using System.Configuration;
using System.Diagnostics;
using System.Globalization;
using CustomerDesk.Properties;

namespace CustomerDesk;

public partial class MainForm : Form
{
    private BindingList<Customer> _customers = new();
    private string? _tierFilter;

    public MainForm()
    {
        InitializeComponent();
        tierCombo.DataSource = Enum.GetValues(typeof(CustomerTier));
        tierColumn.DataSource = Enum.GetValues(typeof(CustomerTier));
        tierColumn.ValueType = typeof(CustomerTier);
    }

    private void MainForm_Load(object? sender, EventArgs e)
    {
        // Application settings: user.config through System.Configuration, with the System.Drawing type converters.
        Settings settings = Settings.Default;
        settings.RunCount++;
        ClientSize = settings.WindowSize.Width > 904 ? settings.WindowSize : ClientSize;
        ApplyAccent(settings.AccentColor);
        customerGrid.Font = settings.GridFont;

        // Resources: a bitmap, an icon and a text file embedded through Properties/Resources.resx.
        logoBox.Image = Resources.Logo;
        notesBox.Text = Resources.Notes + Environment.NewLine
            + $"Company (applicationSettings): {settings.CompanyName}" + Environment.NewLine
            + $"Run count (userSettings): {settings.RunCount}" + Environment.NewLine
            + $"Icon resource: {Resources.AppIcon.Width}x{Resources.AppIcon.Height}" + Environment.NewLine
            + $"Image list: {imageList.Images.Count} images of {imageList.ImageSize.Width}x{imageList.ImageSize.Height}, keys {string.Join(" ", imageList.Images.Keys.Cast<string>())}" + Environment.NewLine
            + $"Executable: {Path.GetFileName(Application.ExecutablePath)}; product {Application.ProductName} {Application.ProductVersion}";
        statusLabel.Text = Resources.Welcome;

        string dataFile = ConfigurationManager.AppSettings["DataFile"] ?? "customers.csv";
        LoadCustomers(Path.Combine(Application.StartupPath, dataFile));
        tierTree.ExpandAll();
        clockTimer.Start();
    }

    private void LoadCustomers(string path)
    {
        _customers = Customer.Load(path);
        _customers.ListChanged += (_, _) => UpdateCount();
        ApplyFilter();
        statusLabel.Text = $"Loaded {Path.GetFileName(path)}";
    }

    private void ApplyFilter()
    {
        string text = filterBox.Text.Trim();
        IEnumerable<Customer> query = _customers;
        if (_tierFilter is not null)
        {
            query = query.Where(c => c.Tier.ToString() == _tierFilter);
        }

        if (text.Length > 0)
        {
            query = query.Where(c => c.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase)
                || c.City.Contains(text, StringComparison.CurrentCultureIgnoreCase));
        }

        // The whole list is bound as it is (so that edits and new rows go to it) unless a filter applies.
        customerBindingSource.DataSource = _tierFilter is null && text.Length == 0 ? _customers : new BindingList<Customer>(query.ToList());
        UpdateCount();
    }

    private void UpdateCount()
    {
        countLabel.Text = string.Format(CultureInfo.CurrentCulture, Resources.CustomerCount, customerBindingSource.Count);
        progressBar.Value = Math.Min(100, customerBindingSource.Count * 100 / Math.Max(1, _customers.Count));
    }

    private void ApplyAccent(Color color)
    {
        toolStrip.BackColor = ControlPaint.LightLight(color);
        customerGrid.ColumnHeadersDefaultCellStyle.BackColor = color;
        customerGrid.ColumnHeadersDefaultCellStyle.ForeColor = color.GetBrightness() < 0.6f ? Color.White : Color.Black;
        customerGrid.EnableHeadersVisualStyles = false;
    }

    private void AddCustomer_Click(object? sender, EventArgs e)
    {
        filterBox.Text = "";
        _tierFilter = null;
        ApplyFilter();
        var customer = new Customer { Id = _customers.Count == 0 ? 1 : _customers.Max(c => c.Id) + 1, Name = "New customer", City = "", Country = "", Tier = CustomerTier.Bronze };
        _customers.Add(customer);
        customerBindingSource.Position = customerBindingSource.Count - 1;
        tabControl.SelectedTab = detailsPage;
        nameBox.Focus();
        nameBox.SelectAll();
        statusLabel.Text = $"Added customer {customer.Id}";
    }

    private void DeleteCustomer_Click(object? sender, EventArgs e)
    {
        if (customerBindingSource.Current is Customer customer
            && MessageBox.Show(this, $"Delete {customer.Name}?", "CustomerDesk", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
        {
            _customers.Remove(customer);
            ApplyFilter();
        }
    }

    private void Open_Click(object? sender, EventArgs e)
    {
        openFileDialog.InitialDirectory = Application.StartupPath;
        if (openFileDialog.ShowDialog(this) == DialogResult.OK)
        {
            LoadCustomers(openFileDialog.FileName);
        }
    }

    private void Save_Click(object? sender, EventArgs e)
    {
        if (saveFileDialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        using var writer = new StreamWriter(saveFileDialog.FileName);
        writer.WriteLine("Id,Name,City,Country,Since,Credit,Active,Tier");
        foreach (Customer c in _customers)
        {
            writer.WriteLine(string.Join(",", c.Id, c.Name, c.City, c.Country, c.Since.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                c.Credit.ToString(CultureInfo.InvariantCulture), c.Active, c.Tier));
        }

        statusLabel.Text = $"Saved {Path.GetFileName(saveFileDialog.FileName)}";
    }

    private void Exit_Click(object? sender, EventArgs e) => Close();

    private void Color_Click(object? sender, EventArgs e)
    {
        colorDialog.Color = Settings.Default.AccentColor;
        if (colorDialog.ShowDialog(this) == DialogResult.OK)
        {
            Settings.Default.AccentColor = colorDialog.Color;
            ApplyAccent(colorDialog.Color);
        }
    }

    private void Font_Click(object? sender, EventArgs e)
    {
        fontDialog.Font = customerGrid.Font;
        if (fontDialog.ShowDialog(this) == DialogResult.OK)
        {
            Settings.Default.GridFont = fontDialog.Font;
            customerGrid.Font = fontDialog.Font;
        }
    }

    private void Preferences_Click(object? sender, EventArgs e)
    {
        using var dialog = new PreferencesForm();
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            ApplyAccent(Settings.Default.AccentColor);
            customerGrid.Font = Settings.Default.GridFont;
        }
    }

    private void About_Click(object? sender, EventArgs e)
    {
        using var dialog = new AboutForm();
        dialog.ShowDialog(this);
    }

    private void Filter_TextChanged(object? sender, EventArgs e) => ApplyFilter();

    private void TierTree_AfterSelect(object? sender, TreeViewEventArgs e)
    {
        _tierFilter = e.Node is null || e.Node.Name == "All" ? null : e.Node.Name;
        ApplyFilter();
    }

    private void CustomerBindingSource_CurrentChanged(object? sender, EventArgs e)
    {
        if (customerBindingSource.Current is Customer customer)
        {
            Text = $"CustomerDesk - {customer.Name}";
            Settings.Default.LastCustomer = customer.Name;
        }
    }

    private void CustomerGrid_DataError(object? sender, DataGridViewDataErrorEventArgs e)
    {
        statusLabel.Text = $"Invalid value in column {customerGrid.Columns[e.ColumnIndex].HeaderText}";
        e.ThrowException = false;
    }

    private void WebsiteLink_LinkClicked(object? sender, LinkLabelLinkClickedEventArgs e)
    {
        websiteLink.LinkVisited = true;
        statusLabel.Text = "Would open https://example.com/customers/" + (customerBindingSource.Current as Customer)?.Id;
    }

    private void ClockTimer_Tick(object? sender, EventArgs e)
    {
        toolTip.SetToolTip(statusStrip, DateTime.Now.ToLongTimeString());
    }

    private void MainForm_FormClosing(object? sender, FormClosingEventArgs e)
    {
        Settings.Default.WindowSize = ClientSize;
        try
        {
            Settings.Default.Save();
        }
        catch (ConfigurationErrorsException ex)
        {
            Debug.WriteLine(ex);
        }
    }
}
