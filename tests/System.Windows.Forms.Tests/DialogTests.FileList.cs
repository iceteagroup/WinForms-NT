// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Tests;

/// <summary>The folder contents of the file dialog: a ListView with the Explorer view modes.</summary>
public partial class DialogTests
{
    [Fact]
    public void FileDialog_ListView_ViewModes()
    {
        using TempTree tree = new();
        using Form owner = CreateOwner();
        using OpenFileDialog dialog = new() { InitialDirectory = tree.Root };
        List<View> views = [];
        string? chosen = null;
        using (OnCommonDialog<NTFileDialogForm>(form =>
        {
            ListView list = form.NTList;
            Assert.Equal(View.Details, list.View);
            Assert.Equal(["Name", "Date modified", "Type", "Size"], list.Columns.Cast<ColumnHeader>().Select(c => c.Text));
            Assert.Equal(["Folder A", "Folder B", "data.csv", "notes.txt", "readme.md"], form.NTListedNames);
            Assert.Equal("file", list.Items[Array.IndexOf(form.NTListedNames, "notes.txt")].ImageKey);
            Assert.Equal("folder", list.Items[0].ImageKey);
            Snapshot(form, "dialogs-openfile-details");

            // The view button opens the view menu (Details, Large icons, List, Tiles).
            Click(form.NTViewButton);
            DoEvents();
            Assert.True(form.NTViewMenu.Visible);
            Assert.Equal(4, form.NTViewMenu.Items.Count);
            ((ToolStripMenuItem)form.NTViewMenu.Items[1]).PerformClick();
            form.NTViewMenu.Close();
            DoEvents();
            views.Add(list.View);
            form.NTSelect("notes.txt");
            Snapshot(form, "dialogs-openfile-largeicons");

            form.NTSetView(View.List);
            views.Add(list.View);
            Snapshot(form, "dialogs-openfile-list");

            form.NTSetView(View.Tile);
            views.Add(list.View);
            Snapshot(form, "dialogs-openfile-tiles");

            // Selection and activation work in every view: Enter on a file chooses it.
            list.Focus();
            form.NTSelect("readme.md");
            WindowOf(form).KeyPress(Keys.Enter);
            DoEvents();
            chosen = form.NTNameBox.Text;
        }))
        {
            Assert.Equal(DialogResult.OK, dialog.ShowDialog(owner));
        }

        Assert.Equal([View.LargeIcon, View.List, View.Tile], views);
        Assert.Equal("readme.md", chosen);
        Assert.Equal(Path.Combine(tree.Root, "readme.md"), dialog.FileName);
    }
}
