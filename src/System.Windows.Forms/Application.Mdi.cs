// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

// WinForms-NT extension: the application-wide default of Form.MdiDisplayMode (tabbed MDI). Not Windows Forms API.
public sealed partial class Application
{
    private static MdiDisplayMode? s_defaultMdiDisplayMode;

    /// <summary>
    ///  Gets how the MDI containers show their MDI children unless <see cref="Form.MdiDisplayMode"/> is set: the mode
    ///  set with <see cref="SetDefaultMdiDisplayMode(MdiDisplayMode)"/>, or else <see cref="MdiDisplayMode.Tabs"/> on
    ///  Android and iOS phones (overlapping windows do not fit a phone screen) and <see cref="MdiDisplayMode.Windows"/>
    ///  everywhere else (desktop, tablets). WinForms-NT extension.
    /// </summary>
    public static MdiDisplayMode DefaultMdiDisplayMode
        => s_defaultMdiDisplayMode ?? (NTIsPhone() ? MdiDisplayMode.Tabs : MdiDisplayMode.Windows);

    /// <summary>
    ///  Sets <see cref="DefaultMdiDisplayMode"/>: how the MDI containers whose <see cref="Form.MdiDisplayMode"/> is not
    ///  set show their MDI children. The open MDI containers switch at once. WinForms-NT extension.
    /// </summary>
    /// <param name="mode">The display mode of the MDI children.</param>
    public static void SetDefaultMdiDisplayMode(MdiDisplayMode mode)
    {
        SourceGenerated.EnumValidator.Validate(mode);
        s_defaultMdiDisplayMode = mode;
        NTSyncMdiDisplayModes();
    }

    /// <summary>
    ///  Goes back to the platform default of <see cref="DefaultMdiDisplayMode"/> (tabs on Android and iOS phones,
    ///  windows elsewhere). WinForms-NT extension.
    /// </summary>
    public static void ResetDefaultMdiDisplayMode()
    {
        s_defaultMdiDisplayMode = null;
        NTSyncMdiDisplayModes();
    }

    /// <summary>Applies the display mode to every open MDI container.</summary>
    private static void NTSyncMdiDisplayModes()
    {
        foreach (NTTopLevelWindow window in NTWindowManager.Windows.ToArray())
        {
            if (window.Root is Form { IsMdiContainer: true, IsDisposed: false } form)
            {
                form.MdiClient.NTSyncDisplayMode();
            }
        }
    }

    /// <summary>Whether the application runs on a phone: Android or iOS with a screen narrower than a tablet.</summary>
    private static bool NTIsPhone()
    {
        if (!NTPlatform.IsInitialized)
        {
            return false;
        }

        Rectangle screen = Screen.PrimaryScreen?.Bounds ?? Rectangle.Empty;
        return NTIsPhone(NTPlatform.Current.Name, screen.Size);
    }

    /// <summary>
    ///  Whether a platform and a screen size (logical pixels) make a phone: Android and iOS with a smallest side under
    ///  600 (the Android sw600dp tablet threshold; every iPad is wider).
    /// </summary>
    internal static bool NTIsPhone(string platformName, Size screen)
        => platformName is "Android" or "iOS" && screen.Width > 0 && Math.Min(screen.Width, screen.Height) < 600;
}
