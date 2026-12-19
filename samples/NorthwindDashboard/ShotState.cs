// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
using System.Linq;
using System.Windows.Forms;
using NorthwindDashboard.Controls;
using NorthwindDashboard.Data;

namespace NorthwindDashboard
{
	/// <summary>
	///  A state of the dashboard that a script can ask for, the same on every platform (docs/NORTHWIND-SHOTS.md): a view,
	///  optionally the details dialog of the most recent order open over the Orders view, and the light or the dark theme.
	///  Given as command line options (<c>--view orders --dialog --theme dark</c>: desktop, iOS launch arguments), as a
	///  link (<c>winformsnt://northwind/orders?dialog=1&amp;theme=dark</c>: Android) or as a query string
	///  (<c>?view=orders&amp;dialog&amp;theme=dark</c>: the browser, which passes it as options).
	/// </summary>
	public sealed class ShotState
	{
		/// <summary>The three states of the screenshot set, by file name.</summary>
		public static readonly string[] Names = ["overview", "orders", "dialog"];

		public DashboardArea Area { get; init; }

		/// <summary>The order dialog open over the Orders view.</summary>
		public bool Dialog { get; init; }

		/// <summary>"light", "dark" (or another theme of <see cref="Nw.UseTheme"/>); <see langword="null"/> keeps the current one.</summary>
		public string Theme { get; init; }

		/// <summary>A state of the set by name: "overview", "orders" or "dialog".</summary>
		public static ShotState Named(string name, string theme = null) => new()
		{
			Area = name == "overview" ? DashboardArea.Overview : DashboardArea.Orders,
			Dialog = name == "dialog",
			Theme = theme
		};

		/// <summary>
		///  From options: <c>--view name</c>, <c>--dialog</c>, <c>--theme name</c>. <see langword="null"/> when none is given.
		/// </summary>
		public static ShotState FromArguments(string[] args)
		{
			string Option(string name)
			{
				int index = Array.IndexOf(args, name);
				return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
			}

			string view = Option("--view"), theme = Option("--theme");
			bool dialog = args.Contains("--dialog");
			if (view is null && theme is null && !dialog)
				return null;

			return new ShotState { Area = ParseArea(view), Dialog = dialog, Theme = theme };
		}

		/// <summary>
		///  From a link: the view is the path (<c>winformsnt://northwind/orders</c>) or <c>view=</c>; <c>dialog=1</c> and
		///  <c>theme=dark|light</c> in the query.
		/// </summary>
		public static ShotState FromUri(Uri uri)
		{
			if (uri is null || !string.Equals(uri.Host, "northwind", StringComparison.OrdinalIgnoreCase))
				return null;

			string view = uri.AbsolutePath.Trim('/');
			string theme = null;
			bool dialog = false;
			foreach (string item in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
			{
				string[] pair = item.Split('=', 2);
				string value = pair.Length > 1 ? Uri.UnescapeDataString(pair[1]) : "";
				switch (pair[0].ToLowerInvariant())
				{
					case "view":
						view = value;
						break;

					case "theme":
						theme = value;
						break;

					case "dialog":
						dialog = value is "" or "1" or "true";
						break;
				}
			}

			return new ShotState { Area = ParseArea(view), Dialog = dialog, Theme = theme };
		}

		/// <summary>
		///  Mobile: shows <paramref name="launch"/> (the state the application was started with, if any) once the page is
		///  loaded, and the state of every link received while it runs (Device.AppLinks:
		///  <c>adb shell am start -d "winformsnt://northwind/orders?dialog=1&amp;theme=dark"</c>).
		/// </summary>
		public static void Attach(MainPage page, ShotState launch)
		{
			System.Windows.Forms.Devices.Device.AppLinks.LinkReceived += (s, e) =>
			{
				if (!page.IsDisposed && FromUri(e.Uri) is { } state)
					state.Apply(page);
			};
			if (launch is not null)
				page.Load += (s, e) => page.BeginInvoke(() => launch.Apply(page));
		}

		/// <summary>
		///  Where the "NORTHWIND-STATE" lines go (the console; Android: the system log): one line once a state is shown and
		///  drawn, which the scripts wait for before they take the picture.
		/// </summary>
		public static Action<string> Log { get; set; } = Console.WriteLine;

		/// <summary>The name of the state in the screenshot set ("overview", "orders", "dialog"; else the view's name).</summary>
		public string Name => Dialog ? "dialog" : Area.ToString().ToLowerInvariant();

		/// <summary>
		///  Installs the theme (when given) and shows the view and the dialog; then logs
		///  <c>NORTHWIND-STATE &lt;name&gt; &lt;light|dark&gt; ...</c>. Returns the dialog, if any.
		/// </summary>
		public Form Apply(MainPage page)
		{
			ApplyTheme();
			Form dialog = page.ShowState(Area, Dialog);

			// After the layout and the first paint of the state.
			Timer timer = new() { Interval = 500 };
			timer.Tick += (s, e) =>
			{
				timer.Dispose();
				Log($"NORTHWIND-STATE {Name} {(Nw.IsDark ? "dark" : "light")} client {page.ClientSize.Width}x{page.ClientSize.Height} scale {page.DeviceDpi / 96f:0.##} " +
					$"profile {Responsive.ActiveProfile} font {Nw.FontFamilyName} platform {Application.Platform.Name}");
			};
			timer.Start();
			return dialog;
		}

		/// <summary>Installs the theme, when one is given and it is not the current one.</summary>
		public void ApplyTheme()
		{
			if (string.IsNullOrEmpty(Theme))
				return;

			string name = Theme.ToLowerInvariant() switch
			{
				"light" or "northwind" => "northwind",
				"dark" or "northwind-dark" => "northwind-dark",
				_ => null
			};
			if (name is null || Application.ThemeName != name)
				Nw.UseTheme(Theme);
		}

		private static DashboardArea ParseArea(string view) =>
			!string.IsNullOrEmpty(view) && Enum.TryParse(view, true, out DashboardArea area) ? area : DashboardArea.Overview;
	}
}
