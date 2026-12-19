// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Threading.Tasks;
using System.Windows.Forms.Devices;
using UIKit;

namespace System.Windows.Forms.Platform.iOS;

// The system's message box on iOS (NativeUI.Dialogs): a UIAlertController with the buttons in Windows' order; the
// Escape button has the cancel style (UIKit places it), the default button is the preferred action.
public sealed partial class IOSPlatform : IPlatformSystemMessageBox
{
    Task<DialogResult?> IPlatformSystemMessageBox.ShowMessageBoxAsync(IPlatformWindow? owner, PlatformMessageBoxRequest request)
    {
        TaskCompletionSource<DialogResult?> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        UIAlertController alert = UIAlertController.Create(
            request.Caption.Length > 0 ? request.Caption : null,
            request.Text,
            UIAlertControllerStyle.Alert);
        for (int i = 0; i < request.Buttons.Count; i++)
        {
            (string label, DialogResult result) = request.Buttons[i];
            UIAlertActionStyle style = result == request.EscapeResult ? UIAlertActionStyle.Cancel : UIAlertActionStyle.Default;
            UIAlertAction action = UIAlertAction.Create(label, style, _ => completion.TrySetResult(result));
            alert.AddAction(action);
            if (i == request.DefaultIndex && style == UIAlertActionStyle.Default)
            {
                alert.PreferredAction = action;
            }
        }

        Controller.Present(alert);
        return NTDeviceTasks.OnUIThread(completion.Task, null);
    }
}
