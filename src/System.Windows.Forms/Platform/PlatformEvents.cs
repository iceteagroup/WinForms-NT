// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using Microsoft.Win32;

namespace System.Windows.Forms.Platform;

/// <summary>
///  Notifications of the system that are not about a window, reported by a platform (backend) to WinForms-NT. Call
///  them on the UI thread (from <see cref="IPlatform.ProcessEvents"/>).
/// </summary>
public static class PlatformEvents
{
    /// <summary>
    ///  A user preference changed, as Windows reports it with WM_SETTINGCHANGE (SystemEvents.UserPreferenceChanged):
    ///  <see cref="UserPreferenceCategory.Locale"/> when the region or the language (number, date and time formats)
    ///  changed. The cached culture data is refreshed and the controls that depend on it update their text.
    /// </summary>
    public static void OnUserPreferenceChanged(UserPreferenceCategory category) => Application.NTOnUserPreferenceChanged(category);
}
