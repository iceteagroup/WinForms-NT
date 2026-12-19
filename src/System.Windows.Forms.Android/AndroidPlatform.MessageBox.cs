// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Threading.Tasks;
using System.Windows.Forms.Devices;
using AAlertDialog = Android.App.AlertDialog;
using ADialogClickEventArgs = Android.Content.DialogClickEventArgs;
using AIDialogInterface = Android.Content.IDialogInterface;
using AIDialogInterfaceOnCancelListener = Android.Content.IDialogInterfaceOnCancelListener;

namespace System.Windows.Forms.Platform.Android;

// The system's message box on Android (NativeUI.Dialogs): an AlertDialog with up to three buttons, positive (the first
// of Windows' order), negative (the second) and neutral (the third); Android shows them neutral, negative, positive
// from the left. Back and a tap outside answer the Escape button; a box without one (Yes/No, Abort/Retry/Ignore) must
// be answered. Ported from WPF-NT's AndroidDialogs.
public sealed partial class AndroidPlatform : IPlatformSystemMessageBox
{
    Task<DialogResult?> IPlatformSystemMessageBox.ShowMessageBoxAsync(IPlatformWindow? owner, PlatformMessageBoxRequest request)
    {
        TaskCompletionSource<DialogResult?> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        RunOnMainThread(() =>
        {
            try
            {
                AAlertDialog.Builder builder = new(Activity);
                if (request.Caption.Length > 0)
                {
                    builder.SetTitle(request.Caption);
                }

                builder.SetMessage(request.Text);
                builder.SetCancelable(request.EscapeResult is not null);
                for (int i = 0; i < request.Buttons.Count && i < 3; i++)
                {
                    (string label, DialogResult result) = request.Buttons[i];
                    EventHandler<ADialogClickEventArgs> click = (_, _) => completion.TrySetResult(result);
                    switch (i)
                    {
                        case 0:
                            builder.SetPositiveButton(label, click);
                            break;
                        case 1:
                            builder.SetNegativeButton(label, click);
                            break;
                        default:
                            builder.SetNeutralButton(label, click);
                            break;
                    }
                }

                builder.SetOnCancelListener(new CancelListener(() => completion.TrySetResult(request.EscapeResult)));
                builder.Show();
            }
            catch (Java.Lang.Exception)
            {
                // No window to show it in (the activity is finishing): WinForms-NT's message box.
                completion.TrySetResult(null);
            }
        });

        return NTDeviceTasks.OnUIThread(completion.Task, null);
    }

    private sealed class CancelListener(Action cancelled) : Java.Lang.Object, AIDialogInterfaceOnCancelListener
    {
        public void OnCancel(AIDialogInterface? dialog) => cancelled();
    }
}
