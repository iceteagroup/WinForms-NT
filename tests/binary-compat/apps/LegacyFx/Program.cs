using System;
using System.Windows.Forms;

namespace LegacyFx
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.Run(new Form { Text = "LegacyFx" });
        }
    }
}
