// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Diagnostics;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.Win32;

namespace System.Windows.Forms.Win32.Tests;

public class ZWindowsProbe
{
    [DllImport("user32.dll")]
    private static extern nint GetWindow(nint hwnd, uint command);

    [DllImport("user32.dll")]
    private static extern int IsWindowVisible(nint hwnd);

    private static bool IsAbove(nint first, nint second)
    {
        for (nint next = GetWindow(first, 2); next != 0; next = GetWindow(next, 2))
        {
            if (next == second)
            {
                return true;
            }
        }

        return false;
    }

    private static void Pump(int milliseconds = 300)
    {
        long end = Environment.TickCount64 + milliseconds;
        while (Environment.TickCount64 < end)
        {
            NTDispatcher.RunOnce(TimeSpan.FromMilliseconds(10));
        }
    }

    private static void RunOnSta(Action action)
    {
        ExceptionDispatchInfo? failure = null;
        Thread thread = new(() =>
        {
            try
            {
                using Win32Platform platform = TestPlatforms.Create();
                NTPlatform.Reset(platform);
                NTDispatcher.Reset();
                NTDispatcher.EnsureUIThread();
                try
                {
                    action();
                }
                finally
                {
                    NTPlatform.Reset(null);
                    NTDispatcher.Reset();
                }
            }
            catch (Exception ex)
            {
                failure = ExceptionDispatchInfo.Capture(ex);
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(120)), "The test thread did not finish.");
        failure?.Throw();
    }

    [WindowsFact]
    public void Dialog_OfATopMostOwner_IsAboveIt() => RunOnSta(() =>
    {
        using Form owner = new() { TopMost = true, StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(100, 100, 400, 300) };
        owner.Show();
        Pump();
        using Form dialog = new() { StartPosition = FormStartPosition.CenterParent, Size = new Size(200, 150) };
        bool? above = null;
        using Timer timer = new() { Interval = 500 };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            above = IsAbove(dialog.GetNativeWindowHandle(), owner.GetNativeWindowHandle());
            dialog.Close();
        };
        timer.Start();
        dialog.ShowDialog(owner);
        Assert.True(above);
    });

    [WindowsFact]
    public void ClosingAChainOfOwnedForms_KeepsTheFirstInFront() => RunOnSta(() =>
    {
        using Form other = new() { StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(80, 80, 500, 400) };
        other.Show();
        Pump();
        using Form root = new() { StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(100, 100, 400, 300) };
        root.Show();
        root.Activate();
        Pump();
        Form child = new() { StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(150, 150, 300, 200) };
        child.Show(root);
        Pump();
        Form popup = new() { StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(180, 180, 200, 100) };
        popup.Show(child);
        Pump();
        popup.Close();
        Pump();
        child.Close();
        Pump();
        Assert.NotEqual(0, IsWindowVisible(root.GetNativeWindowHandle()));
        Assert.True(IsAbove(root.GetNativeWindowHandle(), other.GetNativeWindowHandle()));
    });

    private const string Script = """
        param([int]$procId, [string]$title, [string]$name, [string]$out)
        $ErrorActionPreference = 'Stop'
        Add-Type -AssemblyName UIAutomationClient
        Add-Type -AssemblyName UIAutomationTypes
        $AE = [System.Windows.Automation.AutomationElement]
        try {
            $cond = New-Object System.Windows.Automation.AndCondition(
                (New-Object System.Windows.Automation.PropertyCondition($AE::ProcessIdProperty, $procId)),
                (New-Object System.Windows.Automation.PropertyCondition($AE::NameProperty, $title)))
            $win = $null
            for ($i = 0; $i -lt 100 -and $win -eq $null; $i++) {
                $win = $AE::RootElement.FindFirst([System.Windows.Automation.TreeScope]::Children, $cond)
                if ($win -eq $null) { Start-Sleep -Milliseconds 100 }
            }
            $item = $win.FindFirst([System.Windows.Automation.TreeScope]::Descendants, (New-Object System.Windows.Automation.PropertyCondition($AE::NameProperty, $name)))
            $item.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
            'RETURNED' | Set-Content -Path $out -Encoding UTF8
        } catch {
            ('ERROR ' + $_.Exception.ToString()) | Set-Content -Path $out -Encoding UTF8
        }
        """;

    [WindowsTheory]
    [InlineData("Open button")]
    [InlineData("Open item")]
    public void Invoke_ThatOpensADialog_Returns(string name) => RunOnSta(() =>
    {
        string script = Path.Combine(Path.GetTempPath(), $"zprobe-{Environment.ProcessId}.ps1");
        string output = Path.Combine(Path.GetTempPath(), $"zprobe-{Environment.ProcessId}-{name.Length}.txt");
        File.WriteAllText(script, Script);
        File.Delete(output);
        string? result = null;
        bool shown = false;
        using Form form = new() { Text = "WinForms-NT invoke probe", StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(150, 150, 420, 320) };
        void Open(object? sender, EventArgs e)
        {
            shown = true;
            using Form dialog = new() { Text = "Dialog", Size = new Size(200, 150) };
            long end = Environment.TickCount64 + 20_000;
            using Timer timer = new() { Interval = 100 };
            timer.Tick += (_, _) =>
            {
                if (File.Exists(output) || Environment.TickCount64 > end)
                {
                    timer.Stop();
                    result = File.Exists(output) ? "returned while the dialog was open" : "blocked";
                    dialog.Close();
                }
            };
            timer.Start();
            dialog.ShowDialog(form);
        }

        Button button = new() { Text = "Open button", Bounds = new Rectangle(10, 60, 120, 23) };
        button.Click += Open;
        MenuStrip menu = new();
        menu.Items.Add("Open item").Click += Open;
        form.Controls.Add(button);
        form.Controls.Add(menu);
        form.Show();
        Pump();
        using Process client = Process.Start(new ProcessStartInfo("powershell.exe",
            ["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", script, Environment.ProcessId.ToString(), form.Text, name, output])
        {
            UseShellExecute = false,
            CreateNoWindow = true,
        })!;
        long last = Environment.TickCount64 + 80_000;
        while ((!client.HasExited || result is null) && Environment.TickCount64 < last)
        {
            NTDispatcher.RunOnce(TimeSpan.FromMilliseconds(10));
        }

        Assert.True(shown, File.Exists(output) ? File.ReadAllText(output) : "no output");
        Assert.Equal("returned while the dialog was open", result);
    });
}
