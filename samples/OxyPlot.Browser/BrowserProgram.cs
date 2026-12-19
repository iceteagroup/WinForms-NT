// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Windows.Forms.Platform.Browser;
using ExampleBrowser;
using ExampleLibrary;

namespace OxyPlotBrowser;

/// <summary>
///  OxyPlot's Windows Forms example browser (its MainForm, compiled unchanged from the submodule) in the page: the
///  main form is the page (page mode, docs/WASM.md). Only the asynchronous entry point is used
///  (<see cref="Application.RunAsync(Form)"/>), so it runs with and without JavaScript Promise Integration.
///  Query options: ?example=&lt;index&gt;|&lt;Category/Title&gt;|&lt;text in a title&gt; (the example shown first; the
///  first one by default, ?example=none for none), ?theme=&lt;theme name&gt;, ?dark, ?window (the form as a window on the
///  page), ?nojspi (behave as a browser without JSPI), ?layout (WFNT-NODES lines: the page coordinates of the visible
///  tree nodes, for tools/browser/scenarios/oxyplot.js). On a narrow page (a phone) the tree goes above the plot.
///  Markers: WFNT-START, WFNT-READY, WFNT-SELECT (a node selected), WFNT-EXAMPLE (an example selected), WFNT-PLOT (the
///  plot of the selection painted).
/// </summary>
internal static class BrowserProgram
{
	// Below this width (CSS pixels) the split container stacks the tree above the plot.
	private const int NarrowWidth = 700;

	private static async Task Main(string[] args)
	{
		long start = Stopwatch.GetTimestamp();

		// No system fonts in a page: DejaVu Sans for symbols and other scripts (Selawik, for Segoe UI, OxyPlot's default
		// font, and Liberation Sans, for Arial, are built in).
		string[] families = await BrowserApplication.LoadFontsAsync("fonts/DejaVuSans.ttf", "fonts/DejaVuSans-Bold.ttf");
		Console.WriteLine($"WFNT-START blocking={BrowserPlatform.BlockingMode}; fonts: {string.Join(", ", families)}");
		if (args.Contains("--window"))
			BrowserApplication.MainFormMode = BrowserMainFormMode.Window;

		BrowserApplication.RunAsync(async () =>
		{
			if (Option(args, "--theme") is { } theme)
				Application.SetTheme(theme);

			if (args.Contains("--dark"))
				Application.SetColorMode(SystemColorMode.Dark);

			// The example browser keeps the selected example in its user settings (Properties.Settings, saved at every
			// selection). Their default provider writes user.config under Environment.GetFolderPath(LocalApplicationData),
			// which is empty in the browser (.NET on WebAssembly has no special folders): the settings are kept for the
			// page's lifetime instead (SessionSettingsProvider, a shim of this sample; OxyPlot's code is unchanged).
			SessionSettingsProvider.Use(ExampleBrowser.Properties.Settings.Default);
			using MainForm form = new();
			TreeView tree = Find<TreeView>(form, "treeView1");
			Control plot = Find<Control>(form, "plot1");
			SplitContainer split = Find<SplitContainer>(form, "splitContainer1");
			int examples = tree.Nodes.Cast<TreeNode>().Sum(n => n.Nodes.Count);

			string pending = null;
			tree.AfterSelect += (s, e) =>
			{
				if (e.Node is not null)
					Console.WriteLine($"WFNT-SELECT {(e.Node.Parent is null ? e.Node.Text : $"{e.Node.Parent.Text}/{e.Node.Text}")}");

				if (e.Node?.Tag is ExampleInfo info)
				{
					pending = $"{info.Category}/{info.Title}";
					Console.WriteLine($"WFNT-EXAMPLE {pending}");
					plot.Invalidate();
				}
			};
			plot.Paint += (s, e) =>
			{
				if (pending is not null)
				{
					string painted = pending;
					pending = null;
					form.BeginInvoke(() => Console.WriteLine($"WFNT-PLOT {painted} {plot.ClientSize.Width}x{plot.ClientSize.Height}"));
				}
			};

			form.Resize += (s, e) => Arrange(form, split);
			form.Shown += (s, e) => form.BeginInvoke(() =>
			{
				Arrange(form, split);
				Select(tree, Option(args, "--example") ?? "0");
				Console.WriteLine($"WFNT-READY {Stopwatch.GetElapsedTime(start).TotalMilliseconds:F0} ms after Main, client {form.ClientSize.Width}x{form.ClientSize.Height}, {tree.Nodes.Count} categories, {examples} examples, theme {Application.ThemeName}");
			});
			if (args.Contains("--layout"))
				TrackNodes(tree);

			await Application.RunAsync(form);
		});
	}

	// The tree beside the plot on a wide page (the desktop layout), above it on a narrow one.
	private static void Arrange(Form form, SplitContainer split)
	{
		if (!form.IsHandleCreated || form.ClientSize.Width <= 0)
			return;

		bool narrow = form.ClientSize.Width < NarrowWidth;
		split.Orientation = narrow ? Orientation.Horizontal : Orientation.Vertical;
		int size = narrow ? split.Height : split.Width;
		int distance = narrow ? size * 2 / 5 : Math.Min(314 * form.DeviceDpi / 96, size / 3);
		if (distance > split.Panel1MinSize && distance < size - split.Panel2MinSize)
			split.SplitterDistance = distance;
	}

	// ?example=: an index in the tree's order, Category/Title, or a part of a title; "none" selects nothing.
	private static void Select(TreeView tree, string which)
	{
		if (string.Equals(which, "none", StringComparison.OrdinalIgnoreCase))
			return;

		List<TreeNode> nodes = tree.Nodes.Cast<TreeNode>().SelectMany(c => c.Nodes.Cast<TreeNode>()).ToList();
		TreeNode node = int.TryParse(which, out int index)
			? (index >= 0 && index < nodes.Count ? nodes[index] : null)
			: nodes.FirstOrDefault(n => string.Equals($"{n.Parent.Text}/{n.Text}", which, StringComparison.OrdinalIgnoreCase))
				?? nodes.FirstOrDefault(n => n.Text.Contains(which, StringComparison.OrdinalIgnoreCase));
		if (node is null)
		{
			Console.WriteLine($"WFNT-EXAMPLE not found: {which}");
			return;
		}

		node.EnsureVisible();
		tree.SelectedNode = node;
	}

	// WFNT-NODES {"Category/Title": [x, y], "Category": [x, y], ...}: the page coordinates of the middle of each wholly
	// visible node's text, printed when they change (after an expansion, a scroll or a resize).
	private static void TrackNodes(TreeView tree)
	{
		string last = null;
		Application.Idle += (s, e) =>
		{
			if (!tree.IsHandleCreated)
				return;

			Dictionary<string, int[]> nodes = [];
			for (TreeNode node = tree.TopNode; node is not null; node = node.NextVisibleNode)
			{
				// Whole nodes only, above the room of a horizontal scroll bar (a click there would hit it).
				Rectangle bounds = node.Bounds;
				if (bounds.Bottom > tree.ClientSize.Height - SystemInformation.HorizontalScrollBarHeight)
					break;

				if (bounds.Top < 0)
					continue;

				Point center = tree.PointToScreen(new Point(bounds.Left + Math.Min(bounds.Width, 60) / 2, bounds.Top + bounds.Height / 2));
				nodes[node.Parent is null ? node.Text : $"{node.Parent.Text}/{node.Text}"] = [center.X, center.Y];
			}

			string text = JsonSerializer.Serialize(nodes);
			if (text != last)
			{
				last = text;
				Console.WriteLine("WFNT-NODES " + text);
			}
		};
	}

	private static T Find<T>(Control parent, string name) where T : Control
		=> parent.Controls.Find(name, true).OfType<T>().First();

	private static string Option(string[] args, string name)
	{
		int i = Array.IndexOf(args, name);
		return i >= 0 && i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal) ? args[i + 1] : null;
	}
}
