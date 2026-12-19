// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

namespace System.Windows.Forms;

/// <summary>
///  Specifies the return value for HITTEST on treeview.
/// </summary>
[Flags]
public enum TreeViewHitTestLocations
{
    /// <summary>
    ///  No Information.
    /// </summary>
    None = 1,

    /// <summary>
    ///  On Image.
    /// </summary>
    Image = 2,

    /// <summary>
    ///  On Label.
    /// </summary>
    Label = 4,

    /// <summary>
    ///  Indent.
    /// </summary>
    Indent = 8,

    /// <summary>
    ///  AboveClientArea.
    /// </summary>
    AboveClientArea = 0x100,

    /// <summary>
    ///  BelowClientArea.
    /// </summary>
    BelowClientArea = 0x200,

    /// <summary>
    ///  LeftOfClientArea.
    /// </summary>
    LeftOfClientArea = 0x800,

    /// <summary>
    ///  RightOfClientArea.
    /// </summary>
    RightOfClientArea = 0x400,

    /// <summary>
    ///  RightOfNode.
    /// </summary>
    RightOfLabel = 0x20,

    /// <summary>
    ///  StateImage.
    /// </summary>
    StateImage = 0x40,

    /// <summary>
    ///  PlusMinus.
    /// </summary>
    PlusMinus = 0x10,
}
