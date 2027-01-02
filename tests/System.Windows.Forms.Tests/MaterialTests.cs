// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.ComponentModel.Design.Serialization;
using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms.Tests;

/// <summary>The materials of docs/MATERIALS.md: <c>control.Material</c>, and <c>Nt.Material</c> in XAML.</summary>
public class MaterialTests : HeadlessTest
{
    private static Form Show(out Panel panel, Color behind, SurfaceMaterial? material, Control? child = null)
    {
        panel = new Panel { Bounds = new Rectangle(40, 40, 200, 90), Material = material };
        if (child is not null)
        {
            panel.Controls.Add(child);
        }

        Form form = new() { FormBorderStyle = FormBorderStyle.None, ClientSize = new Size(280, 170), StartPosition = FormStartPosition.Manual, BackColor = behind };
        form.Controls.Add(panel);
        form.Show();
        DoEvents();
        return form;
    }

    private static Color At(Form form, int x, int y) => WindowOf(form).Surface!.GetPixel(x, y);

    private static object? Convert(string text) => TypeDescriptor.GetConverter(typeof(SurfaceMaterial)).ConvertFromInvariantString(text);

    [Fact]
    public void Material_IsAPropertyOfEveryControl()
    {
        using Button button = new();
        Assert.Null(button.Material);
        GlassMaterial glass = new() { Blur = 12 };
        button.Material = glass;
        Assert.Same(glass, button.Material);
        Assert.Same(glass, Nt.GetMaterial(button));
        button.Material = null;
        Assert.Null(button.NTMaterial);

        using Form form = new();
        Assert.Throws<ArgumentException>(() => form.Material = glass);
        Assert.Throws<ArgumentNullException>(() => Nt.SetMaterial(null!, glass));
        using ContextMenuStrip menu = new();
        Assert.Throws<ArgumentException>(() => menu.Material = glass);

        using MaterialProvider provider = new();
        Assert.True(provider.CanExtend(button));
        Assert.False(provider.CanExtend(form));
        provider.SetMaterial(button, glass);
        Assert.Same(glass, provider.GetMaterial(button));
    }

    [Fact]
    public void Materials_ShowInEveryTheme()
    {
        Application.SetTheme("windows11-light");
        using Form form = Show(out Panel panel, Color.SteelBlue, new GlassMaterial());
        Assert.True(Nt.IsMaterialActive(panel));
        panel.Material = new AcrylicMaterial();
        Assert.True(Nt.IsMaterialActive(panel));
        panel.Material = new FrostedGlassMaterial();
        Assert.True(Nt.IsMaterialActive(panel));
        Nt.PreferSolid = true;
        Assert.False(Nt.IsMaterialActive(panel));
        panel.Material = new MetalMaterial();
        Assert.True(Nt.IsMaterialActive(panel), "metal is solid anyway");
        Nt.PreferSolid = false;
    }

    [Fact]
    public void Tint_IsTheColorOfTheMaterial_AndOfItsText()
    {
        Application.SetTheme("ios-light");
        Label label = new() { Text = "Label", AutoSize = true };
        GlassMaterial glass = new() { Tint = Color.Transparent, Saturation = 1 };
        using Form form = Show(out Panel panel, Color.FromArgb(200, 180, 160), glass, label);
        Color clear = At(form, 140, 100);
        Assert.InRange(clear.R, 198, 202);
        Assert.Equal(Color.Black.ToArgb(), label.ForeColor.ToArgb());

        // To change the material repaints the control.
        glass.Tint = Color.Navy;
        DoEvents();
        DoEvents();
        Assert.InRange(At(form, 140, 100).B, 126, 130);
        Assert.Equal(Color.White.ToArgb(), label.ForeColor.ToArgb());

        glass.TintOpacity = 0.5f;
        DoEvents();
        Assert.InRange(At(form, 140, 100).R, 98, 102);
    }

    [Theory]
    [InlineData("Silver", MetalFinish.Brushed, false)]
    [InlineData("DarkSlateGray", MetalFinish.Polished, true)]
    public void Metal_IsOpaque_AndItsTextCanBeRead(string color, MetalFinish finish, bool white)
    {
        Application.SetTheme("windows11-light");
        Label label = new() { Text = "Label", AutoSize = true };
        MetalMaterial metal = new() { Color = Color.FromName(color), Finish = finish };
        using Form form = Show(out Panel panel, Color.Red, metal, label);
        Snapshot(form, $"Metal_{color}_{finish}");
        Color first = At(form, 140, 100);
        Assert.True(Math.Abs(first.R - first.B) < 60, $"no red through it: {first}");
        Assert.Equal((white ? Color.White : Color.Black).ToArgb(), label.ForeColor.ToArgb());
        form.BackColor = Color.Blue;
        DoEvents();
        Assert.Equal(first, At(form, 140, 100));
    }

    public static TheoryData<OpaqueMaterial> OpaqueMaterials =>
    [
        new WoodMaterial(), new CarbonFiberMaterial(), new LeatherMaterial { Stitched = true }, new PaperMaterial(), new StoneMaterial { Kind = StoneKind.Slate },
        new PlasticMaterial { Finish = PlasticFinish.Matte }, new HolographicMaterial(), new SoftMaterial(),
    ];

    [Theory]
    [MemberData(nameof(OpaqueMaterials))]
    public void OpaqueMaterial_ShowsItsColor_AndItsTextCanBeRead(OpaqueMaterial material)
    {
        Application.SetTheme("windows11-light");
        foreach (Color color in new[] { Color.FromArgb(40, 60, 90), Color.FromArgb(220, 210, 190) })
        {
            material.Color = color;
            Label label = new() { Text = "Label", AutoSize = true };
            using Form form = Show(out Panel panel, Color.Red, material, label);
            Snapshot(form, $"{material.GetType().Name}_{color.R}");
            Color at = At(form, 140, 100);
            Assert.True(at.B > at.R - 90 && Math.Abs(at.GetBrightness() - color.GetBrightness()) < 0.25f, $"{at} for {color}");
            Assert.Equal((color.R < 100 ? Color.White : Color.Black).ToArgb(), label.ForeColor.ToArgb());
            panel.Material = null;
        }
    }

    [Fact]
    public void Soft_HasTheColorOfItsParent()
    {
        Label label = new() { Text = "Label", AutoSize = true };
        using Form form = Show(out _, Color.FromArgb(200, 210, 220), new SoftMaterial(), label);
        Assert.InRange(At(form, 140, 100).R, 190, 215);
        Assert.Equal(Color.Black.ToArgb(), label.ForeColor.ToArgb());
        form.BackColor = Color.FromArgb(40, 50, 60);
        DoEvents();
        DoEvents();
        Assert.InRange(At(form, 140, 100).R, 30, 60);
        Assert.Equal(Color.White.ToArgb(), label.ForeColor.ToArgb());
    }

    [Fact]
    public void Values_AreChecked()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new GlassMaterial { Blur = -1 });
        Assert.Throws<ArgumentOutOfRangeException>(() => new GlassMaterial { Highlight = 2 });
        Assert.Throws<ArgumentOutOfRangeException>(() => new AcrylicMaterial { TintOpacity = float.NaN });
        Assert.Throws<InvalidEnumArgumentException>(() => new MetalMaterial { Finish = (MetalFinish)9 });
        Assert.Throws<InvalidEnumArgumentException>(() => new StoneMaterial { Kind = (StoneKind)3 });
    }

    [Fact]
    public void Converter_KnowsTheNames()
    {
        TypeConverter converter = TypeDescriptor.GetConverter(typeof(SurfaceMaterial));
        foreach (object? material in converter.GetStandardValues()!)
        {
            string name = converter.ConvertToInvariantString(material)!;
            Assert.Equal(material?.GetType(), Convert(name)?.GetType());
        }

        Assert.Throws<FormatException>(() => Convert("Cardboard"));
        InstanceDescriptor own = (InstanceDescriptor)converter.ConvertTo(new MetalMaterial(), typeof(InstanceDescriptor))!;
        Assert.False(own.IsComplete);
        Assert.IsType<MetalMaterial>(own.Invoke());
    }

    [Fact]
    public void CornerRadius_IsOfTheControl_OrTheTheme()
    {
        using Form form = Show(out Panel panel, Color.Red, new MetalMaterial { Color = Color.Blue });

        // Near the corner: in a square, outside a circle.
        bool IsMetal(int x)
        {
            DoEvents();
            Color color = At(form, 40 + x, 40 + x);
            return color.B > color.R;
        }

        Assert.Equal(-1, Nt.GetCornerRadius(panel));
        Assert.True(IsMetal(8));
        Nt.SetCornerRadius(panel, 45);
        Assert.False(IsMetal(8));
        Assert.True(IsMetal(20));
        Nt.SetCornerRadius(panel, 0);
        Assert.True(IsMetal(3));
        Assert.Throws<ArgumentOutOfRangeException>(() => Nt.SetCornerRadius(panel, -2));
    }

    [Fact]
    public void Xaml_SetsTheMaterial()
    {
        using Xaml.Design.MaterialForm form = new();
        Assert.IsType<MetalMaterial>(form.button1.Material);
        Assert.Equal(5, Nt.GetCornerRadius(form.button1));
        GlassMaterial glass = Assert.IsType<GlassMaterial>(form.panel1.Material);
        Assert.Equal(12, glass.Blur);
        Assert.Equal(Color.FromArgb(128, 0, 0, 255), glass.Tint);
    }
}
