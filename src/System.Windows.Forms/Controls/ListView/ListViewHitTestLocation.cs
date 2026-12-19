// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

namespace System.Windows.Forms;

[Flags]
public enum ListViewHitTestLocations
{
    None = 1,
    AboveClientArea = 0x0100,
    BelowClientArea = 0x10,
    LeftOfClientArea = 0x40,
    RightOfClientArea = 0x20,
    Image = 2,
    StateImage = 0x0200,
    Label = 4
}
