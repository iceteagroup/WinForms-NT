// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Diagnostics;
using System.Runtime.ExceptionServices;
using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.Win32;

namespace System.Windows.Forms.Win32.Tests;

/// <summary>
///  The UI Automation provider on a real Windows desktop: a form shown on the Win32 backend is read and driven by an
///  out-of-process UI Automation client (Windows PowerShell with System.Windows.Automation, the managed UIA client of
///  the .NET Framework), as Narrator or a UI test tool would.
/// </summary>
public class AccessibilityIntegrationTests
{
    private const string Script = """
        param([int]$procId, [string]$title, [string]$out)
        $ErrorActionPreference = 'Stop'
        Add-Type -AssemblyName UIAutomationClient
        Add-Type -AssemblyName UIAutomationTypes
        $AE = [System.Windows.Automation.AutomationElement]
        $lines = New-Object System.Collections.Generic.List[string]
        try {
            $cond = New-Object System.Windows.Automation.AndCondition(
                (New-Object System.Windows.Automation.PropertyCondition($AE::ProcessIdProperty, $procId)),
                (New-Object System.Windows.Automation.PropertyCondition($AE::NameProperty, $title)))
            $win = $null
            for ($i = 0; $i -lt 100 -and $win -eq $null; $i++) {
                $win = $AE::RootElement.FindFirst([System.Windows.Automation.TreeScope]::Children, $cond)
                if ($win -eq $null) { Start-Sleep -Milliseconds 100 }
            }
            if ($win -eq $null) { throw "window not found" }
            $lines.Add("WINDOW|" + $win.Current.ControlType.ProgrammaticName + "|" + $win.Current.Name)
            $all = $win.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
            foreach ($e in $all) {
                $c = $e.Current
                $lines.Add("NODE|" + $c.ControlType.ProgrammaticName + "|" + $c.Name + "|" + $c.AutomationId + "|" + $c.IsEnabled + "|" + $c.BoundingRectangle.Width)
            }
            function Find([string]$id) {
                $win.FindFirst([System.Windows.Automation.TreeScope]::Descendants,
                    (New-Object System.Windows.Automation.PropertyCondition($AE::AutomationIdProperty, $id)))
            }
            # The events a screen reader listens to (handlers in C#: UI Automation calls them on its own threads).
            Add-Type -ReferencedAssemblies UIAutomationClient, UIAutomationTypes, WindowsBase -TypeDefinition @"
        using System.Collections.Concurrent;
        using System.Windows.Automation;
        public static class UiaEvents
        {
            public static readonly ConcurrentQueue<string> Log = new ConcurrentQueue<string>();
            public static void Start(AutomationElement window)
            {
                Automation.AddAutomationFocusChangedEventHandler((s, e) =>
                {
                    try { Log.Enqueue("FOCUS " + ((AutomationElement)s).Current.AutomationId); } catch { }
                });
                Automation.AddAutomationPropertyChangedEventHandler(window, TreeScope.Descendants, (s, e) =>
                {
                    Log.Enqueue("PROP " + e.Property.ProgrammaticName + " " + e.NewValue);
                }, ValuePattern.ValueProperty, TogglePattern.ToggleStateProperty);
            }
        }
        "@
            [UiaEvents]::Start($win)
            (Find 'okButton').GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
            $check = Find 'rememberBox'
            $check.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle()
            $edit = Find 'nameBox'
            $edit.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue('typed by UIA')
            $list = Find 'colorList'
            $items = $list.FindAll([System.Windows.Automation.TreeScope]::Children, [System.Windows.Automation.Condition]::TrueCondition)
            $items[2].GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
            Start-Sleep -Milliseconds 700
            $lines.Add("VALUE|" + $edit.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value)
            $lines.Add("TOGGLE|" + $check.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState)
            $lines.Add("SELECTED|" + $items[2].GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Current.IsSelected)
            $edit.SetFocus()
            Start-Sleep -Milliseconds 500
            $lines.Add("FOCUS|" + [System.Windows.Automation.AutomationElement]::FocusedElement.Current.AutomationId)
            $pt = $list.GetClickablePoint()
            $hit = $AE::FromPoint($pt)
            $lines.Add("POINT|" + $hit.Current.ControlType.ProgrammaticName + "|" + $hit.Current.Name)
            foreach ($event in [UiaEvents]::Log) { $lines.Add("EVENT|" + $event) }
            $lines.Add("DONE")
        } catch {
            $lines.Add("ERROR|" + $_.Exception.ToString())
        }
        $lines | Set-Content -Path $out -Encoding UTF8
        """;

    [WindowsFact]
    public void UiaClient_ReadsAndDrivesTheForm()
    {
        ExceptionDispatchInfo? failure = null;
        Thread thread = new(() =>
        {
            try
            {
                using Win32Platform platform = TestPlatforms.Create();
                Run(platform);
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

    private static void Run(Win32Platform platform)
    {
        NTPlatform.Reset(platform);
        NTDispatcher.Reset();
        NTDispatcher.EnsureUIThread();
        string directory = Path.Combine(Path.GetTempPath(), $"winforms-nt-uia-{Environment.ProcessId}");
        Directory.CreateDirectory(directory);
        string script = Path.Combine(directory, "uia.ps1");
        string output = Path.Combine(directory, "uia.txt");
        File.WriteAllText(script, Script);
        File.Delete(output);
        const string Title = "WinForms-NT UIA test";
        try
        {
            int clicks = 0;
            using Form form = new() { Text = Title, StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(150, 150, 420, 320) };
            Label label = new() { Text = "&Name:", Bounds = new Rectangle(10, 14, 60, 20), TabIndex = 0 };
            TextBox textBox = new() { Name = "nameBox", Bounds = new Rectangle(80, 10, 150, 23), TabIndex = 1 };
            Button button = new() { Name = "okButton", Text = "OK", Bounds = new Rectangle(10, 50, 75, 23), TabIndex = 2 };
            button.Click += (_, _) => clicks++;
            CheckBox checkBox = new() { Name = "rememberBox", Text = "Remember me", Bounds = new Rectangle(10, 85, 150, 20), TabIndex = 3 };
            ListBox listBox = new() { Name = "colorList", Bounds = new Rectangle(240, 10, 150, 100), TabIndex = 4 };
            listBox.Items.AddRange(["Red", "Green", "Blue"]);
            form.Controls.AddRange([label, textBox, button, checkBox, listBox]);
            form.Show();
            for (int i = 0; i < 20; i++)
            {
                NTDispatcher.RunOnce(TimeSpan.FromMilliseconds(10));
            }

            using Process client = Process.Start(new ProcessStartInfo("powershell.exe",
                ["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", script, Environment.ProcessId.ToString(), Title, output])
            {
                UseShellExecute = false,
                CreateNoWindow = true,
            })!;

            // The UI thread keeps pumping: UI Automation sends WM_GETOBJECT to it and the actions run on it.
            long end = Environment.TickCount64 + 90_000;
            while (!client.HasExited && Environment.TickCount64 < end)
            {
                NTDispatcher.RunOnce(TimeSpan.FromMilliseconds(10));
            }

            Assert.True(client.HasExited, "The UI Automation client did not finish.");
            for (int i = 0; i < 10; i++)
            {
                NTDispatcher.RunOnce(TimeSpan.FromMilliseconds(10));
            }

            string[] lines = File.ReadAllLines(output);
            string text = string.Join(Environment.NewLine, lines);
            Console.WriteLine(text);
            Assert.DoesNotContain("ERROR|", text);
            Assert.Contains("WINDOW|ControlType.Window|" + Title, lines);
            Assert.Contains(lines, l => l.StartsWith("NODE|ControlType.Button|OK|okButton|True|", StringComparison.Ordinal));
            Assert.Contains(lines, l => l.StartsWith("NODE|ControlType.Edit|Name:|nameBox|True|", StringComparison.Ordinal));
            Assert.Contains(lines, l => l.StartsWith("NODE|ControlType.CheckBox|Remember me|rememberBox|", StringComparison.Ordinal));
            Assert.Contains(lines, l => l.StartsWith("NODE|ControlType.Text|Name:|", StringComparison.Ordinal));
            Assert.Contains(lines, l => l.StartsWith("NODE|ControlType.List||colorList|", StringComparison.Ordinal) || l.StartsWith("NODE|ControlType.List|", StringComparison.Ordinal));
            Assert.Contains(lines, l => l.StartsWith("NODE|ControlType.ListItem|Blue|", StringComparison.Ordinal));
            Assert.Contains("VALUE|typed by UIA", lines);
            Assert.Contains("TOGGLE|On", lines);
            Assert.Contains("SELECTED|True", lines);
            Assert.Contains("FOCUS|nameBox", lines);
            Assert.Contains(lines, l => l.StartsWith("POINT|ControlType.List", StringComparison.Ordinal));
            Assert.Contains("DONE", lines);
            Assert.Contains("EVENT|FOCUS nameBox", lines);
            Assert.Contains("EVENT|PROP ValuePatternIdentifiers.ValueProperty typed by UIA", lines);
            Assert.Contains(lines, l => l.StartsWith("EVENT|PROP TogglePatternIdentifiers.ToggleStateProperty", StringComparison.Ordinal));

            Assert.Equal(1, clicks);
            Assert.Equal("typed by UIA", textBox.Text);
            Assert.True(checkBox.Checked);
            Assert.Equal(2, listBox.SelectedIndex);
            form.Close();
            NTDispatcher.RunOnce(TimeSpan.Zero);
        }
        finally
        {
            NTPlatform.Reset(null);
            NTDispatcher.Reset();
        }
    }
}
