// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Markup;

namespace System.Windows.Forms.Tests;

/// <summary>Hot reload of views written in fluent markup.</summary>
public sealed class MarkupHotReloadTests : HeadlessTest
{
    private sealed class Model
    {
        public string Name { get; set; } = "Ada";
    }

    private sealed class View : Form, IMarkupView
    {
        public static string Caption = "Save";
        public readonly Model Model = new();
        public int Builds;

        public View()
        {
            ClientSize = new Size(300, 120);
            Build();
        }

        public void Build()
        {
            Builds++;
            this.DataContext(Model).Children(
                new TextBox().Name("name").Bind((Model m) => m.Name),
                new Button().Name("save").Text(Caption).Location(new Point(0, 40)));
        }
    }

    [Fact]
    public void AppliedChangesRebuildShownViewsAndKeepTheData()
    {
        using var view = new View();
        view.Show();
        view.Location = new Point(50, 60);
        DoEvents();
        Button before = (Button)view.Controls["save"]!;
        view.Model.Name = "Grace";
        View.Caption = "Store";
        Type[]? updated = null;
        Action<Type[]?> onUpdated = t => updated = t ?? [];
        MarkupHotReload.Updated += onUpdated;
        try
        {
            MarkupHotReload.UpdateApplication([typeof(View)]);
            DoEvents();
        }
        finally
        {
            MarkupHotReload.Updated -= onUpdated;
            View.Caption = "Save";
        }

        Assert.Equal(2, view.Builds);
        Assert.True(before.IsDisposed);
        Assert.Equal("Store", view.Controls["save"]!.Text);
        Assert.Equal("Grace", view.Controls["name"]!.Text);
        Assert.Equal(new Point(50, 60), view.Location);
        Assert.Equal([typeof(View)], updated);
        Assert.Throws<ArgumentException>(() => MarkupHotReload.Rebuild(new Panel()));
    }
}
