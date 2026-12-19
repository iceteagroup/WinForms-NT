// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Diagnostics;
using System.Runtime.ExceptionServices;
using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.Win32;

namespace System.Windows.Forms.Win32.Tests;

/// <summary>
///  Text navigation, grid cells and combo box items through UI Automation on a real Windows desktop: an out-of-process
///  client (Windows PowerShell with System.Windows.Automation) reads a multi-line text box by word and by line, moves
///  the caret, reads and edits a DataGridView cell through the Grid, GridItem and TableItem patterns, and selects an
///  item of a combo box, as Narrator or a UI test tool would.
/// </summary>
public class AccessibilityTextIntegrationTests
{
    private const string Script = """
        param([int]$procId, [string]$title, [string]$out)
        $ErrorActionPreference = 'Stop'
        Add-Type -AssemblyName UIAutomationClient
        Add-Type -AssemblyName UIAutomationTypes
        $AE = [System.Windows.Automation.AutomationElement]
        $TU = [System.Windows.Automation.Text.TextUnit]
        $EP = [System.Windows.Automation.Text.TextPatternRangeEndpoint]
        $lines = New-Object System.Collections.Generic.List[string]
        function Esc([string]$s) { $s.Replace("`r", "\r").Replace("`n", "\n") }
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
            function Find([string]$id) {
                $win.FindFirst([System.Windows.Automation.TreeScope]::Descendants,
                    (New-Object System.Windows.Automation.PropertyCondition($AE::AutomationIdProperty, $id)))
            }

            # Text: the document, a word, the next word, the second line, its rectangles, the caret.
            $edit = Find 'notesBox'
            $tp = $edit.GetCurrentPattern([System.Windows.Automation.TextPattern]::Pattern)
            $doc = $tp.DocumentRange
            $lines.Add("DOC|" + (Esc $doc.GetText(-1)))
            $lines.Add("LABELEDBY|" + $edit.Current.LabeledBy.Current.Name)
            $r = $doc.Clone()
            $r.MoveEndpointByRange($EP::End, $r, $EP::Start)
            $r.ExpandToEnclosingUnit($TU::Word)
            $lines.Add("WORD1|" + $r.GetText(-1))
            $moved = $r.Move($TU::Word, 1)
            $lines.Add("WORD2|" + $moved + "|" + $r.GetText(-1))
            $l = $doc.Clone()
            $l.MoveEndpointByRange($EP::End, $l, $EP::Start)
            $movedLines = $l.Move($TU::Line, 1)
            $l.ExpandToEnclosingUnit($TU::Line)
            $lines.Add("LINE2|" + $movedLines + "|" + (Esc $l.GetText(-1)))
            $lines.Add("RECTS|" + $l.GetBoundingRectangles().Length + "|" + $l.GetBoundingRectangles()[0].Width)
            $caret = $l.Clone()
            $caret.MoveEndpointByRange($EP::End, $caret, $EP::Start)
            $caret.Select()
            Start-Sleep -Milliseconds 500
            $sel = $tp.GetSelection()
            $lines.Add("CARET|" + $sel[0].CompareEndpoints($EP::Start, $doc, $EP::Start) + "|" + $sel[0].GetText(-1).Length)
            $word = $doc.Clone()
            $found = $word.FindText("line", $false, $true)
            $lines.Add("FIND|" + $found.CompareEndpoints($EP::Start, $doc, $EP::Start))

            # Text attributes: a rich text box with a bold word (mixed weight over the document, FindAttribute), the
            # font of a text box; ScrollIntoView of a range of a long text box.
            $TA = [System.Windows.Automation.TextPattern]
            $rich = (Find 'richBox').GetCurrentPattern($TA::Pattern).DocumentRange
            $lines.Add("MIXED|" + [object]::ReferenceEquals($rich.GetAttributeValue($TA::FontWeightAttribute), $TA::MixedAttributeValue))
            $bold = $rich.FindAttribute($TA::FontWeightAttribute, 700, $false)
            $lines.Add("BOLD|" + $bold.GetText(-1) + "|" + $bold.GetAttributeValue($TA::FontWeightAttribute) + "|" + $bold.GetAttributeValue($TA::IsItalicAttribute))
            $red = $rich.FindAttribute($TA::ForegroundColorAttribute, 255, $true)
            $lines.Add("RED|" + $red.GetText(-1))
            $lines.Add("FONT|" + $doc.GetAttributeValue($TA::FontNameAttribute) + "|" + $doc.GetAttributeValue($TA::FontSizeAttribute) + "|" + [int]$doc.GetAttributeValue($TA::UnderlineStyleAttribute))
            $ltp = (Find 'longBox').GetCurrentPattern($TA::Pattern)
            $line30 = $ltp.DocumentRange.FindText("Line 30", $false, $false)
            $line30.ScrollIntoView($true)
            Start-Sleep -Milliseconds 500
            $lines.Add("SCROLLED|" + $ltp.GetVisibleRanges()[0].GetText(7))

            # Grid: size, a cell with its position and headers, edited through its value.
            $grid = Find 'peopleGrid'
            $gp = $grid.GetCurrentPattern([System.Windows.Automation.GridPattern]::Pattern)
            $lines.Add("GRID|" + $gp.Current.RowCount + "|" + $gp.Current.ColumnCount)
            $cell = $gp.GetItem(1, 0)
            $lines.Add("CELL|" + $cell.Current.ControlType.ProgrammaticName + "|" + $cell.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value)
            $gi = $cell.GetCurrentPattern([System.Windows.Automation.GridItemPattern]::Pattern)
            $lines.Add("GRIDITEM|" + $gi.Current.Row + "|" + $gi.Current.Column)
            $ti = $cell.GetCurrentPattern([System.Windows.Automation.TableItemPattern]::Pattern)
            $lines.Add("HEADER|" + $ti.Current.GetColumnHeaderItems()[0].Current.Name)
            $tbl = $grid.GetCurrentPattern([System.Windows.Automation.TablePattern]::Pattern)
            $lines.Add("HEADERS|" + $tbl.Current.GetColumnHeaders().Length)
            $cell.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue('Hopper')
            Start-Sleep -Milliseconds 500
            $lines.Add("EDITED|" + $gp.GetItem(1, 0).GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value)

            # A ListView in details view is a grid of sub-item cells; a large grid realizes far rows on demand
            # (GridPattern.GetItem, ItemContainerPattern.FindItemByProperty).
            $files = (Find 'filesList').GetCurrentPattern([System.Windows.Automation.GridPattern]::Pattern)
            $lines.Add("LVCELL|" + $files.GetItem(1, 1).Current.Name + "|" + (Find 'filesList').GetCurrentPattern([System.Windows.Automation.TablePattern]::Pattern).Current.GetColumnHeaders().Length)
            $bigElement = Find 'bigGrid'
            $far = $bigElement.GetCurrentPattern([System.Windows.Automation.GridPattern]::Pattern).GetItem(800, 0)
            $lines.Add("FAR|" + $far.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value)
            $ic = $bigElement.GetCurrentPattern([System.Windows.Automation.ItemContainerPattern]::Pattern)
            $row = $ic.FindItemByProperty($null, $AE::NameProperty, 'Row 951')
            $lines.Add("FOUND|" + $row.Current.Name)

            # Combo box: opened, an item selected.
            $combo = Find 'fruitCombo'
            $combo.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
            Start-Sleep -Milliseconds 500
            $item = $combo.FindFirst([System.Windows.Automation.TreeScope]::Descendants,
                (New-Object System.Windows.Automation.PropertyCondition($AE::NameProperty, 'Cherry')))
            $lines.Add("ITEM|" + $item.Current.ControlType.ProgrammaticName)
            $item.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
            Start-Sleep -Milliseconds 500
            $lines.Add("COMBO|" + $combo.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value)
            $lines.Add("DONE")
        } catch {
            $lines.Add("ERROR|" + $_.Exception.ToString())
        }
        $lines | Set-Content -Path $out -Encoding UTF8
        """;

    [WindowsFact]
    public void UiaClient_ReadsTextGridCellsAndComboItems()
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
        string directory = Path.Combine(Path.GetTempPath(), $"winforms-nt-uia-text-{Environment.ProcessId}");
        Directory.CreateDirectory(directory);
        string script = Path.Combine(directory, "uia-text.ps1");
        string output = Path.Combine(directory, "uia-text.txt");
        File.WriteAllText(script, Script);
        File.Delete(output);
        const string Title = "WinForms-NT UIA text test";
        try
        {
            using Form form = new() { Text = Title, StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(150, 150, 520, 420) };
            TextBox notes = new()
            {
                Name = "notesBox",
                Multiline = true,
                WordWrap = false,
                Bounds = new Rectangle(10, 10, 240, 90),
                Text = "Hello world\r\nSecond line\r\nThird",
                TabIndex = 1,
            };
            DataGridView grid = new() { Name = "peopleGrid", Bounds = new Rectangle(10, 110, 300, 150), AllowUserToAddRows = false, TabIndex = 2 };
            grid.Columns.Add("name", "Name");
            grid.Columns.Add("city", "City");
            grid.Rows.Add("Ada", "London");
            grid.Rows.Add("Grace", "New York");
            ComboBox combo = new() { Name = "fruitCombo", Bounds = new Rectangle(10, 270, 150, 23), DropDownStyle = ComboBoxStyle.DropDownList, TabIndex = 3 };
            combo.Items.AddRange(["Apple", "Banana", "Cherry"]);
            RichTextBox rich = new() { Name = "richBox", Bounds = new Rectangle(260, 10, 240, 40), Text = "Plain bold red", TabIndex = 4 };
            rich.Select(6, 4);
            rich.SelectionFont = new Font(rich.Font, FontStyle.Bold);
            rich.Select(11, 3);
            rich.SelectionColor = Color.Red;
            rich.Select(0, 0);
            TextBox longBox = new()
            {
                Name = "longBox",
                Multiline = true,
                ScrollBars = ScrollBars.Vertical,
                Bounds = new Rectangle(260, 55, 240, 48),
                Text = string.Join("\r\n", Enumerable.Range(1, 40).Select(i => $"Line {i}")),
                TabIndex = 5,
            };
            ListView files = new() { Name = "filesList", View = View.Details, Bounds = new Rectangle(320, 110, 190, 70), TabIndex = 6 };
            files.Columns.Add("File", 90);
            files.Columns.Add("Size", 60);
            files.Items.Add(new ListViewItem(["a.txt", "1 KB"]));
            files.Items.Add(new ListViewItem(["b.txt", "2 KB"]));
            DataGridView big = new() { Name = "bigGrid", Bounds = new Rectangle(320, 190, 190, 70), AllowUserToAddRows = false, TabIndex = 7 };
            big.Columns.Add("n", "N");
            for (int i = 0; i < 1000; i++)
            {
                big.Rows.Add($"Value {i}");
            }

            Label notesLabel = new() { Text = "&Notes:", Bounds = new Rectangle(170, 270, 60, 20), TabIndex = 0 };
            form.Controls.AddRange([notesLabel, notes, grid, combo, rich, longBox, files, big]);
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
            Assert.Contains(@"DOC|Hello world\r\nSecond line\r\nThird", lines);
            Assert.Contains("WORD1|Hello ", lines);
            Assert.Contains("WORD2|1|world", lines);
            Assert.Contains(@"LINE2|1|Second line\r\n", lines);
            Assert.Contains(lines, l => l.StartsWith("RECTS|1|", StringComparison.Ordinal) && !l.EndsWith("|0", StringComparison.Ordinal));
            Assert.Contains("CARET|13|0", lines);
            Assert.Contains("FIND|20", lines);
            Assert.Contains("LABELEDBY|Notes:", lines);
            Assert.Contains("MIXED|True", lines);
            Assert.Contains("BOLD|bold|700|False", lines);
            Assert.Contains("RED|red", lines);
            Assert.Contains($"FONT|{notes.Font.Name}|{notes.Font.SizeInPoints}|0", lines);
            Assert.Contains("SCROLLED|Line 30", lines);
            Assert.Equal(0, longBox.SelectionStart);
            Assert.Contains("GRID|2|2", lines);
            Assert.Contains("LVCELL|2 KB|2", lines);
            Assert.Contains("FAR|Value 800", lines);
            Assert.Contains("FOUND|Row 951", lines);
            Assert.Contains("CELL|ControlType.DataItem|Grace", lines);
            Assert.Contains("GRIDITEM|1|0", lines);
            Assert.Contains("HEADER|Name", lines);
            Assert.Contains("HEADERS|2", lines);
            Assert.Contains("EDITED|Hopper", lines);
            Assert.Contains("ITEM|ControlType.ListItem", lines);
            Assert.Contains("COMBO|Cherry", lines);
            Assert.Contains("DONE", lines);

            Assert.Equal(13, notes.SelectionStart);
            Assert.Equal("Hopper", grid.Rows[1].Cells[0].Value);
            Assert.Equal("Cherry", combo.Text);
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
