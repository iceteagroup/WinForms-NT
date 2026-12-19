// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

namespace NorthwindDashboard.Controls
{
	/// <summary>
	///  Applies the responsive properties of a form or a view (the Wisej <c>control.ResponsiveProfiles</c>) when the
	///  client profile changes, then calls the container's ResponsiveProfileChanged handler for what properties cannot
	///  express.
	/// </summary>
	/// <remarks>
	///  <para>
	///  The properties come from <see cref="Responsive.PropertiesOf"/> by the name of the form or view (its type name,
	///  which is the name of the original .resx file) and are matched to the controls of the container by
	///  <see cref="Control.Name"/>, and to <see cref="DataGridViewColumn"/>s by their name.
	///  </para>
	///  <para>
	///  The first time a profile sets a property, its designed value (the Default profile) is recorded. Entering a
	///  profile restores every recorded property the profile does not set, and Default restores them all, so going
	///  Default → Tablet → Phone → Default always ends at the designed layout (the README's caveat about Wisej, which
	///  records only the properties of the profile being entered, does not apply).
	///  </para>
	///  <para>
	///  Like Wisej, a container created while a profile other than Default is active gets that profile (and its
	///  handler) right away. The layout unsubscribes when the container is disposed.
	///  </para>
	/// </remarks>
	public sealed class ResponsiveLayout
	{
		private readonly Control _container;
		private readonly Action<ResponsiveProfileChangedEventArgs> _changed;
		private readonly Action<ResponsiveProfileChangedEventArgs> _changing;
		private readonly List<(object Target, string Control, Dictionary<string, Dictionary<string, string>> Profiles)> _targets = new();
		private readonly Dictionary<(object Target, string Property), object> _designed = new();
		private readonly Dictionary<Control, Padding> _margins = new();

		/// <summary>Binds the responsive properties of <paramref name="form"/> to <paramref name="container"/>.</summary>
		/// <param name="container">The form or view.</param>
		/// <param name="form">The name of its properties in the data (defaults to the container's type name).</param>
		/// <param name="changed">The container's handler, called after the properties are applied.</param>
		/// <param name="changing">Called before the properties are applied (to make room for them).</param>
		public ResponsiveLayout(Control container, string form = null, Action<ResponsiveProfileChangedEventArgs> changed = null,
			Action<ResponsiveProfileChangedEventArgs> changing = null)
		{
			_container = container ?? throw new ArgumentNullException(nameof(container));
			_changed = changed;
			_changing = changing;

			foreach (var pair in Responsive.PropertiesOf(form ?? container.GetType().Name))
			{
				object target = Find(pair.Key);
				if (target is null)
					System.Diagnostics.Debug.WriteLine($"ResponsiveLayout: no control or column '{pair.Key}' in {form ?? container.GetType().Name}");
				else
					_targets.Add((target, pair.Key, pair.Value));
			}

			Responsive.ProfileChanged += OnProfileChanged;
			container.Disposed += (s, e) => Responsive.ProfileChanged -= OnProfileChanged;

			if (Responsive.ActiveProfile != Responsive.Default)
				OnProfileChanged(null, new ResponsiveProfileChangedEventArgs(Responsive.Default, Responsive.ActiveProfile));
		}

		/// <summary>The profile last applied.</summary>
		public string Profile { get; private set; } = Responsive.Default;

		/// <summary>Applies the properties of <paramref name="profile"/> (and restores the others) without the handler.</summary>
		public void Apply(string profile)
		{
			Profile = profile;
			_container.SuspendLayout();
			try
			{
				foreach (var (target, _, profiles) in _targets)
				{
					profiles.TryGetValue(profile, out var values);

					// Restore what this profile does not set (and everything for Default): Dock first, which resets Anchor...
					bool undocked = false;
					foreach (var designed in _designed.Where(d => d.Key.Target == target).OrderBy(d => Order(d.Key.Property)).ToList())
					{
						if (values is null || !values.ContainsKey(designed.Key.Property))
						{
							SetValue(target, designed.Key.Property, designed.Value);
							undocked |= designed.Key.Property == "Dock";
						}
					}

					if (undocked)
						Reanchor((Control)target);

					if (values is null)
						continue;

					// ...record the designed values of what this profile sets, all of them before any changes (docking changes
					// the size); docking also resets Anchor, so it is recorded with Dock...
					foreach (var value in values)
					{
						PropertyInfo property = PropertyOf(target, value.Key);
						if (property is null)
						{
							System.Diagnostics.Debug.WriteLine($"ResponsiveLayout: {target.GetType().Name} has no property {value.Key}");
							continue;
						}

						if (!_designed.ContainsKey((target, value.Key)))
						{
							_designed[(target, value.Key)] = GetValue(target, property);

							// An anchored control about to be docked: remember its distances to the parent's edges, which
							// anchoring keeps however the parent is resized in the meantime.
							if (value.Key == "Dock" && target is Control { Dock: DockStyle.None, Parent: not null } anchored)
							{
								_designed.TryAdd((target, "Anchor"), anchored.Anchor);
								Rectangle area = anchored.Parent.DisplayRectangle;
								_margins[anchored] = new Padding(anchored.Left - area.Left, anchored.Top - area.Top,
									area.Right - anchored.Right, area.Bottom - anchored.Bottom);
							}
						}
					}

					// ...then set them, Dock before Size and Location (as the designer serializes them).
					foreach (var value in values.OrderBy(v => Order(v.Key)))
					{
						if (PropertyOf(target, value.Key) is PropertyInfo property)
							SetValue(target, value.Key, Parse(value.Value, property.PropertyType));
					}
				}
			}
			finally
			{
				_container.ResumeLayout(true);
			}
		}

		private void OnProfileChanged(object sender, ResponsiveProfileChangedEventArgs e)
		{
			if (_container.IsDisposed)
				return;

			_changing?.Invoke(e);
			Apply(e.CurrentProfile);
			_changed?.Invoke(e);
		}

		// Dock resets Anchor, and Size and Location only mean something once both are set.
		private static int Order(string property) => property switch { "Dock" => 0, "Anchor" => 1, _ => 2 };

		// Undocked again: back at its distances to the edges it is anchored to (the bounds it had before it was docked
		// may be those of a parent of another size).
		private void Reanchor(Control control)
		{
			if (control.Dock != DockStyle.None || control.Parent is null || !_margins.TryGetValue(control, out Padding margins))
				return;

			Rectangle area = control.Parent.DisplayRectangle;
			Size size = _designed.TryGetValue((control, "Size"), out object designedSize) ? (Size)designedSize : control.Size;
			AnchorStyles horizontal = control.Anchor & (AnchorStyles.Left | AnchorStyles.Right);
			AnchorStyles vertical = control.Anchor & (AnchorStyles.Top | AnchorStyles.Bottom);
			int x = horizontal == AnchorStyles.Right ? area.Right - margins.Right - size.Width : area.Left + margins.Left;
			int y = vertical == AnchorStyles.Bottom ? area.Bottom - margins.Bottom - size.Height : area.Top + margins.Top;
			int width = horizontal == (AnchorStyles.Left | AnchorStyles.Right) ? area.Width - margins.Horizontal : size.Width;
			int height = vertical == (AnchorStyles.Top | AnchorStyles.Bottom) ? area.Height - margins.Vertical : size.Height;
			control.Bounds = new Rectangle(x, y, width, height);
		}

		// A control by name, else a column of one of the container's grids.
		private object Find(string name)
		{
			if (_container.Controls.Find(name, true).FirstOrDefault() is Control control)
				return control;

			return Grids(_container).SelectMany(g => g.Columns.Cast<DataGridViewColumn>()).FirstOrDefault(c => c.Name == name);
		}

		private static IEnumerable<DataGridView> Grids(Control root)
		{
			foreach (Control child in root.Controls)
			{
				if (child is DataGridView grid)
					yield return grid;

				foreach (DataGridView inner in Grids(child))
					yield return inner;
			}
		}

		private static PropertyInfo PropertyOf(object target, string name) =>
			target.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance);

		private static readonly PropertyInfo s_desiredVisibility =
			typeof(Control).GetProperty("DesiredVisibility", BindingFlags.NonPublic | BindingFlags.Instance);

		private static object GetValue(object target, PropertyInfo property)
		{
			// A control's own visibility, not whether it shows now (its form or view may not be visible yet).
			if (property.Name == "Visible" && target is Control && s_desiredVisibility is not null)
				return s_desiredVisibility.GetValue(target);

			return property.GetValue(target);
		}

		private static void SetValue(object target, string name, object value)
		{
			PropertyInfo property = PropertyOf(target, name);
			if (property is not null && !Equals(GetValue(target, property), value))
				property.SetValue(target, value);
		}

		/// <summary>Parses a value as the Wisej designer serialized it.</summary>
		private static object Parse(string text, Type type)
		{
			int[] Numbers() => text.Split(',').Select(s => int.Parse(s.Trim(), CultureInfo.InvariantCulture)).ToArray();

			if (type == typeof(bool))
				return bool.Parse(text);
			if (type == typeof(int))
				return int.Parse(text, CultureInfo.InvariantCulture);
			if (type == typeof(float))
				return float.Parse(text, CultureInfo.InvariantCulture);
			if (type.IsEnum)
				return Enum.Parse(type, text);
			if (type == typeof(Size))
			{
				int[] n = Numbers();
				return new Size(n[0], n[1]);
			}

			if (type == typeof(Point))
			{
				int[] n = Numbers();
				return new Point(n[0], n[1]);
			}

			if (type == typeof(Padding))
			{
				int[] n = Numbers();
				return n.Length == 1 ? new Padding(n[0]) : new Padding(n[0], n[1], n[2], n[3]);
			}

			return Convert.ChangeType(text, type, CultureInfo.InvariantCulture);
		}
	}
}
