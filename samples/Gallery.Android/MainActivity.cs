// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms;
using System.Windows.Forms.Platform.Android;
using Android.App;
using Android.Content;
using Android.Content.PM;

namespace GalleryMobile;

/// <summary>The whole Android entry point: an activity that hosts the main form.</summary>
[Activity(Label = "WinForms-NT Gallery", MainLauncher = true, Icon = "@mipmap/appicon",
    Theme = "@android:style/Theme.Material.Light.NoActionBar",
    ConfigurationChanges = WinFormsActivity.HandledConfigurationChanges, LaunchMode = LaunchMode.SingleTop,
    SupportsPictureInPicture = true)]
// Deep links: winformsnt://gallery/device opens the Device page (Device.AppLinks).
[IntentFilter([Intent.ActionView], Categories = [Intent.CategoryDefault, Intent.CategoryBrowsable], DataScheme = "winformsnt", DataHost = "gallery")]
public sealed class MainActivity : WinFormsActivity
{
    /// <summary>Follow the system light/dark setting.</summary>
    protected override void OnInitializeApplication()
    {
        System.Windows.Forms.Application.SetColorMode(SystemColorMode.System);
        WebPage.LogSink = text => Android.Util.Log.Info("GalleryWeb", text);
        MediaPage.LogSink = text => Android.Util.Log.Info("GalleryMedia", text);
    }

    protected override Form CreateMainForm() => new MainForm();
}
