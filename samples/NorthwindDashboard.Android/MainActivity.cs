// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using System.Windows.Forms.Platform.Android;
using Android.App;
using Android.Content;
using Android.Content.PM;
using NorthwindDashboard.Controls;

namespace NorthwindDashboard;

// Any orientation (phones run portrait, tablets landscape): the page fills the screen, and its client width in dp chooses
// the responsive profile (Phone up to 767 dp, Tablet up to 1199 dp, Default), again on every rotation or window resize,
// which the activity handles itself (no restart).
[Activity(Label = "Northwind", MainLauncher = true, Icon = "@mipmap/appicon",
    Theme = "@android:style/Theme.Material.Light.NoActionBar.Fullscreen",
    ConfigurationChanges = WinFormsActivity.HandledConfigurationChanges, LaunchMode = LaunchMode.SingleTop)]
// Deep links (scripts, docs/NORTHWIND-SHOTS.md): winformsnt://northwind/<view>?theme=dark|light&dialog=1 shows a view in a
// theme, with dialog=1 the order dialog over the Orders view, at launch or while the app runs:
//   adb shell am start -a android.intent.action.VIEW -d "winformsnt://northwind/orders?theme=dark\&dialog=1" org.winformsnt.northwind
[IntentFilter([Intent.ActionView], Categories = [Intent.CategoryDefault, Intent.CategoryBrowsable], DataScheme = "winformsnt", DataHost = "northwind")]
public sealed class MainActivity : WinFormsActivity
{
    private ShotState _launch;

    protected override void OnInitializeApplication()
    {
        // The live app formats for en-US (dates, currency).
        CultureInfo culture = CultureInfo.GetCultureInfo("en-US");
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.DefaultThreadCurrentUICulture = culture;
        Thread.CurrentThread.CurrentCulture = Thread.CurrentThread.CurrentUICulture = culture;

        ShotState.Log = text => Android.Util.Log.Info("Northwind", text);

        // Started by a link: its theme from the first frame, and nothing moves (scripts take screenshots).
        _launch = Intent?.Data?.ToString() is { Length: > 0 } link && Uri.TryCreate(link, UriKind.Absolute, out Uri uri) ? ShotState.FromUri(uri) : null;
        if (_launch is not null)
            System.Windows.Forms.Animation.AnimationSettings.ReduceMotion = true;

        Nw.UseTheme(_launch?.Theme);
    }

    // The page fills the screen (no window frame on Android).
    protected override Form CreateMainForm()
    {
        MainPage page = new() { FormBorderStyle = FormBorderStyle.None };
        ShotState.Attach(page, _launch);
        return page;
    }
}
