// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform;

namespace System.Windows.Forms;

/// <summary>
///  What WinForms-NT adds to every control, with the same names as in WPF-NT and MAUI-NT: <c>control.Material</c> in C#,
///  <c>Nt.Material="Glass"</c> in XAML. See docs/MATERIALS.md.
/// </summary>
/// <remarks>
///  <para>
///   With high contrast, where the system asks for less transparency and with <see cref="PreferSolid"/>, a control of
///   glass or acrylic is a solid rounded surface in its <see cref="Control.BackColor"/>. The other materials are only with high contrast.
///  </para>
///  <para>
///   Text on a material is black or white. The control and the controls in it get that color as their
///   <see cref="Control.ForeColor"/>, unless they have one of their own; labels and other controls without a background
///   color of their own are transparent.
///  </para>
/// </remarks>
public static class Nt
{
    private static bool? s_preferSolid;

    extension(Control control)
    {
        /// <summary>
        ///  What the control is made of: <see cref="GlassMaterial"/>, <see cref="MetalMaterial"/>, <see cref="WoodMaterial"/>
        ///  or another <see cref="SurfaceMaterial"/>, or <see langword="null"/> for its own background.
        /// </summary>
        /// <exception cref="ArgumentException">A form or a drop-down: there is nothing of the window behind it.</exception>
        public SurfaceMaterial? Material
        {
            get => GetMaterial(control);
            set => SetMaterial(control, value);
        }
    }

    /// <summary>What <paramref name="control"/> is made of; <see langword="null"/> when it has its own background.</summary>
    public static SurfaceMaterial? GetMaterial(Control control)
    {
        ArgumentNullException.ThrowIfNull(control);
        return control.NTMaterial?.Material;
    }

    /// <summary>Makes <paramref name="control"/> of <paramref name="value"/>, or gives it its own background again (<see langword="null"/>).</summary>
    /// <exception cref="ArgumentException">A form or a drop-down: there is nothing of the window behind it.</exception>
    public static void SetMaterial(Control control, SurfaceMaterial? value)
    {
        ArgumentNullException.ThrowIfNull(control);
        if (!CanHaveMaterial(control))
        {
            throw new ArgumentException($"A {control.GetType().Name} cannot have a material: only a control on a form.", nameof(control));
        }

        NTMaterialPane.Set(control, value);
    }

    /// <summary>The radius of the corners of the material of <paramref name="control"/> in logical pixels; -1, the default, for that of the theme.</summary>
    public static int GetCornerRadius(Control control)
    {
        ArgumentNullException.ThrowIfNull(control);
        return control.NTCornerRadius;
    }

    /// <summary>
    ///  Sets the radius of the corners of the material of <paramref name="control"/> in logical pixels, up to half of its
    ///  height: 0 for square corners, -1 for the radius of the theme.
    /// </summary>
    public static void SetCornerRadius(Control control, int value)
    {
        ArgumentNullException.ThrowIfNull(control);
        ArgumentOutOfRangeException.ThrowIfLessThan(value, -1);
        if (control.NTCornerRadius != value)
        {
            control.NTCornerRadius = value;
            control.NTInvalidateMaterial(control.NTMaterial?.Reach ?? 0);
        }
    }

    /// <summary>Whether <paramref name="control"/> shows its material now, and not a solid surface in its place.</summary>
    public static bool IsMaterialActive(Control control)
    {
        ArgumentNullException.ThrowIfNull(control);
        return control.NTMaterial is { IsActive: true };
    }

    /// <summary>
    ///  Whether the material of <paramref name="control"/> is dark now, and what is on it white. The control and the ones
    ///  in it raise <see cref="Control.ForeColorChanged"/> when it changes: the event to choose other images in.
    /// </summary>
    public static bool IsMaterialDark(Control control)
    {
        ArgumentNullException.ThrowIfNull(control);
        return control.NTMaterial is { IsActive: true, IsDark: true };
    }

    /// <summary>
    ///  Whether controls of glass and acrylic are solid. On by default over a remote connection (docs/REMOTE.md), where
    ///  everything that moves behind them has to be sent again with them.
    /// </summary>
    public static bool PreferSolid
    {
        get => s_preferSolid ?? NTPlatform.Current.Name == "Remote";
        set
        {
            if (s_preferSolid != value)
            {
                s_preferSolid = value;
                NTMaterialPane.UpdateAll();
            }
        }
    }

    internal static void ResetPreferSolid()
    {
        s_preferSolid = null;
        NTMaterialPane.UpdateAll();
    }

    /// <summary>Whether there is something of the window behind the control: not for a window of its own.</summary>
    internal static bool CanHaveMaterial(Control control) => control is not (ToolStripDropDown or Form { TopLevel: true });
}
