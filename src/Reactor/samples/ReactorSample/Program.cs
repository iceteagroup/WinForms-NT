// Copyright (c) Ice Tea Group LLC.
// Licensed under the MIT license.

using System.Windows.Forms.Reactor;

namespace ReactorSample;

public static class Program
{
    [STAThread]
    public static void Main() => ReactorApp.Run<MainPage>("NT Reactor on WinForms NT", 640, 620, theme: "windows11");
}
