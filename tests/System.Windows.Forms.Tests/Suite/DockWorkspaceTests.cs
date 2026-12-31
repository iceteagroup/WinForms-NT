// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Windows.Forms.Automation;
using System.Windows.Forms.Platform.Headless;
using System.Windows.Forms.Suite;

namespace System.Windows.Forms.Tests.Suite;

/// <summary>The docking workspace: moving panes from code and with the mouse, keys, layouts, windows, automation.</summary>
public class DockWorkspaceTests : HeadlessTest
{
    private sealed class Host : Form
    {
        internal readonly DockWorkspace Workspace = new() { Name = "workspace", Dock = DockStyle.Fill };

        internal Host(int width = 900, int height = 600)
        {
            StartPosition = FormStartPosition.Manual;
            Location = new Point(100, 60);
            ClientSize = new Size(width, height);
            Controls.Add(Workspace);
        }

        internal DockPane Tool(string name, DockEdge edge = DockEdge.Left, DockPaneState state = DockPaneState.Docked)
        {
            DockPane pane = new(name, new TextBox { Multiline = true, Name = name + "Box", AccessibleName = name }) { Name = name, Edge = edge, State = state };
            Workspace.Panes.Add(pane);
            return pane;
        }

        internal DockPane Doc(string name) => Workspace.Panes.AddDocument(name, name, new TextBox { Multiline = true, Name = name + "Box", AccessibleName = name });

        internal DockPane this[string name] => Workspace.Panes[name]!;
    }

    private static Host Create(bool show = true)
    {
        Host host = new();
        host.Tool("files");
        host.Tool("search");
        host.Tool("log", DockEdge.Bottom);
        host.Tool("properties", DockEdge.Right);
        host.Doc("a");
        host.Doc("b");
        host.Doc("c");
        if (show)
        {
            host.Show();
            DoEvents();
        }

        return host;
    }

    private static HeadlessWindow Mouse(Control control, Point client, out Point surface)
    {
        Control top = control.TopLevelControl!;
        surface = control.NTClientOriginOnSurface + (Size)client;
        return WindowOf(top);
    }

    private static void Down(Control control, Point p, MouseButtons button = MouseButtons.Left)
    {
        HeadlessWindow window = Mouse(control, p, out Point s);
        window.MouseMove(s.X, s.Y);
        window.MouseDown(s.X, s.Y, button);
        DoEvents();
    }

    private static void Click(Control control, Point p, MouseButtons button = MouseButtons.Left)
    {
        Down(control, p, button);
        HeadlessWindow window = Mouse(control, p, out Point s);
        window.MouseUp(s.X, s.Y, button);
        DoEvents();
    }

    /// <summary>Moves the mouse to a screen point, as the window that has the capture gets it.</summary>
    private static void MoveTo(Control source, Point screen, bool up = false)
    {
        HeadlessWindow window = Mouse(source, source.PointToClient(screen), out Point s);
        window.MouseMove(s.X, s.Y);
        if (up)
        {
            // The window may have moved with the mouse.
            Mouse(source, source.PointToClient(screen), out s);
            window.MouseUp(s.X, s.Y, MouseButtons.Left);
        }

        DoEvents();
    }

    private static void KeyDown(Control top, Keys keys)
    {
        Platform.ModifierKeys = keys & Keys.Modifiers;
        WindowOf(top).Sink.OnKeyDown(keys, repeat: false);
        Platform.ModifierKeys = Keys.None;
        DoEvents();
    }

    private static void KeyUp(Control top, Keys keys)
    {
        Platform.ModifierKeys = keys & Keys.Modifiers;
        WindowOf(top).Sink.OnKeyUp(keys);
        Platform.ModifierKeys = Keys.None;
        DoEvents();
    }

    private static Point Middle(Rectangle r) => new(r.X + r.Width / 2, r.Y + r.Height / 2);

    private static DockGroupView View(DockPane pane) => pane.Group!.View!;

    private static Rectangle Tab(DockPane pane) => View(pane).Tabs[pane.Group!.Panes.IndexOf(pane)];

    private static Point TabPoint(DockPane pane) => new(Tab(pane).X + 12, Tab(pane).Y + Tab(pane).Height / 2);

    private static Rectangle ScreenBounds(DockPane pane) => View(pane).RectangleToScreen(View(pane).ClientRectangle);

    /// <summary>Drags a tab (or the caption) out and over a point; the drag is left open.</summary>
    private static Control DragTo(DockPane pane, Point screen, bool caption = false)
    {
        DockGroupView view = View(pane);
        Point start = caption ? new Point(20, 8) : TabPoint(pane);
        Down(view, start);
        MoveTo(view, view.PointToScreen(new Point(start.X + 30, start.Y + 60)));
        MoveTo(view, screen);
        return view;
    }

    private static Point GuidePoint(DockWorkspace workspace, DockDrag.Action action, DockEdge edge)
    {
        DockDrag.Guide guide = workspace.Drag!.Guides.Single(g => g.Target.Action == action && (action == DockDrag.Action.Tab || g.Target.Edge == edge));
        return workspace.Drag.OverSurface!.PointToScreen(Middle(guide.Bounds));
    }

    private static void Verify(DockWorkspace workspace)
    {
        HashSet<DockPane> seen = [];
        foreach (DockSurface surface in workspace.FloatingWindows.Select(w => w.Surface).Prepend(workspace.Surface))
        {
            foreach (DockGroupNode group in surface.Groups)
            {
                Assert.Equal(group.IsShown, group.View is not null);
                foreach (DockPane pane in group.Panes)
                {
                    Assert.True(seen.Add(pane), pane.Name + " is in two groups");
                    Assert.Same(group, pane.Group);
                    Assert.Same(group.View, pane.Parent);
                    Assert.Equal(surface.FloatingWindow is null ? DockPaneState.Docked : DockPaneState.Floating, pane.State);
                    Assert.True(group.IsDocuments || pane.Kind == DockPaneKind.Tool);
                    Assert.Null(pane.HomeGroup is { } h && surface.FloatingWindow is null ? h : null);
                }

                foreach (DockPane pane in group.Absent)
                {
                    Assert.Same(group, pane.HomeGroup);
                    Assert.NotEqual(DockPaneState.Docked, pane.State);
                }

                if (group.Panes.Count > 0)
                {
                    Assert.Contains(group.Selected!, group.Panes);
                }

                if (group.IsShown)
                {
                    Assert.Equal(group.Bounds, group.View!.Bounds);
                    Assert.True(group.Bounds.IsEmpty || surface.ClientRectangle.Contains(group.Bounds), $"{group.Bounds} in {surface.ClientRectangle}");
                }
            }

            DockGroupNode[] shown = [.. surface.Groups.Where(g => g.IsShown)];
            for (int i = 0; i < shown.Length; i++)
            {
                for (int j = i + 1; j < shown.Length; j++)
                {
                    Assert.False(shown[i].Bounds.IntersectsWith(shown[j].Bounds), "two groups overlap");
                }
            }
        }

        foreach (DockPane pane in workspace.Panes)
        {
            Assert.Same(workspace, pane.Workspace);
            if (pane.State is DockPaneState.Docked or DockPaneState.Floating)
            {
                Assert.Contains(pane, seen);
            }
            else
            {
                Assert.DoesNotContain(pane, seen);
                Assert.Equal(pane.State == DockPaneState.AutoHidden, workspace.AutoHiddenPanes.Contains(pane));
            }
        }

        Assert.Contains(workspace.Surface.Groups, g => g.IsDocuments && g.IsShown);
        Assert.All(workspace.FloatingWindows, w => Assert.NotEmpty(w.Panes));
    }

    [Fact]
    public void Panes_StartAtTheirEdges_AndDocumentsFillTheRest()
    {
        using Host host = Create();
        DockWorkspace w = host.Workspace;
        Verify(w);
        Assert.Same(host["files"].Group, host["search"].Group);
        Assert.Equal(240, View(host["files"]).Width);
        Assert.Equal(200, View(host["log"]).Height);
        Assert.Equal(240, View(host["properties"]).Width);
        Assert.Equal(w.Width, View(host["properties"]).Right + w.Surface.Left);
        Assert.True(host["c"].IsShown);
        Assert.False(host["a"].IsShown);
        Assert.False(host["a"].Visible);

        // The tool panes keep their size when the window changes, the documents take the rest.
        host.ClientSize = new Size(1100, 700);
        DoEvents();
        Assert.Equal(240, View(host["files"]).Width);
        Assert.Equal(200, View(host["log"]).Height);
        Verify(w);

        // In a window that is too small everything shrinks, and comes back.
        host.ClientSize = new Size(260, 200);
        DoEvents();
        Verify(w);
        host.ClientSize = new Size(1100, 700);
        DoEvents();
        Assert.Equal(240, View(host["files"]).Width);
    }

    [Fact]
    public void EveryState_ComesBackToTheSamePlace()
    {
        using Host host = Create();
        DockWorkspace w = host.Workspace;
        w.DockBeside(host["search"], host["files"], DockEdge.Bottom);
        Rectangle place = View(host["search"]).Bounds;
        foreach (DockPaneState state in (DockPaneState[])[DockPaneState.Hidden, DockPaneState.AutoHidden, DockPaneState.Floating])
        {
            host["search"].State = state;
            DoEvents();
            Verify(w);
            Assert.Equal(state, host["search"].State);
            Assert.True(View(host["files"]).Height > place.Height * 3 / 2);
            host["search"].State = DockPaneState.Docked;
            DoEvents();
            Verify(w);
            Assert.Equal(place, View(host["search"]).Bounds);
        }

        // A tab goes back between its neighbors.
        host["b"].State = DockPaneState.Floating;
        host["b"].State = DockPaneState.Docked;
        Assert.Equal(["a", "b", "c"], host["b"].Group!.Panes.Select(p => p.Name));
    }

    [Fact]
    public void Close_HidesToolsAndDisposesDocuments_UnlessCancelled()
    {
        using Host host = Create();
        DockWorkspace w = host.Workspace;
        List<string> events = [];
        w.PaneClosing += (_, e) => events.Add("closing " + e.Pane.Name);
        w.PaneClosed += (_, e) => events.Add("closed " + e.Pane.Name + " " + e.Pane.IsDisposed);
        DockPane files = host["files"], b = host["b"];
        Assert.True(files.Close());
        Assert.Equal(DockPaneState.Hidden, files.State);
        Assert.False(files.IsDisposed);
        w.Activate(host["a"]);
        w.Activate(b);
        Assert.True(b.Close());
        Assert.True(b.IsDisposed);
        Assert.Null(w.Panes["b"]);
        Assert.Same(host["a"], w.ActivePane);
        Assert.Equal(["closing files", "closed files False", "closing b", "closed b False"], events);
        host["a"].Closing += (_, e) => e.Cancel = true;
        Assert.False(w.CloseDocuments());
        Assert.NotNull(w.Panes["a"]);
        files.Open();
        Assert.True(files.IsShown);
        Assert.True(files.ContainsFocus);
        Verify(w);
    }

    [Fact]
    public void LastDocument_LeavesTheEmptyArea()
    {
        using Host host = Create();
        DockWorkspace w = host.Workspace;
        w.DockBeside(host["c"], host["a"], DockEdge.Right);
        Verify(w);
        Assert.NotSame(host["a"].Group, host["c"].Group);
        host["a"].Close();
        host["b"].Close();
        Verify(w);
        Assert.Single(w.Surface.Groups, g => g.IsDocuments);
        host["c"].Close();
        DoEvents();
        Verify(w);
        host.Doc("d");
        Assert.True(host["d"].IsShown);
        Verify(w);
    }

    [Theory]
    [InlineData(MouseButtons.Left)]
    [InlineData(MouseButtons.Right)]
    [InlineData(MouseButtons.Middle)]
    public void Click_WhereThereIsNoPart_DoesNothing(MouseButtons button)
    {
        using Host host = Create();
        DockWorkspace w = host.Workspace;

        // On the border around the pane: none of the tabs is meant, not the first one either.
        w.Activate(host["b"]);
        DockGroupView view = View(host["b"]);
        Point border = new(view.Width / 2, view.Height - 1);
        Assert.Equal(DockGroupView.Part.None, view.HitTest(border).Part);
        Click(view, border, button);
        Assert.Same(host["b"], w.ActivePane);
        Assert.Equal(3, view.Node.Panes.Count);

        // In the empty area, after the last document was closed.
        w.CloseDocuments();
        DoEvents();
        view = w.Surface.Groups.Single(g => g.IsDocuments).View!;
        Click(view, Middle(view.ClientRectangle), button);
        Assert.Empty(view.Node.Panes);
        Verify(w);
    }

    [Fact]
    public void Drag_ShowsGuides_ChangesNothingUntilTheDrop_AndEscapeCancels()
    {
        using Host host = Create();
        DockWorkspace w = host.Workspace;
        int changes = 0;
        w.Activate(host["search"]);
        string before = w.SaveLayout();
        w.LayoutChanged += (_, _) => changes++;
        Control source = DragTo(host["search"], Middle(ScreenBounds(host["a"])));
        Assert.NotNull(w.Drag);
        Assert.Equal(9, w.Drag.Guides.Count);
        MoveTo(source, GuidePoint(w, DockDrag.Action.Edge, DockEdge.Top));
        Assert.Equal(DockDrag.Action.Edge, w.Drag.Current!.Action);
        Snapshot(host, "dock-drag");
        Assert.Equal(0, changes);
        KeyDown(host, Keys.Escape);
        KeyUp(host, Keys.Escape);
        DoEvents();
        Assert.Null(w.Drag);
        Assert.Equal(before, w.SaveLayout());
        Assert.Same(host["files"].Group, host["search"].Group);

        // And the same drag, dropped.
        MoveTo(source, w.PointToScreen(new Point(5, 5)), up: true);
        source = DragTo(host["search"], Middle(ScreenBounds(host["a"])));
        MoveTo(source, GuidePoint(w, DockDrag.Action.Edge, DockEdge.Top), up: true);
        Verify(w);
        Assert.Null(w.Drag);
        Assert.Equal(DockEdge.Top, host["search"].Edge);
        Assert.Equal(new Rectangle(0, 0, w.Surface.Width, 200), View(host["search"]).Bounds);
        Assert.True(host["search"].ContainsFocus);
        Assert.Equal(1, changes);
    }

    [Fact]
    public void Drag_TheTabInTheMiddle_AndBesideAGroup()
    {
        using Host host = Create();
        DockWorkspace w = host.Workspace;
        Control source = DragTo(host["log"], Middle(ScreenBounds(host["files"])), caption: true);
        MoveTo(source, GuidePoint(w, DockDrag.Action.Tab, default), up: true);
        Verify(w);
        Assert.Same(host["files"].Group, host["log"].Group);

        source = DragTo(host["b"], Middle(ScreenBounds(host["a"])));
        Assert.DoesNotContain(w.Drag!.Guides, g => g.Target.Action == DockDrag.Action.Edge);
        MoveTo(source, GuidePoint(w, DockDrag.Action.Beside, DockEdge.Right), up: true);
        Verify(w);
        Assert.NotSame(host["a"].Group, host["b"].Group);
        Assert.True(host["b"].Group!.IsDocuments);
        Assert.True(View(host["b"]).Left > View(host["a"]).Left);

        // A document over a tool pane has nowhere to go there.
        source = DragTo(host["b"], Middle(ScreenBounds(host["files"])));
        Assert.Empty(w.Drag!.Guides);
        w.Drag.Cancel();
        Assert.Null(w.Drag);
        MoveTo(source, w.PointToScreen(Point.Empty), up: true);
        Verify(w);
    }

    [Fact]
    public void Drag_OutsideFloats_AndTheWindowDocksAgain()
    {
        using Host host = Create();
        DockWorkspace w = host.Workspace;
        List<DockPaneState> states = [];
        w.PaneStateChanged += (_, e) => states.Add(e.Pane.State);
        Control source = DragTo(host["properties"], new Point(1150, 700), caption: true);
        Assert.Null(w.Drag!.Current);
        MoveTo(source, new Point(1150, 700), up: true);
        Verify(w);
        DockFloatingWindow window = Assert.Single(w.FloatingWindows);
        Assert.True(window.Visible);
        Assert.Same(host, window.Owner);
        Assert.True(host["properties"].ContainsFocus);
        Assert.Equal("properties", window.Text);

        // Its caption moves the window; over the workspace it docks.
        window.Location = new Point(1050, 500);
        DoEvents();
        DockGroupView view = View(host["properties"]);
        Down(view, new Point(20, 8));
        MoveTo(view, new Point(900, 400));
        Point at = Middle(ScreenBounds(host["files"]));
        MoveTo(view, at);
        Assert.True(Math.Abs(window.Left - at.X) < 100, "the window follows the mouse");
        MoveTo(view, GuidePoint(w, DockDrag.Action.Beside, DockEdge.Bottom), up: true);
        Verify(w);
        Assert.Empty(w.FloatingWindows);
        Assert.Equal([DockPaneState.Floating, DockPaneState.Docked], states);
        Assert.Equal(View(host["files"]).Left, View(host["properties"]).Left);
        Assert.True(View(host["properties"]).Top > View(host["files"]).Top);
    }

    [Fact]
    public void WindowWithSeveralGroups_DocksAsAWhole()
    {
        using Host host = Create();
        DockWorkspace w = host.Workspace;
        w.Float(host["files"], new Rectangle(200, 150, 300, 300));
        w.DockBeside(host["log"], host["files"], DockEdge.Bottom);
        DoEvents();
        Verify(w);
        DockFloatingWindow window = Assert.Single(w.FloatingWindows);
        Assert.True(window.Bar.Visible);
        Snapshot(window, "dock-window");
        Down(window.Bar, new Point(30, 10));
        MoveTo(window.Bar, new Point(700, 300));
        MoveTo(window.Bar, Middle(ScreenBounds(host["a"])));
        MoveTo(window.Bar, GuidePoint(w, DockDrag.Action.Edge, DockEdge.Left), up: true);
        Verify(w);
        Assert.Empty(w.FloatingWindows);
        Assert.Equal(DockPaneState.Docked, host["log"].State);
        Assert.True(View(host["log"]).Top > View(host["files"]).Top);
        Assert.Equal(0, View(host["log"]).Left);
    }

    [Fact]
    public void AllowedPlaces_LimitTheGuides()
    {
        using Host host = Create();
        DockWorkspace w = host.Workspace;
        host["properties"].AllowedPlaces = DockPlaces.Right | DockPlaces.Left;
        Control source = DragTo(host["properties"], Middle(ScreenBounds(host["a"])), caption: true);
        Assert.All(w.Drag!.Guides, g => Assert.True(g.Target.Edge is DockEdge.Left or DockEdge.Right && g.Target.Action != DockDrag.Action.Tab));
        string before = w.SaveLayout();
        MoveTo(source, new Point(5, 5), up: true);
        Assert.Equal(before, w.SaveLayout());

        host["properties"].AllowedPlaces = DockPlaces.None;
        DragTo(host["properties"], Middle(ScreenBounds(host["a"])), caption: true);
        Assert.Null(w.Drag);
    }

    [Fact]
    public void Tabs_ChangePlacesUnderTheMouse_CloseWithTheMiddleButton_AndOverflow()
    {
        using Host host = Create();
        DockWorkspace w = host.Workspace;
        DockGroupView view = View(host["a"]);
        Point from = TabPoint(host["a"]);
        Down(view, from);
        MoveTo(view, view.PointToScreen(new Point(Tab(host["b"]).Right - 3, from.Y)), up: true);
        Assert.Equal(["b", "a", "c"], host["a"].Group!.Panes.Select(p => p.Name));
        Click(view, TabPoint(host["b"]), MouseButtons.Middle);
        Assert.Null(w.Panes["b"]);
        for (int i = 0; i < 30; i++)
        {
            host.Doc("document " + i);
        }

        DoEvents();
        view = View(host["a"]);
        Assert.True(view.Overflows);
        Assert.False(Tab(host["document 29"]).IsEmpty);
        w.Activate(host["a"]);
        Assert.False(Tab(host["a"]).IsEmpty);
        Click(view, Middle(view.OverflowButton));
        Assert.Equal(32, w.PaneMenu!.Items.Count);
        w.PaneMenu.Close();
        Verify(w);
    }

    [Fact]
    public void AutoHide_SlidesOut_AndGoesWhenTheFocusLeaves()
    {
        using Host host = Create();
        DockWorkspace w = host.Workspace;
        DockGroupView view = View(host["files"]);
        Click(view, Middle(view.ButtonBounds(DockGroupView.Part.Pin)));
        Verify(w);
        Assert.Equal(DockPaneState.AutoHidden, host["files"].State);
        Assert.Equal(DockPaneState.AutoHidden, host["search"].State);
        DockEdgeStrip strip = w.Strip(DockEdge.Left);
        Assert.True(strip.Visible);
        Click(strip, Middle(strip.ButtonBounds(1)));
        Assert.True(w.Flyout.Visible);
        Assert.Same(host["search"], w.Flyout.Pane);
        Assert.True(host["search"].ContainsFocus);
        Assert.Equal(240 + DockSurface.SplitterSize, w.Flyout.Width);
        Snapshot(host, "dock-flyout");
        w.Activate(host["a"]);
        DoEvents();
        Assert.False(w.Flyout.Visible);
        Verify(w);

        host["files"].Open();
        KeyDown(host, Keys.Escape);
        DoEvents();
        Assert.False(w.Flyout.Visible);
        Assert.True(host["a"].ContainsFocus);

        // The pin brings both back.
        host["files"].Open();
        view = View(host["files"]);
        Click(view, Middle(view.ButtonBounds(DockGroupView.Part.Pin)));
        Verify(w);
        Assert.Equal(["files", "search"], host["files"].Group!.Panes.Select(p => p.Name));
        Assert.False(strip.Visible);
    }

    [Fact]
    public void Splitters_MoveWithTheMouseAndTheKeyboard()
    {
        using Host host = Create();
        DockWorkspace w = host.Workspace;
        DockSurface.Splitter splitter = w.Surface.Splitters.First(s => s.Split.SideBySide && s.Bounds.X == 240);
        Point p = Middle(splitter.Bounds);
        Down(w.Surface, p);
        MoveTo(w.Surface, w.Surface.PointToScreen(new Point(p.X + 60, p.Y)), up: true);
        Assert.Equal(300, View(host["files"]).Width);
        Assert.Equal(240, View(host["properties"]).Width);
        w.Activate(host["files"]);
        KeyDown(host, Keys.Right | Keys.Alt | Keys.Shift);
        Assert.Equal(300 + DockSurface.KeyboardStep, View(host["files"]).Width);
        Down(w.Surface, Middle(w.Surface.Splitters.First(s => s.Before == host["files"].Group).Bounds));
        MoveTo(w.Surface, w.Surface.PointToScreen(new Point(5000, p.Y)), up: true);
        Verify(w);
    }

    [Fact]
    public void ControlTab_GoesThroughThePanesByTheirLastUse()
    {
        using Host host = Create();
        DockWorkspace w = host.Workspace;
        w.Activate(host["a"]);
        w.Activate(host["b"]);
        KeyDown(host, Keys.Tab | Keys.Control);
        DoEvents();
        Assert.NotNull(w.Navigator);
        Assert.Same(host["a"], w.Navigator.Selected);
        Snapshot(host, "dock-navigator");
        KeyUp(host, Keys.ControlKey);
        DoEvents();
        Assert.Null(w.Navigator);
        Assert.Same(host["a"], w.ActivePane);
        Assert.True(host["a"].ContainsFocus);
        KeyDown(host, Keys.Tab | Keys.Control);
        KeyDown(host, Keys.Escape | Keys.Control);
        DoEvents();
        Assert.Null(w.Navigator);
        Assert.Same(host["a"], w.ActivePane);
        KeyDown(host, Keys.F4 | Keys.Control);
        Assert.Null(w.Panes["a"]);
        w.Activate(host["log"]);
        KeyDown(host, Keys.Escape | Keys.Shift);
        Assert.Equal(DockPaneState.Hidden, host["log"].State);
        Verify(w);
    }

    [Fact]
    public void Menu_MovesAPane()
    {
        using Host host = Create();
        DockWorkspace w = host.Workspace;
        w.PaneMenuOpening += (_, e) => e.Menu.Items.Add("Mine");
        w.Activate(host["log"]);
        KeyDown(host, Keys.OemMinus | Keys.Alt);
        DoEvents();
        ContextMenuStrip menu = w.PaneMenu!;
        Assert.True(menu.Visible);
        Assert.Equal("Mine", menu.Items[^1].Text);
        ((ToolStripMenuItem)menu.Items["MoveTo"]!).DropDownItems["Right"]!.PerformClick();
        DoEvents();
        Assert.Equal(DockEdge.Right, host["log"].Edge);
        Assert.Equal(w.Surface.Width, View(host["log"]).Right);
        Verify(w);
    }

    [Fact]
    public void Layout_RoundTrips_WithWindowsHiddenAndRequestedPanes()
    {
        string saved;
        Rectangle files;
        using (Host host = Create())
        {
            DockWorkspace w = host.Workspace;
            w.DockBeside(host["c"], host["a"], DockEdge.Bottom);
            w.Float(host["properties"], new Rectangle(500, 200, 320, 280));
            host["log"].State = DockPaneState.AutoHidden;
            host["search"].State = DockPaneState.Hidden;
            w.Activate(host["b"]);
            DoEvents();
            saved = w.SaveLayout();
            files = View(host["files"]).Bounds;
        }

        using (Host host = new())
        {
            DockWorkspace w = host.Workspace;
            host.Tool("files", DockEdge.Right);
            host.Tool("search", DockEdge.Top);
            host.Tool("log", DockEdge.Top);
            host.Tool("properties");
            host.Tool("new", DockEdge.Bottom);
            host.Doc("a");
            List<string> requested = [];
            w.PaneRequested += (_, e) =>
            {
                requested.Add(e.Name);
                e.Pane = e.Name == "b" ? new DockPane("B", new TextBox()) { Kind = DockPaneKind.Document } : null;
            };
            host.Show();
            DoEvents();
            w.LoadLayout(saved);
            DoEvents();
            Verify(w);
            Assert.Equal(["b", "c"], requested.Order());
            Assert.Equal(new Rectangle(500, 200, 320, 280), Assert.Single(w.FloatingWindows).Bounds);
            Assert.Equal(DockPaneState.AutoHidden, host["log"].State);
            Assert.Equal(DockPaneState.Hidden, host["search"].State);
            Assert.Equal(DockPaneState.Docked, host["new"].State);
            Assert.Same(host["b"], w.ActivePane);
            Assert.Equal(files.Width, View(host["files"]).Width);
            Assert.Equal(0, View(host["files"]).Left);

            // The hidden pane still goes back to its old tab.
            host["search"].Open();
            Assert.Same(host["files"].Group, host["search"].Group);
        }
    }

    [Fact]
    public void Layout_LoadedTwice_IsTheSame()
    {
        using Host host = Create();
        DockWorkspace w = host.Workspace;
        w.DockBeside(host["log"], host["properties"], DockEdge.Top);
        w.DockBeside(host["b"], host["a"], DockEdge.Left);
        w.Float(host["c"]);
        DoEvents();
        string first = w.SaveLayout();
        w.LoadLayout(first);
        DoEvents();
        Verify(w);
        Assert.Equal(first, w.SaveLayout());
    }

    [Theory]
    [InlineData("")]
    [InlineData("{}")]
    [InlineData("[1]")]
    [InlineData("{ \"version\": 9, \"main\": {}, \"windows\": [], \"panes\": {} }")]
    [InlineData("{ \"version\": 1, \"main\": { \"size\": 1, \"split\": \"diagonal\", \"nodes\": [] }, \"windows\": [], \"panes\": {} }")]
    [InlineData("{ \"version\": 1, \"main\": { \"size\": 1, \"panes\": [3] }, \"windows\": [], \"panes\": {} }")]
    [InlineData("{ \"version\": 1, \"main\": { \"size\": 1, \"panes\": [] }, \"windows\": [], \"panes\": { \"a\": { \"state\": \"7\", \"edge\": \"Left\", \"size\": [1, 2] } } }")]
    public void Layout_ThatCannotBeRead_ChangesNothing(string text)
    {
        using Host host = Create();
        string before = host.Workspace.SaveLayout();
        Assert.Throws<FormatException>(() => host.Workspace.LoadLayout(text));
        Assert.Equal(before, host.Workspace.SaveLayout());
        Verify(host.Workspace);
    }

    [Fact]
    public void Layout_OfAnotherMonitor_ComesOnTheScreen()
    {
        using Host host = Create();
        DockWorkspace w = host.Workspace;
        w.Float(host["files"], new Rectangle(300, 200, 300, 200));
        string saved = w.SaveLayout();
        w.LoadLayout(System.Text.RegularExpressions.Regex.Replace(saved, "300,\\s+200,\\s+300,\\s+200", "-4000, 3000, 300, 200"));
        Rectangle bounds = Assert.Single(w.FloatingWindows).Bounds;
        Assert.True(Screen.PrimaryScreen!.WorkingArea.Contains(bounds), bounds.ToString());
    }

    [Fact]
    public void FloatingWindow_GoesWithTheWorkspace_AndClosesItsPanes()
    {
        Host host = Create();
        DockWorkspace w = host.Workspace;
        w.Float(host["files"]);
        DoEvents();
        DockFloatingWindow window = Assert.Single(w.FloatingWindows);
        w.Visible = false;
        DoEvents();
        Assert.False(window.Visible);
        w.Visible = true;
        DoEvents();
        Assert.True(window.Visible);
        window.Close();
        DoEvents();
        Assert.Equal(DockPaneState.Hidden, host["files"].State);
        Assert.Empty(w.FloatingWindows);

        // The layout can still be saved while the main window closes.
        w.Float(host["log"], new Rectangle(300, 200, 300, 200));
        DoEvents();
        string saved = string.Empty;
        DockPane log = host["log"];
        host.FormClosed += (_, _) => saved = w.SaveLayout();
        host.Close();
        Assert.Contains("\"bounds\"", saved, StringComparison.Ordinal);
        host.Dispose();
        Assert.True(log.IsDisposed);
    }

    [Fact]
    public void Panes_AreCheckedWhenAdded()
    {
        using Host host = Create();
        DockWorkspace w = host.Workspace;
        Assert.Throws<ArgumentException>(() => w.Panes.Add(host["a"]));
        Assert.Throws<ArgumentException>(() => w.Controls.Add(new Button()));
        Assert.Throws<ArgumentException>(() => w.DockToEdge(host["a"], DockEdge.Left));
        Assert.Throws<ArgumentException>(() => w.Float(new DockPane("other")));
        Assert.Throws<ArgumentException>(() => w.TabWith(host["a"], host["files"]));
        Assert.Throws<InvalidEnumArgumentException>(() => host["a"].State = (DockPaneState)9);
        host["files"].Dispose();
        Assert.Null(w.Panes["files"]);
        DockPane pane = host["a"];
        w.Panes.Remove(pane);
        Assert.Null(pane.Workspace);
        Assert.False(pane.IsDisposed);
        w.Controls.Add(pane);
        Assert.Same(w, pane.Workspace);
        Verify(w);
        host["b"].Name = "c";
        Assert.Throws<InvalidOperationException>(w.SaveLayout);
        w.Panes.Clear();
        Verify(w);
    }

    [Fact]
    public void ScreenReaders_GetTabsAndButtons()
    {
        using Host host = Create();
        AccessibleObject group = View(host["files"]).AccessibilityObject;
        AccessibleObject[] children = [.. Enumerable.Range(0, group.GetChildCount()).Select(i => group.GetChild(i)!)];
        Assert.Equal(["files", "search", "Pane Menu", "Auto Hide", "Close", "files"], children.Select(c => c.Name));
        Assert.Equal(AccessibleRole.PageTab, children[1].Role);
        Assert.True((children[0].State & AccessibleStates.Selected) != 0);
        children[1].DoDefaultAction();
        Assert.True(host["search"].IsShown);
        children[4].DoDefaultAction();
        Assert.Equal(DockPaneState.Hidden, host["search"].State);
        Assert.Empty(AccessibilityAudit.Run(host).Where(i => i.Severity == AccessibilitySeverity.Error));
    }

    [Fact]
    public void Agents_ReadAndMoveThePanes()
    {
        using Host host = Create();
        IAutomationActions actions = host.Workspace;
        actions.Invoke("dock_beside", new Dictionary<string, object?> { ["pane"] = "log", ["target"] = "files", ["edge"] = "bottom" });
        actions.Invoke("float", new Dictionary<string, object?> { ["pane"] = "properties" });
        AutomationDataPage page = ((IAutomationData)host.Workspace).GetData(0, 100);
        Assert.Equal(7, page.Count);
        Assert.Equal("Left", page.Rows.Single(r => (string?)r[0] == "log")[4]);
        Assert.Equal("Window 1", page.Rows.Single(r => (string?)r[0] == "properties")[4]);
        string layout = (string)actions.Invoke("save_layout", new Dictionary<string, object?>())!;
        actions.Invoke("close", new Dictionary<string, object?> { ["pane"] = "log" });
        actions.Invoke("load_layout", new Dictionary<string, object?> { ["layout"] = layout });
        Assert.Equal(DockPaneState.Docked, host["log"].State);
        Assert.Throws<NTAutomationException>(() => actions.Invoke("float", new Dictionary<string, object?> { ["pane"] = "none" }));
        Verify(host.Workspace);
    }

    [Fact]
    public void ClosedWindow_IsCollected()
    {
        static WeakReference[] Run()
        {
            Host host = Create();
            DockWorkspace w = host.Workspace;
            w.Float(host["files"]);
            host["log"].State = DockPaneState.AutoHidden;
            host["log"].Open();
            w.ShowPaneMenu(host["a"]);
            DoEvents();
            w.PaneMenu!.Close();
            KeyDown(host, Keys.Tab | Keys.Control);
            KeyUp(host, Keys.ControlKey);
            Control source = DragTo(host["b"], Middle(ScreenBounds(host["a"])));
            MoveTo(source, new Point(5, 5), up: true);
            DoEvents();
            WeakReference[] references = [new(host), new(w), new(w.FloatingWindows[0]), new(host["a"])];
            host.Close();
            host.Dispose();
            DoEvents();
            return references;
        }

        WeakReference[] references = Run();
        for (int i = 0; i < 20 && references.Any(r => r.IsAlive); i++)
        {
            Thread.Sleep(50);
            DoEvents();
            using (Form other = new())
            {
                other.Show();
                DoEvents();
            }

            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        Assert.All(references, r => Assert.False(r.IsAlive, r.Target?.ToString()));
    }

    [Fact]
    public void PaneSize_OfADockedPane_ResizesItsPlace()
    {
        using Host host = Create();
        host["files"].PaneSize = new Size(310, 100);
        host["log"].PaneSize = new Size(100, 90);
        DoEvents();
        Assert.Equal(310, View(host["files"]).Width);
        Assert.Equal(90, View(host["log"]).Height);

        // The hidden tab of the same place counts too, a document does not.
        host["search"].PaneSize = new Size(260, 100);
        host["a"].PaneSize = new Size(100, 100);
        DoEvents();
        Assert.Equal(260, View(host["files"]).Width);

        host["properties"].AutoHide();
        host.Workspace.Activate(host["properties"]);
        int before = View(host["properties"]).Width;
        host["properties"].PaneSize += new Size(40, 0);
        Assert.Equal(before + 40, View(host["properties"]).Width);
    }

    [Fact]
    public void ClosingAPane_WhileItIsDragged_EndsTheDrag()
    {
        using Host host = Create();
        DockPane pane = host["a"];
        host.Workspace.Activate(pane);
        DockGroupView view = View(pane);
        DragTo(pane, new Point(300, 300), caption: false);
        Assert.NotNull(host.Workspace.Drag);
        Assert.True(host.Workspace.Close(pane));
        Assert.Null(host.Workspace.Drag);
        MoveTo(view, new Point(320, 320), up: true);
        DoEvents();
        Assert.Null(host.Workspace.Panes["a"]);
        Verify(host.Workspace);
    }

    /// <summary>Random moves of all kinds, with the tree checked after each and the layout loaded again.</summary>
    [Theory]
    [InlineData(1, 120)]
    [InlineData(2, 120)]
    [InlineData(3, 120)]
    [InlineData(4, 120)]
    [InlineData(5, 120)]
    [InlineData(6, 120)]
    [InlineData(101, 80)]
    [InlineData(125, 80)]
    [InlineData(222, 80)]
    public void RandomMoves_KeepTheLayoutWhole(int seed, int steps) => RandomMoves(seed, steps);

    [Theory]
    [InlineData("files", true)]
    [InlineData("a", true)]
    [InlineData("a", false)]
    public void ClosingTheForm_WithAPaneSlidOut_Ends(string name, bool small)
    {
        Host host = Create();
        DockPane pane = host[name];
        pane.State = DockPaneState.AutoHidden;
        if (small)
        {
            host["search"].State = DockPaneState.Hidden;
            host["properties"].State = DockPaneState.Floating;
        }

        host.Workspace.Activate(pane);
        DoEvents();
        Assert.True(pane.ContainsFocus);
        host.Dispose();
        Assert.True(pane.IsDisposed);
        DoEvents();
    }

    internal static void RandomMoves(int seed, int steps)
    {
        Random random = new(seed);
        using Host host = Create();
        DockWorkspace w = host.Workspace;
        int documents = 0;
        for (int step = 0; step < steps; step++)
        {
            DockPane[] panes = [.. w.Panes];
            DockPane pane = panes[random.Next(panes.Length)];
            DockPane other = panes[random.Next(panes.Length)];
            DockEdge edge = (DockEdge)random.Next(4);
            string what = $"seed {seed}, step {step}: ";
            try
            {
                switch (random.Next(13))
                {
                    case 0 when pane.Kind == DockPaneKind.Tool:
                        w.DockToEdge(pane, edge, random.Next(3) == 0 ? random.Next(1, 900) : 0);
                        break;
                    case 1 or 2 when pane != other && other.State is DockPaneState.Docked or DockPaneState.Floating && (pane.Kind == DockPaneKind.Tool || other.Group!.IsDocuments):
                        w.DockBeside(pane, other, edge);
                        break;
                    case 3 when pane != other && other.State is DockPaneState.Docked or DockPaneState.Floating && (pane.Kind == DockPaneKind.Tool || other.Group!.IsDocuments):
                        w.TabWith(pane, other, random.Next(-1, 4));
                        break;
                    case 4:
                        w.DockAsDocument(pane);
                        break;
                    case 5:
                        pane.State = (DockPaneState)random.Next(4);
                        break;
                    case 6:
                        w.Activate(pane);
                        break;
                    case 7 when w.Panes.Count > 4:
                        w.Close(pane);
                        break;
                    case 8 when w.Panes.Count < 14:
                        host.Doc("new" + documents++);
                        break;
                    case 9:
                        host.ClientSize = new Size(random.Next(100, 1200), random.Next(60, 700));
                        break;
                    case 10:
                        string layout = w.SaveLayout();
                        w.LoadLayout(layout);
                        Assert.Equal(layout, w.SaveLayout());
                        break;
                    case 11 when pane.IsShown && View(pane).Surface is not null:
                        DockGroupView view = View(pane);
                        DragTo(pane, new Point(random.Next(20, 1200), random.Next(20, 760)), caption: !pane.Group!.IsDocuments);
                        if (w.Drag is { Guides.Count: > 0 } drag)
                        {
                            Point target = drag.OverSurface!.PointToScreen(Middle(drag.Guides[random.Next(drag.Guides.Count)].Bounds));
                            MoveTo(view, target);
                        }

                        if (!view.IsDisposed)
                        {
                            MoveTo(view, Control.MousePosition, up: true);
                        }

                        Assert.Null(w.Drag);
                        break;
                    case 12:
                        pane.Kind = pane.Kind;
                        pane.Edge = edge;
                        break;
                }

                DoEvents();
                Verify(w);
            }
            catch (Exception e)
            {
                throw new InvalidOperationException(what + e.Message, e);
            }
        }
    }
}
