// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

namespace System.Windows.Forms;

/// <summary>
///  Specifies the style of a three-dimensional border.
/// </summary>
public enum Border3DStyle
{
    /// <summary>
    ///  The border is drawn outside the specified rectangle, preserving the
    ///  dimensions of the rectangle for drawing.
    /// </summary>
    Adjust = 0x2000,

    /// <summary>
    ///  The border has a raised outer edge and a sunken inner edge.
    /// </summary>
    Bump = 9,

    /// <summary>
    ///  The border has a with a sunken inner edge and a raised outer edge.
    /// </summary>
    Etched = 6,

    /// <summary>
    ///  The border has a with no three-dimensional effects.
    /// </summary>
    Flat = 0x4000 | 0xa,

    /// <summary>
    ///  The border has a with raised inner and outer edges.
    /// </summary>
    Raised = 5,

    /// <summary>
    ///  The border has a with a raised inner edge and no outer edge.
    /// </summary>
    RaisedInner = 4,

    /// <summary>
    ///  The border has a with a raised outer edge and no inner edge.
    /// </summary>
    RaisedOuter = 1,

    /// <summary>
    ///  The border has a with sunken inner and outer edges.
    /// </summary>
    Sunken = 0xa,

    /// <summary>
    ///  The border has a with a sunken inner edge and no outer edge.
    /// </summary>
    SunkenInner = 8,

    /// <summary>
    ///  The border has a with a sunken outer edge and no inner edge.
    /// </summary>
    SunkenOuter = 2,
}
