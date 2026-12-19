// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Xml.Linq;

namespace RelayCrm.Controls
{
	/// <summary>
	///  A small SVG renderer for outline icons: <c>svg</c> (viewBox), <c>g</c>, <c>path</c> (all commands, arcs
	///  included), <c>line</c>, <c>polyline</c>, <c>polygon</c>, <c>rect</c> (rx/ry), <c>circle</c>, <c>ellipse</c>,
	///  with <c>fill</c>, <c>stroke</c>, <c>stroke-width</c>, <c>stroke-linecap</c>, <c>stroke-linejoin</c> and
	///  <c>opacity</c> and <c>fill-rule</c> inherited from groups. <c>currentColor</c> is the tint given when drawing, so one icon renders
	///  at any size in any color (as Wisej tints its SVG icons with the text color).
	/// </summary>
	/// <remarks>
	///  Self-contained: it only needs System.Drawing (SDM) and System.Xml.Linq. The renderer of the Northwind dashboard
	///  sample, with <c>fill-rule</c> added for the Bootstrap icons of Relay CRM (filled shapes with holes).
	/// </remarks>
	public sealed class SvgIcon
	{
		private static readonly ConcurrentDictionary<string, SvgIcon> s_cache = new(StringComparer.OrdinalIgnoreCase);

		private readonly List<Shape> _shapes = new();

		private SvgIcon(RectangleF viewBox)
		{
			ViewBox = viewBox;
		}

		/// <summary>The view box of the icon (the coordinate space of its shapes).</summary>
		public RectangleF ViewBox { get; }

		/// <summary>Parses SVG markup.</summary>
		public static SvgIcon Parse(string svg)
		{
			XElement root = XElement.Parse(svg);
			RectangleF viewBox = new(0, 0, 24, 24);
			if ((string)root.Attribute("viewBox") is string vb)
			{
				float[] v = ParseNumbers(vb);
				if (v.Length == 4)
					viewBox = new RectangleF(v[0], v[1], v[2], v[3]);
			}
			else if (Number((string)root.Attribute("width"), 0) is float w and > 0 && Number((string)root.Attribute("height"), 0) is float h and > 0)
			{
				viewBox = new RectangleF(0, 0, w, h);
			}

			SvgIcon icon = new(viewBox);
			icon.Read(root, Style.Default.Apply(root));
			return icon;
		}

		/// <summary>Reads an SVG file or stream.</summary>
		public static SvgIcon Load(Stream stream)
		{
			using StreamReader reader = new(stream);
			return Parse(reader.ReadToEnd());
		}

		/// <summary>
		///  The icon embedded in the sample as "Assets/Icons/name.svg" (or "Assets/name.svg"); a source string such as
		///  "Assets/Icons/team.svg" or a bare name ("team") both work. Icons are parsed once.
		/// </summary>
		public static SvgIcon FromResource(string source)
		{
			if (string.IsNullOrEmpty(source))
				return null;

			if (s_byUri.TryGetValue(source, out SvgIcon known))
				return known;

			if (source.StartsWith("data:", StringComparison.Ordinal))
				return null;

			string name = Path.GetFileNameWithoutExtension(source);
			return s_cache.GetOrAdd(name, static n =>
			{
				using Stream stream = typeof(SvgIcon).Assembly.GetManifestResourceStream("RelayCrm.Assets." + n + ".svg");
				return stream is null ? new SvgIcon(new RectangleF(0, 0, 24, 24)) : Load(stream);
			});
		}

		/// <summary>Draws the icon into <paramref name="bounds"/> (aspect kept, centered), currentColor = <paramref name="color"/>.</summary>
		public void Draw(Graphics graphics, RectangleF bounds, Color color)
		{
			if (bounds.Width <= 0 || bounds.Height <= 0 || ViewBox.Width <= 0 || ViewBox.Height <= 0)
				return;

			float scale = Math.Min(bounds.Width / ViewBox.Width, bounds.Height / ViewBox.Height);
			float dx = bounds.X + (bounds.Width - ViewBox.Width * scale) / 2 - ViewBox.X * scale;
			float dy = bounds.Y + (bounds.Height - ViewBox.Height * scale) / 2 - ViewBox.Y * scale;

			GraphicsState state = graphics.Save();
			try
			{
				graphics.SmoothingMode = SmoothingMode.AntiAlias;
				graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
				foreach (Shape shape in _shapes)
				{
					using GraphicsPath path = (GraphicsPath)shape.Path.Clone();
					path.FillMode = shape.Style.EvenOdd ? FillMode.Alternate : FillMode.Winding;
					using (Matrix matrix = new(scale, 0, 0, scale, dx, dy))
						path.Transform(matrix);

					Color fill = Resolve(shape.Style.Fill, color, shape.Style.Opacity);
					if (fill.A > 0)
					{
						using SolidBrush brush = new(fill);
						graphics.FillPath(brush, path);
					}

					Color stroke = Resolve(shape.Style.Stroke, color, shape.Style.Opacity);
					if (stroke.A > 0 && shape.Style.StrokeWidth > 0)
					{
						using Pen pen = new(stroke, Math.Max(0.75f, shape.Style.StrokeWidth * scale));
						pen.StartCap = pen.EndCap = shape.Style.LineCap;
						pen.LineJoin = shape.Style.LineJoin;
						graphics.DrawPath(pen, path);
					}
				}
			}
			finally
			{
				graphics.Restore(state);
			}
		}

		/// <summary>Draws the icon at <paramref name="size"/> pixels, centered in <paramref name="bounds"/>.</summary>
		public void Draw(Graphics graphics, Rectangle bounds, int size, Color color) =>
			Draw(graphics, new RectangleF(bounds.X + (bounds.Width - size) / 2f, bounds.Y + (bounds.Height - size) / 2f, size, size), color);

		/// <summary>Renders the icon to a new 32bpp bitmap.</summary>
		public Bitmap ToBitmap(int width, int height, Color color)
		{
			Bitmap bitmap = new(width, height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
			using Graphics graphics = Graphics.FromImage(bitmap);
			graphics.Clear(Color.Transparent);
			Draw(graphics, new RectangleF(0, 0, width, height), color);
			return bitmap;
		}

		/// <summary>
		///  The icon rendered as a PNG data URI ("data:image/png;base64,..."), for the controls that take an image source
		///  string (the modern controls resolve file paths and data URIs, not SVG).
		/// </summary>
		public string ToDataUri(int size, Color color)
		{
			using Bitmap bitmap = ToBitmap(size, size, color);
			using MemoryStream stream = new();
			bitmap.Save(stream, System.Drawing.Imaging.ImageFormat.Png);
			return "data:image/png;base64," + Convert.ToBase64String(stream.ToArray());
		}

		/// <summary>The data URI of an embedded icon (see <see cref="FromResource"/> and <see cref="ToDataUri"/>).</summary>
		public static string DataUri(string source, int size, Color color)
		{
			string key = source + "|" + size + "|" + color.ToArgb();
			return s_uris.GetOrAdd(key, _ =>
			{
				SvgIcon icon = FromResource(source);
				string uri = icon.ToDataUri(size, color);
				s_byUri[uri] = icon;
				return uri;
			});
		}

		private static readonly ConcurrentDictionary<string, string> s_uris = new();
		private static readonly ConcurrentDictionary<string, SvgIcon> s_byUri = new();

		private static Color Resolve(string paint, Color current, float opacity)
		{
			if (string.IsNullOrEmpty(paint) || paint == "none" || paint == "transparent")
				return Color.Empty;

			Color color = paint == "currentColor" ? current : ParseColor(paint);
			return opacity >= 1 ? color : Color.FromArgb((int)Math.Round(color.A * Math.Clamp(opacity, 0, 1)), color);
		}

		internal static Color ParseColor(string text)
		{
			text = text.Trim();
			if (text.StartsWith('#'))
			{
				string hex = text[1..];
				if (hex.Length == 3)
					hex = string.Concat(hex[0], hex[0], hex[1], hex[1], hex[2], hex[2]);

				int value = int.Parse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
				return hex.Length == 8 ? Color.FromArgb(value) : Color.FromArgb(255, Color.FromArgb(value));
			}

			if (text.StartsWith("rgb", StringComparison.OrdinalIgnoreCase))
			{
				float[] v = ParseNumbers(text[(text.IndexOf('(') + 1)..text.IndexOf(')')]);
				return Color.FromArgb(v.Length > 3 ? (int)(v[3] * 255) : 255, (int)v[0], (int)v[1], (int)v[2]);
			}

			return Color.FromName(text);
		}

		private void Read(XElement element, Style style)
		{
			foreach (XElement child in element.Elements())
			{
				Style childStyle = style.Apply(child);
				string name = child.Name.LocalName;
				if (name == "g")
				{
					Read(child, childStyle);
					continue;
				}

				GraphicsPath path = name switch
				{
					"path" => PathData.Parse((string)child.Attribute("d") ?? string.Empty),
					"rect" => Rect(child),
					"circle" => Ellipse(Number(child, "cx"), Number(child, "cy"), Number(child, "r"), Number(child, "r")),
					"ellipse" => Ellipse(Number(child, "cx"), Number(child, "cy"), Number(child, "rx"), Number(child, "ry")),
					"line" => Poly(new[] { Number(child, "x1"), Number(child, "y1"), Number(child, "x2"), Number(child, "y2") }, false),
					"polyline" => Poly(ParseNumbers((string)child.Attribute("points") ?? string.Empty), false),
					"polygon" => Poly(ParseNumbers((string)child.Attribute("points") ?? string.Empty), true),
					_ => null
				};

				if (path is not null)
					_shapes.Add(new Shape(path, childStyle));
			}
		}

		private static GraphicsPath Rect(XElement e)
		{
			float x = Number(e, "x"), y = Number(e, "y"), w = Number(e, "width"), h = Number(e, "height");
			float rx = Number(e, "rx", -1), ry = Number(e, "ry", -1);
			if (rx < 0) rx = ry < 0 ? 0 : ry;
			if (ry < 0) ry = rx;
			rx = Math.Min(rx, w / 2);
			ry = Math.Min(ry, h / 2);

			GraphicsPath path = new();
			if (rx <= 0 || ry <= 0)
			{
				path.AddRectangle(new RectangleF(x, y, w, h));
				return path;
			}

			path.AddArc(x, y, rx * 2, ry * 2, 180, 90);
			path.AddArc(x + w - rx * 2, y, rx * 2, ry * 2, 270, 90);
			path.AddArc(x + w - rx * 2, y + h - ry * 2, rx * 2, ry * 2, 0, 90);
			path.AddArc(x, y + h - ry * 2, rx * 2, ry * 2, 90, 90);
			path.CloseFigure();
			return path;
		}

		private static GraphicsPath Ellipse(float cx, float cy, float rx, float ry)
		{
			GraphicsPath path = new();
			path.AddEllipse(cx - rx, cy - ry, rx * 2, ry * 2);
			return path;
		}

		private static GraphicsPath Poly(float[] v, bool closed)
		{
			GraphicsPath path = new();
			if (v.Length < 4)
				return path;

			PointF[] points = new PointF[v.Length / 2];
			for (int i = 0; i < points.Length; i++)
				points[i] = new PointF(v[i * 2], v[i * 2 + 1]);

			if (closed)
				path.AddPolygon(points);
			else
				path.AddLines(points);

			return path;
		}

		private static float Number(XElement e, string name, float fallback = 0) => Number((string)e.Attribute(name), fallback);

		private static float Number(string text, float fallback)
		{
			if (string.IsNullOrWhiteSpace(text))
				return fallback;

			text = text.Trim();
			if (text.EndsWith("px", StringComparison.Ordinal))
				text = text[..^2];

			return float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float value) ? value : fallback;
		}

		private static float[] ParseNumbers(string text)
		{
			List<float> values = new();
			PathData.Scanner scanner = new(text);
			while (scanner.TryNumber(out float value))
				values.Add(value);

			return values.ToArray();
		}

		private sealed record Shape(GraphicsPath Path, Style Style);

		private sealed record Style(string Fill, string Stroke, float StrokeWidth, LineCap LineCap, LineJoin LineJoin, float Opacity, bool EvenOdd = false)
		{
			public static readonly Style Default = new("#000000", "none", 1, LineCap.Flat, LineJoin.Miter, 1);

			public Style Apply(XElement e)
			{
				Style style = this;
				Dictionary<string, string> attributes = new();
				foreach (XAttribute attribute in e.Attributes())
					attributes[attribute.Name.LocalName] = attribute.Value;

				// style="stroke: ...; fill: ..." overrides the presentation attributes.
				if (attributes.TryGetValue("style", out string css))
				{
					foreach (string declaration in css.Split(';', StringSplitOptions.RemoveEmptyEntries))
					{
						int colon = declaration.IndexOf(':');
						if (colon > 0)
							attributes[declaration[..colon].Trim()] = declaration[(colon + 1)..].Trim();
					}
				}

				foreach ((string name, string value) in attributes)
				{
					style = name switch
					{
						"fill" => style with { Fill = value },
						"stroke" => style with { Stroke = value },
						"stroke-width" => style with { StrokeWidth = Number(value, 1) },
						"stroke-linecap" => style with { LineCap = value switch { "round" => LineCap.Round, "square" => LineCap.Square, _ => LineCap.Flat } },
						"stroke-linejoin" => style with { LineJoin = value switch { "round" => LineJoin.Round, "bevel" => LineJoin.Bevel, _ => LineJoin.Miter } },
						"opacity" => style with { Opacity = style.Opacity * Number(value, 1) },
						"fill-rule" => style with { EvenOdd = value == "evenodd" },
						_ => style
					};
				}

				return style;
			}
		}

		/// <summary>SVG path data ("d") to a GraphicsPath.</summary>
		private static class PathData
		{
			public static GraphicsPath Parse(string d)
			{
				GraphicsPath path = new();
				Scanner s = new(d);
				PointF current = default, start = default, lastControl = default;
				char command = ' ', previous = ' ';

				while (true)
				{
					if (s.TryCommand(out char c))
						command = c;
					else if (command == ' ' || !s.HasMore)
						break;

					bool rel = char.IsLower(command);
					PointF Abs(float x, float y) => rel ? new PointF(current.X + x, current.Y + y) : new PointF(x, y);

					switch (char.ToUpperInvariant(command))
					{
						case 'M':
							current = start = Abs(s.Number(), s.Number());
							path.StartFigure();
							command = rel ? 'l' : 'L'; // following pairs are line-to
							previous = 'M';
							continue;

						case 'L':
						{
							PointF p = Abs(s.Number(), s.Number());
							path.AddLine(current, p);
							current = p;
							break;
						}

						case 'H':
						{
							float x = s.Number();
							PointF p = new(rel ? current.X + x : x, current.Y);
							path.AddLine(current, p);
							current = p;
							break;
						}

						case 'V':
						{
							float y = s.Number();
							PointF p = new(current.X, rel ? current.Y + y : y);
							path.AddLine(current, p);
							current = p;
							break;
						}

						case 'C':
						{
							PointF c1 = Abs(s.Number(), s.Number()), c2 = Abs(s.Number(), s.Number()), p = Abs(s.Number(), s.Number());
							path.AddBezier(current, c1, c2, p);
							lastControl = c2;
							current = p;
							break;
						}

						case 'S':
						{
							PointF c1 = "CcSs".Contains(previous) ? Reflect(lastControl, current) : current;
							PointF c2 = Abs(s.Number(), s.Number()), p = Abs(s.Number(), s.Number());
							path.AddBezier(current, c1, c2, p);
							lastControl = c2;
							current = p;
							break;
						}

						case 'Q':
						{
							PointF q = Abs(s.Number(), s.Number()), p = Abs(s.Number(), s.Number());
							AddQuadratic(path, current, q, p);
							lastControl = q;
							current = p;
							break;
						}

						case 'T':
						{
							PointF q = "QqTt".Contains(previous) ? Reflect(lastControl, current) : current;
							PointF p = Abs(s.Number(), s.Number());
							AddQuadratic(path, current, q, p);
							lastControl = q;
							current = p;
							break;
						}

						case 'A':
						{
							float rx = s.Number(), ry = s.Number(), rotation = s.Number();
							bool large = s.Flag(), sweep = s.Flag();
							PointF p = Abs(s.Number(), s.Number());
							AddArc(path, current, rx, ry, rotation, large, sweep, p);
							current = p;
							break;
						}

						case 'Z':
							path.CloseFigure();
							current = start;
							previous = 'Z';
							command = ' ';
							continue;

						default:
							return path;
					}

					previous = command;
				}

				return path;
			}

			private static PointF Reflect(PointF control, PointF about) => new(2 * about.X - control.X, 2 * about.Y - control.Y);

			private static void AddQuadratic(GraphicsPath path, PointF p0, PointF q, PointF p) =>
				path.AddBezier(p0,
					new PointF(p0.X + 2f / 3 * (q.X - p0.X), p0.Y + 2f / 3 * (q.Y - p0.Y)),
					new PointF(p.X + 2f / 3 * (q.X - p.X), p.Y + 2f / 3 * (q.Y - p.Y)),
					p);

			// Endpoint to center parameterization (SVG 1.1 F.6.5), then cubic Bézier segments of at most 90°.
			private static void AddArc(GraphicsPath path, PointF p0, float rx, float ry, float rotation, bool large, bool sweep, PointF p1)
			{
				if (p0 == p1)
					return;

				if (rx == 0 || ry == 0)
				{
					path.AddLine(p0, p1);
					return;
				}

				double phi = rotation * Math.PI / 180, cos = Math.Cos(phi), sin = Math.Sin(phi);
				double dx = (p0.X - p1.X) / 2.0, dy = (p0.Y - p1.Y) / 2.0;
				double x1 = cos * dx + sin * dy, y1 = -sin * dx + cos * dy;
				double arx = Math.Abs(rx), ary = Math.Abs(ry);
				double lambda = x1 * x1 / (arx * arx) + y1 * y1 / (ary * ary);
				if (lambda > 1)
				{
					arx *= Math.Sqrt(lambda);
					ary *= Math.Sqrt(lambda);
				}

				double num = arx * arx * ary * ary - arx * arx * y1 * y1 - ary * ary * x1 * x1;
				double den = arx * arx * y1 * y1 + ary * ary * x1 * x1;
				double k = Math.Sqrt(Math.Max(0, num / den)) * (large == sweep ? -1 : 1);
				double cx1 = k * arx * y1 / ary, cy1 = -k * ary * x1 / arx;
				double cx = cos * cx1 - sin * cy1 + (p0.X + p1.X) / 2.0, cy = sin * cx1 + cos * cy1 + (p0.Y + p1.Y) / 2.0;

				double Angle(double ux, double uy, double vx, double vy)
				{
					double a = Math.Atan2(ux * vy - uy * vx, ux * vx + uy * vy);
					return a;
				}

				double theta1 = Angle(1, 0, (x1 - cx1) / arx, (y1 - cy1) / ary);
				double delta = Angle((x1 - cx1) / arx, (y1 - cy1) / ary, (-x1 - cx1) / arx, (-y1 - cy1) / ary);
				if (!sweep && delta > 0) delta -= 2 * Math.PI;
				else if (sweep && delta < 0) delta += 2 * Math.PI;

				int segments = (int)Math.Ceiling(Math.Abs(delta) / (Math.PI / 2));
				double step = delta / segments;
				double t = 4.0 / 3 * Math.Tan(step / 4);
				PointF Point(double ex, double ey) => new((float)(cos * ex - sin * ey + cx), (float)(sin * ex + cos * ey + cy));

				double angle = theta1;
				PointF from = p0;
				for (int i = 0; i < segments; i++)
				{
					double a1 = angle, a2 = angle + step;
					double c1x = arx * (Math.Cos(a1) - t * Math.Sin(a1)), c1y = ary * (Math.Sin(a1) + t * Math.Cos(a1));
					double c2x = arx * (Math.Cos(a2) + t * Math.Sin(a2)), c2y = ary * (Math.Sin(a2) - t * Math.Cos(a2));
					PointF to = i == segments - 1 ? p1 : Point(arx * Math.Cos(a2), ary * Math.Sin(a2));
					path.AddBezier(from, Point(c1x, c1y), Point(c2x, c2y), to);
					from = to;
					angle = a2;
				}
			}

			internal sealed class Scanner
			{
				private readonly string _text;
				private int _pos;

				public Scanner(string text) => _text = text;

				public bool HasMore
				{
					get
					{
						SkipSeparators();
						return _pos < _text.Length;
					}
				}

				public bool TryCommand(out char command)
				{
					SkipSeparators();
					if (_pos < _text.Length && char.IsLetter(_text[_pos]) && _text[_pos] is not ('e' or 'E'))
					{
						command = _text[_pos++];
						return true;
					}

					command = default;
					return false;
				}

				public float Number() => TryNumber(out float value) ? value : 0;

				public bool Flag()
				{
					SkipSeparators();
					if (_pos < _text.Length && _text[_pos] is '0' or '1')
						return _text[_pos++] == '1';

					return Number() != 0;
				}

				public bool TryNumber(out float value)
				{
					SkipSeparators();
					int start = _pos;
					if (_pos < _text.Length && _text[_pos] is '+' or '-')
						_pos++;

					bool dot = false, digits = false;
					while (_pos < _text.Length)
					{
						char c = _text[_pos];
						if (char.IsDigit(c))
						{
							digits = true;
							_pos++;
						}
						else if (c == '.' && !dot)
						{
							dot = true;
							_pos++;
						}
						else
						{
							break;
						}
					}

					if (digits && _pos < _text.Length && _text[_pos] is 'e' or 'E')
					{
						int mark = _pos++;
						if (_pos < _text.Length && _text[_pos] is '+' or '-')
							_pos++;

						if (_pos < _text.Length && char.IsDigit(_text[_pos]))
						{
							while (_pos < _text.Length && char.IsDigit(_text[_pos]))
								_pos++;
						}
						else
						{
							_pos = mark;
						}
					}

					if (!digits)
					{
						_pos = start;
						value = 0;
						return false;
					}

					value = float.Parse(_text.AsSpan(start, _pos - start), NumberStyles.Float, CultureInfo.InvariantCulture);
					return true;
				}

				private void SkipSeparators()
				{
					while (_pos < _text.Length && (char.IsWhiteSpace(_text[_pos]) || _text[_pos] == ','))
						_pos++;
				}
			}
		}
	}
}
