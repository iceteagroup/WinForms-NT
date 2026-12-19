// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

namespace System.Windows.Forms;

public enum MessageBoxIcon
{
    /// <summary>
    ///  Specifies that the message box contain no symbols.
    /// </summary>
    None = 0,

    /// <summary>
    ///  Specifies that the message box contains a hand symbol.
    /// </summary>
    Hand = 0x10,

    /// <summary>
    ///  Specifies that the message box contains a question mark symbol.
    /// </summary>
    Question = 0x20,

    /// <summary>
    ///  Specifies that the message box contains an exclamation symbol.
    /// </summary>
    Exclamation = 0x30,

    /// <summary>
    ///  Specifies that the message box contains an asterisk symbol.
    /// </summary>
    Asterisk = 0x40,

    /// <summary>
    ///  Specifies that the message box contains a hand icon. This field is constant.
    /// </summary>
    Stop = Hand,

    /// <summary>
    ///  Specifies that the message box contains a hand icon.
    /// </summary>
    Error = Hand,

    /// <summary>
    ///  Specifies that the message box contains an exclamation icon.
    /// </summary>
    Warning = Exclamation,

    /// <summary>
    ///  Specifies that the message box contains an asterisk icon.
    /// </summary>
    Information = Asterisk,
}
