// Copyright (c) Ice Tea Group LLC.
// Licensed under the MIT license.

using System.Drawing;
using System.Windows.Forms;
using System.Windows.Forms.Reactor;
using NT.Reactor;

namespace ReactorSample;

public sealed class MainState
{
    public int Count { get; set; }
    public string Name { get; set; } = "";
    public bool Agree { get; set; }
    public int Volume { get; set; } = 30;
    public List<string> Items { get; set; } = ["Apple", "Banana", "Cherry"];
}

/// <summary>A counter, a form, a list rendered from state and a child component with its own state, laid out in a
/// table layout panel.</summary>
public sealed class MainPage : ReactorComponent<MainState>
{
    public override VisualNode Render() =>
        TableLayoutPanel().DockFill().Padding(new Padding(16)).Columns("*, *").Rows("Auto, Auto, Auto, Auto, Auto, Auto, Auto, Auto, *, Auto").Children(
            Label().Text("NT Reactor on WinForms NT").Font(new Font("Segoe UI", 16f)).AutoSize().Name("Title").Cell(0, 0, columnSpan: 2),
            Label().Text($"Counter: {State.Count}").AutoSize().Name("CounterLabel").Cell(1, 0),
            FlowLayoutPanel().AutoSize().Cell(1, 1).Children(
                Button().Text("Increment").Name("Inc").AutoSize().OnClick(_ => SetState(s => s.Count++)),
                Button().Text("Reset").Name("Reset").AutoSize().OnClick(_ => SetState(s => s.Count = 0))),
            TextBox().Text(State.Name).Name("NameBox").Dock(DockStyle.Fill).Cell(2, 0)
                .OnTextChanged(t => SetState(s => s.Name = t.Text)),
            Label().Text(State.Name.Length == 0 ? "Hello, stranger" : $"Hello, {State.Name}").AutoSize().Name("Greeting").Cell(2, 1),
            CheckBox().Text("I agree").Checked(State.Agree).AutoSize().Name("Agree").Cell(3, 0)
                .OnCheckedChanged(c => SetState(s => s.Agree = c.Checked)),
            Label().Text(State.Agree ? "Agreed" : "Not agreed").AutoSize().Name("AgreeLabel").Cell(3, 1),
            TrackBar().Minimum(0).Maximum(100).Value(State.Volume).Name("Volume").Dock(DockStyle.Fill).Cell(4, 0)
                .OnValueChanged(t => SetState(s => s.Volume = t.Value)),
            Label().Text($"Volume: {State.Volume}").AutoSize().Name("VolumeLabel").Cell(4, 1),
            Button().Text("Add item").Name("Add").AutoSize().Cell(5, 0)
                .OnClick(_ => SetState(s => s.Items = [.. s.Items, $"Item {s.Items.Count + 1}"])),
            Label().Text($"Items: {State.Items.Count}").AutoSize().Name("ItemCount").Cell(5, 1),
            ListBox().Items(State.Items).Name("List").Dock(DockStyle.Fill).Cell(6, 0, rowSpan: 3),
            Badge().Caption("Stars").Count(State.Count).Name("Stars").Cell(9, 0),
            new ChildCounter { Title = "Child component" }.WithKey("child"));
}

public sealed class ChildState
{
    public int Clicks { get; set; }
}

/// <summary>A component with its own state, kept across the parent's renders.</summary>
public sealed class ChildCounter : ReactorComponent<ChildState>
{
    public string Title { get; init; } = "";

    public override VisualNode Render() =>
        GroupBox().Text(Title).Dock(DockStyle.Fill).Cell(6, 1, rowSpan: 2).Children(
            Button().Text("Child +1").Name("ChildInc").DockTop().OnClick(_ => SetState(s => s.Clicks++)),
            Label().Text($"{Title}: {State.Clicks}").Name("ChildLabel").DockTop());
}
