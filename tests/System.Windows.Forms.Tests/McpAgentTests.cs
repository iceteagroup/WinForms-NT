// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows.Forms.Mcp;
using WinFormsNT.Mcp;

namespace System.Windows.Forms.Tests;

/// <summary>
///  The MCP agent (docs/MCP.md) in process, on the headless platform: the shared engine (targets, properties,
///  conversions, select, menus), input through the platform window sink, the tools that run on the UI thread and the
///  tool catalog. The test thread is the UI thread: tools are called with <see cref="McpTools.Run"/>, or through
///  <see cref="McpTools.CallAsync"/> while the test pumps the dispatcher.
/// </summary>
public class McpAgentTests : HeadlessTest
{
    public McpAgentTests() => NTSyntheticInput.Reset();

    private sealed class Fixture : IDisposable
    {
        public Form Form { get; } = new() { Name = "MainForm", Text = "Mcp test", FormBorderStyle = FormBorderStyle.None, ClientSize = new Size(600, 400), StartPosition = FormStartPosition.Manual, Location = new Point(50, 40) };

        public Panel Panel { get; } = new() { Name = "panel", Bounds = new Rectangle(0, 0, 600, 400) };

        public Button Ok { get; } = new() { Name = "okButton", Text = "&Save", Bounds = new Rectangle(10, 10, 80, 26) };

        public TextBox Box { get; } = new() { Name = "nameBox", Bounds = new Rectangle(10, 50, 200, 24) };

        public ListBox List { get; } = new() { Name = "list", Bounds = new Rectangle(10, 90, 120, 80) };

        public ComboBox Combo { get; } = new() { Name = "combo", Bounds = new Rectangle(140, 90, 120, 24), DropDownStyle = ComboBoxStyle.DropDownList };

        public TabControl Tabs { get; } = new() { Name = "tabs", Bounds = new Rectangle(280, 10, 300, 160) };

        public TreeView Tree { get; } = new() { Name = "tree", Bounds = new Rectangle(10, 180, 200, 150) };

        public MenuStrip Menu { get; } = new() { Name = "menu" };

        public int OpenClicks { get; set; }

        public Fixture()
        {
            List.Items.AddRange(["Apples", "Pears", "Plums"]);
            Combo.Items.AddRange(["Red", "Green", "Blue"]);
            Tabs.TabPages.Add(new TabPage("&General") { Name = "general" });
            Tabs.TabPages.Add(new TabPage("Advanced") { Name = "advanced" });
            TreeNode fruit = Tree.Nodes.Add("fruit", "Fruit");
            fruit.Nodes.Add("Apple");
            fruit.Nodes.Add("Pear");
            Tree.Nodes.Add("Vegetables").Nodes.Add("Leek");
            var file = new ToolStripMenuItem("&File") { Name = "fileMenu" };
            file.DropDownItems.Add(new ToolStripMenuItem("&Open...", null, (s, e) => OpenClicks++) { Name = "openItem" });
            file.DropDownItems.Add(new ToolStripMenuItem("Disabled") { Enabled = false });
            Menu.Items.Add(file);
            Panel.Controls.AddRange([Ok, Box, List, Combo, Tabs, Tree]);
            Form.Controls.Add(Panel);
            Form.Controls.Add(Menu);
            Form.MainMenuStrip = Menu;
            Form.Show();
            DoEvents();
        }

        public void Dispose() => Form.Dispose();
    }

    private static JsonObject Args(string json) => (JsonObject)JsonNode.Parse(json)!;

    /// <summary>Runs a tool through the asynchronous entry point, pumping the UI thread (the test's) until it answers.</summary>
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
    // Targets
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void Find_ByNameTextTypePathAndId()
    {
        using var f = new Fixture();
        Assert.Same(f.Ok, McpEngine.Find("okButton"));
        Assert.Same(f.Ok, McpEngine.Find("OKBUTTON"));
        Assert.Same(f.Ok, McpEngine.Find("Save"));
        Assert.Same(f.Ok, McpEngine.Find("&Save"));
        Assert.Same(f.Form, McpEngine.Find("MainForm"));
        Assert.Same(f.Tree, McpEngine.Find("type:TreeView"));
        Assert.Same(f.Form, McpEngine.Find("type:Form"));
        Assert.Same(f.Box, McpEngine.Find("type:TextBoxBase"));
        Assert.Same(f.Box, McpEngine.Find("MainForm/panel/nameBox"));
        Assert.Same(f.Ok, McpEngine.Find("MainForm/Save"));
        Assert.Same(f.Menu.Items[0], McpEngine.Find("fileMenu"));
        Assert.Same(((ToolStripMenuItem)f.Menu.Items[0]).DropDownItems[0], McpEngine.Find("MainForm/menu/File/Open"));

        string id = McpEngine.IdOf(f.Combo);
        Assert.Same(f.Combo, McpEngine.Find("#" + id));
        Assert.Equal(id, McpEngine.IdOf(f.Combo));
        Assert.Equal(id, McpEngine.Describe(f.Combo)["id"]!.GetValue<string>());

        Assert.Equal(2, McpEngine.FindAll("type:ListControl").Count);
        McpToolException missing = Assert.Throws<McpToolException>(() => McpEngine.Find("nothing"));
        Assert.Contains("Mcp test", missing.Message);
        Assert.Throws<McpToolException>(() => McpEngine.Find("#c999999"));
    }

    [Fact]
    public void FindTool_ReturnsMatchesWithForm()
    {
        using var f = new Fixture();
        JsonObject result = McpTools.Run("find", Args("""{"selector": "type:ListControl", "all": true}"""));
        Assert.Equal(2, result["count"]!.GetValue<int>());
        JsonObject first = (JsonObject)result["matches"]![0]!;
        Assert.Equal("list", first["name"]!.GetValue<string>());
        Assert.Equal(McpEngine.IdOf(f.Form), first["form"]!.GetValue<string>());
        Assert.Equal(1, McpTools.Run("find", Args("""{"selector": "type:ListControl"}"""))["count"]!.GetValue<int>());
    }

    [Fact]
    public void Find_PrefersShownControls()
    {
        using var f = new Fixture();

        // A hidden control of the same name, before the shown one in the tree, does not win.
        var hidden = new Button { Name = "twin", Text = "Twin", Visible = false };
        var shown = new Button { Name = "twin", Text = "Twin", Bounds = new Rectangle(10, 340, 80, 26) };
        f.Panel.Controls.Add(hidden);
        f.Panel.Controls.Add(shown);
        DoEvents();
        Assert.Same(shown, McpEngine.Find("twin"));
        Assert.Same(shown, McpEngine.Find("Twin"));
        Assert.Equal([shown, hidden], McpEngine.FindAll("twin"));
    }

    [Fact]
    public void Actions_ReportWhatOpenedAndWasAdded()
    {
        using var f = new Fixture();
        Form? dialog = null;
        Label? toast = null;
        f.Ok.Click += (s, e) =>
        {
            // A dialog shown without a nested loop (as ShowDialogAsync does) and a toast added to the form.
            dialog = new Form { Name = "Details", Text = "Details", FormBorderStyle = FormBorderStyle.None, ClientSize = new Size(200, 100) };
            dialog.Show(f.Form);
            toast = new Label { Name = "toast", Text = "Saved", Bounds = new Rectangle(400, 10, 100, 20) };
            f.Form.Controls.Add(toast);
            toast.BringToFront();
        };

        JsonObject result = Call("invoke", Args("""{"target": "okButton", "action": "click"}"""));
        Assert.Equal("Details", result["opened"]![0]!["name"]!.GetValue<string>());
        Assert.Equal("toast", result["added"]![0]!["name"]!.GetValue<string>());
        Assert.Equal(McpEngine.IdOf(f.Form), result["added"]![0]!["parent"]!.GetValue<string>());

        JsonObject closed = Call("invoke", Args("""{"target": "Details", "action": "close"}"""));
        Assert.Equal("Details", closed["closed"]![0]!["name"]!.GetValue<string>());
        Assert.Null(closed["opened"]);
        dialog?.Dispose();
    }

    [Fact]
    public void Actions_DescribeAMessageBoxShownAsynchronously()
    {
        // ShowAsync shows the box through the synchronization context: the application's (WinForms') one, as in an
        // application, not xUnit's, which would show it from another thread at any time.
        SynchronizationContext? previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        using var restore = new Restore(() => SynchronizationContext.SetSynchronizationContext(previous));
        using var f = new Fixture();
        DialogResult answer = DialogResult.None;
        f.Ok.Click += (s, e) => MessageBox.ShowAsync("Delete 3 files?", "Confirm", MessageBoxButtons.YesNoCancel,
            MessageBoxIcon.Question, MessageBoxDefaultButton.Button2, 0, displayHelpButton: false)
            .ContinueWith(t => answer = t.Result, TaskContinuationOptions.ExecuteSynchronously);

        JsonObject result = Call("invoke", Args("""{"target": "okButton", "action": "click"}"""));
        JsonObject box = (JsonObject)result["opened"]![0]!["message_box"]!;
        Assert.Equal("Confirm", box["caption"]!.GetValue<string>());
        Assert.Equal("Delete 3 files?", box["text"]!.GetValue<string>());
        Assert.Equal("Question", box["icon"]!.GetValue<string>());
        JsonArray buttons = (JsonArray)box["buttons"]!;
        Assert.Equal(["Yes", "No", "Cancel"], buttons.Select(b => b!["result"]!.GetValue<string>()));
        Assert.True(buttons[1]!["default"]!.GetValue<bool>());
        Assert.True(buttons[2]!["cancel"]!.GetValue<bool>());

        // The agent answers it with the button's id.
        JsonObject closed = Call("invoke", Args($$"""{"target": "#{{buttons[1]!["id"]!.GetValue<string>()}}", "action": "click"}"""));
        Assert.Equal("NTMessageBoxForm", closed["closed"]![0]!["type"]!.GetValue<string>());
        DoEvents();
        Assert.Equal(DialogResult.No, answer);
    }

    private sealed record Person(string Name, int Age);

    private sealed class Restore(Action undo) : IDisposable
    {
        public void Dispose() => undo();
    }

    [Fact]
    public void Data_ReadsGridsListsAndTrees()
    {
        using var f = new Fixture();

        // A grid: the visible columns in display order, displayed values, paging, the underlying values on request.
        var grid = new DataGridView { Name = "grid", Bounds = new Rectangle(220, 180, 300, 150), AllowUserToAddRows = true };
        grid.Columns.Add("name", "Name");
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "amount", HeaderText = "Amount", ValueType = typeof(decimal), DefaultCellStyle = { Format = "0.00" } });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "hidden", HeaderText = "Hidden", Visible = false });
        for (int i = 0; i < 5; i++)
        {
            grid.Rows.Add("row " + i, 1.5m * i, "secret");
        }

        f.Panel.Controls.Add(grid);
        DoEvents();
        JsonObject data = McpTools.Run("data", Args("""{"target": "grid", "offset": 1, "limit": 2, "values": true}"""));
        Assert.Equal("grid", data["kind"]!.GetValue<string>());
        Assert.Equal(["Name", "Amount"], ((JsonArray)data["columns"]!).Select(c => c!["header"]!.GetValue<string>()));
        Assert.Equal(5, data["count"]!.GetValue<int>());
        Assert.True(data["more"]!.GetValue<bool>());
        Assert.Equal("""[["row 1","1.50"],["row 2","3.00"]]""", data["rows"]!.ToJsonString());
        Assert.Equal(1.5, McpWire.Number(data["values"]![0]![1]!));
        Assert.Equal("""[["secret"]]""", McpTools.Run("data", Args("""{"target": "grid", "limit": 1, "columns": ["Hidden"]}"""))["rows"]!.ToJsonString());

        // A list view: the item's text and its sub-items, checked and group.
        var view = new ListView { Name = "view", View = View.Details, CheckBoxes = true, Bounds = new Rectangle(220, 340, 300, 50) };
        view.Columns.Add("File");
        view.Columns.Add("Size");
        var group = new ListViewGroup("Docs");
        view.Groups.Add(group);
        view.Items.Add(new ListViewItem(["a.txt", "1 KB"], group) { Checked = true });
        view.Items.Add(new ListViewItem(["b.txt", "2 KB"]));
        f.Panel.Controls.Add(view);
        data = McpTools.Run("data", Args("""{"target": "view"}"""));
        Assert.Equal(["File", "Size", "Selected", "Checked", "Group"], data["columns"]!.AsArray().Select(c => c!["name"]!.GetValue<string>()));
        Assert.Equal("""["a.txt","1 KB",false,true,"Docs"]""", data["rows"]![0]!.ToJsonString());
        Assert.Equal("list-view", data["kind"]!.GetValue<string>());
        Assert.Equal(2, data["count"]!.GetValue<int>());

        // A combo box of objects: the items as displayed (DisplayMember), the selected one marked.
        f.Combo.DropDownStyle = ComboBoxStyle.DropDown;
        f.Combo.DataSource = new List<Person> { new("Ada", 36), new("Linus", 28) };
        f.Combo.DisplayMember = nameof(Person.Name);
        f.Combo.SelectedIndex = 1;
        data = McpTools.Run("data", Args("""{"target": "combo"}"""));
        Assert.Equal("""[["Ada",false],["Linus",true]]""", data["rows"]!.ToJsonString());
        Assert.Equal(1, McpWire.Number(data["selected_index"]!));
        Assert.Equal("Linus", data["text"]!.GetValue<string>());

        // A tree: every node depth first, with its path of indexes (what the actions take), the selected path.
        f.Tree.SelectedNode = f.Tree.Nodes[0].Nodes[1];
        data = McpTools.Run("data", Args("""{"target": "tree"}"""));
        Assert.Equal(["Path", "Text", "Level", "Children", "Expanded", "Checked", "Selected"], data["columns"]!.AsArray().Select(c => c!["name"]!.GetValue<string>()));
        Assert.Equal(5, data["count"]!.GetValue<int>());
        Assert.Equal("""["0","Fruit",0,2,true,null,false]""", data["rows"]![0]!.ToJsonString());
        Assert.Equal("""["0/1","Pear",1,0,false,null,true]""", data["rows"]![2]!.ToJsonString());
        Assert.Equal(@"Fruit\Pear", data["selected_path"]!.GetValue<string>());

        McpToolException unsupported = Assert.Throws<McpToolException>(() => McpTools.Run("data", Args("""{"target": "okButton"}""")));
        Assert.Contains("Button", unsupported.Message);
    }

    private sealed class OrdersPanel : Panel, System.Windows.Forms.Automation.IAutomationActions
    {
        public List<string> Shipped { get; } = [];

        [System.Windows.Forms.Automation.AutomationAction("Ships an order.")]
        public string ShipOrder(int number, string shipper = "Speedy") => $"#{number} via {shipper}";

        public IEnumerable<System.Windows.Forms.Automation.AutomationActionInfo> GetActions()
            => [new("refresh", "Reloads the orders.", [new("days", typeof(int), "How many days back.", Required: false)])];

        public object? Invoke(string action, IReadOnlyDictionary<string, object?> arguments)
        {
            Shipped.Add(action + ":" + (arguments.TryGetValue("days", out object? days) ? days : "all"));
            return Shipped.Count;
        }
    }

    [Fact]
    public void Actions_BuiltInForGridsListsTreesAndTabs()
    {
        using var f = new Fixture();
        var grid = new DataGridView { Name = "grid", Bounds = new Rectangle(220, 180, 360, 150), AllowUserToAddRows = false, RowHeadersVisible = false };
        grid.Columns.Add("name", "Name");
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "qty", HeaderText = "Qty", ValueType = typeof(int) });
        for (int i = 0; i < 30; i++)
        {
            grid.Rows.Add("item " + i, 30 - i);
        }

        var clicked = new List<string>();
        grid.CellClick += (s, e) => clicked.Add($"{e.RowIndex}/{e.ColumnIndex}");
        f.Panel.Controls.Add(grid);
        f.List.SelectionMode = SelectionMode.MultiExtended;
        DoEvents();

        JsonObject list = McpTools.Run("actions", Args("""{"target": "grid"}"""));
        string[] names = [.. ((JsonArray)list["actions"]!).Select(a => a!["name"]!.GetValue<string>())];
        Assert.Equal("control", list["actions"]!.AsArray().First(a => a!["name"]!.GetValue<string>() == "select_cell")!["from"]!.GetValue<string>());
        Assert.Equal("input", list["actions"]!.AsArray().First(a => a!["name"]!.GetValue<string>() == "click")!["from"]!.GetValue<string>());
        Assert.Contains("select_cell", names);
        Assert.Contains("edit_cell", names);
        Assert.DoesNotContain("click_node", names);
        Assert.Equal("integer", list["actions"]!.AsArray().First(a => a!["name"]!.GetValue<string>() == "select_cell")!["arguments"]!["properties"]!["row"]!["type"]!.GetValue<string>());

        // A grid: the current cell, a real click in a row scrolled away, an edit, a sort.
        Call("invoke", Args("""{"target": "grid", "action": "select_cell", "arguments": {"row": 2, "column": "Qty"}}"""));
        Assert.Equal((2, 1), (grid.CurrentCell!.RowIndex, grid.CurrentCell.ColumnIndex));
        Call("invoke", Args("""{"target": "grid", "action": "click_cell", "arguments": {"row": 25, "column": "name"}}"""));
        Assert.Equal("25/0", clicked.Last());
        Call("invoke", Args("""{"target": "grid", "action": "edit_cell", "arguments": {"row": 0, "column": "Name", "value": "renamed"}}"""));
        Assert.Equal("renamed", grid.Rows[0].Cells[0].Value);
        Call("invoke", Args("""{"target": "grid", "action": "sort", "arguments": {"column": "Qty"}}"""));
        Assert.Equal(1, grid.Rows[0].Cells[1].Value);
        Call("invoke", Args("""{"target": "grid", "action": "select_rows", "arguments": {"rows": [3, 5]}}"""));
        Assert.Equal([3, 5], grid.SelectedRows.Cast<DataGridViewRow>().Select(r => r.Index).Order());

        // Lists: several items, a real click on one, a check; a tree node; a tab header.
        Call("invoke", Args("""{"target": "list", "action": "select_items", "arguments": {"items": ["Apples", 2]}}"""));
        Assert.Equal([0, 2], f.List.SelectedIndices.Cast<int>());
        Call("invoke", Args("""{"target": "list", "action": "click_item", "value": "Pears"}"""));
        Assert.Equal(1, f.List.SelectedIndex);
        var checks = new CheckedListBox { Name = "checks", Bounds = new Rectangle(10, 340, 120, 50) };
        checks.Items.AddRange(["One", "Two"]);
        f.Panel.Controls.Add(checks);
        Call("invoke", Args("""{"target": "checks", "action": "check", "arguments": {"item": "Two", "state": "indeterminate"}}"""));
        Assert.Equal(CheckState.Indeterminate, checks.GetItemCheckState(1));

        string? nodeClicked = null;
        f.Tree.NodeMouseClick += (s, e) => nodeClicked = e.Node?.Text;
        Call("invoke", Args("""{"target": "tree", "action": "click_node", "value": "Fruit/Pear"}"""));
        Assert.Equal("Pear", nodeClicked);
        Assert.Equal("Pear", f.Tree.SelectedNode?.Text);

        Call("invoke", Args("""{"target": "tabs", "action": "click_tab", "value": "Advanced"}"""));
        Assert.Equal(1, f.Tabs.SelectedIndex);

        McpToolException wrong = Assert.Throws<McpToolException>(() => Call("invoke", Args("""{"target": "grid", "action": "select_cell", "arguments": {"row": 99}}""")));
        Assert.Contains("out of range", wrong.Message);
    }

    [Fact]
    public void Actions_PublishedByTheApplication()
    {
        using var f = new Fixture();
        var orders = new OrdersPanel { Name = "orders", Bounds = new Rectangle(400, 300, 50, 50) };
        f.Panel.Controls.Add(orders);
        DoEvents();

        JsonObject list = McpTools.Run("actions", Args("""{"target": "orders"}"""));
        JsonArray published = new([.. list["actions"]!.AsArray().Where(a => a!["from"]!.GetValue<string>() == "application").Select(a => a!.DeepClone())]);
        JsonObject ship = (JsonObject)published.First(a => a!["name"]!.GetValue<string>() == "ShipOrder")!;
        Assert.Equal("Ships an order.", ship["description"]!.GetValue<string>());
        Assert.Equal("integer", ship["arguments"]!["properties"]!["number"]!["type"]!.GetValue<string>());
        Assert.Equal(["number"], ship["arguments"]!["required"]!.AsArray().Select(r => r!.GetValue<string>()));
        Assert.Contains(published, a => a!["name"]!.GetValue<string>() == "refresh");
        Assert.Equal("published", McpTools.Run("tree", Args("""{"target": "panel", "depth": 1}"""))["tree"]![0]!["children"]!.AsArray()
            .First(c => c!["name"]!.GetValue<string>() == "orders")!["actions"]!.GetValue<string>());

        Assert.Equal("#11077 via Speedy", Call("invoke", Args("""{"target": "orders", "action": "ShipOrder", "arguments": {"number": 11077}}"""))["result"]!.GetValue<string>());
        Assert.Equal(1, McpWire.Number(Call("invoke", Args("""{"target": "orders", "action": "refresh", "arguments": {"days": "7"}}"""))["result"]!));
        Assert.Equal("refresh:7", orders.Shipped[0]);

        // Published only: the built-in and published actions still run, other public methods do not.
        AppContext.SetSwitch("System.Windows.Forms.Mcp.PublishedActionsOnly", true);
        try
        {
            Assert.Contains("not allowed", McpTools.Run("actions", Args("""{"target": "orders"}"""))["public_methods"]!.GetValue<string>());
            Call("invoke", Args("""{"target": "orders", "action": "refresh"}"""));
            McpToolException refused = Assert.Throws<McpToolException>(() => Call("invoke", Args("""{"target": "orders", "action": "BringToFront"}""")));
            Assert.Contains("only built-in and published", refused.Message);
        }
        finally
        {
            AppContext.SetSwitch("System.Windows.Forms.Mcp.PublishedActionsOnly", false);
        }
    }

    private sealed record Stock(string Product, int Units, decimal Price);

    private sealed class StockPanel : Panel, System.Windows.Forms.Automation.IAutomationData
    {
        [System.Windows.Forms.Automation.AutomationData("Products low on stock.")]
        public IEnumerable<Stock> Low => [new("Tofu", 2, 23.25m), new("Ikura", 0, 31m), new("Konbu", 1, 6m)];

        [System.Windows.Forms.Automation.AutomationData("Names only.", Name = "names")]
        public List<string> Names => ["Tofu", "Ikura"];

        public System.Windows.Forms.Automation.AutomationDataPage GetData(int offset, int limit)
            => new(["Metric", "Value"], [.. new List<IReadOnlyList<object?>> { new object?[] { "Lines", 3 }, new object?[] { "Alerts", 1 } }.Skip(offset).Take(limit)], 2);
    }

    [Fact]
    public void Data_PublishedByTheApplication()
    {
        using var f = new Fixture();
        var stock = new StockPanel { Name = "stock", Bounds = new Rectangle(400, 300, 50, 50) };
        f.Panel.Controls.Add(stock);
        DoEvents();

        // IAutomationData first; the answer lists every source.
        JsonObject data = McpTools.Run("data", Args("""{"target": "stock"}"""));
        Assert.Equal("data", data["source"]!.GetValue<string>());
        Assert.Equal("""[["Lines",3],["Alerts",1]]""", data["rows"]!.ToJsonString());
        Assert.Equal(["data", "Low", "names"], data["sources"]!.AsArray().Select(s => s!["name"]!.GetValue<string>()));

        // An [AutomationData] list: its items' properties are the columns; paging and column choice as for a grid.
        data = McpTools.Run("data", Args("""{"target": "stock", "source": "Low", "offset": 1, "limit": 1, "columns": ["Product", "Units"]}"""));
        Assert.Equal(["Product", "Units"], data["columns"]!.AsArray().Select(c => c!["name"]!.GetValue<string>()));
        Assert.Equal("""[["Ikura",0]]""", data["rows"]!.ToJsonString());
        Assert.Equal(3, data["count"]!.GetValue<int>());
        Assert.True(data["more"]!.GetValue<bool>());

        // A list of simple values: one column.
        data = McpTools.Run("data", Args("""{"target": "stock", "source": "names"}"""));
        Assert.Equal("""[["Tofu"],["Ikura"]]""", data["rows"]!.ToJsonString());
        Assert.Throws<McpToolException>(() => McpTools.Run("data", Args("""{"target": "stock", "source": "nothing"}""")));

        Assert.Equal("published", McpTools.Run("tree", Args("""{"target": "panel", "depth": 1}"""))["tree"]![0]!["children"]!.AsArray()
            .First(c => c!["name"]!.GetValue<string>() == "stock")!["data"]!.GetValue<string>());
    }

    [Fact]
    public void Hooks_RefuseHandleChangeAndReplaceCalls()
    {
        using var f = new Fixture();
        var audit = new List<string>();
        Action<McpCall> before = e =>
        {
            switch (e.Tool)
            {
                case "props_set" when e.Arguments["path"]?.ToString() == "Tag":
                    e.Refuse("Tag is off limits");
                    break;
                case "props_set":
                    // Changes what the call runs with.
                    e.Arguments["value"] = "changed by the hook";
                    break;
                case "app_info":
                    e.Handled = true;
                    e.Result = new JsonObject { ["answered"] = "by the hook" };
                    break;
                case "windows_list":
                    throw new InvalidOperationException("the policy cannot decide");
            }
        };
        Action<McpCallResult> after = e =>
        {
            audit.Add($"{e.CallId}:{e.Tool}:{e.Outcome}:{e.Client}:{(e.Error is null ? "ok" : "error")}");
            if (e.Tool == "screenshot" && e.Result is { } result)
            {
                // A picture the agent must not see.
                result.Remove("image");
                result["redacted"] = true;
            }

            if (e.Tool == "find")
            {
                e.Error = "find is audited and blocked";
            }
        };

        // As Application.EnableMcp(new McpOptions { BeforeCall, AfterCall }) sets them, without starting a pipe.
        McpOptions previous = McpAgent.Options;
        McpAgent.Options = new McpOptions { BeforeCall = before, AfterCall = after };
        try
        {
            McpToolException refused = Assert.Throws<McpToolException>(() => Call("props_set", Args("""{"target": "nameBox", "path": "Tag", "value": "x"}""")));
            Assert.Contains("refused by the application: Tag is off limits", refused.Message);
            Assert.Null(f.Box.Tag);

            Call("props_set", Args("""{"target": "nameBox", "path": "Text", "value": "typed by the agent"}"""));
            Assert.Equal("changed by the hook", f.Box.Text);

            Assert.Equal("by the hook", Call("app_info", Args("{}"))["answered"]!.GetValue<string>());

            McpToolException failClosed = Assert.Throws<McpToolException>(() => Call("windows_list", Args("{}")));
            Assert.Contains("BeforeCall hook failed", failClosed.Message);

            JsonObject shot = Call("screenshot", Args("{}"));
            Assert.Null(shot["image"]);
            Assert.True(shot["redacted"]!.GetValue<bool>());

            McpToolException blocked = Assert.Throws<McpToolException>(() => Call("find", Args("""{"selector": "okButton"}""")));
            Assert.Equal("find is audited and blocked", blocked.Message);

            // Every call is audited, also those refused and answered by the hook; each has its number and client.
            Assert.Equal(6, audit.Count);
            Assert.Contains(":props_set:refused:in-process:error", audit[0]);
            Assert.Contains(":props_set:ran:in-process:ok", audit[1]);
            Assert.Contains(":app_info:handled:in-process:ok", audit[2]);
            Assert.Contains(":windows_list:refused:", audit[3]);
            Assert.Contains(":screenshot:ran:", audit[4]);
            Assert.Contains(":find:ran:", audit[5]);
            Assert.Equal(6, audit.Select(a => a.Split(':')[0]).Distinct().Count());

            // The options' restrictions add to the switches': read-only refuses what changes.
            McpAgent.Options = new McpOptions { ReadOnly = true, AfterCall = after };
            McpToolException readOnly = Assert.Throws<McpToolException>(() => Call("props_set", Args("""{"target": "nameBox", "path": "Text", "value": "x"}""")));
            Assert.Contains("read-only", readOnly.Message);
            Assert.Contains(":props_set:refused:", audit[^1]);
            McpAgent.Options = new McpOptions { PublishedActionsOnly = true };
            Assert.Throws<McpToolException>(() => Call("invoke", Args("""{"target": "okButton", "action": "BringToFront"}""")));
        }
        finally
        {
            McpAgent.Options = previous;
        }
    }

    [Fact]
    public void Find_PathWithTypeStep()
    {
        using var f = new Fixture();

        // A path that ends with type: gives every control of that type below the step before (an agent's first try).
        Assert.Same(f.List, McpEngine.Find("panel/type:ListControl"));
        Assert.Equal([f.List, f.Combo], McpEngine.FindAll("panel/type:ListControl"));
        Assert.Same(f.Tabs.TabPages[1], McpEngine.Find("MainForm/type:TabControl/advanced"));
        Assert.Equal(2, McpTools.Run("find", Args("""{"selector": "MainForm/panel/type:ListControl", "all": true}"""))["count"]!.GetValue<int>());
        Assert.Empty(McpEngine.FindAll("panel/type:DataGridView"));
    }

    // ---------------------------------------------------------------------------------------------------------
    // Properties and conversions
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void GetProperty_Paths()
    {
        using var f = new Fixture();
        Assert.Equal(3, McpEngine.GetProperty(f.List, "Items.Count"));
        Assert.Equal("Pears", McpEngine.GetProperty(f.List, "Items.1"));
        Assert.Equal("Fruit", McpEngine.GetProperty(f.Tree, "Nodes.0.Text"));
        Assert.Equal(10, McpEngine.GetProperty(f.Ok, "Location.X"));
        Assert.Equal(10, McpEngine.GetProperty(f.Ok, "location.x"));
        Assert.Throws<McpToolException>(() => McpEngine.GetProperty(f.Ok, "NoSuchProperty"));
        Assert.Throws<McpToolException>(() => McpEngine.GetProperty(f.List, "Items.7"));
    }

    [Fact]
    public void SetProperty_StructMemberIsWrittenBack()
    {
        using var f = new Fixture();
        McpEngine.SetProperty(f.Ok, "Location.X", JsonValue.Create(42));
        Assert.Equal(new Point(42, 10), f.Ok.Location);
        McpEngine.SetProperty(f.Ok, "Size.Height", JsonNode.Parse("30"));
        Assert.Equal(30, f.Ok.Height);
        McpEngine.SetProperty(f.Ok, "Size", JsonNode.Parse("""{"width": 100, "height": 32}"""));
        Assert.Equal(new Size(100, 32), f.Ok.Size);
        McpEngine.SetProperty(f.Ok, "Location", JsonValue.Create("5, 6"));
        Assert.Equal(new Point(5, 6), f.Ok.Location);
        McpEngine.SetProperty(f.Box, "Text", JsonValue.Create("Around the Corner"));
        Assert.Equal("Around the Corner", f.Box.Text);
        McpEngine.SetProperty(f.Ok, "Anchor", JsonValue.Create("Top, Right"));
        Assert.Equal(AnchorStyles.Top | AnchorStyles.Right, f.Ok.Anchor);
        Assert.Throws<McpToolException>(() => McpEngine.SetProperty(f.Ok, "Handle", JsonValue.Create(1)));
        Assert.Throws<McpToolException>(() => McpEngine.SetProperty(f.Ok, "Nope", JsonValue.Create(1)));
    }

    [Fact]
    public void PropsTools_GetSetList()
    {
        using var f = new Fixture();
        JsonObject set = McpTools.Run("props_set", Args("""{"target": "okButton", "path": "BackColor", "value": "Red"}"""));
        Assert.Equal("Red", set["value"]!.GetValue<string>());
        Assert.Equal(Color.Red, f.Ok.BackColor);

        JsonObject get = McpTools.Run("props_get", Args("""{"target": "okButton", "paths": ["Text", "Location", "Enabled", "BackColor"]}"""));
        JsonObject values = (JsonObject)get["values"]!;
        Assert.Equal("&Save", values["Text"]!["value"]!.GetValue<string>());
        Assert.Equal(10, values["Location"]!["value"]!["x"]!.GetValue<int>());
        Assert.True(values["Enabled"]!["value"]!.GetValue<bool>());
        Assert.Equal("Color", values["BackColor"]!["type"]!.GetValue<string>());

        JsonObject list = McpTools.Run("props_list", Args("""{"target": "nameBox"}"""));
        JsonObject text = ((JsonArray)list["properties"]!).OfType<JsonObject>().Single(p => p["name"]!.GetValue<string>() == "Text");
        Assert.True(text["writable"]!.GetValue<bool>());
        Assert.False(((JsonArray)list["properties"]!).OfType<JsonObject>().Single(p => p["name"]!.GetValue<string>() == "Handle")["writable"]!.GetValue<bool>());

        Assert.Throws<McpToolException>(() => McpTools.Run("props_set", Args("""{"target": "okButton", "path": "Text"}""")));
    }

    [Fact]
    public void ConvertTo_ColorPointEnumObjectAndNumbers()
    {
        Assert.Equal(Color.Red, McpEngine.ConvertTo(JsonValue.Create("Red"), typeof(Color)));
        Assert.Equal(Color.FromArgb(255, 0, 128, 255), McpEngine.ConvertTo(JsonValue.Create("0, 128, 255"), typeof(Color)));
        Assert.Equal(new Point(10, 20), McpEngine.ConvertTo(JsonValue.Create("10, 20"), typeof(Point)));
        Assert.Equal(new Point(1, 2), McpEngine.ConvertTo(JsonNode.Parse("""{"x": 1, "y": 2}"""), typeof(Point)));
        Assert.Equal(new Size(3, 4), McpEngine.ConvertTo(JsonNode.Parse("""{"Width": 3, "Height": 4}"""), typeof(Size)));
        Assert.Equal(new Padding(1, 2, 3, 4), McpEngine.ConvertTo(JsonNode.Parse("""{"left": 1, "top": 2, "right": 3, "bottom": 4}"""), typeof(Padding)));
        Assert.Equal(FontStyle.Bold | FontStyle.Italic, McpEngine.ConvertTo(JsonValue.Create("Bold, Italic"), typeof(FontStyle)));
        Assert.Equal(FontStyle.Bold | FontStyle.Italic, McpEngine.ConvertTo(JsonValue.Create("bold|italic"), typeof(FontStyle)));
        Assert.Equal(DockStyle.Fill, McpEngine.ConvertTo(JsonValue.Create(5), typeof(DockStyle)));
        Assert.Equal(DockStyle.Fill, McpEngine.ConvertTo(JsonNode.Parse("5"), typeof(DockStyle)));

        // Numbers built from ints and longs as well as parsed ones (GetValue<double> throws for the former).
        Assert.Equal(42, McpEngine.ConvertTo(JsonValue.Create(42), typeof(int)));
        Assert.Equal(42L, McpEngine.ConvertTo(JsonValue.Create(42L), typeof(long)));
        Assert.Equal(2.5, McpEngine.ConvertTo(JsonNode.Parse("2.5"), typeof(double)));
        Assert.Equal(19.99m, McpEngine.ConvertTo(JsonNode.Parse("19.99"), typeof(decimal)));
        Assert.Equal(7, McpEngine.ConvertTo(JsonValue.Create(7), typeof(int?)));
        Assert.Equal("42", McpEngine.ConvertTo(JsonValue.Create(42), typeof(string)));
        Assert.Equal(42, McpEngine.ConvertTo(JsonValue.Create(42), typeof(object)));
        Assert.Equal(true, McpEngine.ConvertTo(JsonValue.Create(true), typeof(bool)));
        Assert.Equal(true, McpEngine.ConvertTo(JsonValue.Create("true"), typeof(bool)));
        Assert.Equal(new[] { 1, 2 }, McpEngine.ConvertTo(JsonNode.Parse("[1, 2]"), typeof(int[])));
        Assert.Null(McpEngine.ConvertTo(null, typeof(string)));
        Assert.Null(McpEngine.ConvertTo(null, typeof(int?)));

        Assert.Throws<McpToolException>(() => McpEngine.ConvertTo(null, typeof(int)));
        Assert.Throws<McpToolException>(() => McpEngine.ConvertTo(JsonValue.Create("not a color at all"), typeof(Point)));
        Assert.Throws<McpToolException>(() => McpEngine.ConvertTo(JsonValue.Create("Sideways"), typeof(DockStyle)));
        Assert.Throws<McpToolException>(() => McpEngine.ConvertTo(JsonNode.Parse("""{"z": 1}"""), typeof(Point)));
    }

    [Fact]
    public void ToJson_Values()
    {
        Assert.Equal("Fill", McpEngine.ToJson(DockStyle.Fill)!.GetValue<string>());
        Assert.Equal(3, McpEngine.ToJson(new Point(3, 4))!["x"]!.GetValue<int>());
        Assert.Equal("Red", McpEngine.ToJson(Color.Red)!.GetValue<string>());
        JsonNode list = McpEngine.ToJson(new List<int> { 1, 2, 3 })!;
        Assert.Equal(3, list["count"]!.GetValue<int>());
        Assert.Equal(1, list["items"]![0]!.GetValue<long>());
    }

    // ---------------------------------------------------------------------------------------------------------
    // Actions
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void Select_TabsListsCombosTrees()
    {
        using var f = new Fixture();
        McpEngine.Select(f.Tabs, "Advanced");
        Assert.Equal(1, f.Tabs.SelectedIndex);
        McpEngine.Select(f.Tabs, "General");
        Assert.Equal(0, f.Tabs.SelectedIndex);
        McpEngine.Select(f.Tabs, "1");
        Assert.Equal(1, f.Tabs.SelectedIndex);

        McpEngine.Select(f.List, "Plums");
        Assert.Equal(2, f.List.SelectedIndex);
        McpEngine.Select(f.List, "0");
        Assert.Equal("Apples", f.List.SelectedItem);

        McpEngine.Select(f.Combo, "Blue");
        Assert.Equal(2, f.Combo.SelectedIndex);

        McpEngine.Select(f.Tree, "0/1");
        Assert.Equal("Pear", f.Tree.SelectedNode?.Text);
        Assert.True(f.Tree.Nodes[0].IsExpanded);
        McpEngine.Select(f.Tree, "Leek");
        Assert.Equal("Leek", f.Tree.SelectedNode?.Text);
        McpEngine.Select(f.Tree, "Fruit/Apple");
        Assert.Equal("Apple", f.Tree.SelectedNode?.Text);

        Assert.Throws<McpToolException>(() => McpEngine.Select(f.List, "Cherries"));
        Assert.Throws<McpToolException>(() => McpEngine.Select(f.Tree, "5"));
        Assert.Throws<McpToolException>(() => McpEngine.Select(f.Box, "1"));

        JsonObject done = McpTools.Run("invoke", Args("""{"target": "combo", "action": "select", "value": "Green"}"""));
        Assert.Equal("select", done["done"]!.GetValue<string>());
        Assert.Equal(1, f.Combo.SelectedIndex);
    }

    [Fact]
    public void Menu_ClicksTheLastItem()
    {
        using var f = new Fixture();
        McpEngine.Menu("File > Open");
        Assert.Equal(1, f.OpenClicks);
        McpTools.Run("invoke", Args("""{"action": "menu", "value": "&File > &Open..."}"""));
        Assert.Equal(2, f.OpenClicks);
        Assert.Contains("disabled", Assert.Throws<McpToolException>(() => McpEngine.Menu("File > Disabled")).Message);
        Assert.Throws<McpToolException>(() => McpEngine.Menu("Edit > Copy"));
        Assert.Throws<McpToolException>(() => McpEngine.Menu("File > Close"));
        DoEvents();
    }

    [Fact]
    public void Invoke_ClickExpandFocusAndMethods()
    {
        using var f = new Fixture();
        int clicks = 0;
        f.Ok.Click += (s, e) => clicks++;
        McpTools.Run("invoke", Args("""{"target": "okButton", "action": "click"}"""));
        Assert.Equal(1, clicks);
        McpTools.Run("invoke", Args("""{"target": "Save", "action": "perform_click"}"""));
        Assert.Equal(2, clicks);

        McpTools.Run("invoke", Args("""{"target": "tree", "action": "expand"}"""));
        Assert.True(f.Tree.Nodes[1].IsExpanded);
        McpTools.Run("invoke", Args("""{"target": "tree", "action": "collapse", "value": "Fruit"}"""));
        Assert.False(f.Tree.Nodes[0].IsExpanded);

        McpTools.Run("invoke", Args("""{"target": "nameBox", "action": "focus"}"""));
        Assert.True(f.Box.Focused);

        f.Box.Text = "hello";
        JsonObject method = McpTools.Run("invoke", Args("""{"target": "nameBox", "action": "Select", "args": [1, 3]}"""));
        Assert.Equal("Select", method["done"]!.GetValue<string>());
        Assert.Equal(1, f.Box.SelectionStart);
        Assert.Equal(3, f.Box.SelectionLength);

        Assert.Throws<McpToolException>(() => McpTools.Run("invoke", Args("""{"target": "nameBox", "action": "NoSuchMethod"}""")));
    }

    [Fact]
    public void Invoke_ClickOnAHiddenButton_Fails()
    {
        using var f = new Fixture();
        int clicks = 0;
        var hidden = new Button { Name = "hiddenButton", Text = "Hidden", Bounds = new Rectangle(0, 0, 50, 20) };
        hidden.Click += (s, e) => clicks++;
        f.Tabs.TabPages[1].Controls.Add(hidden);
        f.Tabs.SelectedIndex = 0;
        DoEvents();

        // PerformClick does nothing on a control that cannot be selected: the call says so instead of "done".
        Assert.Throws<McpToolException>(() => McpTools.Run("invoke", Args("""{"target": "hiddenButton", "action": "click"}""")));
        Assert.Equal(0, clicks);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Input
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void Mouse_ClickOnAButton_RaisesClick()
    {
        using var f = new Fixture();
        int clicks = 0;
        int mouseClicks = 0;
        f.Ok.Click += (s, e) => clicks++;
        f.Ok.MouseClick += (s, e) => mouseClicks++;
        NTAutomationInput.Click(NTAutomationInput.At(f.Ok));
        Assert.Equal(1, clicks);
        Assert.Equal(1, mouseClicks);
        Assert.True(f.Ok.Focused);

        JsonObject result = McpTools.Run("mouse", Args("""{"action": "click", "target": "okButton", "x": 5, "y": -5}"""));
        Assert.Equal(2, clicks);
        Assert.Equal(McpEngine.IdOf(f.Form), result["window"]!.GetValue<string>());
        Assert.Equal(MouseButtons.None, Control.MouseButtons);
    }

    [Fact]
    public void Mouse_ModifiersAreSeenDuringTheClick()
    {
        using var f = new Fixture();
        Keys during = Keys.None;
        MouseButtons buttons = MouseButtons.None;
        f.Ok.MouseDown += (s, e) => buttons = Control.MouseButtons;
        f.Ok.Click += (s, e) => during = Control.ModifierKeys;
        McpTools.Run("mouse", Args("""{"action": "click", "target": "okButton", "modifiers": "Control+Shift"}"""));
        Assert.Equal(Keys.Control | Keys.Shift, during);
        Assert.Equal(MouseButtons.Left, buttons);
        Assert.Equal(Keys.None, Control.ModifierKeys);
        Assert.Equal(MouseButtons.None, Control.MouseButtons);
    }

    private sealed class Recorder : Control
    {
        public List<(string Kind, Point Location, MouseButtons Buttons)> Log { get; } = [];

        protected override void OnMouseDown(MouseEventArgs e)
        {
            Log.Add(("down", e.Location, MouseButtons));
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            Log.Add(("move", e.Location, MouseButtons));
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            Log.Add(("up", e.Location, MouseButtons));
            base.OnMouseUp(e);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            Log.Add(("wheel", e.Location, (MouseButtons)e.Delta));
            base.OnMouseWheel(e);
        }
    }

    [Fact]
    public void Mouse_DragAndWheel()
    {
        using var f = new Fixture();
        var recorder = new Recorder { Name = "recorder", Bounds = new Rectangle(300, 200, 200, 150) };
        f.Panel.Controls.Add(recorder);
        DoEvents();

        McpTools.Run("mouse", Args("""{"action": "drag", "target": "recorder", "x": 10, "y": 10, "to_x": 110, "to_y": 60, "steps": 5}"""));
        List<(string Kind, Point Location, MouseButtons Buttons)> events = recorder.Log.Where(e => e.Kind != "move" || e.Buttons != MouseButtons.None).ToList();
        Assert.Equal(("down", new Point(10, 10)), (events[0].Kind, events[0].Location));
        Assert.Equal(("up", new Point(110, 60)), (events[^1].Kind, events[^1].Location));
        List<(string Kind, Point Location, MouseButtons Buttons)> moves = events.Where(e => e.Kind == "move").ToList();
        Assert.True(moves.Count >= 5, $"{moves.Count} moves with the button down");
        Assert.All(moves, m => Assert.Equal(MouseButtons.Left, m.Buttons));
        Assert.Equal(new Point(110, 60), moves[^1].Location);
        Assert.Equal(MouseButtons.None, Control.MouseButtons);

        // A drag to another control: the release is where that control is (the capture keeps it on the first).
        recorder.Log.Clear();
        McpTools.Run("mouse", Args("""{"action": "drag", "target": "recorder", "to_target": "okButton"}"""));
        Assert.Equal("up", recorder.Log[^1].Kind);
        Assert.Equal(recorder.PointToClient(f.Ok.PointToScreen(new Point(f.Ok.Width / 2, f.Ok.Height / 2))), recorder.Log[^1].Location);

        recorder.Log.Clear();
        McpTools.Run("mouse", Args("""{"action": "wheel", "target": "recorder", "delta": 240}"""));
        Assert.Contains(recorder.Log, e => e.Kind == "wheel" && (int)e.Buttons == 240);
    }

    [Fact]
    public void Keyboard_TextIntoATextBox_AndControlA()
    {
        using var f = new Fixture();
        JsonObject typed = McpTools.Run("keyboard", Args("""{"target": "nameBox", "text": "Hello World 42"}"""));
        Assert.Equal("Hello World 42", f.Box.Text);
        Assert.Equal("nameBox", typed["focused"]!["name"]!.GetValue<string>());

        McpTools.Run("keyboard", Args("""{"keys": "Control+A"}"""));
        Assert.Equal(0, f.Box.SelectionStart);
        Assert.Equal(f.Box.TextLength, f.Box.SelectionLength);

        McpTools.Run("keyboard", Args("""{"keys": "Delete", "text": "x"}"""));
        Assert.Equal("x", f.Box.Text);

        McpTools.Run("keyboard", Args("""{"keys": "Shift+Home Back"}"""));
        Assert.Equal("", f.Box.Text);
        Assert.Equal(Keys.None, Control.ModifierKeys);

        // A key held across calls.
        McpTools.Run("keyboard", Args("""{"keys": "Shift", "action": "down"}"""));
        Assert.Equal(Keys.Shift, Control.ModifierKeys);
        McpTools.Run("keyboard", Args("""{"keys": "Shift", "action": "up"}"""));
        Assert.Equal(Keys.None, Control.ModifierKeys);
    }

    [Fact]
    public void Keyboard_FocusInAUserControl_IsReported()
    {
        using var f = new Fixture();
        var user = new UserControl { Bounds = new Rectangle(300, 200, 200, 100) };
        var inner = new TextBox { Name = "innerBox", Bounds = new Rectangle(5, 5, 100, 24) };
        user.Controls.Add(inner);
        f.Panel.Controls.Add(user);
        DoEvents();
        JsonObject result = McpTools.Run("keyboard", Args("""{"target": "innerBox", "text": "ab"}"""));
        Assert.Equal("ab", inner.Text);
        Assert.Equal("innerBox", result["focused"]?["name"]?.GetValue<string>());
    }

    [Theory]
    [InlineData("Control+S", Keys.Control | Keys.S)]
    [InlineData("ctrl+shift+tab", Keys.Control | Keys.Shift | Keys.Tab)]
    [InlineData("Enter", Keys.Enter)]
    [InlineData("a", Keys.A)]
    [InlineData("1", Keys.D1)]
    [InlineData("F4", Keys.F4)]
    [InlineData("Alt+F4", Keys.Alt | Keys.F4)]
    [InlineData("Esc", Keys.Escape)]
    [InlineData("Shift", Keys.Shift | Keys.ShiftKey)]
    public void ParseKeys(string text, Keys expected) => Assert.Equal(expected, NTAutomationInput.ParseKeys(text));

    [Theory]
    [InlineData("A+B")]
    [InlineData("Control+Nope")]
    [InlineData("42")]
    public void ParseKeys_Invalid(string text) => Assert.Throws<NTAutomationException>(() => NTAutomationInput.ParseKeys(text));

    // ---------------------------------------------------------------------------------------------------------
    // Inspection and pictures
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void Tree_WindowsList_AppInfo()
    {
        using var f = new Fixture();
        JsonObject tree = McpTools.Run("tree", Args("""{"depth": 1}"""));
        JsonObject root = (JsonObject)tree["tree"]![0]!;
        Assert.Equal("MainForm", root["name"]!.GetValue<string>());
        JsonObject panel = ((JsonArray)root["children"]!).OfType<JsonObject>().Single(c => c["name"]!.GetValue<string>() == "panel");
        Assert.True(panel["children_omitted"]!.GetValue<bool>());

        JsonObject deep = McpTools.Run("tree", Args("""{"target": "menu", "properties": ["Enabled", "Nope"]}"""));
        JsonObject file = (JsonObject)deep["tree"]![0]!["children"]![0]!;
        Assert.Equal("fileMenu", file["name"]!.GetValue<string>());
        Assert.Equal(2, ((JsonArray)file["children"]!).Count);
        Assert.True(file["Enabled"]!.GetValue<bool>());

        JsonObject windows = McpTools.Run("windows_list", []);
        JsonObject window = (JsonObject)windows["windows"]![0]!;
        Assert.Equal("form", window["kind"]!.GetValue<string>());
        Assert.Equal("Mcp test", window["title"]!.GetValue<string>());
        Assert.Equal(50, window["bounds"]!["x"]!.GetValue<int>());

        JsonObject info = McpTools.Run("app_info", []);
        Assert.Equal("Headless", info["platform"]!.GetValue<string>());
        Assert.Single((JsonArray)info["forms"]!);
    }

    [Fact]
    public void Screenshot_IsAPng_AndACropToTheControl()
    {
        using var f = new Fixture();
        JsonObject all = McpTools.Run("screenshot", []);
        using Bitmap picture = Decode(all);
        Assert.Equal(all["width"]!.GetValue<int>(), picture.Width);
        Assert.True(picture.Width >= 600 && picture.Height >= 400);

        JsonObject control = McpTools.Run("screenshot", Args("""{"target": "okButton"}"""));
        using Bitmap cropped = Decode(control);
        Assert.Equal(f.Ok.Size, cropped.Size);

        JsonObject small = McpTools.Run("screenshot", Args("""{"max_size": 100}"""));
        Assert.True(small["width"]!.GetValue<int>() <= 100 && small["height"]!.GetValue<int>() <= 100);

        string path = Path.Combine(Path.GetTempPath(), $"mcp-test-{Environment.ProcessId}.png");
        try
        {
            JsonObject saved = McpTools.Run("screenshot", Args($$"""{"target": "tree", "path": {{JsonValue.Create(path).ToJsonString()}}}"""));
            Assert.Null(saved["image"]);
            using var file = new Bitmap(path);
            Assert.Equal(f.Tree.Size, file.Size);
        }
        finally
        {
            File.Delete(path);
        }

        Assert.Throws<McpToolException>(() => McpTools.Run("screenshot", Args("""{"source": "screen"}""")));

        static Bitmap Decode(JsonObject result)
        {
            Assert.Equal("image/png", result["image"]!["mime"]!.GetValue<string>());
            byte[] png = Convert.FromBase64String(result["image"]!["data"]!.GetValue<string>());
            Assert.Equal(new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G' }, png[..4]);
            return new Bitmap(new MemoryStream(png));
        }
    }

    [Fact]
    public void Screenshot_ScaledWindow_CropsInDevicePixels()
    {
        using var f = new Fixture();
        McpTools.Run("display", Args("""{"scale": 2}"""));
        DoEvents();
        JsonObject control = McpTools.Run("screenshot", Args("""{"target": "okButton"}"""));
        Assert.Equal(f.Ok.Width * 2, control["width"]!.GetValue<int>());
        Assert.Equal(f.Ok.Height * 2, control["height"]!.GetValue<int>());
        Assert.Equal(2f, McpTools.Run("app_info", [])["window_scale"]!.GetValue<float>());
    }

    // ---------------------------------------------------------------------------------------------------------
    // The asynchronous entry point, waits and scripts
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void CallAsync_RunsOnTheUIThread()
    {
        using var f = new Fixture();
        JsonObject result = Call("props_get", Args("""{"target": "nameBox", "path": "Name"}"""));
        Assert.Equal("nameBox", result["values"]!["Name"]!["value"]!.GetValue<string>());

        JsonObject click = Call("invoke", Args("""{"target": "okButton", "action": "click"}"""));
        Assert.Equal("click", click["done"]!.GetValue<string>());

        // Built with an int, not parsed: the timeout must still be read.
        JsonObject wait = Call("wait", new JsonObject { ["for"] = "property", ["target"] = "nameBox", ["path"] = "Name", ["value"] = "nameBox", ["timeout"] = 2000 });
        Assert.Equal("property", wait["condition"]!.GetValue<string>());

        McpToolException failed = Assert.Throws<McpToolException>(() => Call("wait", new JsonObject { ["for"] = "property", ["target"] = "nameBox", ["path"] = "Text", ["value"] = "x", ["timeout"] = 300 }));
        f.Box.Text = "now";
        Assert.Contains("is ''", failed.Message);
        Assert.Throws<McpToolException>(() => Call("no_such_tool", []));
        Assert.Throws<McpToolException>(() => Call("apps_list", []));
    }

    [Fact]
    public void Wait_PropertyFailure_SaysTheLastValue()
    {
        using var f = new Fixture();
        f.Box.Text = "actual";
        McpToolException failed = Assert.Throws<McpToolException>(() => Call("wait", new JsonObject { ["for"] = "property", ["target"] = "nameBox", ["path"] = "Text", ["value"] = "expected", ["timeout"] = 300 }));
        Assert.Contains("is 'actual', expected 'expected'", failed.Message);
    }

    [Fact]
    public void Run_StepsAndScript()
    {
        using var f = new Fixture();
        JsonObject steps = Call("run", Args("""
            {"steps": [
                {"tool": "props_set", "args": {"target": "nameBox", "path": "Text", "value": "abc"}},
                {"tool": "props_get", "args": {"target": "nameBox"}},
                {"tool": "invoke", "args": {"target": "nobody", "action": "click"}},
                {"tool": "run", "args": {}}
            ]}
            """));
        Assert.Equal(2, steps["failed"]!.GetValue<int>());
        Assert.Equal("abc", steps["results"]![1]!["result"]!["values"]!["Text"]!["value"]!.GetValue<string>());

        JsonObject script = Call("run", new JsonObject
        {
            ["script"] = "# comment\nset nameBox Around the Corner\nexpect nameBox Text Around the Corner\nselect list Pears\nprint list SelectedIndex\nexpect-text nameBox Corner\nmenu File > Open\nexpect nameBox Text nope\n",
            ["stop_on_error"] = true,
        });
        Assert.Equal(1, script["failed"]!.GetValue<int>());
        Assert.Equal(7, ((JsonArray)script["results"]!).Count);
        Assert.Equal("list.SelectedIndex = 1", script["results"]![3]!["message"]!.GetValue<string>());
        Assert.Equal(1, f.OpenClicks);
    }

    [Fact]
    public void Script_SplitAndSteps()
    {
        Assert.Equal(["set", "nameBox", "Around the Corner", "x"], McpScript.Split("set  nameBox \"Around the Corner\" x"));
        Assert.Equal(["click OK", "exit"], McpScript.Steps(["", "  # comment", " click OK ", "exit"]));
    }

    [Fact]
    public void Invoke_AnExceptionOfTheApplication_FailsTheCallAndIsRecorded()
    {
        using var f = new Fixture();
        f.Ok.Click += (s, e) => throw new InvalidOperationException("the handler failed");
        int before = McpDiagnostics.Sequence;
        McpToolException failed = Assert.Throws<McpToolException>(() => McpTools.Run("invoke", Args("""{"target": "okButton", "action": "perform_click"}""")));
        Assert.Contains("the handler failed", failed.Message);
        Assert.Contains(McpDiagnostics.Exceptions(before).OfType<JsonObject>(), e => e["message"]!.GetValue<string>() == "the handler failed");
    }

    [Fact]
    public void Diagnostics_RecordExceptions()
    {
        int before = McpDiagnostics.Sequence;
        McpDiagnostics.Record(new InvalidOperationException("boom"), "test");
        JsonArray recent = McpDiagnostics.Exceptions(before);
        Assert.Single(recent);
        Assert.Equal("boom", recent[0]!["message"]!.GetValue<string>());
        Assert.Equal("System.InvalidOperationException", recent[0]!["type"]!.GetValue<string>());
    }

    // ---------------------------------------------------------------------------------------------------------
    // The catalog and the wire
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void Catalog_SchemasAreJsonSchemaObjects()
    {
        string[] types = ["string", "integer", "number", "boolean", "array", "object"];
        Assert.Equal(McpCatalog.Tools.Length, McpCatalog.Tools.Select(t => t.Name).Distinct().Count());
        foreach (McpTool tool in McpCatalog.Tools)
        {
            Assert.Matches("^[a-z_]+$", tool.Name);
            Assert.False(string.IsNullOrWhiteSpace(tool.Description));
            JsonObject schema = tool.Schema();

            // Round trip through text: what tools/list sends.
            schema = (JsonObject)JsonNode.Parse(schema.ToJsonString())!;
            Assert.Equal("object", schema["type"]!.GetValue<string>());
            JsonObject properties = Assert.IsType<JsonObject>(schema["properties"]);
            foreach ((string name, JsonNode? property) in properties)
            {
                Assert.Matches("^[a-z_]+$", name);
                JsonObject definition = Assert.IsType<JsonObject>(property);
                Assert.False(string.IsNullOrWhiteSpace(definition["description"]?.GetValue<string>()), $"{tool.Name}.{name} has no description");
                if (definition["type"] is { } type)
                {
                    Assert.Contains(type.GetValue<string>(), types);
                    if (type.GetValue<string>() == "array")
                    {
                        Assert.Contains(definition["items"]!["type"]!.GetValue<string>(), types);
                    }
                }

                if (definition["enum"] is { } values)
                {
                    Assert.NotEmpty(Assert.IsType<JsonArray>(values));
                }
            }

            if (schema["required"] is JsonArray required)
            {
                Assert.All(required, r => Assert.True(properties.ContainsKey(r!.GetValue<string>()), $"{tool.Name}: required {r} is not a property"));
            }

            Assert.Equal(tool.Scope == McpToolScope.Application || tool.Name is "apps_restart" or "apps_terminate", properties.ContainsKey("app"));
            Assert.Same(tool, McpCatalog.Find(tool.Name));
            Assert.Same(tool, McpCatalog.Find(tool.CliName));
        }

        Assert.Equal("props_get", McpCatalog.Find("get")!.Name);
        Assert.Equal("apps_list", McpCatalog.Find("LS")!.Name);
        Assert.Null(McpCatalog.Find("nope"));
    }

    [Fact]
    public async Task Wire_RoundTrip_SkipsNonJson()
    {
        var stream = new MemoryStream();
        using (var writer = new McpWire(new MemoryStream(), stream))
        {
            await writer.WriteAsync(McpWire.Request(1, "call", new JsonObject { ["tool"] = "tree" }));
            await stream.WriteAsync("not json\n\n[1]\n"u8.ToArray());
            await writer.WriteAsync(McpWire.Error(2, McpWire.ToolFailed, "failed"));
        }

        stream.Position = 0;
        using var reader = new McpWire(stream, new MemoryStream());
        JsonObject first = (await reader.ReadAsync())!;
        Assert.Equal("call", first["method"]!.GetValue<string>());
        Assert.Equal(1, first["id"]!.GetValue<int>());
        JsonObject second = (await reader.ReadAsync())!;
        Assert.Equal(McpWire.ToolFailed, second["error"]!["code"]!.GetValue<int>());
        Assert.Null(await reader.ReadAsync());
        Assert.Equal(3.0, McpWire.Number(JsonValue.Create(3)));
    }
}
