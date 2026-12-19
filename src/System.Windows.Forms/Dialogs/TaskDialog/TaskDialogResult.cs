// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

namespace System.Windows.Forms;

/// <summary>
///  Specifies identifiers to indicate the return value of a task dialog.
/// </summary>
internal enum TaskDialogResult : int
{
    /// <summary>
    ///  No button was selected.
    /// </summary>
    None = 0,

    /// <summary>
    ///  The "OK" button was selected.
    /// </summary>
    OK = 1,

    /// <summary>
    ///  The "Cancel" button was selected.
    /// </summary>
    Cancel = 2,

    /// <summary>
    ///  The "Abort" button was selected.
    /// </summary>
    Abort = 3,

    /// <summary>
    ///  The "Retry" button was selected.
    /// </summary>
    Retry = 4,

    /// <summary>
    ///  The "Ignore" button was selected.
    /// </summary>
    Ignore = 5,

    /// <summary>
    ///  The "Yes" button was selected.
    /// </summary>
    Yes = 6,

    /// <summary>
    ///  The "No" button was selected.
    /// </summary>
    No = 7,

    /// <summary>
    ///  The "Close" button was selected.
    /// </summary>
    Close = 8,

    /// <summary>
    ///  The "Help" button was selected.
    /// </summary>
    Help = 9,

    /// <summary>
    ///  The "Try Again" button was selected.
    /// </summary>
    TryAgain = 0xa,

    /// <summary>
    ///  The "Continue" button was selected.
    /// </summary>
    Continue = 0xb
}
