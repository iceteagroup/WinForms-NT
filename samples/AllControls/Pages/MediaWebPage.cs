// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Globalization;
using System.Net;
using System.Text;
using Microsoft.Web.WebView2.WinForms;

namespace AllControls.Pages;

/// <summary>
///  Media, web and images: MediaPlayerView (video) and a MediaPlayer component (audio) with their events, WebBrowser
///  (a generated report, navigation), WebView2 (HTML from a string, scripts, messages), PictureBox in every size mode
///  and the ImageLists of the sample.
/// </summary>
public sealed class MediaWebPage : DemoPage
{
    private readonly TabControl _tabs = new() { Dock = DockStyle.Fill, Name = "MediaTabs", ImageList = Icons.Small };
    private readonly MediaPlayerView _video = new() { Name = "Video", Dock = DockStyle.Fill, Loop = true, AccessibleName = "Color bars video" };
    private readonly MediaPlayer _audio = new() { Loop = true };
    private readonly ListBox _mediaLog = new() { Name = "MediaLog", Dock = DockStyle.Right, Width = 280, IntegralHeight = false };
    private readonly Label _audioState = new() { Name = "AudioState", AutoSize = true, Margin = new Padding(8, 8, 2, 2) };
    private readonly TrackBar _volume = new() { Name = "Volume", Maximum = 100, Value = 60, TickFrequency = 10, Width = 140 };
    private readonly System.Windows.Forms.Timer _position = new() { Interval = 250 };
    private readonly WebBrowser _browser = new() { Name = "Browser", Dock = DockStyle.Fill, ScriptErrorsSuppressed = true };
    private readonly TextBox _address = new() { Name = "Address", Width = 420 };
    private readonly ListBox _webLog = new() { Name = "WebLog", Dock = DockStyle.Bottom, Height = 70, IntegralHeight = false };
    private readonly WebView2 _webView = new() { Name = "WebView2", Dock = DockStyle.Fill };
    private readonly ListBox _webView2Log = new() { Name = "WebView2Log", Dock = DockStyle.Bottom, Height = 70, IntegralHeight = false };
    private readonly FlowLayoutPanel _pictures = new() { Name = "Pictures", Dock = DockStyle.Fill, AutoScroll = true };
    private Bitmap _image;
    private int _reports;
    private int _seed = 1;

    public MediaWebPage(DemoContext context) : base(context)
    {
        _image = Icons.Landscape(320, 200);
        AddTab("MediaPlayerView and MediaPlayer", "video", CreateMedia());
        AddTab("WebBrowser", "globe", CreateBrowser());
        AddTab("WebView2", "globe", CreateWebView2());
        AddTab("PictureBox and ImageList", "image", CreatePictures());
        Controls.Add(_tabs);
    }

    public override string Counts => $"Video: {_video.Player.State} — audio: {_audio.State} — browser: {_browser.Url?.ToString() ?? "(document)"}, {_reports} report(s) — pictures: {_pictures.Controls.Count}";

    private void AddTab(string text, string image, Control content)
    {
        TabPage page = new(text) { ImageKey = image, Padding = new Padding(4) };
        page.Controls.Add(content);
        _tabs.TabPages.Add(page);
    }

    private static string Clip(string name) => Path.Combine(AppContext.BaseDirectory, "Media", name);

    // Media ------------------------------------------------------------------------------------------------------------

    private Control CreateMedia()
    {
        Panel panel = new() { Dock = DockStyle.Fill };
        ComboBox clip = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 150, Name = "Clip" };
        clip.Items.AddRange(["bars.webm", "bars.mp4", "bars-subtitles.mkv"]);
        clip.SelectedItem = OperatingSystem.IsLinux() || OperatingSystem.IsFreeBSD() || OperatingSystem.IsBrowser() ? "bars.webm" : "bars.mp4";
        clip.SelectedIndexChanged += (s, e) => _video.Source = Clip((string)clip.SelectedItem!);
        ComboBox stretch = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 110 };
        stretch.Items.AddRange([.. Enum.GetNames<MediaStretch>()]);
        stretch.SelectedItem = _video.Stretch.ToString();
        stretch.SelectedIndexChanged += (s, e) => _video.Stretch = Enum.Parse<MediaStretch>((string)stretch.SelectedItem!);
        Watch(_video.Player, "video");
        Watch(_audio, "audio");
        _volume.ValueChanged += (s, e) => _audio.Volume = _volume.Value / 100.0;
        _position.Tick += (s, e) => UpdateAudioState();
        _video.Source = Clip((string)clip.SelectedItem!);
        _audio.Source = Clip("tone.wav");
        _audio.Volume = _volume.Value / 100.0;

        FlowLayoutPanel audio = new() { Dock = DockStyle.Bottom, AutoSize = true, Name = "AudioBar" };
        audio.Controls.AddRange(
        [
            Caption("MediaPlayer component (tone.wav):"),
            Command("Play", (s, e) => _audio.Play(), "PlayAudio"),
            Command("Pause", (s, e) => _audio.Pause(), "PauseAudio"),
            Command("Stop", (s, e) => _audio.Stop(), "StopAudio"),
            Caption("Volume:"), _volume, _audioState,
        ]);
        panel.Controls.Add(_video);
        panel.Controls.Add(_mediaLog);
        panel.Controls.Add(audio);
        panel.Controls.Add(CommandBar(Caption("Clip:"), clip, Caption("Stretch:"), stretch,
            Command("Play video", (s, e) => _video.Play(), "PlayVideo"), Command("Pause video", (s, e) => _video.Pause()),
            Caption("Space plays, arrows seek, M mutes, F full screen.")));
        if (Context.Live)
        {
            _position.Start();
        }

        UpdateAudioState();
        return panel;
    }

    private void Watch(MediaPlayer player, string name)
    {
        player.MediaOpened += (s, e) => MediaLog($"{name}: opened, {player.Duration.TotalSeconds:0.0} s{(player.HasVideo ? $", {player.NaturalVideoWidth}×{player.NaturalVideoHeight}" : string.Empty)}");
        player.MediaFailed += (s, e) => MediaLog($"{name}: failed: {e.ErrorException.Message}");
        player.MediaEnded += (s, e) => MediaLog($"{name}: ended");
        player.StateChanged += (s, e) =>
        {
            MediaLog($"{name}: {player.State}");
            NotifyCounts();
        };
    }

    private void MediaLog(string text)
    {
        if (Context.Live)
        {
            _mediaLog.Items.Add(text);
        }
        else
        {
            // Pictures and tests: the two players open in any order; the events of each stay together (stable).
            string player = text[..text.IndexOf(':', StringComparison.Ordinal)];
            int index = _mediaLog.Items.Count;
            while (index > 0 && string.CompareOrdinal(((string)_mediaLog.Items[index - 1]!).Split(':')[0], player) > 0)
            {
                index--;
            }

            _mediaLog.Items.Insert(index, text);
        }

        _mediaLog.TopIndex = Math.Max(0, _mediaLog.Items.Count - 1);
    }

    private void UpdateAudioState()
        => _audioState.Text = $"{_audio.State} {_audio.Position:mm\\:ss}/{_audio.Duration:mm\\:ss} ({_audio.BackendName ?? "no backend"})";

    // WebBrowser -------------------------------------------------------------------------------------------------------

    private Control CreateBrowser()
    {
        Panel panel = new() { Dock = DockStyle.Fill };
        _browser.DocumentCompleted += (s, e) => { WebLog(_webLog, $"Completed: {e.Url}"); NotifyCounts(); };
        _browser.Navigating += (s, e) => WebLog(_webLog, $"Navigating: {e.Url}");
        _browser.Navigated += (s, e) => _address.Text = e.Url?.ToString() ?? string.Empty;
        _address.KeyDown += (s, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                Go();
                e.SuppressKeyPress = true;
            }
        };
        panel.Controls.Add(_browser);
        panel.Controls.Add(_webLog);
        panel.Controls.Add(CommandBar(
            Command("◀", (s, e) => _browser.GoBack()), Command("▶", (s, e) => _browser.GoForward()),
            _address, Command("Go", (s, e) => Go(), "Go"), Command("Reload", (s, e) => _browser.Refresh()),
            Command("New report", (s, e) => ShowReport(), "NewReport")));
        ShowReport();
        return panel;
    }

    private void Go()
    {
        if (Uri.TryCreate(_address.Text, UriKind.Absolute, out Uri? uri))
        {
            _browser.Navigate(uri);
        }
    }

    /// <summary>Shows a generated HTML report (DocumentText): a table of sales by city.</summary>
    public void ShowReport()
    {
        _reports++;
        _browser.DocumentText = ReportHtml(_reports, "WebBrowser");
        NotifyCounts();
    }

    private string ReportHtml(int number, string host)
    {
        Random random = new(number);
        StringBuilder html = new();
        html.Append("<!DOCTYPE html><html><head><meta charset='utf-8'><style>")
            .Append("body{font-family:sans-serif;margin:16px;color:#1f2937} h1{font-size:20px;margin:0 0 4px} p{color:#6b7280;margin:0 0 12px}")
            .Append("table{border-collapse:collapse;width:100%} th,td{padding:4px 8px;border-bottom:1px solid #e5e7eb;text-align:left} td.n{text-align:right}")
            .Append(".bar{background:#4f46e5;height:10px;border-radius:5px}</style></head><body>")
            .Append(CultureInfo.InvariantCulture, $"<h1>Sales report #{number}</h1><p>Generated by the AllControls sample in a {host} control — {Context.Now:D}</p>")
            .Append("<table><tr><th>City</th><th>Country</th><th>Orders</th><th>Revenue</th><th></th></tr>");
        foreach (City city in DemoData.Cities.OrderBy(_ => random.Next()).Take(18))
        {
            int orders = random.Next(20, 900);
            html.Append(CultureInfo.InvariantCulture, $"<tr><td>{WebUtility.HtmlEncode(city.Name)}</td><td>{WebUtility.HtmlEncode(city.Country)}</td><td class='n'>{orders:N0}</td><td class='n'>${orders * 137.5:N0}</td><td style='width:30%'><div class='bar' style='width:{orders * 100 / 900}%'></div></td></tr>");
        }

        return html.Append("</table></body></html>").ToString();
    }

    private static void WebLog(ListBox log, string text)
    {
        log.Items.Add(text);
        log.TopIndex = Math.Max(0, log.Items.Count - 1);
    }

    // WebView2 ---------------------------------------------------------------------------------------------------------

    private Control CreateWebView2()
    {
        Panel panel = new() { Dock = DockStyle.Fill };
        _webView.CoreWebView2InitializationCompleted += (s, e) =>
        {
            WebLog(_webView2Log, e.IsSuccess ? "CoreWebView2 ready" : "Initialization failed: " + e.InitializationException?.Message);
            if (e.IsSuccess)
            {
                _webView.CoreWebView2!.NavigateToString(ReportHtml(100, "WebView2"));
            }
        };
        _webView.NavigationCompleted += (s, e) => WebLog(_webView2Log, $"NavigationCompleted: success {e.IsSuccess}");
        _webView.WebMessageReceived += (s, e) => WebLog(_webView2Log, "Message: " + e.TryGetWebMessageAsString());
        panel.Controls.Add(_webView);
        panel.Controls.Add(_webView2Log);
        panel.Controls.Add(CommandBar(
            Command("Initialize", (s, e) => _ = _webView.EnsureCoreWebView2Async(), "InitWebView2"),
            Command("Run a script", (s, e) => RunScript(), "RunScript"),
            Command("New report", (s, e) => _webView.CoreWebView2?.NavigateToString(ReportHtml(100 + ++_reports, "WebView2")))));
        VisibleChanged += (s, e) =>
        {
            if (Visible && _tabs.SelectedIndex == 2)
            {
                _ = _webView.EnsureCoreWebView2Async();
            }
        };
        _tabs.SelectedIndexChanged += (s, e) =>
        {
            if (_tabs.SelectedIndex == 2)
            {
                _ = _webView.EnsureCoreWebView2Async();
            }
        };
        return panel;
    }

    private async void RunScript()
    {
        if (_webView.CoreWebView2 is null)
        {
            await _webView.EnsureCoreWebView2Async();
        }

        try
        {
            string result = await _webView.ExecuteScriptAsync("document.title + ' / ' + document.querySelectorAll('tr').length + ' rows'");
            WebLog(_webView2Log, "Script result: " + result);
        }
        catch (Exception exception) when (exception is InvalidOperationException or NotSupportedException)
        {
            WebLog(_webView2Log, "Script failed: " + exception.Message);
        }
    }

    // Pictures ---------------------------------------------------------------------------------------------------------

    private Control CreatePictures()
    {
        Panel panel = new() { Dock = DockStyle.Fill };
        BuildPictures();
        ListView icons = new() { Name = "IconList", Dock = DockStyle.Bottom, Height = 110, View = View.LargeIcon, LargeImageList = Icons.Large, SmallImageList = Icons.Small };
        foreach ((string key, _, _) in Icons.All)
        {
            icons.Items.Add(key, key);
        }

        panel.Controls.Add(_pictures);
        panel.Controls.Add(icons);
        panel.Controls.Add(CommandBar(Command("New picture", (s, e) => NewPicture(), "NewPicture"), Command("Clear pictures", (s, e) => { foreach (PictureBox p in _pictures.Controls.OfType<PictureBox>()) p.Image = null; }),
            Caption("ImageList (32 × 32) below: the icons of the sample, drawn in code.")));
        return panel;
    }

    private void BuildPictures()
    {
        foreach (PictureBoxSizeMode mode in Enum.GetValues<PictureBoxSizeMode>())
        {
            GroupBox box = new() { Text = mode.ToString(), Size = new Size(250, 210), Margin = new Padding(6) };
            PictureBox picture = new()
            {
                Name = "Picture" + mode,
                SizeMode = mode,
                Image = _image,
                BorderStyle = BorderStyle.FixedSingle,
                BackColor = Color.FromArgb(235, 238, 244),
                Location = new Point(8, 22),
                Size = mode == PictureBoxSizeMode.AutoSize ? Size.Empty : new Size(232, 178),
            };
            if (mode == PictureBoxSizeMode.AutoSize)
            {
                // AutoSize: the picture box takes the image size (clipped by the group box here).
                box.Size = new Size(250, 210);
            }

            picture.Click += (s, e) => Context.Log($"{mode}: picture box {picture.Size}, image {picture.Image?.Size}");
            box.Controls.Add(picture);
            _pictures.Controls.Add(box);
        }
    }

    /// <summary>Generates another picture (a different size) and shows it in every size mode.</summary>
    public void NewPicture()
    {
        _seed++;
        Bitmap old = _image;
        _image = Icons.Landscape(160 + _seed * 40 % 400, 100 + _seed * 30 % 260);
        foreach (PictureBox picture in _pictures.Controls.OfType<GroupBox>().SelectMany(g => g.Controls.OfType<PictureBox>()))
        {
            picture.Image = _image;
        }

        old.Dispose();
        NotifyCounts();
    }

    public override void RunSmoke(Smoke smoke)
    {
        smoke.Step("media: open, play, pause, stop", () =>
        {
            _video.Play();
            Application.DoEvents();
            _audio.Play();
            Application.DoEvents();
            _audio.Pause();
            _audio.Stop();
            _video.Pause();
            _volume.Value = 30;
            Smoke.Equal(0.3, Math.Round(_audio.Volume, 2), "volume");
            UpdateAudioState();
            Smoke.Check(_audioState.Text.Length > 0, "audio state");
        });
        smoke.Step("web browser: reports and navigation", () =>
        {
            _tabs.SelectedIndex = 1;
            Application.DoEvents();
            int reports = _reports;
            bool completed = false;
            void Completed(object? sender, WebBrowserDocumentCompletedEventArgs e) => completed = true;
            _browser.DocumentCompleted += Completed;
            ShowReport();

            // The engines load the document asynchronously (WebKitGTK, WebView2, WKWebView); the headless one at once.
            DateTime until = DateTime.UtcNow.AddSeconds(15);
            while (!completed && DateTime.UtcNow < until)
            {
                Application.DoEvents();
                Thread.Sleep(10);
            }

            _browser.DocumentCompleted -= Completed;
            Smoke.Equal(reports + 1, _reports, "a new report");
            Smoke.Check(completed, "the document completed");
            Smoke.Check(_browser.DocumentText.Contains("Sales report", StringComparison.Ordinal), "the document text");
            _browser.Navigate("about:blank");
            Application.DoEvents();
        });
        smoke.Step("web view 2: initialize", () =>
        {
            _tabs.SelectedIndex = 2;
            Task init = _webView.EnsureCoreWebView2Async();
            for (int i = 0; i < 200 && !init.IsCompleted; i++)
            {
                Application.DoEvents();
            }

            Smoke.Check(init.IsCompleted, "initialized");
        });
        smoke.Step("pictures in every size mode", () =>
        {
            _tabs.SelectedIndex = 3;
            Application.DoEvents();
            Smoke.Equal(Enum.GetValues<PictureBoxSizeMode>().Length, _pictures.Controls.Count, "one box per mode");
            NewPicture();
            PictureBox auto = (PictureBox)_pictures.Controls.Find("PictureAutoSize", true)[0];
            Smoke.Equal(_image.Size, auto.ClientSize, "AutoSize takes the image size (plus the border)");
            _tabs.SelectedIndex = 0;
        });
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _position.Dispose();
            _audio.Dispose();
            _image.Dispose();
        }

        base.Dispose(disposing);
    }
}
