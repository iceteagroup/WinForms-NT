// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

namespace System.Windows.Forms;

/// <summary>Specifies the formats used with text-related methods of the <see cref="Clipboard"/> and <see cref="DataObject"/> classes.</summary>
public enum TextDataFormat
{
    Text = 0,
    UnicodeText = 1,
    Rtf = 2,
    Html = 3,
    CommaSeparatedValue = 4,
}
