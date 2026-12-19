// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using NorthwindDashboard.Controls;
using NorthwindDashboard.Data;

namespace NorthwindDashboard
{
	internal static class Program
	{
		/// <summary>
		///  Runs the dashboard. Options:
		///  <c>--overlay</c> / <c>--classic</c> choose the scroll bar presentation (Application.ScrollBarMode; Android uses overlay);
		///  <c>--size WxH</c> sets the client size (default 1600x1000; it chooses the Phone/Tablet/Default profile);
		///  <c>--snapshot &lt;dir&gt;</c> renders every view at that size with the headless platform and saves
		///  &lt;dir&gt;/NN-View.png (add <c>--sdl</c> to render through the real window instead);
		///  <c>--view &lt;name&gt;</c> starts on a view; <c>--dialog</c> opens the details dialog of the most recent order over
		///  the Orders view; <c>--search &lt;query&gt;</c> opens the search palette; <c>--theme dark</c> uses the dark
		///  variant, <c>--theme &lt;name|path&gt;</c> another theme;
		///  <c>--shots &lt;dir&gt;</c> takes the screenshot set of docs/NORTHWIND-SHOTS.md with the real window of the
		///  backend (1440x900 unless <c>--size</c> is given): Overview, Orders and the order dialog over Orders, each read
		///  back from the screen, saved as &lt;dir&gt;/&lt;platform&gt;-&lt;light|dark&gt;-&lt;overview|orders|dialog&gt;.png
		///  (platform: linux, windows, macos), then exits (0, or 2 when a picture is missing).
		/// </summary>
		[STAThread]
		private static void Main(string[] args)
		{
			// The live app formats for en-US (dates, currency).
			CultureInfo culture = CultureInfo.GetCultureInfo("en-US");
			CultureInfo.DefaultThreadCurrentCulture = CultureInfo.DefaultThreadCurrentUICulture = culture;
			Thread.CurrentThread.CurrentCulture = Thread.CurrentThread.CurrentUICulture = culture;

			// --shots on macOS: the page keeps its size on a display smaller than it (the runners of CI have 1024x768), see
			// Shots. Before the backend starts: it reads the variable when it registers its window class.
			if (OperatingSystem.IsMacOS() && args.Contains("--shots"))
				Environment.SetEnvironmentVariable("WINFORMS_NT_UNCONSTRAINED", "1");

			// MCP (docs/MCP.md, "Hooks"): when an agent drives the dashboard, every call is audited in the trace output (the
			// logs tool shows it), and the agent may not change the employees' private data. Enabled with WINFORMS_NT_MCP=1.
			if (Environment.GetEnvironmentVariable("WINFORMS_NT_MCP") is { Length: > 0 } mcp && mcp != "0")
			{
				Application.EnableMcp(new McpOptions
				{
					Name = mcp == "1" ? null : mcp,
					BeforeCall = call =>
					{
						if (call.Tool == "props_set" && call.Arguments["path"]?.ToString() is "HomePhone" or "Salary")
							call.Refuse("the dashboard does not let an agent change private data");
					},
					AfterCall = call => System.Diagnostics.Trace.WriteLine($"MCP #{call.CallId} {call.Client}: {call.Tool} {call.Outcome} in " +
						$"{call.Duration.TotalMilliseconds:0} ms" + (call.Error is null ? "" : " (" + call.Error + ")")),
				});
			}

			string snapshot = Option(args, "--snapshot");
			if (snapshot is not null && !args.Contains("--sdl"))
				Application.SetPlatform(new System.Windows.Forms.Platform.Headless.HeadlessPlatform(new Size(1920, 1200)));

			// --overlay: mobile-style overlay scroll bars (what Android uses), --classic: classic ones.
			if (args.Contains("--overlay"))
				Application.ScrollBarMode = ScrollBarMode.Overlay;
			else if (args.Contains("--classic"))
				Application.ScrollBarMode = ScrollBarMode.Classic;

			// --theme dark: the dark variant of the sample's theme; another name or a file: that theme.
			Nw.UseTheme(Option(args, "--theme"));

			// --shots <dir>: the screenshot set; nothing moves (animations jump to their end).
			string shots = Option(args, "--shots");
			if (shots is not null)
				System.Windows.Forms.Animation.AnimationSettings.ReduceMotion = true;

			MainPage page = new() { StartPosition = FormStartPosition.CenterScreen };
			// --size WxH: the client size (412x915 is a phone in portrait, 1024x768 a tablet); it chooses the client profile.
			Size size = shots is not null ? new Size(1440, 900) : new Size(1600, 1000);
			if (Option(args, "--size") is string text && text.Split('x', 'X') is [string w, string h] &&
				int.TryParse(w, out int width) && int.TryParse(h, out int height))
				size = new Size(width, height);

			page.ClientSize = size;
			if (Option(args, "--view") is string view && Enum.TryParse(view, true, out DashboardArea area))
				page.ShowView(area);

			if (snapshot is not null)
			{
				Snapshot(page, snapshot);
				return;
			}

			if (shots is not null)
			{
				Shots.Run(page, shots, Nw.IsDark ? "dark" : "light", size);
				return;
			}

			// --dialog: the details dialog of the most recent order over the Orders view, once the window is shown.
			if (args.Contains("--dialog"))
				page.Shown += (s, e) => page.BeginInvoke(() => page.ShowState(DashboardArea.Orders, true));

			// --search <query>: opens the search palette once the window is shown.
			if (Option(args, "--search") is string query)
				page.Shown += (s, e) => page.BeginInvoke(() => page.ShowSearch(query));

			// The asynchronous start, as in the browser host (BrowserProgram): one code base for every platform. On the
			// desktop RunAsync runs the message loop on this thread and returns a completed task when the application
			// has exited (Main stays synchronous for [STAThread]).
			Application.RunAsync(page).GetAwaiter().GetResult();
		}

		private static string Option(string[] args, string name)
		{
			int index = Array.IndexOf(args, name);
			return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
		}

		// Shows each view and saves the window's client area.
		private static void Snapshot(MainPage page, string directory)
		{
			Directory.CreateDirectory(directory);
			page.Show();
			int index = 1;
			string only = Environment.GetEnvironmentVariable("NW_SNAPSHOT_ONLY");
			foreach (DashboardArea area in Enum.GetValues<DashboardArea>())
			{
				if (only is not null && !string.Equals(only, area.ToString(), StringComparison.OrdinalIgnoreCase))
				{
					index++;
					continue;
				}

				page.ShowView(area);
				Settle();
				using Bitmap bitmap = new(page.ClientSize.Width, page.ClientSize.Height, PixelFormat.Format32bppArgb);
				page.DrawClient(bitmap);
				string file = Path.Combine(directory, $"{index++:00}-{area}.png");
				bitmap.Save(file, ImageFormat.Png);
				Console.WriteLine(file);
			}

			// The order dialog of the last order.
			using (Form dialog = page.CreateOrderDialog())
			{
				dialog.StartPosition = FormStartPosition.Manual;
				dialog.Show(page);
				Settle();
				using Bitmap bitmap = new(dialog.Width, dialog.Height, PixelFormat.Format32bppArgb);
				dialog.DrawToBitmap(bitmap, new Rectangle(0, 0, dialog.Width, dialog.Height));
				string file = Path.Combine(directory, $"{index:00}-OrderDialog.png");
				bitmap.Save(file, ImageFormat.Png);
				Console.WriteLine(file);
				dialog.Close();
			}

			if (Environment.GetEnvironmentVariable("NW_SNAPSHOT_EXTRAS") is not null)
				Extras(page, directory);

			page.Close();
		}

		// NW_SNAPSHOT_EXTRAS=1: profile switches by resizing (Default → Tablet → Phone → Default on the Orders view), the
		// Phone drawer, and the Overview scrolled to its end on a phone. NW_SNAPSHOT_EXTRAS=scroll: only the Overview
		// scrolled by 200 px at the current size.
		private static void Extras(MainPage page, string directory)
		{
			void Save(string name)
			{
				Settle();
				using Bitmap bitmap = new(page.ClientSize.Width, page.ClientSize.Height, PixelFormat.Format32bppArgb);
				page.DrawClient(bitmap);
				string file = Path.Combine(directory, $"x-{name}.png");
				bitmap.Save(file, ImageFormat.Png);
				Console.WriteLine(file);
			}

			if (Environment.GetEnvironmentVariable("NW_SNAPSHOT_EXTRAS") == "scroll")
			{
				page.ShowView(DashboardArea.Overview);
				page.CurrentView.AutoScrollPosition = new Point(0, 200);
				Save("Overview-scrolled-200");
				return;
			}

			page.ShowView(DashboardArea.Orders);
			int step = 0;
			foreach (Size size in new Size[] { new(1600, 1000), new(1024, 768), new(412, 915), new(1600, 1000) })
			{
				page.ClientSize = size;
				Save($"Orders-{++step}-{size.Width}x{size.Height}-{Responsive.ActiveProfile}");
			}

			page.ClientSize = new Size(412, 915);
			page.ShowView(DashboardArea.Overview);
			page.OpenMenu();
			Save("Phone-drawer");
			page.ShowView(DashboardArea.Overview);
			ScrollableControl view = page.CurrentView;
			view.AutoScrollPosition = new Point(0, view.DisplayRectangle.Height);
			Save("Phone-Overview-end");
			view.AutoScrollPosition = new Point(0, 900);
			Save("Phone-Overview-900");
			page.ClientSize = new Size(1600, 1000);
			Save("Overview-back-to-Default");
			view.AutoScrollPosition = new Point(0, 200);
			Save("Overview-Default-scrolled-200");
		}

		private static void Settle()
		{
			for (int i = 0; i < 5; i++)
			{
				Application.DoEvents();
				Thread.Sleep(30);
			}
		}
	}
}
