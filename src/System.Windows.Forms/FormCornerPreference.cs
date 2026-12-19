// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.


namespace System.Windows.Forms;

/// <summary>
///  Specifies the corner preference for a <see cref="Form"/> which can be
///  set using the <see cref="Form.FormCornerPreference"/> property.
/// </summary>
public enum FormCornerPreference
{
    /// <summary>
    ///  The default corner preference.
    /// </summary>
    Default = 0,

    /// <summary>
    ///  Do not round the corners of the form window.
    /// </summary>
    DoNotRound = 1,

    /// <summary>
    ///  Round the corners of the form window.
    /// </summary>
    Round = 2,

    /// <summary>
    ///  Round the corners of the form window with a small radius.
    /// </summary>
    RoundSmall = 3
}
