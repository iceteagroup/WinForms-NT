// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Windows.Forms.Platform.Browser;
using NorthwindDashboard.Controls;
using NorthwindDashboard.Data;

namespace NorthwindDashboard;

/// <summary>
///  The Northwind Dashboard in the page: the main form is the page (page mode, docs/WASM.md: it follows the page's
///  size, and the page width chooses the Phone/Tablet/Default profile). Query options: ?view=name (start on a view),
///  ?theme=dark|light|name, ?dialog (the Orders view with the order dialog of the last order open),
///  ?still (animations jump to their end: screenshots, docs/NORTHWIND-SHOTS.md), ?tour (every view in turn, WFNT-VIEW
///  markers), ?bench (scroll and view timings, WFNT-BENCH markers), ?nojspi (behave as a browser without JavaScript
///  Promise Integration). WFNT-LAYOUT lines give the page coordinates of the navigation buttons for
///  tools/browser/scenarios/northwind.js. The program uses only the asynchronous calls (Application.RunAsync,
///  ShowDialogAsync, MessageBox.ShowAsync, Application.DoEventsAsync), so it runs in every browser: with JSPI the loop
///  blocks inside RunAsync, without it the events of the page drive the loop (docs/WASM.md, "Two modes"). F8 shows a
///  message box (WFNT-MSGBOX lines).
/// </summary>
internal static class BrowserProgram
{
	private static async Task Main(string[] args)
	{
		long start = Stopwatch.GetTimestamp();

		// The live app formats for en-US (dates, currency).
		CultureInfo culture = CultureInfo.GetCultureInfo("en-US");
		CultureInfo.DefaultThreadCurrentCulture = CultureInfo.DefaultThreadCurrentUICulture = culture;
		Thread.CurrentThread.CurrentCulture = Thread.CurrentThread.CurrentUICulture = culture;

		// No system fonts in a page: Inter, the font of the live app (the family "Inter" with its Bold, and the family
		// "Inter SemiBold": what Nw.Font looks for), and DejaVu Sans for symbols and other scripts (Selawik and
		// Liberation Sans are built in). Loaded before anything reads Nw.FontFamilyName.
		string[] families = await BrowserApplication.LoadFontsAsync(
			"fonts/Inter-Regular.ttf", "fonts/Inter-SemiBold.ttf", "fonts/Inter-Bold.ttf",
			"fonts/DejaVuSans.ttf", "fonts/DejaVuSans-Bold.ttf");
		Console.WriteLine($"WFNT-START blocking={BrowserPlatform.BlockingMode}; fonts: {string.Join(", ", families)}");
		BrowserApplication.RunAsync(async () =>
		{
			if (args.Contains("--still"))
				System.Windows.Forms.Animation.AnimationSettings.ReduceMotion = true;

			Nw.UseTheme(Option(args, "--theme"));
			// The main form is the page (BrowserMainFormMode.Page, the default): no frame, the size of the viewport.
			MainPage page = new();
			if (Option(args, "--view") is string view && Enum.TryParse(view, true, out DashboardArea area))
				page.ShowView(area);

			page.Shown += (s, e) => page.BeginInvoke(() =>
			{
				Console.WriteLine($"WFNT-READY {Stopwatch.GetElapsedTime(start).TotalMilliseconds:F0} ms after Main, client {page.ClientSize.Width}x{page.ClientSize.Height}, profile {Responsive.ActiveProfile}, theme {Application.ThemeName}");
				PrintLayout(page);
				PrintFonts(page);
				if (args.Contains("--tour"))
					Tour(page, Option(args, "--interval") is string ms && int.TryParse(ms, out int interval) ? interval : 1200);
				else if (args.Contains("--bench"))
					_ = BenchAsync(page);
				else if (args.Contains("--dialog"))
					_ = ShowDialogAsync(page);
				else if (args.Contains("--still") && ShotState.FromArguments(args) is { } state)
					state.Apply(page); // The state of the screenshot set, as on the other platforms: prints NORTHWIND-STATE.
			});
			page.Resize += (s, e) => PrintLayout(page);
			page.ViewChanged += (s, e) =>
			{
				Console.WriteLine($"WFNT-VIEW {page.CurrentArea}");
				page.BeginInvoke(() =>
				{
					PrintLayout(page);
					PrintFonts(page);
				});
			};
			TrackActiveForm();
			TrackScrolling(page);
			Application.ThemeChanged += (s, e) => Console.WriteLine($"WFNT-THEME {Application.ThemeName}");

			// F8: a message box without blocking (the smoke test answers it).
			page.KeyPreview = true;
			page.KeyDown += async (s, e) =>
			{
				if (e.KeyCode == Keys.F8)
				{
					e.Handled = true;
					Console.WriteLine("WFNT-MSGBOX shown");
					DialogResult answer = await MessageBox.ShowAsync(page, "Refresh the dashboard data?", "Northwind", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
					Console.WriteLine($"WFNT-MSGBOX {answer} canBlock={Application.CanBlock}");
				}
			};
			await Application.RunAsync(page);
			Console.WriteLine("WFNT-EXIT");
		});
	}

	// The page coordinates of the controls the scenario clicks: the navigation buttons, the search button, the theme
	// button and the first row of the current view's grid.
	private static void PrintLayout(MainPage page)
	{
		if (!page.IsHandleCreated)
			return;

		List<string> items = [];
		foreach ((string name, Control control) in page.LayoutTargets())
		{
			if (control.Visible && control.IsHandleCreated)
			{
				Rectangle r = control.RectangleToScreen(control.ClientRectangle);
				items.Add($"{name}={r.X + r.Width / 2},{r.Y + r.Height / 2}");
			}
		}

		// The first row of the view's main grid (a double click opens the order dialog on the Orders view).
		if (FindGrid(page.CurrentView) is { RowCount: > 0 } grid)
		{
			Rectangle row = grid.RectangleToScreen(grid.GetRowDisplayRectangle(0, true));
			items.Add($"row={row.X + 60},{row.Y + row.Height / 2}");
		}

		Console.WriteLine("WFNT-LAYOUT " + string.Join(" ", items));
	}

	// The fonts the dashboard resolved (WFNT-FONTS, at startup and after each view change; items separated by "; "): the
	// shell's family, some mixin fonts, the page's own font and those of the view's grid (cells and column headers), as
	// family/style/size, so that the scenario can check that the page draws with Inter at the right weights.
	private static void PrintFonts(MainPage page)
	{
		static string Name(Font font) => font is null ? "-" : $"{font.FontFamily.Name}/{font.Style}/{font.SizeInPoints:0.##}pt";

		List<string> items =
		[
			$"family={Nw.FontFamilyName}",
			$"body={Name(Nw.Body)}",
			$"bodyStrong={Name(Nw.BodyStrong)}",
			$"pageTitle={Name(Nw.PageTitle)}",
			$"brand={Name(Nw.Brand)}",
			$"gridHeader={Name(Nw.GridHeader)}",
			$"page={Name(page.Font)}",
		];
		if (FindGrid(page.CurrentView) is { } grid)
		{
			items.Add($"grid.cells={Name(grid.DefaultCellStyle.Font ?? grid.Font)}");
			items.Add($"grid.headers={Name(grid.ColumnHeadersDefaultCellStyle.Font ?? grid.Font)}");
		}

		Console.WriteLine("WFNT-FONTS " + string.Join("; ", items));
	}

	private static DataGridView FindGrid(Control parent)
	{
		foreach (Control child in parent.Controls)
		{
			if (child is DataGridView { Visible: true } grid)
				return grid;

			if (FindGrid(child) is { } found)
				return found;
		}

		return null;
	}

	// Prints the scroll position of the current view and the statistics of the pre-painted scroll margin when they
	// change (WFNT-SCROLL lines, every 250 ms at most).
	private static void TrackScrolling(MainPage page)
	{
		string last = null;
		System.Windows.Forms.Timer timer = new() { Interval = 250 };
		timer.Tick += (s, e) =>
		{
			if (page.CurrentView is not { } view)
				return;

			(int composed, int missed, int bands) = BrowserPlatform.ScrollLayerStatistics;
			bool flinging = BrowserApplication.Platform?.IsFlinging == true;
			string text = $"view={page.CurrentArea} y={-view.AutoScrollPosition.Y} composed={composed} missed={missed} bands={bands} fling={(flinging ? 1 : 0)}";
			if (text != last)
			{
				last = text;
				Console.WriteLine("WFNT-SCROLL " + text);
			}
		};
		timer.Start();
	}

	// Prints the active form when it changes (WFNT-ACTIVE OrderDialog when a dialog opens over the page).
	private static void TrackActiveForm()
	{
		string last = null;
		Application.Idle += (s, e) =>
		{
			string name = Form.ActiveForm?.GetType().Name;
			if (name is not null && name != last)
			{
				last = name;
				Form form = Form.ActiveForm;
				string close = form.Controls.Find("closeButton", true) is [Control button, ..] && button.Visible
					? $" close={button.RectangleToScreen(button.ClientRectangle).X + button.Width / 2},{button.RectangleToScreen(button.ClientRectangle).Y + button.Height / 2}"
					: "";
				Console.WriteLine($"WFNT-ACTIVE {name} {form.Left},{form.Top} {form.Width}x{form.Height}{close}");
			}
		};
	}

	private static async Task ShowDialogAsync(MainPage page)
	{
		long t = Stopwatch.GetTimestamp();
		// The same state as on the other platforms (ShotState): the Orders view with the order selected under the dialog.
		page.ShowState(DashboardArea.Orders, false);
		page.SelectLastOrder();
		using Form dialog = page.CreateOrderDialog();
		dialog.Shown += (s, e) => Console.WriteLine($"WFNT-DIALOG shown {Stopwatch.GetElapsedTime(t).TotalMilliseconds:F0} ms");
		DialogResult result = await dialog.ShowDialogAsync(page);
		Console.WriteLine($"WFNT-DIALOG closed {result}");
	}

	private static void Tour(MainPage page, int interval)
	{
		DashboardArea[] areas = Enum.GetValues<DashboardArea>();
		int next = 0;
		System.Windows.Forms.Timer timer = new() { Interval = interval };
		async void Step()
		{
			if (next >= areas.Length)
			{
				timer.Stop();
				Console.WriteLine("WFNT-TOUR-DONE");
				return;
			}

			long t = Stopwatch.GetTimestamp();
			DashboardArea area = areas[next++];
			page.ShowView(area);
			await Application.DoEventsAsync();
			Console.WriteLine($"WFNT-TOUR {area} {Stopwatch.GetElapsedTime(t).TotalMilliseconds:F0} ms");
		}

		timer.Tick += (s, e) => Step();
		Step();
		timer.Start();
	}

	// View switches (first time: the view is created and laid out; second time: shown again) and programmatic scroll
	// steps of the Overview through the loop (each step: scroll, paint the uncovered strip, present). DoEventsAsync:
	// with JSPI it is DoEvents; without it each step waits for the page's next pass of the loop.
	private static async Task BenchAsync(MainPage page)
	{
		static double Median(List<double> values)
		{
			values.Sort();
			return values[values.Count / 2];
		}

		foreach (int pass in new[] { 1, 2 })
		{
			foreach (DashboardArea area in Enum.GetValues<DashboardArea>())
			{
				long t = Stopwatch.GetTimestamp();
				page.ShowView(area);
				await Application.DoEventsAsync();
				Console.WriteLine($"WFNT-BENCH view {area} pass {pass} {Stopwatch.GetElapsedTime(t).TotalMilliseconds:F1} ms");
			}
		}

		page.ShowView(DashboardArea.Overview);
		await Application.DoEventsAsync();
		ScrollableControl view = page.CurrentView;
		List<double> steps = [];
		int max = Math.Max(0, view.DisplayRectangle.Height - view.ClientSize.Height);
		for (int i = 0, y = 0; i < 120 && max > 0; i++)
		{
			y = (i / 40) % 2 == 0 ? Math.Min(max, y + 12) : Math.Max(0, y - 12);
			long t = Stopwatch.GetTimestamp();
			view.AutoScrollPosition = new Point(0, y);
			await Application.DoEventsAsync();
			steps.Add(Stopwatch.GetElapsedTime(t).TotalMilliseconds);
		}

		if (steps.Count > 0)
			Console.WriteLine($"WFNT-BENCH scroll-step {Median(steps):F1} ms median, max {steps.Max():F1} ({steps.Count} steps of 12 px, Overview {view.ClientSize.Width}x{view.ClientSize.Height})");

		view.AutoScrollPosition = Point.Empty;
		Console.WriteLine("WFNT-BENCH-DONE");
	}

	private static string Option(string[] args, string name)
	{
		int i = Array.IndexOf(args, name);
		return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
	}
}
