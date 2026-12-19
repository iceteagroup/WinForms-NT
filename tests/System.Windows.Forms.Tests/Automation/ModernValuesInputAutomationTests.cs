// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json.Nodes;
using System.Windows.Forms.Automation;
using System.Windows.Forms.Mcp;
using System.Windows.Forms.Tests.Modern;
using WinFormsNT.Mcp;

namespace System.Windows.Forms.Tests.Automation;

/// <summary>
///  The automation (IAutomationData, IAutomationActions; docs/MCP.md) of the modern value and input controls: KpiPanel,
///  MeterBar, RadialGauge, CommandPalette, QueryBuilder, DropZone, MediaPlayerView, and the visual cells of
///  a DataGridView (Modern/DataGridViewColumns). On the headless platform; the clicks are real input.
/// </summary>
public class ModernValuesInputAutomationTests : HeadlessTest
{
    public ModernValuesInputAutomationTests()
    {
        NTSyntheticInput.Reset();
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
    }

    private static Form Host(Size clientSize, params Control[] controls)
    {
        Form form = new() { Name = "ModernForm", ClientSize = clientSize, FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, Location = new Point(30, 30) };
        form.Controls.AddRange(controls);
        form.Show();
        DoEvents();
        return form;
    }

    private static object? Invoke(object target, string action, params (string Name, object? Value)[] arguments)
    {
        object? result = ((IAutomationActions)target).Invoke(action, arguments.ToDictionary(a => a.Name, a => a.Value));
        DoEvents();
        return result;
    }

    private static string[] Actions(object target) => [.. ((IAutomationActions)target).GetActions().Select(a => a.Name)];

    private static AutomationDataPage Data(object target, bool values = false, params string[] columns)
        => ((IAutomationData)target).GetData(0, 100, new AutomationDataOptions(columns.Length == 0 ? null : columns, values));

    private static object? Cell(AutomationDataPage page, int row, string column) => page.Rows[row][page.Columns.ToList().IndexOf(column)];

    private static object? Value(AutomationDataPage page, int row, string column) => page.Values![row][page.Columns.ToList().IndexOf(column)];

    private static JsonObject Args(string json) => (JsonObject)JsonNode.Parse(json)!;

    /// <summary>Runs an MCP tool through the asynchronous entry point, pumping the UI thread (the test's) until it answers.</summary>
    private static JsonObject Call(string tool, JsonObject args)
    {
        Task<JsonObject> call = McpTools.CallAsync(tool, args);
        var watch = Stopwatch.StartNew();
        while (!call.IsCompleted && watch.Elapsed < TimeSpan.FromSeconds(20))
        {
            NTDispatcher.RunOnce(TimeSpan.FromMilliseconds(10));
        }

        Assert.True(call.IsCompleted, $"{tool} did not answer");
        return call.GetAwaiter().GetResult();
    }

    // ---------------------------------------------------------------------------------------------------------
    // KpiPanel
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void KpiPanel_DataAndRealClicks()
    {
        KpiPanel kpi = new()
        {
            Name = "revenueKpi",
            Title = "REVENUE",
            Value = "$12,400",
            Caption = "vs. last month",
            Trend = 4.2m,
            Tone = KpiTone.Success,
            Visual = KpiVisual.Sparkline,
            SparklineValues = [3, 5, 4, 8],
            ProgressValue = 40,
            Clickable = true,
            Icon = "icon-chart",
            Bounds = new Rectangle(10, 10, 270, 160),
        };
        using Form form = Host(new Size(400, 300), kpi);
        int clicks = 0, iconClicks = 0;
        kpi.Click += (s, e) => clicks++;
        kpi.IconClick += (s, e) => iconClicks++;

        AutomationDataPage page = Data(kpi, values: true);
        Assert.Equal(["Title", "Value", "Caption", "Trend", "Tone", "Progress", "Maximum"], page.Columns);
        Assert.Equal(1, page.Count);
        Assert.Equal("REVENUE", Cell(page, 0, "Title"));
        Assert.Equal("$12,400", Cell(page, 0, "Value"));
        Assert.Equal("▲ 4.2", Cell(page, 0, "Trend"));
        Assert.Equal(4.2m, Value(page, 0, "Trend"));
        Assert.Equal("Success", Cell(page, 0, "Tone"));
        Assert.Equal(40d, Cell(page, 0, "Progress"));
        Assert.Equal(new double[] { 3, 5, 4, 8 }, page.Details!["samples"]);
        Assert.Equal("kpi", page.Details["kind"]);
        Assert.Equal(["Value", "Trend"], Data(kpi, false, "Value", "trend").Columns);

        // Through the agent: the card is a data source of its own.
        JsonObject data = McpTools.Run("data", Args("""{"target": "revenueKpi"}"""));
        Assert.Equal("REVENUE", data["rows"]![0]![0]!.GetValue<string>());

        Assert.Equal(["click", "click_icon"], Actions(kpi));
        Call("invoke", Args("""{"target": "revenueKpi", "action": "click"}"""));
        Assert.Equal((1, 0), (clicks, iconClicks));
        Invoke(kpi, "click_icon");
        Assert.Equal((1, 1), (clicks, iconClicks));

        // A card that is not clickable has no click.
        kpi.Clickable = false;
        Assert.Equal(["click_icon"], Actions(kpi));
        Assert.Contains("not clickable", Assert.Throws<NTAutomationException>(() => Invoke(kpi, "click")).Message);
        Assert.Equal(1, clicks);
    }

    // ---------------------------------------------------------------------------------------------------------
    // MeterBar, RadialGauge
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void MeterBarAndRadialGauge_DataOnly()
    {
        MeterBar meter = new() { Label = "Storage", Value = 72, Maximum = 100, Bounds = new Rectangle(10, 10, 300, 42) };
        meter.Thresholds.Add(new MeterThreshold(0, MeterTone.Success));
        meter.Thresholds.Add(new MeterThreshold(70, MeterTone.Warning));
        meter.Segments.Add(new MeterSegment("Photos", 40, MeterTone.Primary));
        RadialGauge gauge = new() { Label = "CPU", Minimum = 0, Maximum = 200, Value = 50, Bounds = new Rectangle(10, 60, 140, 140) };
        gauge.Thresholds.Add(new MeterThreshold(150, MeterTone.Danger));
        using Form form = Host(new Size(400, 260), meter, gauge);

        AutomationDataPage page = Data(meter);
        Assert.Equal(["Label", "Value", "Minimum", "Maximum", "Text", "Tone"], page.Columns);
        Assert.Equal(["Storage", 72d, 0d, 100d, "72 / 100", "Warning"], page.Rows[0]);
        var thresholds = (Dictionary<string, object?>[])page.Details!["thresholds"]!;
        Assert.Equal([0d, 70d], thresholds.Select(t => t["from"]));
        Assert.Equal("Warning", thresholds[1]["tone"]);
        Assert.Equal("Photos", ((Dictionary<string, object?>[])page.Details["segments"]!)[0]["label"]);

        page = Data(gauge);
        Assert.Equal("CPU", Cell(page, 0, "Label"));
        Assert.Equal(50d, Cell(page, 0, "Value"));
        Assert.Equal(200d, Cell(page, 0, "Maximum"));
        Assert.Equal(gauge.ValueText, Cell(page, 0, "Text"));
        Assert.Equal("Primary", Cell(page, 0, "Tone"));
        gauge.Value = 160;
        Assert.Equal("Danger", Cell(Data(gauge), 0, "Tone"));
        gauge.ShowValue = false;
        Assert.Null(Cell(Data(gauge), 0, "Text"));

        // The user cannot change them: no actions of their own.
        Assert.False(meter is IAutomationActions);
        Assert.False(gauge is IAutomationActions);
    }

    // ---------------------------------------------------------------------------------------------------------
    // CommandPalette
    // ---------------------------------------------------------------------------------------------------------

    private static CommandPalette CreatePalette()
    {
        CommandPalette palette = new();
        palette.Commands.Add(new PaletteCommand { Text = "New project", Category = "Projects", Shortcut = "Ctrl+N" });
        palette.Commands.Add(new PaletteCommand { Text = "Open recent", Category = "Projects" });
        palette.Commands.Add(new PaletteCommand { Text = "Invite member", Category = "Team", Keywords = "people user" });
        palette.Commands.Add(new PaletteCommand { Text = "Archive project", Category = "Projects", Enabled = false });
        palette.Commands.Add(new PaletteCommand { Text = "Toggle dark mode", Category = "Settings", Shortcut = "Ctrl+Shift+L" });
        return palette;
    }

    [Fact]
    public void CommandPalette_OpenSearchRunAndClose()
    {
        TextBox editor = new() { Bounds = new Rectangle(10, 10, 200, 23) };
        using Form form = Host(new Size(760, 520), editor);
        using CommandPalette palette = CreatePalette();
        List<string> events = [];
        palette.Opened += (s, e) => events.Add("opened");
        palette.Closed += (s, e) => events.Add("closed");
        palette.QueryChanged += (s, e) => events.Add("query:" + e.Query);
        palette.CommandExecuted += (s, e) => events.Add("executed:" + e.Command.Text + ":" + e.Query);
        editor.Focus();

        AutomationDataPage page = Data(palette);
        Assert.Equal(["Text", "Group", "Shortcut", "Enabled", "Description", "Listed"], page.Columns);
        Assert.Equal(5, page.Count);
        Assert.Equal(["New project", "Projects", "Ctrl+N", true, "", false], page.Rows[0]);
        Assert.Equal(false, page.Details!["open"]);
        Assert.Equal("Control+K", page.Details["shortcut"]);

        Assert.Equal(["open", "close", "search", "run_command"], Actions(palette));
        Invoke(palette, "open");
        Assert.True(palette.IsOpen);
        Assert.Equal("opened", events[0]);

        // The query is typed into the search box, as keys.
        Invoke(palette, "search", ("query", "people"));
        Assert.Equal("people", palette.SearchBox!.Text);
        Assert.Contains("query:people", events);
        page = Data(palette);
        Assert.Equal("people", page.Details!["query"]);
        Assert.Equal(["Invite member"], page.Rows.Where(r => (bool)r[5]!).Select(r => r[0]));
        Assert.Equal("Invite member", ((Dictionary<string, object?>[])page.Details["results"]!).Single()["text"]);

        // A command the query does not list: the query is cleared first, then the command runs as chosen.
        var result = (Dictionary<string, object?>)Invoke(palette, "run_command", ("command", "toggle dark mode"))!;
        Assert.Equal("Toggle dark mode", result["executed"]);
        Assert.False(palette.IsOpen);
        Assert.Equal("executed:Toggle dark mode:", events[^1]);
        Assert.Equal("closed", events[^2]);
        Assert.Equal(["Toggle dark mode"], (string[])Data(palette).Details!["recent"]!);

        // Errors: a disabled command, an unknown one.
        Assert.Contains("disabled", Assert.Throws<NTAutomationException>(() => Invoke(palette, "run_command", ("command", "Archive project"))).Message);
        Assert.Contains("no command 'Print'", Assert.Throws<NTAutomationException>(() => Invoke(palette, "run_command", ("command", "Print"))).Message);
        Invoke(palette, "run_command", ("command", 2));
        Assert.Equal("executed:Invite member:", events[^1]);

        Invoke(palette, "open", ("query", "new"));
        Assert.True(palette.IsOpen);
        Invoke(palette, "close");
        Assert.False(palette.IsOpen);
        Assert.Equal("closed", events[^1]);
    }

    // ---------------------------------------------------------------------------------------------------------
    // QueryBuilder
    // ---------------------------------------------------------------------------------------------------------

    private static QueryBuilder CreateQueryBuilder()
    {
        QueryBuilder builder = new() { Name = "filter", Bounds = new Rectangle(10, 10, 700, 400) };
        builder.Fields.Add(new FilterField("Name", "Name"));
        builder.Fields.Add(new FilterField("Amount", "Amount", FilterFieldType.Number));
        builder.Fields.Add(new FilterField("Status", "Status", FilterFieldType.Choice, ["Open", "Won", "Lost"]));
        builder.Fields.Add(new FilterField("Closed", "Closed", FilterFieldType.Date));
        QueryGroup root = new() { Logic = QueryLogic.And };
        root.Rules.Add(new QueryRule("Status", QueryOperator.Equal, "Open"));
        root.Rules.Add(new QueryRule("Amount", QueryOperator.GreaterThan, "1000"));
        QueryGroup nested = new() { Logic = QueryLogic.Or };
        nested.Rules.Add(new QueryRule("Name", QueryOperator.Contains, "Corp"));
        nested.Rules.Add(new QueryRule("Closed", QueryOperator.IsNull));
        root.Groups.Add(nested);
        builder.Root = root;
        return builder;
    }

    [Fact]
    public void QueryBuilder_ConditionsAndEdits()
    {
        QueryBuilder builder = CreateQueryBuilder();
        using Form form = Host(new Size(720, 420), builder);
        List<string> events = [];
        builder.RuleAdded += (s, e) => events.Add("added:" + e.Rule.Field);
        builder.RuleRemoved += (s, e) => events.Add("removed:" + e.Rule.Field);
        builder.QueryChanged += (s, e) => events.Add("changed");

        AutomationDataPage page = Data(builder, values: true);
        Assert.Equal(["Group", "Index", "Join", "Field", "Operator", "Value"], page.Columns);
        Assert.Equal(4, page.Count);
        Assert.Equal(["root", 1, "And", "Amount", ">", "1000"], page.Rows[1]);
        Assert.Equal(["root", 1, "And", "Amount", "GreaterThan", "1000"], page.Values![1]);
        Assert.Equal(["0", 0, "Or", "Name", "Contains", "Corp"], page.Values[2]);
        Assert.Null(Cell(page, 3, "Value"));
        Assert.Equal(builder.ToExpression(), page.Details!["expression"]);
        Assert.Equal(["root", "0"], ((Dictionary<string, object?>[])page.Details["groups"]!).Select(g => g["path"]));

        Assert.Equal(["add_condition", "remove_condition", "set_condition", "add_group", "remove_group", "set_logic", "clear"], Actions(builder));

        // Through the model: the control's events.
        Invoke(builder, "add_condition", ("field", "Amount"), ("operator", ">="), ("value", 5));
        Assert.Equal(["added:Amount", "changed"], events);
        Assert.Contains("[Amount] >= 5", builder.ToExpression());
        Assert.Equal(5, Data(builder).Count);

        events.Clear();
        Invoke(builder, "set_condition", ("condition", 0), ("value", "won"));
        Assert.Equal(["changed"], events);
        Assert.StartsWith("([Status] = 'Won'", builder.ToExpression());

        Invoke(builder, "set_condition", ("condition", 3), ("field", "Status"), ("operator", "NotEqual"));
        Assert.Equal(["Status", "NotEqual", "Open"], Data(builder, values: true).Values![3].Skip(3));

        events.Clear();
        Invoke(builder, "remove_condition", ("condition", 1));
        Assert.Equal(["removed:Amount", "changed"], events);
        Assert.DoesNotContain("> 1000", builder.ToExpression());

        var added = (Dictionary<string, object?>)Invoke(builder, "add_group", ("group", "0"), ("logic", "or"))!;
        Assert.Equal("0/0", added["group"]);
        Assert.Equal(QueryLogic.Or, builder.Root.Groups[0].Groups[0].Logic);
        Invoke(builder, "add_condition", ("group", "0/0"), ("field", "Closed"), ("value", "2026-01-31"));
        Assert.Contains("[Closed] = '2026-01-31'", builder.ToExpression());
        Invoke(builder, "set_logic", ("logic", "or"));
        Assert.Equal(QueryLogic.Or, builder.Root.Logic);

        // Rejected edits are reported, and the query stays as it was.
        string before = builder.ToExpression();
        Assert.Contains("not a value", Assert.Throws<NTAutomationException>(() => Invoke(builder, "set_condition", ("condition", 1), ("value", "abc"))).Message);
        Assert.Contains("no comparison 'contains'", Assert.Throws<NTAutomationException>(() => Invoke(builder, "add_condition", ("field", "Amount"), ("operator", "contains"))).Message);
        Assert.Contains("no field 'Owner'", Assert.Throws<NTAutomationException>(() => Invoke(builder, "add_condition", ("field", "Owner"))).Message);
        Assert.Contains("out of range", Assert.Throws<NTAutomationException>(() => Invoke(builder, "remove_condition", ("condition", 40))).Message);
        Assert.Contains("no group '5'", Assert.Throws<NTAutomationException>(() => Invoke(builder, "add_group", ("group", "5"))).Message);
        builder.MaxDepth = 2;
        Assert.Throws<NTAutomationException>(() => Invoke(builder, "add_group", ("group", "0/0")));
        Assert.Equal(before, builder.ToExpression());

        Invoke(builder, "remove_group", ("group", "0/0"));
        Assert.Empty(builder.Root.Groups[0].Groups);

        events.Clear();
        Invoke(builder, "clear");
        Assert.Equal(0, Data(builder).Count);
        Assert.Equal("", builder.ToExpression());
        Assert.Contains("removed:Status", events);
        Assert.Equal(QueryLogic.Or, builder.Root.Logic);
    }

    // ---------------------------------------------------------------------------------------------------------
    // DropZone
    // ---------------------------------------------------------------------------------------------------------

    private static string TempFile(string name, string content)
    {
        string directory = Path.Combine(Path.GetTempPath(), "wfnt-automation-dropzone-" + Environment.ProcessId);
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, name);
        File.WriteAllText(path, content);
        return path;
    }

    [Fact]
    public void DropZone_DropBrowseAndRemove()
    {
        DropZone zone = new() { Name = "upload", AllowedExtensions = ["csv"], Bounds = new Rectangle(10, 10, 500, 340) };
        using Form form = Host(new Size(520, 360), zone);
        List<string> events = [];
        zone.DragEnter += (s, e) => events.Add("dragenter");
        zone.DragDrop += (s, e) => events.Add("dragdrop");
        zone.FilesAdded += (s, e) => events.Add("added:" + e.File.Name);
        zone.ValidationFailed += (s, e) => events.Add("invalid:" + e.File.Name);
        zone.UploadCompleted += (s, e) => events.Add("completed:" + e.File.Name);
        zone.FileRemoved += (s, e) => events.Add("removed:" + e.File.Name);
        string csv = TempFile("orders.csv", "a,b,c");
        string png = TempFile("photo.png", "png");
        string more = TempFile("more.csv", "1,2");

        AutomationDataPage page = Data(zone);
        Assert.Equal(0, page.Count);
        Assert.Equal(new[] { ".csv" }, page.Details!["allowed_extensions"]);
        Assert.Equal("idle", page.Details["state"]);

        // A drop of files, as from another application: the drag events, validation, the upload.
        var result = (Dictionary<string, object?>)Invoke(zone, "drop_files", ("files", new object[] { csv, png }))!;
        Assert.Equal("Copy", result["effect"]);
        MediaPlayerTests.WaitFor(() => zone.Entries.Count == 2 && zone.Entries[0].Status == "Completed");
        Assert.Equal(["dragenter", "dragdrop", "added:orders.csv", "invalid:photo.png", "completed:orders.csv"], events);
        page = Data(zone, values: true);
        Assert.Equal(["orders.csv", "photo.png"], page.Rows.Select(r => r[0]));
        Assert.Equal("Completed", Cell(page, 0, "Status"));
        Assert.Equal("Invalid", Cell(page, 1, "Status"));
        Assert.Equal(5L, Value(page, 0, "Size"));
        Assert.Equal(csv, Cell(page, 0, "Path"));

        // The browse button: a real click raises Browse.
        zone.Browse += (s, e) =>
        {
            events.Add("browse");
            e.FileNames.Add(more);
        };
        Invoke(zone, "browse");
        MediaPlayerTests.WaitFor(() => zone.Entries.Count == 3);
        Assert.Contains("browse", events);
        Assert.Contains("added:more.csv", events);

        Invoke(zone, "remove_file", ("file", "orders.csv"));
        Assert.Equal("removed:orders.csv", events[^1]);
        Assert.Equal(["photo.png", "more.csv"], zone.Entries.Select(e => e.Name));

        // Errors: a file that does not exist, a disabled zone.
        Assert.Contains("does not exist", Assert.Throws<NTAutomationException>(() => Invoke(zone, "drop_files", ("files", Path.Combine(Path.GetTempPath(), "missing-" + Guid.NewGuid() + ".csv")))).Message);
        zone.Enabled = false;
        Assert.Contains("disabled", Assert.Throws<NTAutomationException>(() => Invoke(zone, "drop_files", ("files", csv))).Message);
        zone.Enabled = true;

        Invoke(zone, "clear");
        Assert.Equal(0, Data(zone).Count);
    }

    // ---------------------------------------------------------------------------------------------------------
    // MediaPlayerView
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void MediaPlayerView_TransportTracksAndCaptions()
    {
        var media = MediaPlayerTests.ManualMedia();
        MediaPlayerView view = new() { Name = "player", Bounds = new Rectangle(0, 0, 320, 240), NTTouchInput = false };
        view.Player.Backend = media;
        using Form form = Host(new Size(320, 240), view);
        MediaPlayer player = view.Player;
        List<string> events = [];
        player.MediaOpened += (s, e) => events.Add("opened");
        player.StateChanged += (s, e) => events.Add("state:" + player.State);
        player.SettingsChanged += (s, e) => events.Add("settings");
        player.CaptionsChanged += (s, e) => events.Add("captions");

        Assert.Contains("no media is open", Assert.Throws<NTAutomationException>(() => Invoke(view, "play")).Message);
        Assert.Contains("does not exist", Assert.Throws<NTAutomationException>(() => Invoke(view, "open", ("source", "/no/such/clip.webm"))).Message);

        Invoke(view, "open", ("source", "headless://video?duration=3&audiotracks=en:Main,fr:Commentary"));
        MediaPlayerTests.WaitFor(() => player.IsOpen);
        Assert.Contains("opened", events);
        player.AddCaptions([new MediaCaptionCue(TimeSpan.Zero, TimeSpan.FromSeconds(2), "Hello"), new MediaCaptionCue(TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(3), "Bye")], "en", "English");

        AutomationDataPage page = Data(view, values: true);
        Assert.Equal(["Source", "State", "Position", "Duration", "Volume", "Muted", "Rate", "Captions"], page.Columns);
        Assert.Equal("Paused", Cell(page, 0, "State"));
        Assert.Equal(3d, Value(page, 0, "Duration"));
        Assert.Equal("0:03", Cell(page, 0, "Duration"));
        var tracks = (Dictionary<string, object?>[])page.Details!["tracks"]!;
        Assert.Equal(["audio", "audio", "video", "captions"], tracks.Select(t => t["kind"]));
        Assert.Equal(["Main", "Commentary", "English"], tracks.Where(t => (string)t["kind"]! != "video").Select(t => t["label"]));
        Assert.Equal(true, tracks[0]["selected"]);

        Invoke(view, "play");
        Assert.Equal(MediaPlayerState.Playing, player.State);
        Invoke(view, "pause");
        Assert.Equal(MediaPlayerState.Paused, player.State);
        Assert.Contains("state:Playing", events);

        Invoke(view, "seek", ("seconds", 1.5));
        Assert.Equal(1.5, player.Position.TotalSeconds, 2);
        Invoke(view, "set_volume", ("volume", 0.25));
        Invoke(view, "mute");
        Invoke(view, "set_rate", ("rate", 1.5));
        Assert.Equal((0.25, true, 1.5), (player.Volume, player.IsMuted, player.SpeedRatio));
        Assert.Contains("settings", events);
        page = Data(view, values: true);
        Assert.Equal([0.25, true, 1.5], new[] { Cell(page, 0, "Volume"), Cell(page, 0, "Muted"), Cell(page, 0, "Rate") });
        Assert.Equal(1.5, (double)Value(page, 0, "Position")!, 2);
        Invoke(view, "unmute");
        Assert.False(player.IsMuted);

        // Tracks: audio by label, captions by language; the captions shown at the position.
        Invoke(view, "select_track", ("track", "Commentary"), ("kind", "audio"));
        Assert.Equal("Commentary", player.SelectedAudioTrack!.Label);
        Invoke(view, "select_track", ("track", "en"), ("kind", "captions"));
        Assert.Equal("English", player.SelectedCaptionTrack!.Label);
        Assert.Contains("captions", events);
        Assert.Equal("Hello", Cell(Data(view), 0, "Captions"));
        Assert.Equal("Hello", ((Dictionary<string, object?>[])Data(view).Details!["captions"]!).Single()["text"]);
        Invoke(view, "toggle_captions");
        Assert.Null(player.SelectedCaptionTrack);
        Invoke(view, "toggle_captions");
        Assert.Equal("English", player.SelectedCaptionTrack!.Label);
        Invoke(view, "select_track", ("track", "off"));
        Assert.Null(player.SelectedCaptionTrack);

        Invoke(view, "stop");
        Assert.Equal(MediaPlayerState.Stopped, player.State);

        // Errors.
        Assert.Contains("not from 0 to 1", Assert.Throws<NTAutomationException>(() => Invoke(view, "set_volume", ("volume", 3))).Message);
        Assert.Contains("no audio track 'Klingon'", Assert.Throws<NTAutomationException>(() => Invoke(view, "select_track", ("track", "Klingon"), ("kind", "audio"))).Message);
        Assert.Contains("out of range", Assert.Throws<NTAutomationException>(() => Invoke(view, "select_track", ("track", 5), ("kind", "video"))).Message);
    }

    [GStreamerFact]
    public void MediaPlayerView_OpensACommittedClipWithGStreamer()
    {
        MediaPlayerView view = new() { Bounds = new Rectangle(0, 0, 320, 240), ShowControls = false, NTTouchInput = false };
        view.Player.Backend = new System.Windows.Forms.Platform.Linux.GStreamerMediaPlayback();
        using Form form = Host(new Size(320, 240), view);
        MediaPlayer player = view.Player;
        Invoke(view, "open", ("source", MediaBackendTests.Clip("bars-subtitles.mkv")));
        MediaPlayerTests.WaitFor(() => player.State != MediaPlayerState.Opening, 15000);
        Assert.True(player.LastError is null, player.LastError?.Message);
        MediaPlayerTests.WaitFor(() => player.Captions.Count == 2 && player.AudioTracks.Count == 2, 5000);

        AutomationDataPage page = Data(view, values: true);
        Assert.InRange((double)Value(page, 0, "Duration")!, 1.85, 2.15);
        var tracks = (Dictionary<string, object?>[])page.Details!["tracks"]!;
        Assert.Equal(2, tracks.Count(t => (string)t["kind"]! == "audio"));
        Assert.Equal(2, tracks.Count(t => (string)t["kind"]! == "captions"));

        Invoke(view, "select_track", ("track", "de"), ("kind", "captions"));
        Assert.True(MediaPlayer.LanguageMatches(player.SelectedCaptionTrack!.Language, "de"));
        Invoke(view, "select_track", ("track", 1), ("kind", "audio"));
        MediaPlayerTests.WaitFor(() => player.AudioTracks[1].IsSelected, 5000);

        // A seek while paused after the audio switch (playbin switches the stream when playback starts), then playing.
        Assert.Equal(MediaPlayerState.Paused, player.State);
        Invoke(view, "seek", ("seconds", 1));
        MediaPlayerTests.WaitFor(() => Math.Abs(player.Position.TotalSeconds - 1) < 0.1, 5000);
        player.Play();
        MediaPlayerTests.WaitFor(() => player.State is MediaPlayerState.Playing or MediaPlayerState.Ended, 5000);
        Assert.True(player.AudioTracks[1].IsSelected);
        Assert.True(player.LastError is null, player.LastError?.Message);
        form.Close();
    }

    // ---------------------------------------------------------------------------------------------------------
    // DataGridView visual cells
    // ---------------------------------------------------------------------------------------------------------

    public sealed class Order
    {
        public string Number { get; set; } = "";
        public string Customer { get; set; } = "";
        public string City { get; set; } = "";
        public string Status { get; set; } = "";
        public double Share { get; set; }
        public string ShareText { get; set; } = "";
        public double[] Trend { get; set; } = [];
    }

    [Fact]
    public void DataGridView_VisualCells_DisplayedTextAndCellActions()
    {
        DataGridView grid = new() { Name = "orders", Dock = DockStyle.Fill, AutoGenerateColumns = false, RowHeadersVisible = false, AllowUserToAddRows = false };
        grid.RowTemplate.Height = 52;
        DataGridViewSubtitleColumn number = new() { Name = "Number", DataPropertyName = "Number", SubtitleMember = "City", Width = 120 };
        DataGridViewAvatarColumn customer = new() { Name = "Customer", DataPropertyName = "Customer", SubTextMember = "City", Width = 200 };
        DataGridViewChipColumn status = new() { Name = "Status", DataPropertyName = "Status", Width = 110 };
        DataGridViewMeterColumn share = new() { Name = "Share", DataPropertyName = "Share", TextMember = "ShareText", Maximum = 30, Width = 120 };
        DataGridViewSparklineColumn trend = new() { Name = "Trend", DataPropertyName = "Trend", Width = 120 };
        DataGridViewActionsColumn actions = new() { Name = "Actions", Width = 160 };
        actions.Actions.Add(new CardAction { Name = "view", Text = "View" });
        actions.Actions.Add(new CardAction { Name = "ship", Text = "Ship", Primary = true });
        actions.Actions.Add(new CardAction { Name = "cancel", Text = "Cancel", Enabled = false });
        grid.Columns.AddRange(number, customer, status, share, trend, actions);
        List<Order> rows =
        [
            new() { Number = "#11077", Customer = "Rattlesnake Canyon Grocery", City = "Albuquerque", Status = "Open", Share = 15.3, ShareText = "15.3%", Trend = [1, 4, 2] },
            new() { Number = "#11076", Customer = "Bon app'", City = "Marseille", Status = "Shipped", Share = 7.6, ShareText = "7.6%", Trend = [5, 3] },
        ];
        grid.DataSource = new BindingList<Order>(rows);
        using Form form = Host(new Size(900, 220), grid);
        List<string> events = [];
        actions.ActionClick += (s, e) => events.Add(e.Action.Name + ":" + ((Order)e.DataBoundItem).Number);
        status.ChipClick += (s, e) => events.Add("chip:" + e.RowIndex);
        customer.AvatarClick += (s, e) => events.Add("avatar:" + e.RowIndex);

        // The grid's data reads the cells as they are drawn: the visual cells' second lines, meter texts, sparkline
        // values and action buttons too (DataGridView.Automation.Visual.cs).
        AutomationDataPage page = Data(grid);
        Assert.Equal(["#11077 · Albuquerque", "Rattlesnake Canyon Grocery · Albuquerque", "Open", "15.3%", "1, 4, 2", "View, Ship"], page.Rows[0]);

        // Cell by cell.
        DataGridViewRow first = grid.Rows[0];
        Assert.Equal("#11077 · Albuquerque", DataGridView.NTAutomationDisplayed(first.Cells["Number"]));
        Assert.Equal("Rattlesnake Canyon Grocery · Albuquerque", DataGridView.NTAutomationDisplayed(first.Cells["Customer"]));
        Assert.Equal("Open", DataGridView.NTAutomationDisplayed(first.Cells["Status"]));
        Assert.Equal("15.3%", DataGridView.NTAutomationDisplayed(first.Cells["Share"]));
        Assert.Equal("1, 4, 2", DataGridView.NTAutomationDisplayed(first.Cells["Trend"]));
        Assert.Equal("View, Ship", DataGridView.NTAutomationDisplayed(first.Cells["Actions"]));

        // click_cell_action: a button by name or text (ActionClick with the row's item), a chip, an avatar.
        NTAutomationActions.Entry entry = DataGridView.NTAutomationCellActionEntry();
        Assert.Equal("click_cell_action", entry.Info.Name);
        object? Run(params (string Name, object? Value)[] arguments)
        {
            object? result = entry.Run(grid, arguments.ToDictionary(a => a.Name, a => a.Value));
            DoEvents();
            return result;
        }

        var result = (Dictionary<string, object?>)Run(("row", 1), ("column", "Actions"), ("action", "ship"))!;
        Assert.Equal("ship", result["action"]);
        Assert.Equal(["ship:#11076"], events);
        Assert.Equal(1, grid.CurrentCell!.RowIndex);
        Run(("row", 0), ("column", "actions"), ("action", "View"));
        Run(("row", 0), ("column", "Status"), ("action", "chip"));
        Run(("row", 1), ("column", "Customer"));
        Assert.Equal(["ship:#11076", "view:#11077", "chip:0", "avatar:1"], events);

        // Errors: a disabled or unknown action, a chip that is not closable, a column without actions.
        Assert.Contains("disabled", Assert.Throws<NTAutomationException>(() => Run(("row", 0), ("column", "Actions"), ("action", "cancel"))).Message);
        Assert.Contains("no action 'print' (view, ship, cancel)", Assert.Throws<NTAutomationException>(() => Run(("row", 0), ("column", "Actions"), ("action", "print"))).Message);
        Assert.Contains("no action 'close'", Assert.Throws<NTAutomationException>(() => Run(("row", 0), ("column", "Status"), ("action", "close"))).Message);
        Assert.Contains("no cell actions", Assert.Throws<NTAutomationException>(() => Run(("row", 0), ("column", "Share"))).Message);
        Assert.Contains("out of range", Assert.Throws<NTAutomationException>(() => Run(("row", 9), ("column", "Actions"), ("action", "view"))).Message);
        Assert.Equal(4, events.Count);
    }
}
