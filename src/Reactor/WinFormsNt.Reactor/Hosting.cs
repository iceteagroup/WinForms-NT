// Copyright (c) Ice Tea Group LLC.
// Licensed under the MIT license.

using NT.Reactor;

namespace System.Windows.Forms.Reactor;

/// <summary>A form whose content is a tree of nodes; the root control fills the form.</summary>
public class ReactorForm : Form
{
    /// <summary>Creates the form and shows <paramref name="content"/> in it.</summary>
    public ReactorForm(VisualNode content)
    {
        Root = ReactorHosting.CreateRoot(this, this);
        Root.Render(content);
    }

    /// <summary>The root the content is rendered in.</summary>
    public ReactorRoot Root { get; }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        Root.Unmount();
        base.OnFormClosed(e);
    }
}

/// <summary>A control that shows a tree of nodes inside an ordinary form or user control, so an application can adopt
/// NT Reactor one view at a time. The root control fills it.</summary>
public class ReactorHost : Control
{
    private ReactorRoot? _root;
    private VisualNode? _node;

    /// <summary>The node shown. Setting it renders it, reconciled with the previous one.</summary>
    public VisualNode? Node
    {
        get => _node;
        set
        {
            _node = value;
            _root ??= ReactorHosting.CreateRoot(this, this);
            _root.Render(value);
        }
    }

    /// <summary>The root the node is rendered in, once <see cref="Node"/> is set.</summary>
    public ReactorRoot? Root => _root;
}

/// <summary>Starting an application whose main form is a component.</summary>
public static class ReactorApp
{
    /// <summary>
    /// Runs an application whose main form shows <typeparamref name="TComponent"/>. Call it from <c>Main</c> (marked
    /// <c>[STAThread]</c>); the script, screenshot and MCP options every WinForms NT application takes work as usual.
    /// </summary>
    public static void Run<TComponent>(string title, int width = 800, int height = 600, string? theme = null, Action<Form>? configure = null)
        where TComponent : VisualNode, new()
    {
        Application.EnableVisualStyles();
        if (theme is not null)
            Application.SetTheme(theme);
        var form = new ReactorForm(new TComponent()) { Text = title, ClientSize = new Drawing.Size(width, height) };
        configure?.Invoke(form);
        Application.Run(form);
    }
}

internal static class ReactorHosting
{
    /// <summary>A root whose renders are posted to <paramref name="owner"/>'s thread and whose root control fills
    /// <paramref name="container"/>.</summary>
    public static ReactorRoot CreateRoot(Control owner, Control container) =>
        new(action =>
            {
                if (owner.IsHandleCreated)
                {
                    owner.BeginInvoke(action);
                }
                else
                {
                    // Before the form is shown: once it has a handle.
                    EventHandler? created = null;
                    created = (_, _) =>
                    {
                        owner.HandleCreated -= created;
                        owner.BeginInvoke(action);
                    };
                    owner.HandleCreated += created;
                }
            },
            native =>
            {
                container.SuspendLayout();
                container.Controls.Clear();
                if (native is Control control)
                {
                    control.Dock = control.Dock == DockStyle.None ? DockStyle.Fill : control.Dock;
                    container.Controls.Add(control);
                }
                container.ResumeLayout(true);
            });
}
