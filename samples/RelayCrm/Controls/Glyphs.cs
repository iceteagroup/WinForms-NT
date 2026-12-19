// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections.Concurrent;
using System.Drawing;
using System.Windows.Forms;
using RelayCrm.Services;

namespace RelayCrm.Controls
{
	/// <summary>
	///  The icons of the sample: the Bootstrap icon names of RelayCrm.Core and of the Wisej designer files ("person",
	///  "briefcase"...; Wisej loads them from its BootstrapIcons extension) drawn from the embedded SVG files
	///  (Assets/Icons) with <see cref="SvgIcon"/>, as bitmaps for the standard controls and as PNG data URIs for the
	///  modern controls, which take an image source string.
	/// </summary>
	public static class Glyphs
	{
		private static readonly ConcurrentDictionary<string, Bitmap> s_bitmaps = new();

		/// <summary>The icon as a bitmap of <paramref name="size"/> pixels tinted with <paramref name="color"/> (cached).</summary>
		public static Bitmap Image(string name, int size, Color color)
		{
			name = Icons.NameOf(name);
			if (string.IsNullOrEmpty(name))
				return null;

			return s_bitmaps.GetOrAdd(name + "|" + size + "|" + color.ToArgb(), _ => SvgIcon.FromResource(name).ToBitmap(size, size, color));
		}

		/// <summary>The icon as a PNG data URI (the image source of a modern control).</summary>
		public static string Uri(string name, int size, Color color)
		{
			name = Icons.NameOf(name);
			return string.IsNullOrEmpty(name) ? "" : SvgIcon.DataUri(name, size, color);
		}

		/// <summary>The icon in the secondary text color of the theme, for the modern controls (timelines, cards, KPIs).</summary>
		public static string Uri(string name, int size = 18) => Uri(name, size, Rc.TextSecondary);

		/// <summary>An image list with the icons <paramref name="names"/>, keyed by name (list views).</summary>
		public static ImageList List(int size, params string[] names)
		{
			ImageList list = new() { ImageSize = new Size(size, size), ColorDepth = ColorDepth.Depth32Bit };
			foreach (string name in names)
				list.Images.Add(name, Image(name, size, Rc.TextSecondary));
			return list;
		}
	}

	/// <summary>The colors of the <see cref="Tone"/> of the services (the chip and meter colors of the modern controls).</summary>
	public static class ToneColors
	{
		public static Color Primary => Rc.Primary;
		public static Color Success => Rc.IsDark ? Color.FromArgb(0x34, 0xD3, 0x99) : Color.FromArgb(0x05, 0x96, 0x69);
		public static Color Warning => Rc.IsDark ? Color.FromArgb(0xFB, 0xBF, 0x24) : Color.FromArgb(0xD9, 0x77, 0x06);
		public static Color Danger => Rc.IsDark ? Color.FromArgb(0xF8, 0x71, 0x71) : Color.FromArgb(0xDC, 0x26, 0x26);

		/// <summary>The text color of a tone (the Neutral tone is the muted text color).</summary>
		public static Color Of(Tone tone) => tone switch
		{
			Tone.Primary => Primary,
			Tone.Success => Success,
			Tone.Warning => Warning,
			Tone.Danger => Danger,
			_ => Rc.Muted
		};
	}
}
