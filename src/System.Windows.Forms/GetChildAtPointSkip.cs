// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

namespace System.Windows.Forms;

[Flags]
public enum GetChildAtPointSkip
{
    None = 0x0,
    Invisible = 0x1,
    Disabled = 0x2,
    Transparent = 0x4
}
