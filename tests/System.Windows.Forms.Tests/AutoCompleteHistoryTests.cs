// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Tests;

/// <summary>The URL history and the recently used list behind the shell AutoComplete sources.</summary>
public class AutoCompleteHistoryTests : HeadlessTest
{
    private static (Form Form, TextBox Box) Create(AutoCompleteSource source, AutoCompleteMode mode = AutoCompleteMode.SuggestAppend)
    {
        Form form = new() { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, Location = new Point(50, 50), ClientSize = new Size(400, 200) };
        TextBox box = new() { Location = new Point(10, 10), Width = 300, AutoCompleteMode = mode, AutoCompleteSource = source };
        form.Controls.Add(box);
        form.Show();
        box.Focus();
        DoEvents();
        return (form, box);
    }

    [Fact]
    public void Lists_MostRecentFirst_Bounded_Persisted_Cleared()
    {
        AutoCompleteHistory.AddUrl("https://a.example/");
        AutoCompleteHistory.AddUrl("https://b.example/");
        AutoCompleteHistory.AddUrl("HTTPS://A.EXAMPLE/");
        Assert.Equal(["HTTPS://A.EXAMPLE/", "https://b.example/"], AutoCompleteHistory.Urls);

        AutoCompleteHistory.AddRecentlyUsed("/tmp/one.txt");
        Assert.Equal(["/tmp/one.txt"], AutoCompleteHistory.RecentlyUsed);

        // Saved in the file, read again by a new session.
        string path = AutoCompleteHistory.FilePath;
        Assert.True(File.Exists(path));
        AutoCompleteHistory.NTFilePathOverride = path;
        Assert.Equal(["HTTPS://A.EXAMPLE/", "https://b.example/"], AutoCompleteHistory.Urls);
        Assert.Equal(["/tmp/one.txt"], AutoCompleteHistory.RecentlyUsed);

        int maximum = AutoCompleteHistory.MaximumCount;
        try
        {
            AutoCompleteHistory.MaximumCount = 3;
            for (int i = 0; i < 5; i++)
            {
                AutoCompleteHistory.AddUrl($"https://site{i}.example/");
            }

            Assert.Equal(["https://site4.example/", "https://site3.example/", "https://site2.example/"], AutoCompleteHistory.Urls);
        }
        finally
        {
            AutoCompleteHistory.MaximumCount = maximum;
        }

        // Disabled: nothing new is recorded.
        AutoCompleteHistory.Enabled = false;
        AutoCompleteHistory.AddRecentlyUsed("/tmp/two.txt");
        Assert.Equal(["/tmp/one.txt"], AutoCompleteHistory.RecentlyUsed);
        AutoCompleteHistory.Enabled = true;

        AutoCompleteHistory.ClearUrls();
        Assert.Empty(AutoCompleteHistory.Urls);
        Assert.Single(AutoCompleteHistory.RecentlyUsed);
        AutoCompleteHistory.Clear();
        Assert.Empty(AutoCompleteHistory.RecentlyUsed);
        Assert.False(File.Exists(path));
    }

    [Fact]
    public void AllUrl_SuggestsUrlsWithoutTheirScheme_AndAppendsByPrefix()
    {
        AutoCompleteHistory.AddUrl("https://www.example.com/");
        AutoCompleteHistory.AddUrl("https://docs.example.org/guide");
        AutoCompleteHistory.AddRecentlyUsed("exams.txt");
        (Form form, TextBox box) = Create(AutoCompleteSource.AllUrl);
        using (form)
        {
            WindowOf(form).Type("exa");
            DoEvents();
            NTAutoComplete autoComplete = box.NTAutoComplete!;
            Assert.True(autoComplete.IsOpen);
            Assert.Equal(["exams.txt", "https://www.example.com/"], autoComplete.GetMatches("exa"));

            // Append completes only a string that starts with the typed text.
            Assert.Equal("exams.txt", box.Text);
            Assert.Equal("ms.txt", box.SelectedText);

            Assert.Equal(["https://docs.example.org/guide"], autoComplete.GetMatches("docs"));
            Assert.Equal(["https://docs.example.org/guide"], autoComplete.GetMatches("https://do"));
        }
    }

    [Theory]
    [InlineData(AutoCompleteSource.HistoryList, "www.contoso.com", true, false)]
    [InlineData(AutoCompleteSource.HistoryList, "notes", false, false)]
    [InlineData(AutoCompleteSource.RecentlyUsedList, "https://contoso.com", false, true)]
    [InlineData(AutoCompleteSource.AllUrl, "https://contoso.com", true, false)]
    [InlineData(AutoCompleteSource.AllUrl, "notes", false, true)]
    [InlineData(AutoCompleteSource.CustomSource, "https://contoso.com", false, false)]
    public void Enter_RecordsTheAcceptedText(AutoCompleteSource source, string text, bool url, bool recent)
    {
        (Form form, TextBox box) = Create(source, AutoCompleteMode.Suggest);
        using (form)
        {
            box.Text = text;
            WindowOf(form).KeyPress(Keys.Return);
            DoEvents();
            Assert.Equal(url, AutoCompleteHistory.Urls.Contains(text));
            Assert.Equal(recent, AutoCompleteHistory.RecentlyUsed.Contains(text));
        }
    }

    [Fact]
    public void WebBrowserNavigation_GoesToTheHistory()
    {
        AutoCompleteHistory.NTAddNavigatedUrl(new Uri("https://example.net/page"));
        AutoCompleteHistory.NTAddNavigatedUrl(new Uri("about:blank"));
        Assert.Equal(["https://example.net/page"], AutoCompleteHistory.Urls);
    }
}
