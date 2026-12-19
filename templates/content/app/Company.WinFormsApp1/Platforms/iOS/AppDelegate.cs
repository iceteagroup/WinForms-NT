using Foundation;
using System.Windows.Forms.Platform.iOS;
using UIKit;

namespace Company.WinFormsApp1;

/// <summary>The iOS entry point: an application delegate that hosts the main form.</summary>
[Register("AppDelegate")]
public sealed class AppDelegate : WinFormsApplicationDelegate
{
    private static void Main(string[] args) => UIApplication.Main(args, null, typeof(AppDelegate));

    protected override void OnInitializeApplication()
    {
        ApplicationConfiguration.Initialize();
#if (hasTheme)
        Application.SetTheme("NT_THEME_NAME");
#endif
    }

    protected override Form CreateMainForm() => new MainForm();
}
