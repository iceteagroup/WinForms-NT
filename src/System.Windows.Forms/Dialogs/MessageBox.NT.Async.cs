// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms;

// WinForms-NT: MessageBox.ShowAsync, the overloads of MessageBox.Show without a nested message loop: the task
// completes with the button the user chose. They work on every platform, also where the calling code cannot block
// (Application.CanBlock, docs/WASM.md): await MessageBox.ShowAsync(this, "Saved.");
public partial class MessageBox
{
    /// <summary>
    ///  WinForms-NT: displays, without blocking the calling code, a message box with specified text, caption, and style with Help Button.
    /// </summary>
    public static Task<DialogResult> ShowAsync(
        string? text,
        string? caption,
        MessageBoxButtons buttons,
        MessageBoxIcon icon,
        MessageBoxDefaultButton defaultButton,
        MessageBoxOptions options,
        bool displayHelpButton)
    {
        return ShowCoreAsync(null, text, caption, buttons, icon, defaultButton, options, displayHelpButton);
    }

    /// <summary>
    ///  WinForms-NT: displays, without blocking the calling code, a message box with specified text, caption, style and Help file Path .
    /// </summary>
    public static Task<DialogResult> ShowAsync(
        string? text,
        string? caption,
        MessageBoxButtons buttons,
        MessageBoxIcon icon,
        MessageBoxDefaultButton defaultButton,
        MessageBoxOptions options,
        string helpFilePath)
    {
        HelpInfo hpi = new(helpFilePath);
        return ShowCoreAsync(null, text, caption, buttons, icon, defaultButton, options, hpi);
    }

    /// <summary>
    ///  WinForms-NT: displays, without blocking the calling code, a message box with specified text, caption, style and Help file Path for a IWin32Window.
    /// </summary>
    public static Task<DialogResult> ShowAsync(
        IWin32Window? owner,
        string? text,
        string? caption,
        MessageBoxButtons buttons,
        MessageBoxIcon icon,
        MessageBoxDefaultButton defaultButton,
        MessageBoxOptions options,
        string helpFilePath)
    {
        HelpInfo hpi = new(helpFilePath);
        return ShowCoreAsync(owner, text, caption, buttons, icon, defaultButton, options, hpi);
    }

    /// <summary>
    ///  WinForms-NT: displays, without blocking the calling code, a message box with specified text, caption, style, Help file Path and keyword.
    /// </summary>
    public static Task<DialogResult> ShowAsync(
        string? text,
        string? caption,
        MessageBoxButtons buttons,
        MessageBoxIcon icon,
        MessageBoxDefaultButton defaultButton,
        MessageBoxOptions options,
        string helpFilePath,
        string keyword)
    {
        HelpInfo hpi = new(helpFilePath, keyword);
        return ShowCoreAsync(null, text, caption, buttons, icon, defaultButton, options, hpi);
    }

    /// <summary>
    ///  WinForms-NT: displays, without blocking the calling code, a message box with specified text, caption, style, Help file Path and keyword for a IWin32Window.
    /// </summary>
    public static Task<DialogResult> ShowAsync(
        IWin32Window? owner,
        string? text,
        string? caption,
        MessageBoxButtons buttons,
        MessageBoxIcon icon,
        MessageBoxDefaultButton defaultButton,
        MessageBoxOptions options,
        string helpFilePath,
        string keyword)
    {
        HelpInfo hpi = new(helpFilePath, keyword);
        return ShowCoreAsync(owner, text, caption, buttons, icon, defaultButton, options, hpi);
    }

    /// <summary>
    ///  WinForms-NT: displays, without blocking the calling code, a message box with specified text, caption, style, Help file Path and HelpNavigator.
    /// </summary>
    public static Task<DialogResult> ShowAsync(
        string? text,
        string? caption,
        MessageBoxButtons buttons,
        MessageBoxIcon icon,
        MessageBoxDefaultButton defaultButton,
        MessageBoxOptions options,
        string helpFilePath,
        HelpNavigator navigator)
    {
        HelpInfo hpi = new(helpFilePath, navigator);
        return ShowCoreAsync(null, text, caption, buttons, icon, defaultButton, options, hpi);
    }

    /// <summary>
    ///  WinForms-NT: displays, without blocking the calling code, a message box with specified text, caption, style, Help file Path and HelpNavigator for IWin32Window.
    /// </summary>
    public static Task<DialogResult> ShowAsync(
        IWin32Window? owner,
        string? text,
        string? caption,
        MessageBoxButtons buttons,
        MessageBoxIcon icon,
        MessageBoxDefaultButton defaultButton,
        MessageBoxOptions options,
        string helpFilePath,
        HelpNavigator navigator)
    {
        HelpInfo hpi = new(helpFilePath, navigator);
        return ShowCoreAsync(owner, text, caption, buttons, icon, defaultButton, options, hpi);
    }

    /// <summary>
    ///  WinForms-NT: displays, without blocking the calling code, a message box with specified text, caption, style, Help file Path ,HelpNavigator and object.
    /// </summary>
    public static Task<DialogResult> ShowAsync(
        string? text,
        string? caption,
        MessageBoxButtons buttons,
        MessageBoxIcon icon,
        MessageBoxDefaultButton defaultButton,
        MessageBoxOptions options,
        string helpFilePath,
        HelpNavigator navigator,
        object? param)
    {
        HelpInfo hpi = new(helpFilePath, navigator, param);

        return ShowCoreAsync(null, text, caption, buttons, icon, defaultButton, options, hpi);
    }

    /// <summary>
    ///  WinForms-NT: displays, without blocking the calling code, a message box with specified text, caption, style, Help file Path ,HelpNavigator and object for a IWin32Window.
    /// </summary>
    public static Task<DialogResult> ShowAsync(
        IWin32Window? owner,
        string? text,
        string? caption,
        MessageBoxButtons buttons,
        MessageBoxIcon icon,
        MessageBoxDefaultButton defaultButton,
        MessageBoxOptions options,
        string helpFilePath,
        HelpNavigator navigator,
        object? param)
    {
        HelpInfo hpi = new(helpFilePath, navigator, param);

        return ShowCoreAsync(owner, text, caption, buttons, icon, defaultButton, options, hpi);
    }

    /// <summary>
    ///  WinForms-NT: displays, without blocking the calling code, a message box with specified text, caption, and style.
    /// </summary>
    public static Task<DialogResult> ShowAsync(
        string? text,
        string? caption,
        MessageBoxButtons buttons,
        MessageBoxIcon icon,
        MessageBoxDefaultButton defaultButton,
        MessageBoxOptions options)
    {
        return ShowCoreAsync(null, text, caption, buttons, icon, defaultButton, options, false);
    }

    /// <summary>
    ///  WinForms-NT: displays, without blocking the calling code, a message box with specified text, caption, and style.
    /// </summary>
    public static Task<DialogResult> ShowAsync(
        string? text,
        string? caption,
        MessageBoxButtons buttons,
        MessageBoxIcon icon,
        MessageBoxDefaultButton defaultButton)
    {
        return ShowCoreAsync(null, text, caption, buttons, icon, defaultButton, 0, false);
    }

    /// <summary>
    ///  WinForms-NT: displays, without blocking the calling code, a message box with specified text, caption, and style.
    /// </summary>
    public static Task<DialogResult> ShowAsync(
        string? text,
        string? caption,
        MessageBoxButtons buttons,
        MessageBoxIcon icon)
    {
        return ShowCoreAsync(null, text, caption, buttons, icon, MessageBoxDefaultButton.Button1, 0, false);
    }

    /// <summary>
    ///  WinForms-NT: displays, without blocking the calling code, a message box with specified text, caption, and style.
    /// </summary>
    public static Task<DialogResult> ShowAsync(string? text, string? caption, MessageBoxButtons buttons)
    {
        return ShowCoreAsync(null, text, caption, buttons, MessageBoxIcon.None, MessageBoxDefaultButton.Button1, 0, false);
    }

    /// <summary>
    ///  WinForms-NT: displays, without blocking the calling code, a message box with specified text and caption.
    /// </summary>
    public static Task<DialogResult> ShowAsync(string? text, string? caption)
    {
        return ShowCoreAsync(null, text, caption, MessageBoxButtons.OK, MessageBoxIcon.None, MessageBoxDefaultButton.Button1, 0, false);
    }

    /// <summary>
    ///  WinForms-NT: displays, without blocking the calling code, a message box with specified text.
    /// </summary>
    public static Task<DialogResult> ShowAsync(string? text)
    {
        return ShowCoreAsync(null, text, string.Empty, MessageBoxButtons.OK, MessageBoxIcon.None, MessageBoxDefaultButton.Button1, 0, false);
    }

    /// <summary>
    ///  WinForms-NT: displays, without blocking the calling code, a message box with specified text, caption, and style.
    /// </summary>
    public static Task<DialogResult> ShowAsync(
        IWin32Window? owner,
        string? text,
        string? caption,
        MessageBoxButtons buttons,
        MessageBoxIcon icon,
        MessageBoxDefaultButton defaultButton,
        MessageBoxOptions options)
    {
        return ShowCoreAsync(owner, text, caption, buttons, icon, defaultButton, options, false);
    }

    /// <summary>
    ///  WinForms-NT: displays, without blocking the calling code, a message box with specified text, caption, and style.
    /// </summary>
    public static Task<DialogResult> ShowAsync(
        IWin32Window? owner,
        string? text,
        string? caption,
        MessageBoxButtons buttons,
        MessageBoxIcon icon,
        MessageBoxDefaultButton defaultButton)
    {
        return ShowCoreAsync(owner, text, caption, buttons, icon, defaultButton, 0, false);
    }

    /// <summary>
    ///  WinForms-NT: displays, without blocking the calling code, a message box with specified text, caption, and style.
    /// </summary>
    public static Task<DialogResult> ShowAsync(
        IWin32Window? owner,
        string? text,
        string? caption,
        MessageBoxButtons buttons,
        MessageBoxIcon icon)
    {
        return ShowCoreAsync(owner, text, caption, buttons, icon, MessageBoxDefaultButton.Button1, 0, false);
    }

    /// <summary>
    ///  WinForms-NT: displays, without blocking the calling code, a message box with specified text, caption, and style.
    /// </summary>
    public static Task<DialogResult> ShowAsync(
        IWin32Window? owner,
        string? text,
        string? caption,
        MessageBoxButtons buttons)
    {
        return ShowCoreAsync(owner, text, caption, buttons, MessageBoxIcon.None, MessageBoxDefaultButton.Button1, 0, false);
    }

    /// <summary>
    ///  WinForms-NT: displays, without blocking the calling code, a message box with specified text and caption.
    /// </summary>
    public static Task<DialogResult> ShowAsync(IWin32Window? owner, string? text, string? caption)
    {
        return ShowCoreAsync(owner, text, caption, MessageBoxButtons.OK, MessageBoxIcon.None, MessageBoxDefaultButton.Button1, 0, false);
    }

    /// <summary>
    ///  WinForms-NT: displays, without blocking the calling code, a message box with specified text.
    /// </summary>
    public static Task<DialogResult> ShowAsync(IWin32Window? owner, string? text)
    {
        return ShowCoreAsync(owner, text, string.Empty, MessageBoxButtons.OK, MessageBoxIcon.None, MessageBoxDefaultButton.Button1, 0, false);
    }

    private static async Task<DialogResult> ShowCoreAsync(
        IWin32Window? owner,
        string? text,
        string? caption,
        MessageBoxButtons buttons,
        MessageBoxIcon icon,
        MessageBoxDefaultButton defaultButton,
        MessageBoxOptions options,
        HelpInfo hpi)
    {
        try
        {
            PushHelpInfo(hpi);
            return await ShowCoreAsync(owner, text, caption, buttons, icon, defaultButton, options, true).ConfigureAwait(true);
        }
        finally
        {
            PopHelpInfo();
        }
    }

    private static Task<DialogResult> ShowCoreAsync(
        IWin32Window? owner,
        string? text,
        string? caption,
        MessageBoxButtons buttons,
        MessageBoxIcon icon,
        MessageBoxDefaultButton defaultButton,
        MessageBoxOptions options,
        bool showHelp)
    {
        if (AppContextSwitches.NoClientNotifications)
        {
            return Task.FromResult(DialogResult.None);
        }

        ValidateMessageBoxStyle(owner, buttons, icon, defaultButton, options, showHelp);
        if (!showHelp && (options & (MessageBoxOptions.ServiceNotification | MessageBoxOptions.DefaultDesktopOnly)) != 0)
        {
            owner = null;
        }

        if (NTShowSystem(owner, text, caption, buttons, icon, defaultButton, options, showHelp) is { } system)
        {
            return Native();
        }

        return Drawn();

        async Task<DialogResult> Native()
            => await system.ConfigureAwait(true) ?? await Drawn().ConfigureAwait(true);

        Task<DialogResult> Drawn()
        {
            NTMessageBoxForm form = NTCreate(owner, text, caption, buttons, icon, defaultButton, options, showHelp, out Control? ownerControl);
            return Run(form, ownerControl);
        }

        static async Task<DialogResult> Run(NTMessageBoxForm form, Control? ownerControl)
        {
            try
            {
                return await (ownerControl is not null && ownerControl.Visible ? form.ShowDialogAsync(ownerControl) : form.ShowDialogAsync()).ConfigureAwait(true);
            }
            finally
            {
                form.Dispose();
            }
        }
    }

    /// <summary>
    ///  Shows a message box of the library itself: blocking where the platform can block (the result is returned and
    ///  <paramref name="completed"/> is called with it before the method returns), else without blocking
    ///  (<see cref="DialogResult.None"/> is returned at once and <paramref name="completed"/> is called when the user
    ///  has answered). The callers put what depends on the answer in <paramref name="completed"/>.
    /// </summary>
    internal static DialogResult NTShowOrBegin(
        IWin32Window? owner,
        string? text,
        string? caption,
        MessageBoxButtons buttons = MessageBoxButtons.OK,
        MessageBoxIcon icon = MessageBoxIcon.None,
        MessageBoxDefaultButton defaultButton = MessageBoxDefaultButton.Button1,
        MessageBoxOptions options = 0,
        Action<DialogResult>? completed = null)
    {
        if (Application.CanBlock)
        {
            DialogResult result = Show(owner, text, caption, buttons, icon, defaultButton, options);
            completed?.Invoke(result);
            return result;
        }

        NTForget(ShowAsync(owner, text, caption, buttons, icon, defaultButton, options), completed);
        return DialogResult.None;
    }

    /// <summary>Runs <paramref name="completed"/> on the UI thread with the result of a dialog shown without blocking; exceptions go to <see cref="Application.OnThreadException"/>.</summary>
    internal static async void NTForget(Task<DialogResult> task, Action<DialogResult>? completed)
    {
        try
        {
            DialogResult result = await task.ConfigureAwait(true);
            completed?.Invoke(result);
        }
        catch (Exception ex) when (!ex.IsCriticalException())
        {
            Application.OnThreadException(ex);
        }
    }
}
