using Android.App;
using System.Windows.Forms.Platform.Android;

namespace FirstApp;

/// <summary>The Android entry point: an activity that hosts the main form.</summary>
[Activity(Label = "FirstApp", MainLauncher = true, Theme = "@android:style/Theme.Material.Light.NoActionBar",
    ConfigurationChanges = WinFormsActivity.HandledConfigurationChanges)]
public sealed class MainActivity : WinFormsActivity
{
    protected override void OnInitializeApplication()
    {
        ApplicationConfiguration.Initialize();
    }

    // The form fills the screen: no title bar on a phone.
    protected override Form CreateMainForm() => new MainForm { FormBorderStyle = FormBorderStyle.None };
}
