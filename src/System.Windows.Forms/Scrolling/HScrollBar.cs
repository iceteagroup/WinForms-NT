// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.ComponentModel;
using System.Drawing;
namespace System.Windows.Forms;

/// <summary>
///  Represents a standard Windows horizontal scroll bar.
/// </summary>
[SRDescription(nameof(SR.DescriptionHScrollBar))]
[ToolboxItem(true)]
public partial class HScrollBar : ScrollBar
{
    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            cp.Style |= 0;
            return cp;
        }
    }

    protected override Size DefaultSize
        => new(80, SystemInformation.NTClassicScrollBarSize);
}
