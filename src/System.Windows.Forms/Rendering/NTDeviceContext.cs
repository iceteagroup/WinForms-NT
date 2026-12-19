// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
///  Resolves the <see cref="IDeviceContext"/> arguments of the Windows Forms drawing APIs (TextRenderer,
///  VisualStyleRenderer, ControlPaint). Windows Forms draws on the HDC of any device context; WinForms-NT draws with
///  System.Drawing.Managed and has no HDC, so the device context must give access to a <see cref="Graphics"/>: a
///  <see cref="Graphics"/> itself (the usual case: <c>e.Graphics</c>), or the event arguments that wrap one
///  (<see cref="PaintEventArgs"/>, <see cref="DrawItemEventArgs"/>...).
/// </summary>
internal static class NTDeviceContext
{
    internal const string UnsupportedMessage =
        "WinForms-NT draws with System.Drawing.Managed and has no device contexts (HDC): the IDeviceContext must be a "
        + "Graphics (or an object that wraps one, such as PaintEventArgs).";

    /// <summary>Returns the <see cref="Graphics"/> of a device context, or throws <see cref="ArgumentException"/>.</summary>
    internal static Graphics GetGraphics(IDeviceContext dc, string paramName = "dc")
    {
        ArgumentNullException.ThrowIfNull(dc, paramName);
        return dc switch
        {
            Graphics graphics => graphics,
            INTGraphicsProvider provider => provider.NTGraphics,
            _ => throw new ArgumentException(UnsupportedMessage, paramName),
        };
    }
}

/// <summary>An <see cref="IDeviceContext"/> that wraps a <see cref="Graphics"/> (the HDC providers of Windows Forms).</summary>
internal interface INTGraphicsProvider
{
    Graphics NTGraphics { get; }
}
