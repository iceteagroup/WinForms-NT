// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Tests;

/// <summary>
///  <see cref="Application.SetColorMode"/> raises SystemColorsChanged in every window: the application's handlers may open
///  or close windows meanwhile (Wisej ThemeBuilder's color mode menu threw "Collection was modified" there).
/// </summary>
public class ColorModeTests : HeadlessTest
{
    private sealed class OpensAWindow : Form
    {
        public Form? Opened { get; private set; }

        public Form? ToClose { get; set; }

        protected override void OnSystemColorsChanged(EventArgs e)
        {
            base.OnSystemColorsChanged(e);
            if (Opened is null)
            {
                Opened = new Form { Text = "Opened while the colors change" };
                Opened.Show();
            }

            ToClose?.Close();
            ToClose = null;
        }
    }

    [Fact]
    public void SetColorMode_WhileAHandlerOpensAndClosesWindows()
    {
        using OpensAWindow form = new();
        using Form other = new() { Text = "Closed while the colors change" };
        form.ToClose = other;
        form.Show();
        other.Show();
        DoEvents();
        try
        {
            Application.SetColorMode(SystemColorMode.Dark);
            DoEvents();
            Assert.NotNull(form.Opened);
            Assert.True(other.IsDisposed || !other.Visible);

            // The window opened meanwhile takes part in the next change.
            Application.SetColorMode(SystemColorMode.Classic);
            DoEvents();
        }
        finally
        {
            Application.SetColorMode(SystemColorMode.Classic);
            form.Opened?.Dispose();
        }
    }
}
