// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

namespace System.Windows.Forms.VisualStyles;

[Flags]
public enum TextMetricsPitchAndFamilyValues
{
    FixedPitch = 0x1,
    Vector = 0x2,
    TrueType = 0x4,
    Device = 0x8
}
