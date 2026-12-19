// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Collections;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Drawing.Imaging;

namespace System.Drawing.Design;

/// <summary>
///  Provides a base class for editors that may provide users with a user interface to visually edit the values
///  of the supported type or types.
/// </summary>
public class UITypeEditor
{
    // Feature switch, when set to false, UITypeEditor is not supported in trimmed applications.
    [FeatureSwitchDefinition("System.Drawing.Design.UITypeEditor.IsSupported")]
#pragma warning disable IDE0075 // Simplify conditional expression - the simpler expression is hard to read
    private static bool IsSupported { get; } =
        AppContext.TryGetSwitch("System.Drawing.Design.UITypeEditor.IsSupported", out bool isSupported)
            ? isSupported
            : true;
#pragma warning restore IDE0075

    static UITypeEditor()
    {
        // Trimming doesn't support UITypeEditor
        if (!IsSupported)
        {
            return;
        }

        // Our set of intrinsic editors.
        var intrinsicEditors = new Hashtable
        {
            // System.ComponentModel type Editors
            [typeof(DateTime)] = $"System.ComponentModel.Design.DateTimeEditor, {Assemblies.SystemDesign}",
            [typeof(Array)] = $"System.ComponentModel.Design.ArrayEditor, {Assemblies.SystemDesign}",
            [typeof(IList)] = $"System.ComponentModel.Design.CollectionEditor, {Assemblies.SystemDesign}",
            [typeof(ICollection)] = $"System.ComponentModel.Design.CollectionEditor, {Assemblies.SystemDesign}",
            [typeof(byte[])] = $"System.ComponentModel.Design.BinaryEditor, {Assemblies.SystemDesign}",
            [typeof(Stream)] = $"System.ComponentModel.Design.BinaryEditor, {Assemblies.SystemDesign}",

            // System.Windows.Forms type Editors
            [typeof(string[])] = $"System.Windows.Forms.Design.StringCollectionEditor, {Assemblies.SystemDesign}",
            [typeof(Collection<string>)] = $"System.Windows.Forms.Design.StringCollectionEditor, {Assemblies.SystemDesign}",
            [typeof(StringCollection)] = $"System.Windows.Forms.Design.StringCollectionEditor, {Assemblies.SystemDesign}",
            [typeof(System.Windows.Forms.ListBox.ObjectCollection)] = $"System.Windows.Forms.Design.StringCollectionEditor, {Assemblies.SystemDesign}",
            [typeof(System.Windows.Forms.CheckedListBox.ObjectCollection)] = $"System.Windows.Forms.Design.StringCollectionEditor, {Assemblies.SystemDesign}",
            [typeof(System.Windows.Forms.ComboBox.ObjectCollection)] = $"System.Windows.Forms.Design.StringCollectionEditor, {Assemblies.SystemDesign}",
            [typeof(System.Windows.Forms.AnchorStyles)] = $"System.Windows.Forms.Design.AnchorEditor, {Assemblies.SystemDesign}",
            [typeof(System.Windows.Forms.DockStyle)] = $"System.Windows.Forms.Design.DockEditor, {Assemblies.SystemDesign}",
            [typeof(System.Windows.Forms.DataGridViewColumnCollection)] = $"System.Windows.Forms.Design.DataGridViewColumnCollectionEditor, {Assemblies.SystemDesign}",
            [typeof(System.Windows.Forms.ToolStripItemCollection)] = $"System.Windows.Forms.Design.ToolStripCollectionEditor, {Assemblies.SystemDesign}",
            // NT: the types whose [Editor] attribute names an editor. A property finds it by that name; a lookup by the
            // type alone (TypeDescriptor.GetEditor(type)) only through this table.
            [typeof(System.Windows.Forms.Cursor)] = $"System.Drawing.Design.CursorEditor, {Assemblies.SystemDrawingDesign}",
            [typeof(System.Windows.Forms.Keys)] = $"System.Windows.Forms.Design.ShortcutKeysEditor, {Assemblies.SystemDesign}",
            [typeof(System.Windows.Forms.ToolStripStatusLabelBorderSides)] = $"System.Windows.Forms.Design.BorderSidesEditor, {Assemblies.SystemDesign}",
            [typeof(System.Windows.Forms.DataGridViewCellStyle)] = $"System.Windows.Forms.Design.DataGridViewCellStyleEditor, {Assemblies.SystemDesign}",
            [typeof(System.Windows.Forms.TreeNodeCollection)] = $"System.Windows.Forms.Design.TreeNodeCollectionEditor, {Assemblies.SystemDesign}",
            [typeof(System.Windows.Forms.ImageList.ImageCollection)] = $"System.Windows.Forms.Design.ImageCollectionEditor, {Assemblies.SystemDesign}",

            // System.Drawing.Design type Editors
            [typeof(Bitmap)] = $"System.Drawing.Design.BitmapEditor, {Assemblies.SystemDrawingDesign}",
            [typeof(Color)] = $"System.Drawing.Design.ColorEditor, {Assemblies.SystemDrawingDesign}",
            [typeof(ContentAlignment)] = $"System.Drawing.Design.ContentAlignmentEditor, {Assemblies.SystemDrawingDesign}",
            [typeof(Font)] = $"System.Drawing.Design.FontEditor, {Assemblies.SystemDrawingDesign}",
            // No way to add Font.Name and associate it with FontNameEditor.
            [typeof(Icon)] = $"System.Drawing.Design.IconEditor, {Assemblies.SystemDrawingDesign}",
            [typeof(Image)] = $"System.Drawing.Design.ImageEditor, {Assemblies.SystemDrawingDesign}",
            [typeof(Metafile)] = $"System.Drawing.Design.MetafileEditor, {Assemblies.SystemDrawingDesign}",
        };

        // Add our intrinsic editors to TypeDescriptor.
        TypeDescriptor.AddEditorTable(typeof(UITypeEditor), intrinsicEditors);
        NTKeepEditorsFoundByName();
    }

    /// <summary>
    ///  WinForms-NT: the editors live in the design assembly (<see cref="System.Windows.Forms.Design.NTDesignAssembly"/>), and only their names
    ///  refer to them, in the table above and in the [Editor] attributes: a trimmed application keeps them, with the
    ///  constructors they are created through, as long as type editors are supported at all.
    /// </summary>
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, "System.ComponentModel.Design.DateTimeEditor", System.Windows.Forms.Design.NTDesignAssembly.Name)]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, "System.ComponentModel.Design.ArrayEditor", System.Windows.Forms.Design.NTDesignAssembly.Name)]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, "System.ComponentModel.Design.CollectionEditor", System.Windows.Forms.Design.NTDesignAssembly.Name)]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, "System.ComponentModel.Design.BinaryEditor", System.Windows.Forms.Design.NTDesignAssembly.Name)]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, "System.Windows.Forms.Design.StringCollectionEditor", System.Windows.Forms.Design.NTDesignAssembly.Name)]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, "System.Windows.Forms.Design.AnchorEditor", System.Windows.Forms.Design.NTDesignAssembly.Name)]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, "System.Windows.Forms.Design.DockEditor", System.Windows.Forms.Design.NTDesignAssembly.Name)]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, "System.Windows.Forms.Design.DataGridViewColumnCollectionEditor", System.Windows.Forms.Design.NTDesignAssembly.Name)]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, "System.Windows.Forms.Design.ToolStripCollectionEditor", System.Windows.Forms.Design.NTDesignAssembly.Name)]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, "System.Windows.Forms.Design.ShortcutKeysEditor", System.Windows.Forms.Design.NTDesignAssembly.Name)]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, "System.Windows.Forms.Design.BorderSidesEditor", System.Windows.Forms.Design.NTDesignAssembly.Name)]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, "System.Windows.Forms.Design.DataGridViewCellStyleEditor", System.Windows.Forms.Design.NTDesignAssembly.Name)]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, "System.Windows.Forms.Design.TreeNodeCollectionEditor", System.Windows.Forms.Design.NTDesignAssembly.Name)]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, "System.Windows.Forms.Design.ImageCollectionEditor", System.Windows.Forms.Design.NTDesignAssembly.Name)]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, "System.Drawing.Design.CursorEditor", System.Windows.Forms.Design.NTDesignAssembly.Name)]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, "System.Drawing.Design.BitmapEditor", System.Windows.Forms.Design.NTDesignAssembly.Name)]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, "System.Drawing.Design.ColorEditor", System.Windows.Forms.Design.NTDesignAssembly.Name)]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, "System.Drawing.Design.ContentAlignmentEditor", System.Windows.Forms.Design.NTDesignAssembly.Name)]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, "System.Drawing.Design.FontEditor", System.Windows.Forms.Design.NTDesignAssembly.Name)]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, "System.Drawing.Design.IconEditor", System.Windows.Forms.Design.NTDesignAssembly.Name)]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, "System.Drawing.Design.ImageEditor", System.Windows.Forms.Design.NTDesignAssembly.Name)]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, "System.ComponentModel.Design.MultilineStringEditor", System.Windows.Forms.Design.NTDesignAssembly.Name)]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, "System.Windows.Forms.Design.FormatStringEditor", System.Windows.Forms.Design.NTDesignAssembly.Name)]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, "System.Windows.Forms.Design.StringArrayEditor", System.Windows.Forms.Design.NTDesignAssembly.Name)]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, "System.Windows.Forms.Design.ListControlStringCollectionEditor", System.Windows.Forms.Design.NTDesignAssembly.Name)]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, "System.Windows.Forms.Design.LinkAreaEditor", System.Windows.Forms.Design.NTDesignAssembly.Name)]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, "System.Windows.Forms.Design.MaskPropertyEditor", System.Windows.Forms.Design.NTDesignAssembly.Name)]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, "System.Windows.Forms.Design.MaskedTextBoxTextEditor", System.Windows.Forms.Design.NTDesignAssembly.Name)]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, "System.Windows.Forms.Design.ColumnHeaderCollectionEditor", System.Windows.Forms.Design.NTDesignAssembly.Name)]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, "System.Windows.Forms.Design.ListViewItemCollectionEditor", System.Windows.Forms.Design.NTDesignAssembly.Name)]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, "System.Windows.Forms.Design.ListViewSubItemCollectionEditor", System.Windows.Forms.Design.NTDesignAssembly.Name)]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, "System.Windows.Forms.Design.RichTextBoxToolbarButtonCollectionEditor", System.Windows.Forms.Design.NTDesignAssembly.Name)]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, "System.Windows.Forms.Design.ListViewGroupCollectionEditor", System.Windows.Forms.Design.NTDesignAssembly.Name)]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, "System.Windows.Forms.Design.TabPageCollectionEditor", System.Windows.Forms.Design.NTDesignAssembly.Name)]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, "System.Windows.Forms.Design.ImageIndexEditor", System.Windows.Forms.Design.NTDesignAssembly.Name)]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, "System.Windows.Forms.Design.ToolStripImageIndexEditor", System.Windows.Forms.Design.NTDesignAssembly.Name)]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, "System.Windows.Forms.Design.DataMemberFieldEditor", System.Windows.Forms.Design.NTDesignAssembly.Name)]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, "System.Windows.Forms.Design.DataMemberListEditor", System.Windows.Forms.Design.NTDesignAssembly.Name)]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, "System.Windows.Forms.Design.DataGridViewColumnDataPropertyNameEditor", System.Windows.Forms.Design.NTDesignAssembly.Name)]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, "System.Windows.Forms.Design.InitialDirectoryEditor", System.Windows.Forms.Design.NTDesignAssembly.Name)]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, "System.Windows.Forms.Design.SelectedPathEditor", System.Windows.Forms.Design.NTDesignAssembly.Name)]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, "System.Windows.Forms.Design.HelpNamespaceEditor", System.Windows.Forms.Design.NTDesignAssembly.Name)]
    private static void NTKeepEditorsFoundByName()
    {
    }

    public UITypeEditor()
    {
        if (!IsSupported)
        {
            throw new NotSupportedException(string.Format(SR.ControlNotSupportedInTrimming, nameof(UITypeEditor)));
        }
    }

    /// <summary>
    ///  Determines if drop-down editors should be resizable by the user.
    /// </summary>
    public virtual bool IsDropDownResizable => false;

    /// <summary>
    ///  Edits the specified value using the editor style provided by <see cref="GetEditStyle()"/>.
    /// </summary>
    /// <param name="provider">An <see cref="IServiceProvider" /> that this editor can use to obtain services.</param>
    /// <param name="value">The object to edit.</param>
    public object? EditValue(IServiceProvider provider, object? value) => EditValue(null, provider, value);

    /// <summary>
    ///  Edits the specified value using the editor style provided by <see cref="GetEditStyle()"/>.
    /// </summary>
    /// <param name="context">
    ///  The <see cref="ITypeDescriptorContext" /> that can be used to gain additional context information.
    /// </param>
    /// <param name="provider">The <see cref="IServiceProvider" /> that this editor can use to obtain services.</param>
    /// <param name="value">The object to edit.</param>
    public virtual object? EditValue(ITypeDescriptorContext? context, IServiceProvider provider, object? value) => value;

    /// <summary>
    ///  WinForms-NT: edits the specified value without blocking the calling code; the task completes with the edited
    ///  value. The <see cref="System.Windows.Forms.PropertyGrid"/> calls it instead of
    ///  <see cref="EditValue(ITypeDescriptorContext?, IServiceProvider, object?)"/> where the platform cannot block
    ///  (<see cref="System.Windows.Forms.Application.CanBlock"/> is <see langword="false"/>: a browser without
    ///  JavaScript Promise Integration). An editor that shows a drop-down or a dialog overrides it and awaits
    ///  <see cref="System.Windows.Forms.Design.IWindowsFormsEditorService.DropDownControlAsync(System.Windows.Forms.Control)"/>
    ///  or <see cref="System.Windows.Forms.Design.IWindowsFormsEditorService.ShowDialogAsync(System.Windows.Forms.Form)"/>;
    ///  the editors of the library do. The default calls the synchronous method, whose blocking calls throw
    ///  <see cref="PlatformNotSupportedException"/> there.
    /// </summary>
    public virtual Task<object?> EditValueAsync(ITypeDescriptorContext? context, IServiceProvider provider, object? value)
        => Task.FromResult(EditValue(context, provider, value));

    /// <summary>
    ///  Gets the <see cref="UITypeEditorEditStyle"/> of the Edit method.
    /// </summary>
    public UITypeEditorEditStyle GetEditStyle() => GetEditStyle(null);

    /// <summary>
    ///  Gets a value indicating whether this editor supports painting a representation of an object's value.
    /// </summary>
    public bool GetPaintValueSupported() => GetPaintValueSupported(null);

    /// <summary>
    ///  Gets a value indicating whether this editor supports painting a representation of an object's value.
    /// </summary>
    /// <param name="context">
    ///  The <see cref="ITypeDescriptorContext" /> that can be used to gain additional context information.
    /// </param>
    public virtual bool GetPaintValueSupported(ITypeDescriptorContext? context) => false;

    /// <summary>
    ///  Gets the editing style of the Edit method.
    /// </summary>
    /// <param name="context">
    ///  The <see cref="ITypeDescriptorContext" /> that can be used to gain additional context information.
    /// </param>
    public virtual UITypeEditorEditStyle GetEditStyle(ITypeDescriptorContext? context) => UITypeEditorEditStyle.None;

    /// <summary>
    ///  Paints a representative value of the specified object to the specified canvas.
    /// </summary>
    /// <param name="value">The object whose value this type editor will display. </param>
    /// <param name="canvas">A drawing canvas on which to paint the representation of the object's value. </param>
    /// <param name="rectangle">A <see cref="Rectangle" /> within whose boundaries to paint the value. </param>
    public void PaintValue(object? value, Graphics canvas, Rectangle rectangle)
        => PaintValue(new PaintValueEventArgs(null, value, canvas, rectangle));

    /// <summary>
    ///  Paints a representative value of the specified object to the specified canvas.
    /// </summary>
    /// <param name="e">A <see cref="PaintValueEventArgs" /> that indicates what to paint and where to paint it. </param>
    public virtual void PaintValue(PaintValueEventArgs e) { }
}
