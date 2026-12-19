#if ANDROID
using Android.App;
using System.Windows.Forms.Platform.Android;

namespace WinFormsApp;

/// <summary>The Android entry point: an activity that hosts the main form.</summary>
[Activity(Label = "WinForms-NT SDK test", MainLauncher = true, Theme = "@android:style/Theme.Material.Light.NoActionBar",
    ConfigurationChanges = WinFormsActivity.HandledConfigurationChanges)]
public sealed class MainActivity : WinFormsActivity
{
    protected override void OnInitializeApplication() => ApplicationConfiguration.Initialize();

    protected override Form CreateMainForm() => new Form1();
}
#endif
