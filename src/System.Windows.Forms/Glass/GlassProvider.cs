// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;

namespace System.Windows.Forms;

/// <summary>
///  Gives the controls of a form the designer properties <c>GlassMaterial</c> and <c>GlassAppearance</c>: the component
///  form of <see cref="Glass"/>.
/// </summary>
[ProvideProperty("GlassMaterial", typeof(Control))]
[ProvideProperty("GlassAppearance", typeof(Control))]
[ToolboxItemFilter("System.Windows.Forms")]
[Description("Makes tool strips, buttons and panels of glass.")]
public sealed class GlassProvider : Component, IExtenderProvider
{
    public GlassProvider()
    {
    }

    public GlassProvider(IContainer container)
        : this()
    {
        ArgumentNullException.ThrowIfNull(container);
        container.Add(this);
    }

    public bool CanExtend(object extendee) => extendee is Control control && Glass.CanBeGlass(control);

    [DefaultValue(GlassMaterial.None)]
    [Category("Appearance")]
    [Description("What the control is made of: Bar for toolbars and buttons, Sheet for panels with text.")]
    public GlassMaterial GetGlassMaterial(Control control) => Glass.GetMaterial(control);

    public void SetGlassMaterial(Control control, GlassMaterial value) => Glass.SetMaterial(control, value);

    [DefaultValue(GlassAppearance.Automatic)]
    [Category("Appearance")]
    [Description("Whether the glass is light or dark. Automatic: it follows what is behind it.")]
    public GlassAppearance GetGlassAppearance(Control control) => Glass.GetAppearance(control);

    public void SetGlassAppearance(Control control, GlassAppearance value) => Glass.SetAppearance(control, value);
}
