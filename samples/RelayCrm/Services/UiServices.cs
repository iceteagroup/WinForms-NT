// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using RelayCrm.Controls;
using RelayCrm.Data;

namespace RelayCrm.Services
{
	/// <summary>A view that can reload its data, when the user comes back to it from a detail page or refreshes it (Alt+R).</summary>
	public interface IRefreshable
	{
		void RefreshData();
	}

	/// <summary>
	///  Toast notifications in the top-right corner (the Wisej AlertBox, see <see cref="Toast"/>), and the wrapper that
	///  shows a failed data operation as an error toast instead of crashing (the Notify of the Wisej app).
	/// </summary>
	public static class Notify
	{
		public static void Info(string text) => Toast.Show(text, MessageBoxIcon.Information, 4000);

		public static void Success(string text) => Toast.Show(text, MessageBoxIcon.None, 4000);

		public static void Warning(string text) => Toast.Show(text, MessageBoxIcon.Warning, 6000);

		public static void Error(string text) => Toast.Show(text, MessageBoxIcon.Error, 8000);

		/// <summary>Runs a data operation and shows an error toast instead of crashing when it fails.</summary>
		public static bool Try(Action action, string what = "The operation")
		{
			try
			{
				action();
				return true;
			}
			catch (Exception ex) when (ex is not OutOfMemoryException)
			{
				// RELAY_DEBUG=1: the whole exception on the standard error.
				if (Environment.GetEnvironmentVariable("RELAY_DEBUG") == "1")
					Console.Error.WriteLine(ex);
				Error(what + " failed: " + ex.GetBaseException().Message);
				return false;
			}
		}
	}

	/// <summary>
	///  Avatar pictures: the initials of a name on a round patch of the user's color (a rounded square for companies).
	///  The Wisej app sends SVG data URLs to the browser; here they are PNG images for the Avatar control.
	/// </summary>
	public static class Avatars
	{
		private static readonly ConcurrentDictionary<string, string> s_sources = new();

		public static string Source(string name, string color, bool rounded = false)
		{
			string initials = Text.Initials(name);
			return s_sources.GetOrAdd(initials + "|" + color + "|" + rounded, _ =>
			{
				using Bitmap bitmap = new(64, 64, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
				using (Graphics g = Graphics.FromImage(bitmap))
				{
					g.SmoothingMode = SmoothingMode.AntiAlias;
					g.Clear(Color.Transparent);
					using SolidBrush brush = new(ParseColor(color));
					if (rounded)
					{
						using GraphicsPath path = Rc.RoundRect(new RectangleF(0, 0, 64, 64), 14);
						g.FillPath(brush, path);
					}
					else
					{
						g.FillEllipse(brush, 0, 0, 63, 63);
					}

					TextRenderer.DrawText(g, initials, Rc.Font(24, 700), new Rectangle(0, 0, 64, 64), Color.White,
						TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
				}

				using MemoryStream stream = new();
				bitmap.Save(stream, System.Drawing.Imaging.ImageFormat.Png);
				return "data:image/png;base64," + Convert.ToBase64String(stream.ToArray());
			});
		}

		private static readonly ConcurrentDictionary<string, Image> s_images = new();

		/// <summary>The avatar picture for the Avatar control: one shared 64 pixel image per name, color and shape.</summary>
		public static Image Picture(string name, string color, bool rounded = false)
			=> s_images.GetOrAdd(Source(name, color, rounded), source => Bitmap(name, color, 64, rounded));

		/// <summary>The avatar as a bitmap of <paramref name="size"/> pixels (image lists of list views).</summary>
		public static Bitmap Bitmap(string name, string color, int size, bool rounded = false)
		{
			string source = Source(name, color, rounded);
			byte[] data = Convert.FromBase64String(source.Substring(source.IndexOf(',') + 1));
			using MemoryStream stream = new(data);
			using Image image = Image.FromStream(stream);
			Bitmap bitmap = new(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
			using Graphics g = Graphics.FromImage(bitmap);
			g.InterpolationMode = InterpolationMode.HighQualityBicubic;
			g.DrawImage(image, 0, 0, size, size);
			return bitmap;
		}

		/// <summary>The color of an avatar ("#4F46E5"); the first color of the palette when it is missing.</summary>
		public static Color ParseColor(string color)
		{
			if (string.IsNullOrEmpty(color) || color[0] != '#')
				color = SettingsService.AvatarPalette[0];
			try
			{
				return ColorTranslator.FromHtml(color);
			}
			catch (Exception)
			{
				return ColorTranslator.FromHtml(SettingsService.AvatarPalette[0]);
			}
		}

		/// <summary>The palette color of a record (contacts and companies have no color of their own).</summary>
		public static string ColorOf(int id) => SettingsService.AvatarPalette[Math.Abs(id) % SettingsService.AvatarPalette.Length];
	}

	/// <summary>Maps the UI-neutral <see cref="Tone"/> of the services to the tones of the modern controls.</summary>
	internal static class ToneExtensions
	{
		public static ChipTone ToChip(this Tone tone) => Parse<ChipTone>(tone);

		public static MeterTone ToMeter(this Tone tone) => Parse<MeterTone>(tone);

		public static TimelineTone ToTimeline(this Tone tone) => Parse<TimelineTone>(tone);

		public static Color ToColor(this Tone tone) => ToneColors.Of(tone);

		private static T Parse<T>(Tone tone) where T : struct => Enum.TryParse(tone.ToString(), out T value) ? value : default;

		/// <summary>Adds the chip tones of the lifecycle stage names (DataGridViewChipColumn.ToneMap).</summary>
		public static void AddStageTones(IDictionary<string, ChipTone> map)
		{
			foreach (LifecycleStage stage in Enum.GetValues(typeof(LifecycleStage)))
				map[stage.ToString()] = StageTone(stage).ToChip();
		}

		/// <summary>Adds the chip tones of the task status texts ("Overdue", "Due soon", "Done", "Open").</summary>
		public static void AddTaskStatusTones(IDictionary<string, ChipTone> map)
		{
			map["Overdue"] = ChipTone.Danger;
			map["Due soon"] = ChipTone.Warning;
			map["Done"] = ChipTone.Success;
			map["Open"] = ChipTone.Primary;
		}

		public static Tone ParseTone(string name) => Enum.TryParse(name, out Tone tone) ? tone : Tone.Neutral;

		/// <summary>Lead = Neutral, Prospect = Warning, Customer = Success, Churned = Danger.</summary>
		public static Tone StageTone(LifecycleStage stage) => stage switch
		{
			LifecycleStage.Prospect => Tone.Warning,
			LifecycleStage.Customer => Tone.Success,
			LifecycleStage.Churned => Tone.Danger,
			_ => Tone.Neutral
		};

		/// <summary>Won = Success, Lost = Danger, other stages Primary.</summary>
		public static Tone DealStageTone(bool isWon, bool isLost) => isWon ? Tone.Success : isLost ? Tone.Danger : Tone.Primary;
	}

	/// <summary>The common look of the charts (ChartView): the palette of the services, the value axis from 0 with gridlines.</summary>
	public static class ChartStyle
	{
		/// <summary>Applies the common look to <paramref name="chart"/>; <paramref name="format"/> formats the value axis.</summary>
		/// <remarks>
		///  The Wisej ChartView formats the axis with the standard formats only and falls back to "C0" for "$#,##0,K";
		///  the WinForms-NT ChartView takes any .NET format, so the axes read "$800K" as the WinForms app intended.
		/// </remarks>
		public static void Apply(ChartView chart, string format = "N0")
		{
			chart.Palette = ChartColors.Palette;
			chart.YAxis.Format = format;
			chart.YAxis.Min = 0;
			chart.YAxis.Gridlines = true;
			chart.Font = Rc.Small;
		}

		/// <summary>Sets a round maximum on the value axis, or lets the chart choose without data.</summary>
		public static void SetMaximum(ChartView chart, double? max) => chart.YAxis.Max = max;

		/// <summary>Adds a category point, like DataPointCollection.AddXY of the WinForms chart; returns its index.</summary>
		public static int AddXY(this ChartPointCollection points, string category, double value)
		{
			points.Add(new ChartPoint { Category = category, Value = value });
			return points.Count - 1;
		}

		public static void Clear(ChartView chart)
		{
			foreach (ChartSeries series in chart.Series)
				series.Points.Clear();
		}
	}

	/// <summary>Helpers shared by the grids of the lists: the column chooser, the row under a right click, the current record.</summary>
	public static class GridHelper
	{
		/// <summary>Fills a drop-down with one checked item per column; clicking an item shows or hides the column.</summary>
		public static void FillColumnMenu(ToolStripDropDownItem dropDown, DataGridView grid, DataGridViewColumn fixedColumn)
		{
			dropDown.DropDownItems.Clear();
			foreach (DataGridViewColumn column in grid.Columns)
			{
				if (column == fixedColumn || string.IsNullOrEmpty(column.HeaderText))
					continue;

				DataGridViewColumn col = column;
				ToolStripMenuItem item = new(col.HeaderText) { Checked = col.Visible, CheckOnClick = true };
				item.Click += (s, e) => col.Visible = item.Checked;
				dropDown.DropDownItems.Add(item);
			}
		}

		/// <summary>Makes the row under a right click the current row, so that the context menu acts on it.</summary>
		public static void SelectOnRightClick(DataGridView grid, DataGridViewCellMouseEventArgs e)
		{
			if (e.Button != MouseButtons.Right || e.RowIndex < 0)
				return;

			int column = e.ColumnIndex >= 0 ? e.ColumnIndex : grid.Columns.GetFirstColumn(DataGridViewElementStates.Visible)?.Index ?? -1;
			if (column < 0 || !grid.Columns[column].Visible)
				return;

			grid.ClearSelection();
			grid.CurrentCell = grid.Rows[e.RowIndex].Cells[column];
			grid.Rows[e.RowIndex].Selected = true;
		}

		public static T Current<T>(DataGridView grid) where T : class => grid.CurrentRow?.DataBoundItem as T;

		public static T RowAt<T>(DataGridView grid, int rowIndex) where T : class =>
			rowIndex >= 0 && rowIndex < grid.Rows.Count ? grid.Rows[rowIndex].DataBoundItem as T : null;

		/// <summary>Shows the empty state over an empty grid; its action button clears the filters.</summary>
		public static void ShowEmpty(EmptyState empty, bool visible, string text, string actionText)
		{
			empty.Visible = visible;
			if (!visible)
				return;

			empty.BringToFront();
			empty.Title = text;
			empty.ActionText = actionText ?? "";
			empty.Kind = actionText == null ? EmptyStateKind.Empty : EmptyStateKind.NoResults;
		}
	}

	/// <summary>Exports the visible columns and rows of a grid to a CSV file.</summary>
	public static class CsvExport
	{
		/// <summary>
		///  The folder the exports are written to without asking (headless runs, tests and agents), or null to ask with a
		///  SaveFileDialog (the WinForms app; the Wisej app downloads the file). RELAY_EXPORT_DIR sets it.
		/// </summary>
		public static string Folder { get; set; } = Environment.GetEnvironmentVariable("RELAY_EXPORT_DIR");

		/// <summary>The file written last (tests and agents).</summary>
		public static string LastFile { get; private set; }

		public static bool Save(DataGridView grid, string fileName)
		{
			string path;
			if (Folder is not null)
			{
				Directory.CreateDirectory(Folder);
				path = Path.Combine(Folder, fileName);
			}
			else
			{
				using SaveFileDialog dialog = new() { FileName = fileName, Filter = "CSV files (*.csv)|*.csv|All files (*.*)|*.*", Title = "Export" };
				if (dialog.ShowDialog(grid.FindForm()) != DialogResult.OK)
					return false;
				path = dialog.FileName;
			}

			// UTF-8 with a byte order mark, so that Excel reads the accents and the "·" right.
			if (!Notify.Try(() => File.WriteAllText(path, ToCsv(grid), new UTF8Encoding(true)), "Exporting"))
				return false;

			LastFile = path;
			Notify.Success("Exported " + grid.Rows.Count + " rows to " + Path.GetFileName(path) + ".");
			return true;
		}

		public static string ToCsv(DataGridView grid)
		{
			List<DataGridViewColumn> columns = grid.Columns.Cast<DataGridViewColumn>()
				.Where(c => c.Visible && !string.IsNullOrEmpty(c.HeaderText) && c is not DataGridViewButtonColumn)
				.OrderBy(c => c.DisplayIndex)
				.ToList();

			StringBuilder sb = new();
			sb.AppendLine(string.Join(",", columns.Select(c => Escape(c.HeaderText))));
			foreach (DataGridViewRow row in grid.Rows)
			{
				if (!row.Visible || row.IsNewRow)
					continue;
				sb.AppendLine(string.Join(",", columns.Select(c => Escape(FormatValue(row.Cells[c.Index].Value)))));
			}

			return sb.ToString();
		}

		private static string FormatValue(object value) => value switch
		{
			null => "",
			DateTime d => d.ToString("yyyy-MM-dd"),
			double[] values => string.Join(" ", values.Select(v => v.ToString(Fmt.Culture))),
			IFormattable f => f.ToString(null, Fmt.Culture),
			_ => value.ToString()
		};

		private static string Escape(string text)
		{
			text ??= "";
			return text.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0 ? "\"" + text.Replace("\"", "\"\"") + "\"" : text;
		}
	}
}

namespace RelayCrm.Services
{
	/// <summary>
	///  An item of an ActionCardList (the tasks of the dashboard, the deals of a contact): the item of the service with
	///  its Bootstrap icon name turned into an image source of the sample's icons (the Wisej app passes the name to its
	///  BootstrapIcons extension). <see cref="Item"/> is the item of the service.
	/// </summary>
	public sealed class CardItem
	{
		public object Item { get; init; }

		public int Id { get; init; }

		public string Title { get; init; }

		public string Description { get; init; }

		public string Meta { get; init; }

		public string Icon { get; init; }

		public string IconTone { get; init; }

		public string Badge { get; init; }

		public string BadgeTone { get; init; }

		public static CardItem From(DashboardTask task) => new()
		{
			Item = task,
			Id = task.Id,
			Title = task.Title,
			Description = task.Description,
			Meta = task.Meta,
			Icon = RelayCrm.Controls.Glyphs.Uri(task.Icon, 18),
			IconTone = task.IconTone.ToString(),
			Badge = task.Badge,
			BadgeTone = task.BadgeTone.ToString(),
		};

		public static CardItem From(ContactDealItem deal) => new()
		{
			Item = deal,
			Id = deal.Id,
			Title = deal.Title,
			Description = deal.Description,
			Meta = deal.Meta,
			Icon = RelayCrm.Controls.Glyphs.Uri(deal.Icon, 18),
			IconTone = deal.IconTone.ToString(),
			Badge = deal.StageName,
			BadgeTone = deal.StageTone.ToString(),
		};

		/// <summary>Sets the members an ActionCardList shows to the properties of <see cref="CardItem"/>.</summary>
		public static void Bind(System.Windows.Forms.ActionCardList list)
		{
			list.DisplayMembers.Title = nameof(Title);
			list.DisplayMembers.Description = nameof(Description);
			list.DisplayMembers.Meta = nameof(Meta);
			list.DisplayMembers.Icon = nameof(Icon);
			list.DisplayMembers.IconTone = nameof(IconTone);
			list.DisplayMembers.Badge = nameof(Badge);
			list.DisplayMembers.BadgeTone = nameof(BadgeTone);
		}
	}
}
