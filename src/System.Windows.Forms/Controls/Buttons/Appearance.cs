// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

namespace System.Windows.Forms;

/// <summary>
///  Specifies the appearance of a control.
/// </summary>
public enum Appearance
{
    /// <summary>
    ///  The default appearance defined by the control class.
    /// </summary>
    Normal = 0,

    /// <summary>
    ///  The appearance of a Windows button.
    /// </summary>
    Button = 1,

    /// <summary>
    ///  The appearance of a modern UI toggle switch.
    /// </summary>
    /// <remarks>
    ///  <para>
    ///   This value has no effect when <see cref="Control.VisualStylesMode"/> is set to
    ///   <see cref="VisualStylesMode.Disabled"/> or visual styles are not rendered.
    ///  </para>
    ///  <para>
    ///   In WinForms-NT the toggle switch is drawn by the theme (the <c>TOGGLESWITCH</c> parts, docs/THEMES.md) in
    ///   every other mode, <see cref="VisualStylesMode.Classic"/> included; upstream Windows Forms draws it from
    ///   <see cref="VisualStylesMode.Net11"/> on. Each control determines whether and how it supports this value:
    ///   <see cref="CheckBox"/> (two-state) and <see cref="RadioButton"/> do.
    ///  </para>
    /// </remarks>
    ToggleSwitch = 2
}
