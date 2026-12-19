// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Windows.Forms.Platform.iOS;
using Foundation;
using NorthwindDashboard.Controls;
using NorthwindDashboard.Data;
using UIKit;
using WinFormsNT.Samples.iOS;

namespace NorthwindDashboard;

// Any orientation (phones run portrait, tablets landscape): the page fills the safe area, and its client width in points
// chooses the responsive profile (Phone up to 767, Tablet up to 1199, Default), again on every rotation or split view
// resize.
[Register("AppDelegate")]
public sealed class AppDelegate : WinFormsApplicationDelegate
{
	private static void Main(string[] args) => UIApplication.Main(args, null, typeof(AppDelegate));

	protected override void OnInitializeApplication()
	{
		// The live app formats for en-US (dates, currency).
		CultureInfo culture = CultureInfo.GetCultureInfo("en-US");
		CultureInfo.DefaultThreadCurrentCulture = CultureInfo.DefaultThreadCurrentUICulture = culture;
		Thread.CurrentThread.CurrentCulture = Thread.CurrentThread.CurrentUICulture = culture;

		// Launch arguments (scripts, docs/NORTHWIND-SHOTS.md): --view <name>, --dialog (the order dialog over the Orders
		// view), --theme dark|light, as on the desktop:
		//   xcrun simctl launch booted org.winformsnt.northwind --view orders --dialog --theme dark
		// With them nothing moves, and each state shown is reported on the console and in Documents/northwind-state.log
		// (tools/shots/ios.sh waits for the line, then takes the simulator's screenshot).
		// Nothing here may stop the launch: without usable arguments the app starts as usual.
		string[] arguments = NSProcessInfo.ProcessInfo.Arguments ?? [];
		_launch = ShotState.FromArguments(arguments);
		if (_launch is not null)
		{
			System.Windows.Forms.Animation.AnimationSettings.ReduceMotion = true;
			string[] folders = NSSearchPath.GetDirectories(NSSearchPathDirectory.DocumentDirectory, NSSearchPathDomain.User);
			string file = folders is { Length: > 0 } ? Path.Combine(folders[0], "northwind-state.log") : null;
			ShotState.Log = text =>
			{
				Console.WriteLine(text);
				try
				{
					if (file is not null)
					{
						Directory.CreateDirectory(Path.GetDirectoryName(file));
						File.AppendAllText(file, text + Environment.NewLine);
					}
				}
				catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
				{
					Console.WriteLine($"northwind-state.log: {ex.Message}");
				}
			};
			Console.WriteLine($"NORTHWIND-LAUNCH {_launch.Name} {_launch.Theme ?? "(the theme of the system)"}: {string.Join(' ', arguments, 1, Math.Max(0, arguments.Length - 1))}");
		}

		Nw.UseTheme(_launch?.Theme);
	}

	private ShotState _launch;

	// The page fills the screen (no window frame on iOS).
	protected override Form CreateMainForm()
	{
		MainPage page = new() { FormBorderStyle = FormBorderStyle.None };
		ShotState.Attach(page, _launch);
		return page;
	}

	protected override void OnMainFormShown(Form form)
	{
		if (Smoke.Enabled)
		{
			Smoke.Run("Northwind", () => RunSmokeAsync((MainPage)form));
		}
	}

	// Every view of the dashboard, then the order dialog.
	private static async Task RunSmokeAsync(MainPage page)
	{
		Smoke.Log($"profile {Responsive.ActiveProfile}, client {page.ClientSize}");
		foreach (DashboardArea area in Enum.GetValues<DashboardArea>())
		{
			page.ShowView(area);
			await Smoke.Shot(area.ToString(), system: area == DashboardArea.Overview);
		}

		page.ShowView(DashboardArea.Overview);
		ScrollableControl view = page.CurrentView;
		view.AutoScrollPosition = new System.Drawing.Point(0, 400);
		await Smoke.Shot("Overview-scrolled", system: false);

		Form dialog = page.CreateOrderDialog();
		dialog.Show(page);
		await Smoke.Shot("OrderDialog", system: false);
		dialog.Close();
	}
}
