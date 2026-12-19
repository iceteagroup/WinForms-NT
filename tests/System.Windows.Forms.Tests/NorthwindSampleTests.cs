// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using NorthwindDashboard;
using NorthwindDashboard.Controls;

namespace System.Windows.Forms.Tests;

/// <summary>The Northwind dashboard sample on a phone: the drawer and the order dialog.</summary>
public class NorthwindSampleTests : HeadlessTest
{
    private static MainPage CreatePhonePage()
    {
        MainPage page = new() { StartPosition = FormStartPosition.Manual, Location = new Point(0, 0) };
        page.ClientSize = new Size(412, 915);
        page.Show();
        DoEvents();
        return page;
    }

    [Fact]
    public void PhoneDrawer_DimsThePage_AndClosesOnTap()
    {
        using MainPage page = CreatePhonePage();
        try
        {
            Assert.Equal(Responsive.Phone, Responsive.ActiveProfile);
            using Bitmap before = (Bitmap)Snapshot(page, "Northwind-phone-before-drawer").Clone();
            page.OpenMenu();
            DoEvents();
            Control scrim = page.DrawerScrimControl;
            Assert.NotNull(scrim);
            Assert.Equal(page.ClientRectangle, scrim.Bounds);
            Bitmap open = Snapshot(page, "Northwind-phone-drawer");

            // The page behind the drawer is dimmed: a point right of the 232 px drawer is darker than before.
            Point client = page.PointToScreen(new Point(320, 600));
            Point surface = new(client.X - page.Left, client.Y - page.Top);
            Color was = before.GetPixel(surface.X, surface.Y);
            Color now = open.GetPixel(surface.X, surface.Y);
            Assert.True(now.GetBrightness() < was.GetBrightness() - 0.15f, $"{was} -> {now}");

            // The drawer itself is not dimmed.
            Point drawer = page.PointToScreen(new Point(100, 600));
            Assert.True(open.GetPixel(drawer.X - page.Left, drawer.Y - page.Top).GetBrightness() > 0.9f);

            // A tap on the scrim closes the drawer and removes the scrim.
            WindowOf(page).Click(surface.X, surface.Y);
            DoEvents();
            Assert.Null(page.DrawerScrimControl);
            Assert.DoesNotContain(scrim, page.Controls.Cast<Control>());
        }
        finally
        {
            page.ClientSize = new Size(1600, 1000);
            DoEvents();
        }
    }

    [Fact]
    public void ThemeButton_SwitchesToTheDarkThemeAndBack()
    {
        using MainPage page = new() { StartPosition = FormStartPosition.Manual, Location = new Point(0, 0), ClientSize = new Size(1600, 1000) };
        page.Show();
        DoEvents();
        try
        {
            page.ShowView(NorthwindDashboard.Data.DashboardArea.Orders);
            DoEvents();
            DataGridView grid = page.CurrentView.Controls.Find("ordersGrid", true).OfType<DataGridView>().Single();
            Color light = grid.BackgroundColor;
            Control theme = page.LayoutTargets().Single(t => t.Name == "theme").Control;

            ((StyledButton)theme).PerformClick();
            DoEvents();
            Assert.True(Nw.IsDark);
            Assert.Equal("northwind-dark", Application.ThemeName);
            Assert.Equal(Nw.Surface, grid.BackgroundColor);
            Assert.True(grid.BackgroundColor.GetBrightness() < 0.3f, $"{light} -> {grid.BackgroundColor}");

            ((StyledButton)theme).PerformClick();
            DoEvents();
            Assert.False(Nw.IsDark);
            Assert.Equal("northwind", Application.ThemeName);
            Assert.Equal(light, grid.BackgroundColor);
        }
        finally
        {
            Nw.UseTheme(null);
            Application.ResetTheme();
        }
    }

    [Fact]
    public void Stepper_NarrowSteps_EllipsizeInsteadOfWrapping()
    {
        using Form form = new() { FormBorderStyle = FormBorderStyle.None, ClientSize = new Size(380, 120), StartPosition = FormStartPosition.Manual, BackColor = Color.White };
        Stepper stepper = new() { Bounds = new Rectangle(10, 10, 360, 100), Appearance = StepperAppearance.Numbers };
        stepper.Steps.Add(new Step { Text = "Ordered", Description = "May 6, 1998", State = StepState.Completed });
        stepper.Steps.Add(new Step { Text = "Picked and packed", Description = "Waiting" });
        stepper.Steps.Add(new Step { Text = "Shipped", Description = "Not shipped yet" });
        stepper.Steps.Add(new Step { Text = "Delivery due", Description = "Jun 3, 1998" });
        stepper.ActiveIndex = 1;
        form.Controls.Add(stepper);
        form.Show();
        Bitmap shot = Snapshot(form, "Stepper_Narrow_Ellipsis");

        // One line of title (in the 26 px marker row) and one line of description: nothing is painted below them,
        // where the wrapped (mid-word broken) lines used to be.
        int lineHeight = stepper.Font.Height;
        int textBottom = 10 + 4 + 26 + 4 + lineHeight + 2;
        int ink = 0;
        for (int y = textBottom; y < 110; y++)
        {
            for (int x = 10; x < 370; x++)
            {
                if (shot.GetPixel(x, y).GetBrightness() < 0.8f)
                {
                    ink++;
                }
            }
        }

        Assert.Equal(0, ink);

        // The titles are drawn (with an ellipsis), not left empty: ink right of the first marker.
        int titleInk = 0;
        for (int y = 14; y < 40; y++)
        {
            for (int x = 10 + 4 + 26 + 4; x < 10 + 4 + 26 + 30; x++)
            {
                if (shot.GetPixel(x, y).GetBrightness() < 0.6f)
                {
                    titleInk++;
                }
            }
        }

        Assert.True(titleInk > 10);
    }

    [Fact]
    public void PhoneOrderDialog_Snapshot()
    {
        using MainPage page = CreatePhonePage();
        try
        {
            using Form dialog = page.CreateOrderDialog();
            dialog.StartPosition = FormStartPosition.Manual;
            dialog.Show(page);
            DoEvents();
            Snapshot(dialog, "Northwind-phone-order-dialog");
            Stepper stepper = AllControls(dialog).OfType<Stepper>().First();
            Assert.True(stepper.Width < 420);
            dialog.Close();
        }
        finally
        {
            page.ClientSize = new Size(1600, 1000);
            DoEvents();
        }
    }

    private static IEnumerable<Control> AllControls(Control parent)
    {
        foreach (Control child in parent.Controls)
        {
            yield return child;
            foreach (Control nested in AllControls(child))
            {
                yield return nested;
            }
        }
    }
}
