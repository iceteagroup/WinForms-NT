// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;

namespace System.Windows.Forms;

/// <summary>Gives the controls of a form the designer property <c>Material</c>: the component form of <see cref="Nt"/>.</summary>
[ProvideProperty("Material", typeof(Control))]
[ProvideProperty("CornerRadius", typeof(Control))]
[ToolboxItemFilter("System.Windows.Forms")]
[Description("Makes tool strips, buttons and panels of glass, metal, wood or another material.")]
public sealed class MaterialProvider : Component, IExtenderProvider
{
    public MaterialProvider()
    {
    }

    public MaterialProvider(IContainer container)
        : this()
    {
        ArgumentNullException.ThrowIfNull(container);
        container.Add(this);
    }

    public bool CanExtend(object extendee) => extendee is Control control && Nt.CanHaveMaterial(control);

    [DefaultValue(null)]
    [Category("Appearance")]
    [Description("What the control is made of: glass, metal, wood or another material.")]
    public SurfaceMaterial? GetMaterial(Control control) => Nt.GetMaterial(control);

    public void SetMaterial(Control control, SurfaceMaterial? value) => Nt.SetMaterial(control, value);

    [DefaultValue(-1)]
    [Category("Appearance")]
    [Description("The radius of the corners of the material; -1 for the one of the theme.")]
    public int GetCornerRadius(Control control) => Nt.GetCornerRadius(control);

    public void SetCornerRadius(Control control, int value) => Nt.SetCornerRadius(control, value);
}
