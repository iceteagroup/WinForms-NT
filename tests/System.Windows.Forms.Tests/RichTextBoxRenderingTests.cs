// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Tests;

/// <summary>Layout and painting of the rich text box (screenshots under bin/.../screenshots).</summary>
public class RichTextBoxRenderingTests : HeadlessTest
{
    internal const string SampleRtf =
        "{\\rtf1\\ansi\\ansicpg1252\\deff0\\nouicompat\\deflang1033{\\fonttbl{\\f0\\fnil\\fcharset0 Segoe UI;}{\\f1\\fnil\\fcharset2 Symbol;}{\\f2\\fnil Courier New;}{\\f3\\fnil Georgia;}}\r\n"
        + "{\\colortbl ;\\red200\\green0\\blue0;\\red0\\green120\\blue0;\\red255\\green240\\blue120;\\red0\\green0\\blue180;}\r\n"
        + "\\viewkind4\\uc1\\pard\\qc\\b\\f3\\fs32 Rich Text\\b0\\f0\\fs18\\par\r\n"
        + "\\pard Plain, \\b bold\\b0 , \\i italic\\i0 , \\ul underline\\ulnone , \\strike strike\\strike0 , \\cf1 red\\cf0 , \\highlight3 marked\\highlight0 , "
        + "x\\super 2\\nosupersub , H\\sub 2\\nosupersub O and \\f2 monospace\\f0  with a \\fs28 big\\fs18  word.\\par\r\n"
        + "\\pard{\\pntext\\f1\\'B7\\tab}{\\*\\pn\\pnlvlblt\\pnf1\\pnindent0{\\pntxtb\\'B7}}\\fi-360\\li360 First bullet\\par\r\n"
        + "{\\pntext\\f1\\'B7\\tab}Second bullet that is long enough to wrap onto another line of the box\\par\r\n"
        + "\\pard{\\*\\pn\\pnlvlbody\\pnf0\\pnindent0\\pnstart1\\pndec{\\pntxta.}}\\fi-360\\li360 One\\par\r\n"
        + "Two\\par\r\n"
        + "\\pard\\qr\\cf4 Right aligned, see https://example.com\\cf0\\par\r\n"
        + "\\pard\\qj Justified text spreads its words over the whole width of the line except on the last line of the paragraph.\\par\r\n"
        + "\\trowd\\cellx1800\\cellx3600 \\pard\\intbl Cell A\\cell Cell B\\cell\\row\r\n"
        + "\\trowd\\cellx1800\\cellx3600 \\pard\\intbl\\cf2 Cell C\\cf0\\cell Cell D\\cell\\row\r\n"
        + "\\pard\\li720 Indented paragraph\\par\r\n"
        + "}";

    [Fact]
    public void Rendering_MixedFormatting()
    {
        Form form = new() { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, ClientSize = new Size(420, 420) };
        RichTextBox box = new() { Location = new Point(10, 10), Size = new Size(400, 400) };
        form.Controls.Add(box);
        using (form)
        {
            form.Show();
            box.Rtf = SampleRtf;
            box.Select(box.Text.IndexOf("italic", StringComparison.Ordinal), 6);
            box.Focus();
            DoEvents();
            Bitmap shot = Snapshot(form, "RichTextBox_Formatting");

            // Bold title, centered: dark pixels in the middle of the first line, none at the left edge.
            Assert.True(CountDark(shot, new Rectangle(150, 14, 120, 24)) > 20);
            Assert.Equal(0, CountDark(shot, new Rectangle(14, 14, 60, 24)));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Rendering_ToolbarInLightAndDarkThemes(bool dark)
    {
        Application.SetColorMode(dark ? SystemColorMode.Dark : SystemColorMode.Classic);
        try
        {
            Form form = new() { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, ClientSize = new Size(640, 320) };
            RichTextBox box = new() { Dock = DockStyle.Fill, ShowToolbar = true, BorderStyle = BorderStyle.None };
            form.Controls.Add(box);
            using (form)
            {
                form.Show();
                box.Html = "<h2>Toolbar</h2><p>Some <b>bold</b> and <span style=\"color:#1a73e8\">blue</span> text, a link https://example.com "
                    + "and a list:</p><ol><li>one</li><li>two</li></ol>";
                box.Select(box.Text.IndexOf("bold", StringComparison.Ordinal), 4);
                box.Focus();
                DoEvents();
                Bitmap shot = Snapshot(form, dark ? "RichTextBox_Toolbar_Dark" : "RichTextBox_Toolbar_Light");
                Color toolbar = shot.GetPixel(3, 3);
                Color expected = NTRichTextToolbarRenderer.Background;
                Assert.True(Math.Abs(toolbar.R - expected.R) < 8 && Math.Abs(toolbar.G - expected.G) < 8, $"{toolbar} {expected}");
                Color editor = shot.GetPixel(600, 300);
                Assert.Equal(dark, editor.GetBrightness() < 0.5f);
            }
        }
        finally
        {
            Application.SetColorMode(SystemColorMode.Classic);
        }
    }

    private static int CountDark(Bitmap bitmap, Rectangle area)
    {
        int count = 0;
        for (int y = area.Top; y < area.Bottom; y++)
        {
            for (int x = area.Left; x < area.Right; x++)
            {
                Color c = bitmap.GetPixel(x, y);
                if (c.R + c.G + c.B < 300)
                {
                    count++;
                }
            }
        }

        return count;
    }
}
