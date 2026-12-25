// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Forms.Markup;
using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.Headless;
using System.Windows.Input;

namespace System.Windows.Forms.Tests;

/// <summary>ICommand on buttons and tool strip items, and on the button, link and actions columns of the grid.</summary>
public class CommandTests : HeadlessTest
{
    private sealed class TestCommand(Func<object?, bool>? canExecute = null) : ICommand
    {
        public event EventHandler? CanExecuteChanged;

        public List<object?> Executed { get; } = [];

        public List<object?> Asked { get; } = [];

        public int HandlerCount => CanExecuteChanged?.GetInvocationList().Length ?? 0;

        public bool CanExecute(object? parameter)
        {
            Asked.Add(parameter);
            return canExecute?.Invoke(parameter) ?? true;
        }

        public void Execute(object? parameter) => Executed.Add(parameter);

        public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }

    private sealed class Order : INotifyPropertyChanged
    {
        private bool _isOpen = true;

        public event PropertyChangedEventHandler? PropertyChanged;

        public int Id { get; init; }

        public bool IsOpen
        {
            get => _isOpen;
            set
            {
                _isOpen = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsOpen)));
            }
        }

        [Browsable(false)]
        public TestCommand? Cancel { get; init; }
    }

    private sealed class ViewModel
    {
        public ICommand? Save { get; set; } = new TestCommand();
    }

    // ---------------------------------------------------------------------------------------------------------
    // Buttons and tool strip items
    // ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void Command_BindsWithoutFormatting()
    {
        ViewModel model = new();
        using Form form = new();
        Button button = new();
        using ToolStripButton item = new();
        form.Controls.Add(button);
        button.DataBindings.Add("Command", model, "Save");
        item.DataBindings.Add("Command", model, "Save");
        form.Show();
        DoEvents();

        Assert.Same(model.Save, button.Command);
        Assert.Same(model.Save, item.Command);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CommandParameter_AsksCanExecuteAgain(bool toolStrip)
    {
        TestCommand command = new(p => p is "yes");
        using Button button = new();
        using ToolStripButton item = new();
        if (toolStrip)
        {
            item.Command = command;
        }
        else
        {
            button.Command = command;
        }

        bool Enabled() => toolStrip ? item.Enabled : button.Enabled;
        void Set(string value)
        {
            if (toolStrip)
            {
                item.CommandParameter = value;
            }
            else
            {
                button.CommandParameter = value;
            }
        }

        Assert.False(Enabled());
        Set("yes");
        Assert.True(Enabled());
        Set("no");
        Assert.False(Enabled());
    }

    [Fact]
    public void Dispose_ReleasesTheCommand()
    {
        TestCommand command = new();
        Form form = new();
        ToolStrip strip = new();
        strip.Items.Add(new ToolStripButton { Command = command });
        form.Controls.Add(strip);
        form.Controls.Add(new Button { Command = command });
        form.Controls.Add(new CheckBox { Command = command });
        form.Show();
        DoEvents();
        Assert.Equal(3, command.HandlerCount);

        form.Dispose();
        Assert.Equal(0, command.HandlerCount);
    }

    [Fact]
    public void CanExecuteChanged_OnAWorkerThread_IsHandledOnTheUIThread()
    {
        bool allowed = true;
        TestCommand command = new(_ => allowed);
        using Form form = new();
        Button button = new() { Command = command };
        form.Controls.Add(button);
        form.Show();
        DoEvents();

        Thread? handledOn = null;
        button.EnabledChanged += (s, e) => handledOn = Thread.CurrentThread;
        allowed = false;
        RunOnWorker(command.RaiseCanExecuteChanged);
        Assert.True(button.Enabled);
        DoEvents();
        Assert.False(button.Enabled);
        Assert.Same(Thread.CurrentThread, handledOn);

        // The command is removed before the UI thread handles the change: Enabled is what it was without a command.
        RunOnWorker(command.RaiseCanExecuteChanged);
        button.Command = null;
        DoEvents();
        Assert.True(button.Enabled);
    }

    private static void RunOnWorker(Action action)
    {
        Thread thread = new(() => action());
        thread.Start();
        thread.Join();
    }

    [Fact]
    public void Markup_BindCommand_OnToolStripItems()
    {
        ViewModel model = new(), other = new();
        ToolStripMenuItem menu = new("File"), save = new("Save");
        ToolStripButton button = new("Save"), fixedSource = new("Other");
        save.BindCommand((ViewModel m) => m.Save, parameter: 5);
        menu.DropDownItems.Add(save);
        button.BindCommand("Save");
        fixedSource.BindCommand("Save", source: other);

        using Form form = new();
        ToolStrip strip = new();
        strip.Items.AddRange([menu, button, fixedSource]);
        form.Controls.Add(strip);
        form.DataContext = model;
        form.Show();
        DoEvents();
        Assert.Same(model.Save, save.Command);
        Assert.Equal(5, save.CommandParameter);
        Assert.Same(model.Save, button.Command);
        Assert.Same(other.Save, fixedSource.Command);

        ViewModel next = new();
        form.DataContext = next;
        Assert.Same(next.Save, save.Command);
        Assert.Same(next.Save, button.Command);
        Assert.Same(other.Save, fixedSource.Command);

        strip.Items.Remove(button);
        Assert.Null(button.Command);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Grid columns
    // ---------------------------------------------------------------------------------------------------------

    private static (Form Form, DataGridView Grid) Create(object? source, params DataGridViewColumn[] columns)
    {
        Form form = new()
        {
            FormBorderStyle = FormBorderStyle.None,
            StartPosition = FormStartPosition.Manual,
            ClientSize = new Size(500, 260),
        };

        DataGridView grid = new()
        {
            Dock = DockStyle.Fill,
            AutoGenerateColumns = false,
            AllowUserToAddRows = false,
            RowHeadersVisible = false,
        };
        grid.Columns.AddRange(columns);
        grid.DataSource = source;
        form.Controls.Add(grid);
        form.Show();
        grid.Focus();
        DoEvents();
        return (form, grid);
    }

    private static DataGridViewColumn Column(string kind) => kind == "button"
        ? new DataGridViewButtonColumn { Text = "Ship", UseColumnTextForButtonValue = true }
        : new DataGridViewLinkColumn { Text = "Ship", UseColumnTextForLinkValue = true };

    private static void Set(DataGridViewColumn column, ICommand? command = null, string commandMember = "", string parameterMember = "", string enabledMember = "")
    {
        if (column is DataGridViewButtonColumn button)
        {
            (button.Command, button.CommandMember, button.CommandParameterMember, button.EnabledMember) = (command, commandMember, parameterMember, enabledMember);
        }
        else
        {
            DataGridViewLinkColumn link = (DataGridViewLinkColumn)column;
            (link.Command, link.CommandMember, link.CommandParameterMember, link.EnabledMember) = (command, commandMember, parameterMember, enabledMember);
        }
    }

    private static void ClickContent(Form form, DataGridView grid, int column, int row)
    {
        Rectangle cell = grid.GetCellDisplayRectangle(column, row, cutOverflow: false);
        Rectangle content = grid.Rows[row].Cells[column].ContentBounds;
        HeadlessWindow window = WindowOf(form);
        window.Click(cell.X + content.X + 4, cell.Y + content.Y + content.Height / 2);
        DoEvents();
    }

    [Theory]
    [InlineData("button")]
    [InlineData("link")]
    public void Column_Command_GetsTheRow_AfterTheEvent(string kind)
    {
        BindingList<Order> orders = [new() { Id = 1 }, new() { Id = 2 }, new() { Id = 3 }];
        TestCommand command = new(p => ((Order)p!).Id != 2);
        DataGridViewColumn column = Column(kind);
        Set(column, command);
        (Form form, DataGridView grid) = Create(orders, column);
        using (form)
        {
            List<(int Row, int Executed)> clicks = [];
            grid.CellContentClick += (s, e) => clicks.Add((e.RowIndex, command.Executed.Count));

            ClickContent(form, grid, 0, 0);
            Assert.Equal([(0, 0)], clicks);
            Assert.Equal([orders[0]], command.Executed);

            // The command cannot run for the second row: neither the event nor the command.
            ClickContent(form, grid, 0, 1);
            Assert.Single(clicks);
            Assert.Single(command.Executed);

            // The keyboard does the same.
            foreach (int row in new[] { 1, 2 })
            {
                grid.CurrentCell = grid[0, row];
                WindowOf(form).KeyPress(Keys.Space);
                DoEvents();
            }

            Assert.Equal([(0, 0), (2, 1)], clicks);
            Assert.Equal([orders[0], orders[2]], command.Executed);
            if (grid[0, 1] is DataGridViewLinkCell link)
            {
                Assert.False(link.LinkVisited);
                Assert.True(((DataGridViewLinkCell)grid[0, 2]).LinkVisited);
            }

            Assert.True((grid[0, 1].AccessibilityObject.State & AccessibleStates.Unavailable) != 0);
            Assert.True((grid[0, 2].AccessibilityObject.State & AccessibleStates.Unavailable) == 0);
        }
    }

    [Theory]
    [InlineData("button")]
    [InlineData("link")]
    public void Column_Members_ReadTheRow(string kind)
    {
        TestCommand unused = new();
        BindingList<Order> orders = [new() { Id = 1, Cancel = new() }, new() { Id = 2, Cancel = new() }, new() { Id = 3 }];
        DataGridViewColumn column = Column(kind);
        Set(column, unused, nameof(Order.Cancel), nameof(Order.Id), nameof(Order.IsOpen));
        (Form form, DataGridView grid) = Create(orders, column);
        using (form)
        {
            ClickContent(form, grid, 0, 0);
            ClickContent(form, grid, 0, 1);
            ClickContent(form, grid, 0, 2); // no command in this row
            Assert.Equal([1], orders[0].Cancel!.Executed);
            Assert.Equal([2], orders[1].Cancel!.Executed);
            Assert.Empty(unused.Executed);

            orders[1].IsOpen = false;
            DoEvents();
            ClickContent(form, grid, 0, 1);
            Assert.Single(orders[1].Cancel!.Executed);
        }
    }

    [Fact]
    public void Column_ClickHandlerThatMovesTheRow_StillRunsTheCommandOfTheClickedRow()
    {
        BindingList<Order> orders = [new() { Id = 1 }, new() { Id = 2 }];
        Order first = orders[0];
        TestCommand command = new();
        DataGridViewColumn column = Column("button");
        Set(column, command);
        (Form form, DataGridView grid) = Create(orders, column);
        using (form)
        {
            grid.CellContentClick += (s, e) => orders.Insert(0, new Order { Id = 0 });
            ClickContent(form, grid, 0, 0);
            Assert.Equal([first], command.Executed);
        }
    }

    [Fact]
    public void Column_AsksOnlyForRowsOnScreen_AndRepaintsOnChanges()
    {
        BindingList<Order> orders = [.. Enumerable.Range(0, 2000).Select(i => new Order { Id = i, Cancel = new(_ => i != 1) })];
        bool allowed = true;
        TestCommand command = new(_ => allowed);
        DataGridViewButtonColumn shared = (DataGridViewButtonColumn)Column("button"), own = (DataGridViewButtonColumn)Column("button");
        shared.Command = command;
        own.CommandMember = nameof(Order.Cancel);
        (Form form, DataGridView grid) = Create(orders, shared, own);
        using (form)
        {
            Assert.InRange(command.Asked.Distinct().Count(), 1, 20);
            Assert.Equal(1, command.HandlerCount);

            Assert.True(TextColorCount(form, grid, 0, 0) > 0);
            allowed = false;
            RunOnWorker(command.RaiseCanExecuteChanged);
            DoEvents();
            Assert.Equal(0, TextColorCount(form, grid, 0, 0));
            Assert.Equal(0, TextColorCount(form, grid, 1, 1));
            Assert.True(TextColorCount(form, grid, 1, 0) > 0);

            // Scrolled over the whole list, the grid does not keep listening to every row's command.
            for (int row = 0; row < orders.Count; row += 8)
            {
                grid.FirstDisplayedScrollingRowIndex = row;
                DoEvents();
            }

            Assert.InRange(orders.Sum(o => o.Cancel!.HandlerCount), 1, 200);

            grid.Columns.Remove(own);
            Assert.Equal(0, orders.Sum(o => o.Cancel!.HandlerCount));
        }

        Assert.Equal(0, command.HandlerCount);
    }

    // Nearly black pixels: the text of an enabled button.
    private static int TextColorCount(Form form, DataGridView grid, int column, int row)
    {
        Bitmap surface = Snapshot(form, "command-columns");
        Rectangle cell = Rectangle.Inflate(grid.GetCellDisplayRectangle(column, row, cutOverflow: true), -8, -5);
        int count = 0;
        for (int y = cell.Top; y < cell.Bottom; y++)
        {
            for (int x = cell.Left; x < cell.Right; x++)
            {
                Color color = surface.GetPixel(x, y);
                if (color.R < 60 && color.G < 60 && color.B < 60)
                {
                    count++;
                }
            }
        }

        return count;
    }

    [Fact]
    public void Column_WithoutDataSource_UsesTheCellsOfTheRow()
    {
        TestCommand command = new();
        DataGridViewButtonColumn column = (DataGridViewButtonColumn)Column("button");
        column.Command = command;
        column.EnabledMember = "Open";
        (Form form, DataGridView grid) = Create(null, column, new DataGridViewCheckBoxColumn { Name = "Open" }, new DataGridViewTextBoxColumn { Name = "Id" });
        using (form)
        {
            grid.Rows.Add(null, true, "a");
            grid.Rows.Add(null, false, "b");
            DoEvents();
            ClickContent(form, grid, 0, 0);
            ClickContent(form, grid, 0, 1);
            Assert.Equal([grid.Rows[0]], command.Executed);

            column.CommandParameterMember = "Id";
            grid[1, 1].Value = true;
            DoEvents();
            ClickContent(form, grid, 0, 1);
            Assert.Equal([grid.Rows[0], "b"], command.Executed);
        }
    }

    [Fact]
    public void Columns_CloneTheCommands_AndHaveDefaults()
    {
        TestCommand command = new();
        foreach (string kind in new[] { "button", "link" })
        {
            DataGridViewColumn column = Column(kind);
            Assert.Null(TypeDescriptor.GetProperties(column)["Command"]!.GetValue(column));
            Assert.False(TypeDescriptor.GetProperties(column)["CommandMember"]!.ShouldSerializeValue(column));
            Set(column, command, "A", "B", "C");
            object clone = column.Clone();
            PropertyDescriptorCollection properties = TypeDescriptor.GetProperties(clone);
            Assert.Same(command, properties["Command"]!.GetValue(clone));
            Assert.Equal(["A", "B", "C"], new[] { "CommandMember", "CommandParameterMember", "EnabledMember" }.Select(n => properties[n]!.GetValue(clone)));
        }

        using DataGridViewActionsColumn actions = new();
        actions.Actions.Add(new CardAction { Command = command, CommandMember = "A", CommandParameterMember = "B", EnabledMember = "C", VisibleMember = "D" });
        using DataGridViewActionsColumn copy = (DataGridViewActionsColumn)actions.Clone();
        CardAction action = copy.Actions[0];
        Assert.Same(command, action.Command);
        Assert.Equal(("A", "B", "C", "D"), (action.CommandMember, action.CommandParameterMember, action.EnabledMember, action.VisibleMember));
        action.CommandMember = "";
        Assert.Equal("A", actions.Actions[0].CommandMember);
    }

    [Fact]
    public void ActionsColumn_Commands()
    {
        BindingList<Order> orders = [new() { Id = 1, Cancel = new() }, new() { Id = 2, Cancel = new(_ => false) }, new() { Id = 3, IsOpen = false, Cancel = new() }];
        TestCommand view = new();
        DataGridViewActionsColumn column = new() { Width = 200 };
        column.Actions.Add(new CardAction { Name = "cancel", Text = "Cancel", CommandMember = "Cancel", CommandParameterMember = "Id", VisibleMember = "IsOpen" });
        column.Actions.Add(new CardAction { Name = "view", Text = "View", Command = view });
        List<string> clicks = [];
        column.ActionClick += (s, e) => clicks.Add($"{e.Action.Name} {e.RowIndex} {view.Executed.Count}");
        (Form form, DataGridView grid) = Create(orders, column);
        using (form)
        {
            string[] Roles(int row) => [.. Enumerable.Range(0, 200).Select(x => ((DataGridViewVisualCell)grid[0, row]).HitTest(row, new Point(x, grid.Rows[row].Height / 2))).OfType<string>().Distinct()];
            string cancel = column.Actions[0].Key, viewKey = column.Actions[1].Key;
            Assert.Equal([cancel, viewKey], Roles(0));
            Assert.Equal([viewKey], Roles(1)); // disabled
            Assert.Equal([viewKey], Roles(2)); // hidden: View is first

            // Enter runs the first action the row can run.
            foreach (int row in new[] { 0, 1, 2 })
            {
                grid.CurrentCell = grid[0, row];
                WindowOf(form).KeyPress(Keys.Enter);
                DoEvents();
            }

            Assert.Equal(["cancel 0 0", "view 1 0", "view 2 1"], clicks);
            Assert.Equal([1], orders[0].Cancel!.Executed);
            Assert.Equal([orders[1], orders[2]], view.Executed);
            Assert.False(((IGridVisualColumn)column).Activate((DataGridViewVisualCell)grid[0, 1], 1, cancel));

            // Only the actions of the row count for the overflow menu.
            column.Overflow = 1;
            Assert.Contains("overflow", Roles(0));
            Assert.DoesNotContain("overflow", Roles(2));
            Snapshot(form, "command-actions");
        }

        Assert.Equal(0, view.HandlerCount);
    }

    // ---------------------------------------------------------------------------------------------------------
    // LinkLabel and the modern controls
    // ---------------------------------------------------------------------------------------------------------

    private static Form Show(Control control, Size size)
    {
        Form form = new() { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, ClientSize = size };
        control.Bounds = new Rectangle(Point.Empty, size);
        form.Controls.Add(control);
        form.Show();
        DoEvents();
        return form;
    }

    private static void ClickAt(Form form, Rectangle bounds)
    {
        WindowOf(form).Click(bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2);
        DoEvents();
    }

    [Fact]
    public void LinkLabel_Command_GetsTheLinkData()
    {
        TestCommand command = new(p => p is not "b");
        LinkLabel label = new() { Text = "First Second", Command = command };
        label.Links.Clear();
        label.Links.Add(0, 5, "a");
        label.Links.Add(6, 6, "b");
        List<object?> clicked = [];
        label.LinkClicked += (s, e) => clicked.Add(e.Link!.LinkData);
        using (Form form = Show(label, new Size(200, 30)))
        {
            void ClickLink(int index)
            {
                RectangleF bounds = label.Links[index].VisualRegion!.GetBounds(label.CreateGraphics());
                WindowOf(form).Click((int)bounds.X + 5, (int)(bounds.Y + bounds.Height / 2));
                DoEvents();
            }

            ClickLink(0);
            ClickLink(1); // disabled by its command
            Assert.Equal(["a"], clicked);
            Assert.Equal(["a"], command.Executed);

            label.CommandParameter = "c";
            DoEvents();
            ClickLink(1);
            Assert.Equal(["a", "c"], command.Executed);
        }

        Assert.Equal(0, command.HandlerCount);
    }

    [Fact]
    public void EmptyState_Commands()
    {
        bool allowed = false;
        TestCommand command = new(_ => allowed), secondary = new();
        EmptyState empty = new() { ActionText = "Create", ActionCommand = command, ActionCommandParameter = 1, SecondaryActionText = "Help", SecondaryActionCommand = secondary };
        int clicks = 0;
        empty.ActionClick += (s, e) => clicks += command.Executed.Count + 1;
        using (Form form = Show(empty, new Size(420, 220)))
        {
            Assert.False(empty.ActionButton.Enabled);
            allowed = true;
            command.RaiseCanExecuteChanged();
            ClickAt(form, empty.ActionButton.Bounds);
            ClickAt(form, empty.SecondaryActionButton.Bounds);
            Assert.Equal(1, clicks);
            Assert.Equal([1], command.Executed);
            Assert.Equal([null], secondary.Executed);
        }

        Assert.Equal(0, command.HandlerCount);
    }

    [Fact]
    public void ActionCard_Commands_UseTheDataContext()
    {
        Order order = new() { Id = 7, Cancel = new() };
        TestCommand view = new();
        ActionCard card = new() { Title = "Order", DataContext = order };
        card.Actions.Add(new CardAction { Text = "Cancel", CommandMember = "Cancel", CommandParameterMember = "Id", EnabledMember = "IsOpen" });
        card.Actions.Add(new CardAction { Text = "View", Command = view });
        using (Form form = Show(card, new Size(480, 108)))
        {
            ClickAt(form, card.GetActionBounds(0));
            ClickAt(form, card.GetActionBounds(1));
            Assert.Equal([7], order.Cancel!.Executed);
            Assert.Equal([order], view.Executed);

            order.IsOpen = false;
            DoEvents();
            ClickAt(form, card.GetActionBounds(0));
            Assert.Single(order.Cancel!.Executed);

            card.Actions[0].EnabledMember = "";
            card.Actions[0].VisibleMember = "IsOpen";
            DoEvents();
            Assert.True(card.GetActionBounds(0).IsEmpty);
            card.DataContext = null;
            DoEvents();
            ClickAt(form, card.GetActionBounds(1));
            Assert.Equal([order, card], view.Executed);
        }

        Assert.Equal(0, view.HandlerCount + order.Cancel!.HandlerCount);
    }

    [Fact]
    public void ActionCardList_Commands_GetTheRecord()
    {
        TestCommand command = new(p => ((Order)p!).Id != 1);
        BindingList<Order> orders = [new() { Id = 1 }, new() { Id = 2 }];
        ActionCardList list = new() { DataSource = orders };
        list.CardCreated += (s, e) => e.Card.Actions.Add(new CardAction { Text = "Run", Command = command });
        list.RefreshData();
        using (Form form = Show(list, new Size(500, 300)))
        {
            foreach (ActionCard card in list.Controls.OfType<ActionCard>().OrderBy(c => c.Top).ToList())
            {
                Rectangle button = card.GetActionBounds(0);
                ClickAt(form, new Rectangle(form.PointToClient(card.PointToScreen(button.Location)), button.Size));
            }

            Assert.Equal([orders[1]], command.Executed);
        }

        Assert.Equal(0, command.HandlerCount);
    }

    [Fact]
    public void CommandPalette_Commands()
    {
        bool allowed = false;
        TestCommand first = new(_ => allowed), second = new();
        using Form form = new() { ClientSize = new Size(700, 500), StartPosition = FormStartPosition.Manual };
        form.Show();
        form.Activate();
        using CommandPalette palette = new() { ShowRecent = false };
        palette.Commands.Add(new PaletteCommand { Text = "First", Command = first, CommandParameter = "p" });
        palette.Commands.Add(new PaletteCommand { Text = "Second", Command = second, Tag = "tag" });
        int raised = 0;
        palette.CommandExecuted += (s, e) => raised = first.Executed.Count + second.Executed.Count + 1;

        palette.Show();
        DoEvents();
        Assert.True(palette.VisibleRows[1].Selected); // the first one is disabled
        WindowOf(form).KeyPress(Keys.Enter);
        DoEvents();
        Assert.Equal(1, raised);
        Assert.Equal(["tag"], second.Executed);
        Assert.Equal(0, first.HandlerCount + second.HandlerCount);

        palette.Show();
        DoEvents();
        allowed = true;
        first.RaiseCanExecuteChanged();
        DoEvents();
        WindowOf(form).KeyPress(Keys.Up);
        WindowOf(form).KeyPress(Keys.Enter);
        DoEvents();
        Assert.Equal(["p"], first.Executed);
    }
}
