using Android.App;
using System.Windows.Forms.Platform.Android;

namespace Company.WinFormsApp1;

/// <summary>The Android entry point: an activity that hosts the main form.</summary>
[Activity(Label = "Company.WinFormsApp1", MainLauncher = true, Theme = "@android:style/Theme.Material.Light.NoActionBar",
    ConfigurationChanges = WinFormsActivity.HandledConfigurationChanges)]
public sealed class MainActivity : WinFormsActivity
{
    protected override void OnInitializeApplication()
    {
        ApplicationConfiguration.Initialize();
#if (hasTheme)
        Application.SetTheme("NT_THEME_NAME");
#endif
    }

    protected override Form CreateMainForm() => new MainForm();
}
