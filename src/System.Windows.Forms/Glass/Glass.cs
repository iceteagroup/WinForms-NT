// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms;

/// <summary>What a control is made of (<see cref="Glass"/>).</summary>
public enum GlassMaterial
{
    /// <summary>The control paints its own background.</summary>
    None,

    /// <summary>Clear glass for toolbars and buttons that float over the content. It turns light or dark with what is behind it.</summary>
    Bar,

    /// <summary>Thicker glass for panels with text. It is light or dark as the theme is.</summary>
    Sheet,
}

/// <summary>Whether glass is light or dark (<see cref="Glass"/>).</summary>
public enum GlassAppearance
{
    /// <summary>A <see cref="GlassMaterial.Bar"/> follows what is behind it, a <see cref="GlassMaterial.Sheet"/> the theme.</summary>
    Automatic,

    /// <summary>Light glass with black text.</summary>
    Light,

    /// <summary>Dark glass with white text.</summary>
    Dark,
}

/// <summary>
///  Glass for what floats over the content of a form: a tool strip, a button, a panel. The control shows what is behind
///  it blurred and bent at its rounded edge, with light on its rim and a shadow. See docs/GLASS.md.
/// </summary>
/// <remarks>
///  <para>
///   The theme decides whether there is glass (metric <c>Glass</c>: the iOS themes have it). In the others, with high
///  contrast, where the system asks for less transparency and with <see cref="PreferSolid"/>, the control is a solid
///   rounded surface in its <see cref="Control.BackColor"/>.
///  </para>
///  <para>
///   Text on glass is black or white. The control and the controls in it get that color as their
///   <see cref="Control.ForeColor"/>, unless they have one of their own; labels and other controls without a background
///   color of their own are transparent.
///  </para>
/// </remarks>
public static class Glass
{
    private static bool? s_preferSolid;

    /// <summary>What <paramref name="control"/> is made of.</summary>
    public static GlassMaterial GetMaterial(Control control)
    {
        ArgumentNullException.ThrowIfNull(control);
        return control.NTGlass?.Material ?? GlassMaterial.None;
    }

    /// <summary>
    ///  Makes <paramref name="control"/> of glass, or of its own background again (<see cref="GlassMaterial.None"/>).
    /// </summary>
    /// <exception cref="ArgumentException">A form or a drop-down: there is nothing of the window behind it.</exception>
    public static void SetMaterial(Control control, GlassMaterial value)
    {
        ArgumentNullException.ThrowIfNull(control);
        if (!Enum.IsDefined(value))
        {
            throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(GlassMaterial));
        }

        if (!CanBeGlass(control))
        {
            throw new ArgumentException($"A {control.GetType().Name} cannot be glass: only a control on a form.", nameof(control));
        }

        NTGlassPane.Set(control, pane => pane.Material = value);
    }

    /// <summary>Whether the glass of <paramref name="control"/> is light or dark.</summary>
    public static GlassAppearance GetAppearance(Control control)
    {
        ArgumentNullException.ThrowIfNull(control);
        return control.NTGlass?.Appearance ?? GlassAppearance.Automatic;
    }

    /// <summary>Makes the glass of <paramref name="control"/> light or dark, or lets it follow what is behind it.</summary>
    public static void SetAppearance(Control control, GlassAppearance value)
    {
        ArgumentNullException.ThrowIfNull(control);
        if (!Enum.IsDefined(value))
        {
            throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(GlassAppearance));
        }

        NTGlassPane.Set(control, pane => pane.Appearance = value);
    }

    /// <summary>Whether <paramref name="control"/> shows glass now, and not a solid surface.</summary>
    public static bool IsActive(Control control)
    {
        ArgumentNullException.ThrowIfNull(control);
        return control.NTGlass is { IsActive: true };
    }

    /// <summary>
    ///  Whether the glass of <paramref name="control"/> is dark now, and what is on it white. The control and the ones in
    ///  it raise <see cref="Control.ForeColorChanged"/> when it changes: the event to choose other images in.
    /// </summary>
    public static bool IsDark(Control control)
    {
        ArgumentNullException.ThrowIfNull(control);
        return control.NTGlass is { IsActive: true, IsDark: true };
    }

    /// <summary>
    ///  Whether the controls are solid although the theme has glass. On by default over a remote connection (docs/REMOTE.md),
    ///  where everything that moves behind glass has to be sent again with the glass.
    /// </summary>
    public static bool PreferSolid
    {
        get => s_preferSolid ?? NTPlatform.Current.Name == "Remote";
        set
        {
            if (s_preferSolid != value)
            {
                s_preferSolid = value;
                NTGlassPane.UpdateAll();
            }
        }
    }

    internal static void ResetPreferSolid()
    {
        s_preferSolid = null;
        NTGlassPane.UpdateAll();
    }

    /// <summary>Whether there is something of the window behind the control: not for a window of its own.</summary>
    internal static bool CanBeGlass(Control control) => control is not (ToolStripDropDown or Form { TopLevel: true });
}
