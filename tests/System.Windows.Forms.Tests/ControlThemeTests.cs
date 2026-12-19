// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Text;
using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms.Tests;

/// <summary>
///  <see cref="Application.SetTheme(Control, Stream)"/>: a part of the user interface with its own theme (a theme
///  preview next to the user interface of a theme editor). The part, its popups and the windows shown for it are drawn
///  with that theme; the rest of the application keeps the application theme.
/// </summary>
public class ControlThemeTests : HeadlessTest
{
    private static readonly Color s_red = Color.FromArgb(255, 0, 0);

    private static Stream Theme(string json) => new MemoryStream(Encoding.UTF8.GetBytes(json));

    private static Stream Red() => Theme("""
        { "name": "red", "base": "windows11-light",
          "palette": { "Control": "#FF0000", "Window.Caption.Back": "#FF0000", "Window.Caption.BackInactive": "#FF0000",
            "Menu": "#FF0000", "Menu.Fluent.Fill": "#FF0000" },
          "metrics": { "Window.CaptionHeight": 50, "Window.ToolCaptionHeight": 50, "Window.MdiChildCaptionHeight": 50 } }
        """);

    private static Form CreateForm(out Panel plain, out Panel themed)
    {
        Form form = new() { ClientSize = new Size(420, 260), StartPosition = FormStartPosition.Manual, Location = new Point(20, 20) };
        plain = new Panel { Bounds = new Rectangle(10, 10, 190, 240) };
        themed = new Panel { Bounds = new Rectangle(220, 10, 190, 240) };
        form.Controls.AddRange([plain, themed]);
        return form;
    }

    private static Color At(Control topLevel, Control control, Point point)
    {
        Bitmap surface = WindowOf(topLevel).Surface!;
        Point screen = control.PointToScreen(point);
        Rectangle bounds = WindowOf(topLevel).Bounds;
        return surface.GetPixel(screen.X - bounds.X, screen.Y - bounds.Y);
    }

    [Fact]
    public void SetTheme_Control_DrawsThePartWithItsTheme_AndLeavesTheApplicationTheme()
    {
        using Form form = CreateForm(out Panel plain, out Panel themed);
        Panel inner = new() { Bounds = new Rectangle(10, 10, 100, 100) };
        themed.Controls.Add(inner);
        form.Show();
        DoEvents();

        Application.SetTheme(themed, Red());
        DoEvents();
        Assert.Equal("windows11-light", Application.ThemeName);
        Assert.Equal("red", Application.GetThemeName(themed));
        Assert.Null(Application.GetThemeName(plain));
        Assert.Null(Application.GetThemeName(inner));

        Snapshot(form, "control-theme");
        Assert.Equal(s_red.ToArgb(), At(form, themed, new Point(150, 200)).ToArgb());
        Assert.Equal(s_red.ToArgb(), At(form, inner, new Point(50, 50)).ToArgb());
        Assert.NotEqual(s_red.ToArgb(), At(form, plain, new Point(50, 50)).ToArgb());

        // The form's own caption keeps the application theme.
        Assert.NotEqual(s_red.ToArgb(), WindowOf(form).Surface!.GetPixel(form.Width / 2, 8).ToArgb());

        // Outside the painting of the part, the theme in use is the application's.
        Assert.Equal("windows11-light", NTTheme.Current.Name);

        Application.SetTheme(themed, (string?)null);
        DoEvents();
        Assert.Null(Application.GetThemeName(themed));
        Assert.NotEqual(s_red.ToArgb(), At(form, themed, new Point(150, 200)).ToArgb());
    }

    [Fact]
    public void SetTheme_Control_BuiltInNamesAndFamilies()
    {
        using Form form = CreateForm(out _, out Panel themed);
        Application.SetTheme(themed, "macos-dark");
        Assert.Equal("macos-dark", Application.GetThemeName(themed));
        Application.SetTheme(themed, "gnome");
        Assert.Equal("gnome-light", Application.GetThemeName(themed));
        Assert.Throws<FileNotFoundException>(() => Application.SetTheme(themed, "no-such-theme"));
        Assert.Equal("gnome-light", Application.GetThemeName(themed));
        Assert.Equal("windows11-light", Application.ThemeName);
    }

    [Fact]
    public void SetTheme_Control_WindowsShownForThePart_FollowIt()
    {
        using Form form = CreateForm(out Panel plain, out Panel themed);
        form.Show();
        Application.SetTheme(themed, Red());
        DoEvents();

        using Form forPart = new() { Size = new Size(300, 200), StartPosition = FormStartPosition.Manual, Location = new Point(500, 40) };
        forPart.Show(themed);
        using Form forOther = new() { Size = new Size(300, 200), StartPosition = FormStartPosition.Manual, Location = new Point(500, 300) };
        forOther.Show(plain);
        DoEvents();

        // The chrome of the part's theme: its caption color and its caption height (the layout keeps the client size).
        Assert.Equal(s_red.ToArgb(), WindowOf(forPart).Surface!.GetPixel(forPart.Width / 2, 8).ToArgb());
        Assert.NotEqual(s_red.ToArgb(), WindowOf(forOther).Surface!.GetPixel(forOther.Width / 2, 8).ToArgb());
        Assert.True(forPart.Height - forPart.ClientSize.Height >= forOther.Height - forOther.ClientSize.Height + 15,
            $"{forPart.Height - forPart.ClientSize.Height} vs {forOther.Height - forOther.ClientSize.Height}");
    }

    [Fact]
    public void SetTheme_Control_EmbeddedForms_UseItsChromeMetrics()
    {
        using Form form = CreateForm(out Panel plain, out Panel themed);
        Form inPlain = new() { TopLevel = false, FormBorderStyle = FormBorderStyle.Sizable, Bounds = new Rectangle(0, 0, 180, 150) };
        Form inThemed = new() { TopLevel = false, FormBorderStyle = FormBorderStyle.Sizable, Bounds = new Rectangle(0, 0, 180, 150) };
        plain.Controls.Add(inPlain);
        themed.Controls.Add(inThemed);
        inPlain.Show();
        inThemed.Show();
        form.Show();
        DoEvents();
        int plainCaption = inPlain.Height - inPlain.ClientSize.Height;
        Assert.Equal(plainCaption, inThemed.Height - inThemed.ClientSize.Height);

        Application.SetTheme(themed, Red());
        DoEvents();
        Assert.Equal(plainCaption, inPlain.Height - inPlain.ClientSize.Height);
        Assert.Equal(plainCaption + 20, inThemed.Height - inThemed.ClientSize.Height);
    }

    [Fact]
    public void SetTheme_Control_ContextMenusOfThePart_FollowIt()
    {
        using Form form = CreateForm(out Panel plain, out Panel themed);
        using ContextMenuStrip menu = new();
        menu.Items.AddRange([new ToolStripMenuItem("Cut"), new ToolStripMenuItem("Copy"), new ToolStripMenuItem("Paste")]);
        form.Show();
        Application.SetTheme(themed, Red());
        DoEvents();

        HeadlessWindow Popup() => Platform.Windows.Last(w => w.Visible && w.Surface is not null && w.Options.Kind == PlatformWindowKind.Popup);

        menu.Show(themed, new Point(20, 20));
        DoEvents();
        Bitmap themedMenu = Popup().Surface!;
        Assert.Equal(s_red.ToArgb(), themedMenu.GetPixel(themedMenu.Width - 12, themedMenu.Height / 2).ToArgb());
        menu.Close();
        DoEvents();

        menu.Show(plain, new Point(20, 20));
        DoEvents();
        Bitmap plainMenu = Popup().Surface!;
        Assert.NotEqual(s_red.ToArgb(), plainMenu.GetPixel(plainMenu.Width - 12, plainMenu.Height / 2).ToArgb());
        menu.Close();
    }

    [Fact]
    public void SetTheme_Control_ADisposedPartIsForgotten()
    {
        Panel themed;
        using (Form form = CreateForm(out _, out themed))
        {
            Application.SetTheme(themed, Red());
            Assert.True(NTTheme.HasControlThemes);
        }

        Assert.True(themed.IsDisposed);
        Assert.False(NTTheme.HasControlThemes);
    }
}
