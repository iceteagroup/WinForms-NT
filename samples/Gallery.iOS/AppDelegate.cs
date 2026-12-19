// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Windows.Forms.Platform.iOS;
using Foundation;
using UIKit;
using WinFormsNT.Samples.iOS;

namespace GalleryMobile;

/// <summary>The whole iOS entry point: an application delegate that hosts the main form (shared with Gallery.Android).</summary>
[Register("AppDelegate")]
public sealed class AppDelegate : WinFormsApplicationDelegate
{
    private static void Main(string[] args) => UIApplication.Main(args, null, typeof(AppDelegate));

    /// <summary>Follow the system light/dark setting.</summary>
    protected override void OnInitializeApplication()
    {
        System.Windows.Forms.Application.SetColorMode(SystemColorMode.System);

        // Attached before the message loop runs: the link of a cold start is received too (CI check of tools/ios/coldlink.sh).
        ColdLinkSmoke.Attach();
    }

    protected override Form CreateMainForm() => new MainForm();

    protected override void OnMainFormShown(Form form)
    {
        if (Smoke.Enabled)
        {
            Smoke.Run("Gallery", () => GallerySmoke.RunAsync(form));
        }
        else
        {
            ColdLinkSmoke.OnMainFormShown(form);
        }
    }
}

/// <summary>The smoke run of the gallery (see <see cref="Smoke"/>).</summary>
internal static class GallerySmoke
{
    internal static async Task RunAsync(Form main)
    {
        await Smoke.Shot("main");

        // A tap on a tile is a click.
        Panel tile = Smoke.All(main).OfType<Panel>().First(p => p.Tag as string == "Panel 2");
        bool clicked = false;
        tile.Click += (s, e) => clicked = true;
        await Smoke.Tap(tile);
        Smoke.Check(clicked, "a tap on a tile did not click it");
        await Smoke.Shot("tapped-tile", system: false);

        // A tap on the text box focuses it and opens the keyboard; typed text reaches it.
        TextBox name = Smoke.All(main).OfType<TextBox>().First(t => t.PlaceholderText == "Tap to type");
        await Smoke.Tap(name);
        Smoke.Check(name.Focused, "a tap on the text box did not focus it");
        Smoke.Check(await Smoke.WaitFor(() => Smoke.Platform.IsKeyboardRequested, 3000), "the keyboard was not requested");
        Smoke.Platform.SimulateTyping("WinForms on iOS");
        await Smoke.Delay(300);
        Smoke.Check(name.Text == "WinForms on iOS", $"typed text: \"{name.Text}\"");
        Smoke.Log($"keyboard: working area {Screen.PrimaryScreen!.WorkingArea}");
        await Smoke.Shot("keyboard");

        // UITextInput: input method composition, auto-correction, the edit menu.
        await TextInputSmoke.RunAsync(main, name);

        // Done: hide the keyboard (the focus moves to a button).
        Smoke.Find<Button>(main, "Say hello").Focus();
        await Smoke.WaitFor(() => !Smoke.Platform.IsKeyboardRequested, 3000);

        // A long press on a tile opens its context menu.
        await Smoke.Tap(tile, hold: 700);
        bool menu = await Smoke.WaitFor(() => tile.ContextMenuStrip?.Visible == true, 2000);
        Smoke.Check(menu, "a long press did not open the context menu");
        await Smoke.Shot("context-menu", system: false);
        tile.ContextMenuStrip?.Close();

        // A modal dialog: the message loop keeps running while it waits.
        Button hello = Smoke.Find<Button>(main, "Say hello");
        main.BeginInvoke(() => hello.PerformClick());
        await Smoke.WaitFor(() => System.Windows.Forms.Application.OpenForms.Count > 1, 3000);
        await Smoke.Shot("messagebox", system: false);
        Form? dialog = System.Windows.Forms.Application.OpenForms.Cast<Form>().LastOrDefault(f => f != main);
        Smoke.Check(dialog is not null, "the message box did not open");
        dialog?.Close();
        await Smoke.Delay(300);

        // Accessibility: the elements VoiceOver reads, a double tap on a button.
        await AccessibilitySmoke.RunAsync(main);

        // The device features page.
        Smoke.Find<Button>(main, "Device features ›").PerformClick();
        bool device = await Smoke.WaitFor(() => System.Windows.Forms.Application.OpenForms.Cast<Form>().Any(f => f is DevicePage), 3000);
        Smoke.Check(device, "the Device page did not open");
        await Smoke.Shot("device-page");
        Form? page = System.Windows.Forms.Application.OpenForms.Cast<Form>().FirstOrDefault(f => f is DevicePage);
        if (page is not null)
        {
            await DeviceSmoke.RunAsync(page);
            page.Close();
        }

        // Drag and drop: drops of another app, this app's drag items, a drag inside the app.
        await DragDropSmoke.RunAsync(main);

        // The WebBrowser page: WKWebView placed on the control, the script bridge, navigation.
        await WebSmoke.RunAsync(main);

        // Audio and video: the Media page plays the color bars with AVFoundation.
        await MediaSmoke.RunAsync(main);

        // Local notifications: authorization, delivery in the foreground and in the background, tap.
        await NotificationSmoke.RunAsync();

        // Push notifications: APNs registration, pushes from xcrun simctl push in the foreground and the background, tap.
        await PushSmoke.RunAsync();
    }
}
