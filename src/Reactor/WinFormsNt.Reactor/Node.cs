// Copyright (c) Ice Tea Group LLC.
// Licensed under the MIT license.

using System.ComponentModel;
using NT.Reactor;

namespace System.Windows.Forms.Reactor;

/// <summary>
/// A node that stands for a WinForms NT control (or a tool strip item) of type <typeparamref name="T"/>. The generated
/// fluent methods set its properties (<c>.Text("OK")</c>, <c>.Dock(DockStyle.Top)</c>) and handle its events
/// (<c>.OnClick(b => ...)</c>); <see cref="NodeExtensions"/> adds its children. Made by the factory methods of
/// <see cref="ReactorComponent"/>: <c>Button()</c>, <c>Panel()</c>.
/// </summary>
/// <remarks>
/// Each render's changes to a control are made between <see cref="Control.SuspendLayout"/> and
/// <see cref="Control.ResumeLayout(bool)"/>; a control that leaves the tree is disposed.
/// </remarks>
public class Node<T> : ElementNode where T : System.ComponentModel.Component, new()
{
    protected override object CreateNative() => new T();

    protected override ChildSlot? GetDefaultSlot(object native) => WinFormsSlots.Default(native);

    protected override void DisposeNative(object native) => ((IDisposable)native).Dispose();

    protected override void OnCreated(object native) => (native as Control)?.SuspendLayout();

    protected override void BeginUpdate(object native) => (native as Control)?.SuspendLayout();

    protected override void EndUpdate(object native) => (native as Control)?.ResumeLayout(true);

    protected override void OnChildrenMounted(object native) => (native as Control)?.ResumeLayout(true);
}
