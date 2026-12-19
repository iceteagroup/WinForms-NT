// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms.Devices;
using Foundation;
using MessageUI;
using UIKit;

namespace System.Windows.Forms.Platform.iOS;

/// <summary>Opening URLs for the communication modules (<c>canOpenURL</c> needs the scheme in <c>LSApplicationQueriesSchemes</c>).</summary>
internal static class IOSUrls
{
    internal static bool CanOpen(string url)
        => NSUrl.FromString(url) is { } nsUrl && UIApplication.SharedApplication.CanOpenUrl(nsUrl);

    internal static Task<bool> OpenAsync(string url)
    {
        TaskCompletionSource<bool> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        if (NSUrl.FromString(url) is not { } nsUrl)
        {
            IOSDevice.Log($"Not a valid URL: {url}");
            completion.SetResult(false);
        }
        else
        {
            UIApplication.SharedApplication.OpenUrl(nsUrl, new UIApplicationOpenUrlOptions(), success => completion.TrySetResult(success));
        }

        return completion.Task;
    }
}

/// <summary>
///  The mail composer (<c>MFMailComposeViewController</c>, attachments included) when a mail account is set up; else a
///  <c>mailto:</c> link (the Mail app, without the attachments), as in the simulator, which has no mail account.
///  Completes with <see langword="true"/> when the mail was sent or saved as a draft (the link: when it opened).
/// </summary>
internal sealed class IOSEmail : IPlatformEmail
{
    private readonly IOSDevice _device;

    internal IOSEmail(IOSDevice device) => _device = device;

    public bool IsComposeSupported => MFMailComposeViewController.CanSendMail || IOSUrls.CanOpen("mailto:someone@example.com");

    public Task<bool> ComposeAsync(EmailMessage message)
    {
        if (!MFMailComposeViewController.CanSendMail)
        {
            if (message.Attachments.Count > 0)
            {
                IOSDevice.Log("Device.Email: no mail account, opening a mailto: link without the attachments");
            }

            return IOSUrls.OpenAsync(message.ToMailtoLink());
        }

        TaskCompletionSource<bool> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        MFMailComposeViewController composer = new();
        composer.SetToRecipients([.. message.To]);
        composer.SetCcRecipients([.. message.Cc]);
        composer.SetBccRecipients([.. message.Bcc]);
        composer.SetSubject(message.Subject ?? string.Empty);
        composer.SetMessageBody(message.Body ?? string.Empty, message.BodyFormat == EmailBodyFormat.Html);
        foreach (EmailAttachment attachment in message.Attachments)
        {
            composer.AddAttachmentData(NSData.FromArray(File.ReadAllBytes(attachment.FullPath)), attachment.ContentType, attachment.FileName);
        }

        composer.Finished += (s, e) =>
        {
            _device.OnPresentedFinished();
            e.Controller.DismissViewController(true, null);
            completion.TrySetResult(e.Result is MFMailComposeResult.Sent or MFMailComposeResult.Saved);
        };
        _device.Present(composer, () => completion.TrySetResult(false));
        return completion.Task;
    }
}

/// <summary>
///  The message composer (<c>MFMessageComposeViewController</c>) on devices that can send messages; else an
///  <c>sms:</c> link (the Messages app) when one can be opened. The simulator can do neither.
/// </summary>
internal sealed class IOSSms : IPlatformSms
{
    private readonly IOSDevice _device;

    internal IOSSms(IOSDevice device) => _device = device;

    public bool IsComposeSupported => MFMessageComposeViewController.CanSendText || IOSUrls.CanOpen("sms:");

    public Task<bool> ComposeAsync(SmsMessage message)
    {
        if (!MFMessageComposeViewController.CanSendText)
        {
            string link = NTMapLinks.AppleSms(message);
            if (!IOSUrls.CanOpen(link))
            {
                IOSDevice.Log("Device.Sms: this device cannot send messages");
                return Task.FromResult(false);
            }

            return IOSUrls.OpenAsync(link);
        }

        TaskCompletionSource<bool> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        MFMessageComposeViewController composer = new()
        {
            Recipients = [.. message.Recipients.Where(r => !string.IsNullOrWhiteSpace(r))],
            Body = message.Body ?? string.Empty,
        };
        composer.Finished += (s, e) =>
        {
            _device.OnPresentedFinished();
            e.Controller.DismissViewController(true, null);
            completion.TrySetResult(e.Result == MessageComposeResult.Sent);
        };
        _device.Present(composer, () => completion.TrySetResult(false));
        return completion.Task;
    }
}

/// <summary>The phone app with a <c>tel:</c> link (iOS asks the user to confirm the call). The simulator has no phone app.</summary>
internal sealed class IOSPhoneDialer : IPlatformPhoneDialer
{
    public bool IsSupported => IOSUrls.CanOpen("tel:123");

    public Task<bool> OpenAsync(string number)
        => IsSupported ? IOSUrls.OpenAsync("tel:" + Uri.EscapeDataString(number).Replace("%2B", "+")) : Task.FromResult(false);
}

/// <summary>Apple Maps through its universal link (<c>https://maps.apple.com/?...</c>): a place, an address or directions.</summary>
internal sealed class IOSMap : IPlatformMap
{
    public Task<bool> OpenAsync(PlatformMapRequest request) => IOSUrls.OpenAsync(NTMapLinks.Apple(request).AbsoluteUri);
}

/// <summary>The vibration of iPhones (<c>kSystemSoundID_Vibrate</c>, about 0.4 s: the duration is not adjustable). iPads have no motor.</summary>
internal sealed class IOSVibration : IPlatformVibration
{
    public bool IsSupported => UIDevice.CurrentDevice.UserInterfaceIdiom == UIUserInterfaceIdiom.Phone;

    public void Vibrate(TimeSpan duration) => AudioToolbox.SystemSound.Vibrate.PlaySystemSound();

    public void Cancel()
    {
    }
}

/// <summary>
///  Haptics with the feedback generators: impacts (light, medium, heavy; Click is light, LongPress medium), selection,
///  notifications (success, warning, error). iPhones only (iPads and the simulator ignore them).
/// </summary>
internal sealed class IOSHapticFeedback : IPlatformHapticFeedback
{
    public bool IsSupported => UIDevice.CurrentDevice.UserInterfaceIdiom == UIUserInterfaceIdiom.Phone;

    public void Perform(HapticFeedbackType type)
    {
        switch (type)
        {
            case HapticFeedbackType.Selection:
                using (UISelectionFeedbackGenerator selection = new())
                {
                    selection.SelectionChanged();
                }

                break;
            case HapticFeedbackType.Success or HapticFeedbackType.Warning or HapticFeedbackType.Error:
                using (UINotificationFeedbackGenerator notification = new())
                {
                    notification.NotificationOccurred(type switch
                    {
                        HapticFeedbackType.Success => UINotificationFeedbackType.Success,
                        HapticFeedbackType.Warning => UINotificationFeedbackType.Warning,
                        _ => UINotificationFeedbackType.Error,
                    });
                }

                break;
            default:
                using (UIImpactFeedbackGenerator impact = new(type switch
                {
                    HapticFeedbackType.Heavy => UIImpactFeedbackStyle.Heavy,
                    HapticFeedbackType.Medium or HapticFeedbackType.LongPress => UIImpactFeedbackStyle.Medium,
                    _ => UIImpactFeedbackStyle.Light,
                }))
                {
                    impact.ImpactOccurred();
                }

                break;
        }
    }
}
