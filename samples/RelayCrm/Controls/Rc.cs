// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows.Forms;

namespace RelayCrm.Controls
{
	/// <summary>
	///  The shell styles of the sample: the colors and fonts of the Wisej app's Themes/Relay.mixin.theme and relay.css
	///  ("relay-*" colors and fonts). The colors are read from the "Relay.*" names of the embedded relay theme
	///  (Themes/relay.json, or Themes/relay-dark.json for the dark variant), the same file that is installed with
	///  <see cref="Application.SetTheme(Stream)"/>. Modeled on the Nw class of the Northwind dashboard sample.
	/// </summary>
	public static class Rc
	{
		private static Dictionary<string, Color> s_palette = LoadPalette(false);
		private static readonly Dictionary<string, Font> s_fonts = new();

		/// <summary>The embedded theme file (the light theme, or the dark one).</summary>
		public static Stream OpenTheme(bool dark = false) =>
			typeof(Rc).Assembly.GetManifestResourceStream(dark ? "RelayCrm.Themes.relay-dark.json" : "RelayCrm.Themes.relay.json");

		/// <summary>Whether the shell colors are those of the dark variant.</summary>
		public static bool IsDark { get; private set; }

		/// <summary>
		///  Occurs after the shell colors changed (<see cref="UseTheme"/>): the controls that keep a color of the palette
		///  apply it again (MainForm.ApplyPalette).
		/// </summary>
		public static event EventHandler PaletteChanged;

		/// <summary>
		///  Installs a theme: <see langword="null"/>, "light" or "relay" for the sample's theme, "dark" or
		///  "relay-dark" for its dark variant, or any other theme name or file for
		///  <see cref="Application.SetTheme(string)"/> (the shell keeps the light or dark colors, after the theme's color scheme).
		/// </summary>
		public static void UseTheme(string name)
		{
			bool dark;
			switch (name?.ToLowerInvariant())
			{
				case null or "" or "light" or "relay":
					dark = false;
					break;

				case "dark" or "relay-dark":
					dark = true;
					break;

				default:
					Application.SetTheme(name);
					SetPalette(name.Contains("dark", StringComparison.OrdinalIgnoreCase));
					return;
			}

			// The palette first: the theme change repaints every window with the new shell colors.
			SetPalette(dark);
			using Stream stream = OpenTheme(dark);
			Application.SetTheme(stream);
		}

		/// <summary>Switches between the light and the dark theme of the sample.</summary>
		public static void ToggleTheme() => UseTheme(IsDark ? "light" : "dark");

		private static void SetPalette(bool dark)
		{
			if (dark == IsDark && s_palette is not null)
				return;

			s_palette = LoadPalette(dark);
			IsDark = dark;
			PaletteChanged?.Invoke(null, EventArgs.Empty);
		}

		public static Color Page => Get("Page");
		public static Color Surface => Get("Surface");
		public static Color Border => Get("Border");
		public static Color BorderStrong => Get("BorderStrong");
		public static Color Text => Get("Text");
		public static Color TextSecondary => Get("TextSecondary");
		public static Color Muted => Get("Muted");
		public static Color Subtle => Get("Subtle");
		public static Color Primary => Get("Primary");
		public static Color PrimaryHover => Get("PrimaryHover");
		public static Color PrimarySoft => Get("PrimarySoft");
		public static Color PrimarySofter => Get("PrimarySofter");
		public static Color Hover => Get("Hover");
		public static Color RowLine => Get("RowLine");

		/// <summary>A "Relay.<paramref name="name"/>" color of the theme.</summary>
		public static Color Get(string name) => s_palette.TryGetValue(name, out Color color) ? color : Color.Magenta;

		/// <summary>
		///  The font family: Inter (embedded: Regular, SemiBold and Bold), otherwise Segoe UI. The Wisej app uses the
		///  "Segoe UI, Roboto, Helvetica Neue, Arial" stack of the browser; Inter draws the same on every platform.
		/// </summary>
		public static string FontFamilyName { get; } = FindFamily();

		/// <summary>A font of the mixin by pixel size and weight (400 regular, 600/700 bold).</summary>
		public static Font Font(float pixels, int weight = 400)
		{
			string key = pixels + "/" + weight;
			lock (s_fonts)
			{
				if (!s_fonts.TryGetValue(key, out Font font))
				{
					// "Inter SemiBold" is a family of its own; other families get Bold for 600+.
					string family = FontFamilyName;
					FontStyle style = FontStyle.Regular;
					if (weight >= 600)
					{
						if (weight < 700 && family == "Inter" && HasFamily("Inter SemiBold"))
							family = "Inter SemiBold";
						else
							style = FontStyle.Bold;
					}
					else if (weight == 500 && family == "Inter" && HasFamily("Inter Medium"))
					{
						family = "Inter Medium";
					}

					font = new Font(family, pixels * 0.75f, style, GraphicsUnit.Point);
					s_fonts[key] = font;
				}

				return font;
			}
		}

		// The mixin fonts (relay-title, relay-card-title, relay-grid-header) and the ones of relay.css.
		public static Font Brand => Font(17, 700);
		public static Font PageTitle => Font(20, 600);
		public static Font RecordTitle => Font(22, 600);
		public static Font CardTitle => Font(14, 600);
		public static Font Body => Font(13);
		public static Font BodyStrong => Font(13, 600);
		public static Font Nav => Font(14);
		public static Font NavStrong => Font(14, 600);
		public static Font Small => Font(12);
		public static Font Caption => Font(11);
		public static Font Overline => Font(11, 600);
		public static Font GridHeader => Font(12, 600);

		/// <summary>A rounded rectangle path (radius in pixels).</summary>
		public static GraphicsPath RoundRect(RectangleF r, float radius)
		{
			GraphicsPath path = new();
			float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
			if (d <= 0.5f)
			{
				path.AddRectangle(r);
				return path;
			}

			path.AddArc(r.X, r.Y, d, d, 180, 90);
			path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
			path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
			path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
			path.CloseFigure();
			return path;
		}

		/// <summary>Fills (and optionally strokes, 1 px inside) a rounded rectangle, anti-aliased.</summary>
		public static void FillRound(Graphics g, Rectangle bounds, float radius, Color fill, Color border)
		{
			SmoothingMode mode = g.SmoothingMode;
			g.SmoothingMode = SmoothingMode.AntiAlias;
			if (fill.A > 0)
			{
				using GraphicsPath path = RoundRect(bounds, radius);
				using SolidBrush brush = new(fill);
				g.FillPath(brush, path);
			}

			if (border.A > 0)
			{
				using GraphicsPath path = RoundRect(new RectangleF(bounds.X + 0.5f, bounds.Y + 0.5f, bounds.Width - 1, bounds.Height - 1), radius);
				using Pen pen = new(border, 1);
				g.DrawPath(pen, path);
			}

			g.SmoothingMode = mode;
		}

		private static Dictionary<string, Color> LoadPalette(bool dark)
		{
			Dictionary<string, Color> palette = new(StringComparer.OrdinalIgnoreCase);
			using Stream stream = OpenTheme(dark);
			using JsonDocument document = JsonDocument.Parse(stream, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
			foreach (JsonProperty property in document.RootElement.GetProperty("palette").EnumerateObject())
			{
				if (property.Name.StartsWith("Relay.", StringComparison.Ordinal))
					palette[property.Name["Relay.".Length..]] = SvgIcon.ParseColor(property.Value.GetString());
			}

			return palette;
		}

		private static string FindFamily()
		{
			RegisterEmbeddedFonts();
			return HasFamily("Inter") ? "Inter" : "Segoe UI";
		}

		// The Inter files embedded in the application ("RelayCrm.Fonts.*.ttf"), so that every platform draws with the
		// same font.
		// RELAY_SYSTEM_FONTS=1 skips them (the installed Inter, or Segoe UI and its fallbacks).
		private static void RegisterEmbeddedFonts()
		{
			if (Environment.GetEnvironmentVariable("RELAY_SYSTEM_FONTS") == "1")
				return;

			try
			{
				System.Reflection.Assembly assembly = typeof(Rc).Assembly;
				foreach (string name in assembly.GetManifestResourceNames().Where(n => n.StartsWith("RelayCrm.Fonts.", StringComparison.Ordinal) && n.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase)).OrderBy(n => n, StringComparer.Ordinal))
				{
					using Stream stream = assembly.GetManifestResourceStream(name);
					byte[] data = new byte[stream.Length];
					stream.ReadExactly(data);
					System.Drawing.Text.FontRegistry.AddMemoryFont(data);
				}
			}
			catch (Exception ex) when (ex is IOException or ArgumentException or InvalidOperationException or NotSupportedException)
			{
				// The fallback family is used.
			}
		}

		private static bool HasFamily(string name)
		{
			try
			{
				return FontFamily.Families.Any(f => string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase));
			}
			catch
			{
				return false;
			}
		}
	}
}
