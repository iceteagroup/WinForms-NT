// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing.Text;

namespace AnimatedDialog;

/// <summary>Runs the sample: a window whose button opens the dialog.</summary>
public static class Program
{
    [STAThread]
    public static void Main()
    {
        foreach (string name in typeof(Program).Assembly.GetManifestResourceNames().Where(n => n.StartsWith("AnimatedDialog.Fonts.", StringComparison.Ordinal)))
        {
            using Stream stream = typeof(Program).Assembly.GetManifestResourceStream(name)!;
            byte[] font = new byte[stream.Length];
            stream.ReadExactly(font);
            FontRegistry.AddMemoryFont(font);
        }

        Application.SetTheme("macos-dark");
        Application.Run(new MainForm());
    }
}
