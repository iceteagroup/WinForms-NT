// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Reflection;

namespace System.Windows.Forms.Tests;

/// <summary>
///  Regressions for the behavior differences found by running the dotnet/winforms unit tests against WinForms-NT
///  (tests/System.Windows.Forms.UpstreamTests, docs/HARDENING.md). Each test names the upstream test that found it.
/// </summary>
public class UpstreamRegressionTests : HeadlessTest
{
    // Button_AutoSizeMode_SetWithParentWithHandle_GetReturnsExpected, Control_CreateHandle_InvokeWithChildren_Success
    [Fact]
    public void Handle_OfVisibleParent_CreatesChildren()
    {
        using Control parent = new();
        using Button child = new() { Parent = parent };

        Assert.NotEqual(IntPtr.Zero, parent.Handle);

        Assert.True(parent.Created);
        Assert.True(child.IsHandleCreated);
        Assert.True(child.Created);
    }

    [Fact]
    public void Handle_OfInvisibleParent_DoesNotCreateChildren()
    {
        using Control parent = new() { Visible = false };
        using Button child = new() { Parent = parent };

        Assert.NotEqual(IntPtr.Zero, parent.Handle);

        Assert.False(parent.Created);
        Assert.False(child.IsHandleCreated);
    }

    // Control_CreateHandle_InvokeWithParent_Success: the parent realized for a child is not "created".
    [Fact]
    public void CreateControl_OfChild_DoesNotCreateParent()
    {
        using Control parent = new();
        using Control sibling = new() { Parent = parent };
        using Control child = new() { Parent = parent };

        child.CreateControl();

        Assert.True(child.Created);
        Assert.False(parent.Created);
        Assert.False(sibling.IsHandleCreated);
    }

    // SplitterPanel_Size_Set_GetReturnsExpected, Control_SetBounds_InvokeIntIntIntIntWithHandle_Success
    [Fact]
    public void NegativeSize_IsKeptWithoutHandle_AndClampedWithHandle()
    {
        using Control control = new();
        control.Size = new Size(-3, -4);
        Assert.Equal(new Size(-3, -4), control.Size);
        Assert.Equal(Size.Empty, control.ClientSize);

        Assert.NotEqual(IntPtr.Zero, control.Handle);
        Assert.Equal(Size.Empty, control.Size);

        control.Size = new Size(-1, -2);
        Assert.Equal(Size.Empty, control.Size);
        Assert.Equal(Size.Empty, control.ClientSize);
    }

    // Form_Opacity_Set_GetReturnsExpected
    [Fact]
    public void Form_Opacity_KeepsDoubleValue_AndAllowsTransparency()
    {
        using Form form = new();
        Assert.False(form.AllowTransparency);

        form.Opacity = 0.1;

        Assert.Equal(0.1, form.Opacity);
        Assert.True(form.AllowTransparency);
    }

    // Button_OnMouseUp_InvokeMouseDown_CallsMouseUp, TextBoxBase_OnMouseUp_Invoke_CallsMouseUp: a control that is not
    // in a window is never under the mouse (WindowFromPoint), so OnMouseUp does not click.
    [Fact]
    public void OnMouseUp_OfControlNotInWindow_DoesNotClick()
    {
        using SubButton button = new();
        int clicks = 0;
        button.Click += (s, e) => clicks++;

        button.CallOnMouseDown(new MouseEventArgs(MouseButtons.Left, 1, 0, 0, 0));
        button.CallOnMouseUp(new MouseEventArgs(MouseButtons.Left, 1, 2, 3, 0));

        Assert.Equal(0, clicks);
    }

    [Fact]
    public void Click_OfButtonInShownForm_StillClicks()
    {
        using Form form = new() { FormBorderStyle = FormBorderStyle.None, ClientSize = new Size(200, 100) };
        using Button button = new() { Bounds = new Rectangle(10, 10, 80, 30) };
        form.Controls.Add(button);
        form.Show();
        DoEvents();
        int clicks = 0;
        button.Click += (s, e) => clicks++;

        WindowOf(form).MouseDown(50, 25);
        WindowOf(form).MouseUp(50, 25);
        DoEvents();

        Assert.Equal(1, clicks);
    }

    // ToolStripComboBox_SelectionStart_SetAndGet, ComboBoxTests.CtrlBackspaceTextChanged
    [Fact]
    public void ComboBox_Selection_IsKeptBeforeTheComboBoxIsShown()
    {
        using ComboBox comboBox = new();
        comboBox.Items.AddRange(["Item1", "Item2"]);
        comboBox.SelectedIndex = 1;

        comboBox.SelectionStart = 1;
        comboBox.SelectionLength = 3;

        Assert.Equal(1, comboBox.SelectionStart);
        Assert.Equal(3, comboBox.SelectionLength);
        Assert.Equal("tem", comboBox.SelectedText);
    }

    // ToolStripTextBox_GetFirstCharIndexOfCurrentLine_Success
    [Fact]
    public void TextBox_GetFirstCharIndexOfCurrentLine_UsesSelectionSetBeforeTheHandle()
    {
        using TextBox textBox = new() { Multiline = true, Text = "Hello\r\nWorld\r\nTest" };
        textBox.SelectionStart = 7;

        Assert.Equal(7, textBox.GetFirstCharIndexOfCurrentLine());
    }

    // TreeNode_Bounds_GetWithTreeView_ReturnsExpected, TreeView_GetNodeAt_InvokePointNotEmptyValid_Success,
    // TreeView_HitTest_InvokePointNotEmptyInvalid_Success
    [Fact]
    public void TreeView_Queries_WorkBeforeTheTreeViewIsShown()
    {
        using TreeView treeView = new();
        TreeNode node = new("Some Long Text");
        treeView.Nodes.Add(node);

        Rectangle bounds = node.Bounds;
        Assert.True(bounds.X > 0);
        Assert.True(bounds.Width > 0);
        Assert.Same(node, treeView.GetNodeAt(bounds.X + 1, bounds.Y + 1));
        Assert.Equal(TreeViewHitTestLocations.AboveClientArea | TreeViewHitTestLocations.LeftOfClientArea, treeView.HitTest(-1, -2).Location);
    }

    // ListBox_GetItemRectangle_InvokeWithoutHandle_ReturnsExpectedAndCreatedHandle,
    // ListView_GetItemRect_InvokeWithoutHandle_ReturnsExpectedAndCreatedHandle
    [Fact]
    public void ItemRectangles_WorkBeforeTheListIsShown()
    {
        using ListBox listBox = new();
        listBox.Items.Add("item");
        Assert.True(listBox.GetItemRectangle(0).Width > 0);

        using ListView listView = new();
        listView.Items.Add("item");
        Assert.True(listView.GetItemRect(0).Width > 0);
    }

    // The upstream tests override these (internal in Windows Forms, they were protected).
    [Fact]
    public void OnParentHandleRecreated_IsNotPublicApi()
    {
        MethodInfo method = typeof(Control).GetMethod("OnParentHandleRecreated", BindingFlags.Instance | BindingFlags.NonPublic)!;
        Assert.True(method.IsAssembly);
    }

    private sealed class SubButton : Button
    {
        public void CallOnMouseDown(MouseEventArgs e) => OnMouseDown(e);

        public void CallOnMouseUp(MouseEventArgs e) => OnMouseUp(e);
    }
}
