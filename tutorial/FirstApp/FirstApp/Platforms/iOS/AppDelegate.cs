using Foundation;
using System.Windows.Forms.Platform.iOS;
using UIKit;

namespace FirstApp;

/// <summary>The iOS entry point: an application delegate that hosts the main form.</summary>
[Register("AppDelegate")]
public sealed class AppDelegate : WinFormsApplicationDelegate
{
    private static void Main(string[] args) => UIApplication.Main(args, null, typeof(AppDelegate));

    protected override void OnInitializeApplication()
    {
        ApplicationConfiguration.Initialize();
    }

    // The form fills the screen: no title bar on a phone.
    protected override Form CreateMainForm() => new MainForm { FormBorderStyle = FormBorderStyle.None };
}
