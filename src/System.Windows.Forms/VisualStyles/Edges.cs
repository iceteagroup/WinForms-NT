// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

namespace System.Windows.Forms.VisualStyles;

[Flags]
public enum Edges
{
    Left = 1,
    Top = 2,
    Right = 4,
    Bottom = 8,
    Diagonal = 0x10,
}
