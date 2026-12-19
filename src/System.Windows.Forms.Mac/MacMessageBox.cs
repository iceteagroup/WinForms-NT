// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform.Cocoa;

namespace System.Windows.Forms.Platform.Mac;

/// <summary>
///  The system's message box on macOS for <see cref="NativeUI.Dialogs"/>: an <c>NSAlert</c> run with <c>runModal</c>
///  (AppKit's modal loop; WinForms-NT's timers wait until it closes, as in Windows' own message box loop). Ported from
///  WPF-NT's <c>MacDialogs</c>.
/// </summary>
internal static class MacMessageBox
{
    private const nint AlertFirstButtonReturn = 1000;

    /// <summary>Shows the alert; completes with the button chosen.</summary>
    public static Task<DialogResult?> Show(PlatformMessageBoxRequest request)
    {
        using AutoreleasePool pool = new();
        nint alert = ObjC.Send(ObjC.New("NSAlert"), "autorelease");
        if (request.Caption.Length > 0)
        {
            ObjC.Send(alert, "setMessageText:", ObjC.NSString(request.Caption));
            ObjC.Send(alert, "setInformativeText:", ObjC.NSString(request.Text));
        }
        else
        {
            ObjC.Send(alert, "setMessageText:", ObjC.NSString(request.Text));
        }

        // NSAlertStyleWarning 0, Informational 1, Critical 2.
        ObjC.Send(alert, "setAlertStyle:", request.Icon switch
        {
            MessageBoxIcon.Error => 2,
            MessageBoxIcon.Warning => 0,
            _ => 1,
        });

        // The first button added is the default one (Return, the rightmost); AppKit gives Escape to a button named Cancel.
        List<(string Label, DialogResult Result)> order = AlertOrder(request);
        foreach ((string label, DialogResult result) in order)
        {
            nint button = ObjC.Send(alert, "addButtonWithTitle:", ObjC.NSString(label));
            if (result == request.EscapeResult && result != DialogResult.Cancel && result != order[0].Result)
            {
                ObjC.Send(button, "setKeyEquivalent:", ObjC.NSString("\u001b"));
            }
        }

        nint index = ObjC.Send(alert, "runModal") - AlertFirstButtonReturn;
        DialogResult? chosen = index >= 0 && index < order.Count ? order[(int)index].Result : request.EscapeResult;
        return Task.FromResult(chosen);
    }

    /// <summary>The buttons in the order they are added to the alert: the default first, then the others in Windows' order.</summary>
    internal static List<(string Label, DialogResult Result)> AlertOrder(PlatformMessageBoxRequest request)
    {
        List<(string, DialogResult)> order = [request.Buttons[request.DefaultIndex]];
        for (int i = 0; i < request.Buttons.Count; i++)
        {
            if (i != request.DefaultIndex)
            {
                order.Add(request.Buttons[i]);
            }
        }

        return order;
    }
}
