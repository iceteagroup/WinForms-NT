// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Windows.Forms.Animation;

namespace AllControls.Pages;

/// <summary>
///  Dialogs, components and windows: the common dialogs, MessageBox, TaskDialog, ThreadExceptionDialog and a modal form;
///  ErrorProvider, HelpProvider, ToolTip, NotifyIcon, Timer, BackgroundWorker and the Animator extender; the MDI demo,
///  a custom title bar (WindowChrome) and a tool window.
/// </summary>
public sealed class DialogsPage : DemoPage
{
    private readonly Label _result = new() { Name = "DialogResult", AutoSize = true, Font = new Font(Control.DefaultFont, FontStyle.Bold), Margin = new Padding(6) };
    private readonly Panel _swatch = new() { Name = "ColorSwatch", Size = new Size(60, 26), BorderStyle = BorderStyle.FixedSingle, BackColor = Color.SteelBlue, Margin = new Padding(6) };
    private readonly Label _fontSample = new() { Name = "FontSample", Text = "The quick brown fox", AutoSize = true, Margin = new Padding(6) };
    private readonly ErrorProvider _errors = new() { BlinkStyle = ErrorBlinkStyle.NeverBlink };
    private readonly HelpProvider _help = new();
    private readonly ToolTip _tips = new() { IsBalloon = false, ToolTipIcon = ToolTipIcon.Info, ToolTipTitle = "Tip", AutoPopDelay = 10000 };
    private readonly ToolTip _balloon = new() { IsBalloon = true };
    private readonly NotifyIcon _notify = new() { Text = "AllControls sample" };
    private readonly ContextMenuStrip _notifyMenu = new();
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 100 };
    private readonly BackgroundWorker _worker = new() { WorkerReportsProgress = true, WorkerSupportsCancellation = true };
    private readonly Animator _animator = new();
    private readonly TextBox _name = new() { Name = "ValidatedName", Width = 160 };
    private readonly TextBox _age = new() { Name = "ValidatedAge", Width = 60 };
    private readonly TextBox _email = new() { Name = "ValidatedEmail", Width = 200 };
    private readonly ProgressBar _timerBar = new() { Name = "TimerBar", Width = 200, Height = 18, Maximum = 50 };
    private readonly ProgressBar _workerBar = new() { Name = "WorkerBar", Width = 200, Height = 18 };
    private readonly Label _timerLabel = new() { AutoSize = true, Margin = new Padding(6, 8, 2, 2) };
    private readonly Label _workerLabel = new() { AutoSize = true, Margin = new Padding(6, 8, 2, 2) };
    private readonly Button _animated = new() { Text = "Animate me", Name = "AnimatedButton", Size = new Size(140, 40) };
    private readonly ComboBox _animation = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 140, Name = "AnimationName" };
    private readonly ComboBox _buttons = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 140 };
    private readonly ComboBox _icon = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 110 };
    private readonly Button _hover = new() { Text = "Hover: pulse", Size = new Size(120, 32) };
    private readonly Button _click = new() { Text = "Click: shake", Size = new Size(120, 32) };
    private int _ticks;
    private int _balloons;

    public DialogsPage(DemoContext context) : base(context)
    {
        TableLayoutPanel grid = new() { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 3 };
        AutoScroll = true;
        AutoScrollMinSize = new Size(860, 600);
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        for (int i = 0; i < 3; i++)
        {
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 33.3f));
        }

        grid.Controls.Add(CreateCommonDialogs(), 0, 0);
        grid.Controls.Add(CreateMessages(), 1, 0);
        grid.Controls.Add(CreateValidation(), 0, 1);
        grid.Controls.Add(CreateComponents(), 1, 1);
        grid.Controls.Add(CreateAnimations(), 0, 2);
        grid.Controls.Add(CreateWindows(), 1, 2);
        Controls.Add(grid);
    }

    public override string Counts => $"Last result: {_result.Text} — timer ticks: {_ticks} — worker: {_workerBar.Value} % — notify icon {(_notify.Visible ? "shown" : "hidden")}, {_balloons} balloon(s)";

    private void ShowResult(string text)
    {
        _result.Text = text;
        Context.Log(text);
        NotifyCounts();
    }

    // Common dialogs ---------------------------------------------------------------------------------------------------

    private GroupBox CreateCommonDialogs()
    {
        GroupBox box = Section("Common dialogs", DockStyle.Fill);
        FlowLayoutPanel flow = new() { Dock = DockStyle.Fill, AutoScroll = true };
        flow.Controls.AddRange(
        [
            Command("Open files...", (s, e) => OpenFiles(), "OpenFiles"),
            Command("Save as...", (s, e) => SaveFile(), "SaveFile"),
            Command("Choose a folder...", (s, e) => ChooseFolder(), "ChooseFolder"),
            Command("Color...", (s, e) => ChooseColor(), "ChooseColor"),
            Command("Font...", (s, e) => ChooseFont(), "ChooseFont"),
            _swatch, _fontSample, _result,
        ]);
        flow.SetFlowBreak(flow.Controls[4], true);
        box.Controls.Add(flow);
        return box;
    }

    public DialogResult OpenFiles()
    {
        using OpenFileDialog dialog = new() { Title = "Open data files", Multiselect = true, Filter = "Data files|*.csv;*.json;*.xml|Text files|*.txt|All files|*.*", FilterIndex = 1, InitialDirectory = Path.GetTempPath() };
        DialogResult result = dialog.ShowDialog(this);
        ShowResult(result == DialogResult.OK ? $"Opened {dialog.FileNames.Length} file(s): {string.Join(", ", dialog.FileNames.Select(Path.GetFileName))}" : "Open: " + result);
        return result;
    }

    public DialogResult SaveFile()
    {
        using SaveFileDialog dialog = new() { Title = "Save the report", FileName = "report.csv", DefaultExt = "csv", Filter = "CSV|*.csv|All files|*.*", OverwritePrompt = true, InitialDirectory = Path.GetTempPath() };
        DialogResult result = dialog.ShowDialog(this);
        ShowResult(result == DialogResult.OK ? "Save to " + dialog.FileName : "Save: " + result);
        return result;
    }

    public DialogResult ChooseFolder()
    {
        using FolderBrowserDialog dialog = new() { Description = "Choose the export folder", UseDescriptionForTitle = true, ShowNewFolderButton = true, InitialDirectory = Path.GetTempPath() };
        DialogResult result = dialog.ShowDialog(this);
        ShowResult(result == DialogResult.OK ? "Folder " + dialog.SelectedPath : "Folder: " + result);
        return result;
    }

    public DialogResult ChooseColor()
    {
        using ColorDialog dialog = new() { Color = _swatch.BackColor, FullOpen = true, AnyColor = true, CustomColors = [0x00D77800, 0x0000A5FF, 0x0050AF4C] };
        DialogResult result = dialog.ShowDialog(this);
        if (result == DialogResult.OK)
        {
            _swatch.BackColor = dialog.Color;
        }

        ShowResult("Color: " + (result == DialogResult.OK ? ColorTranslator.ToHtml(dialog.Color) : result.ToString()));
        return result;
    }

    public DialogResult ChooseFont()
    {
        using FontDialog dialog = new() { Font = _fontSample.Font, ShowColor = true, Color = _fontSample.ForeColor, ShowEffects = true, MinSize = 6, MaxSize = 48 };
        DialogResult result = dialog.ShowDialog(this);
        if (result == DialogResult.OK)
        {
            _fontSample.Font = dialog.Font;
            _fontSample.ForeColor = dialog.Color;
        }

        ShowResult("Font: " + (result == DialogResult.OK ? dialog.Font.Name + " " + dialog.Font.SizeInPoints + " pt" : result.ToString()));
        return result;
    }

    // Messages ---------------------------------------------------------------------------------------------------------

    private GroupBox CreateMessages()
    {
        GroupBox box = Section("MessageBox, TaskDialog, exception dialog, modal form", DockStyle.Fill);
        FlowLayoutPanel flow = new() { Dock = DockStyle.Fill, AutoScroll = true };
        _buttons.Items.AddRange([.. Enum.GetNames<MessageBoxButtons>()]);
        _buttons.SelectedItem = nameof(MessageBoxButtons.YesNoCancel);
        _icon.Items.AddRange(["None", "Information", "Question", "Warning", "Error"]);
        _icon.SelectedItem = "Question";
        flow.Controls.AddRange(
        [
            Caption("Buttons:"), _buttons, Caption("Icon:"), _icon,
            Command("MessageBox...", (s, e) => ShowMessage(), "ShowMessage"),
            Command("TaskDialog...", (s, e) => ShowTaskDialog(), "ShowTaskDialog"),
            Command("Exception dialog...", (s, e) => ShowException(), "ShowException"),
            Command("Modal form with validation...", (s, e) => ShowContactDialog(), "ShowContact"),
        ]);
        flow.SetFlowBreak(_icon, true);
        box.Controls.Add(flow);
        return box;
    }

    public DialogResult ShowMessage()
    {
        MessageBoxIcon icon = (string)_icon.SelectedItem! switch
        {
            "Information" => MessageBoxIcon.Information,
            "Question" => MessageBoxIcon.Question,
            "Warning" => MessageBoxIcon.Warning,
            "Error" => MessageBoxIcon.Error,
            _ => MessageBoxIcon.None,
        };
        DialogResult result = MessageBox.Show(this, "Save the changes to the 10,000 orders before closing?\n\nThe changes are kept in memory only.", "AllControls",
            Enum.Parse<MessageBoxButtons>((string)_buttons.SelectedItem!), icon, MessageBoxDefaultButton.Button1);
        ShowResult("MessageBox: " + result);
        return result;
    }

    public string ShowTaskDialog()
    {
        TaskDialogButton retry = new("Retry now") { };
        TaskDialogPage page = new()
        {
            Caption = "AllControls",
            Heading = "The export did not finish",
            Text = "3 of 12 files could not be written. You can retry now or keep the partial export.",
            Icon = TaskDialogIcon.Warning,
            Buttons = { retry, TaskDialogButton.Ignore, TaskDialogButton.Cancel },
            Verification = new TaskDialogVerificationCheckBox("Do not ask again"),
            RadioButtons = { new TaskDialogRadioButton("Overwrite existing files") { Checked = true }, new TaskDialogRadioButton("Keep both") },
            Expander = new TaskDialogExpander("Files: report-04.csv, report-07.csv, report-11.csv (access denied)") { CollapsedButtonText = "Details", ExpandedButtonText = "Hide details" },
            Footnote = new TaskDialogFootnote("Exports are written to the temporary folder.") { Icon = TaskDialogIcon.Information },
            ProgressBar = new TaskDialogProgressBar(TaskDialogProgressBarState.Normal) { Value = 75 },
        };
        TaskDialogButton result = TaskDialog.ShowDialog(this, page);
        ShowResult($"TaskDialog: {result.Text}, verification {page.Verification.Checked}");
        return result.Text ?? string.Empty;
    }

    public void ShowException()
    {
        try
        {
            throw new InvalidOperationException("A sample exception: the order 10248 could not be saved.", new IOException("The disk is full."));
        }
        catch (InvalidOperationException exception)
        {
            using ThreadExceptionDialog dialog = new(exception);
            DialogResult result = dialog.ShowDialog(this);
            ShowResult("Exception dialog: " + result);
        }
    }

    public DialogResult ShowContactDialog()
    {
        using DemoForms.ContactDialog dialog = new() { ContactName = "Ada Lovelace", Email = "ada@example.com" };
        DialogResult result = dialog.ShowDialog(this);
        ShowResult(result == DialogResult.OK ? $"Contact: {dialog.ContactName} <{dialog.Email}>" : "Contact: " + result);
        return result;
    }

    // Validation, help, tool tips --------------------------------------------------------------------------------------

    private GroupBox CreateValidation()
    {
        GroupBox box = Section("ErrorProvider, HelpProvider, ToolTip", DockStyle.Fill);
        TableLayoutPanel table = new() { Dock = DockStyle.Fill, ColumnCount = 2, AutoScroll = true };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        void Row(string text, Control control)
        {
            int row = table.RowCount++;
            table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            table.Controls.Add(new Label { Text = text, AutoSize = true, Anchor = AnchorStyles.Left }, 0, row);
            table.Controls.Add(control, 1, row);
        }

        Row("Name (required):", _name);
        Row("Age (0-130):", _age);
        Row("E-mail:", _email);
        _errors.SetIconAlignment(_age, ErrorIconAlignment.MiddleLeft);
        _name.Validating += (s, e) => _errors.SetError(_name, _name.Text.Trim().Length == 0 ? "The name is required." : string.Empty);
        _age.Validating += (s, e) => _errors.SetError(_age, int.TryParse(_age.Text, out int age) && age is >= 0 and <= 130 ? string.Empty : "Enter an age from 0 to 130.");
        _email.Validating += (s, e) => _errors.SetError(_email, _email.Text.Contains('@') ? string.Empty : "Not an e-mail address.");
        _help.SetHelpString(_name, "The full name of the contact, as printed on invoices.");
        _help.SetHelpString(_age, "The age in years.");
        _help.SetShowHelp(_name, true);
        _help.SetShowHelp(_age, true);
        _tips.SetToolTip(_email, "We never share e-mail addresses.");
        _tips.SetToolTip(_name, "Press F1 for help on this field.");
        FlowLayoutPanel buttons = new() { AutoSize = true };
        buttons.Controls.AddRange(
        [
            Command("Validate", (s, e) => ValidateFields(), "ValidateFields"),
            Command("Fill valid values", (s, e) => { _name.Text = "Grace Hopper"; _age.Text = "85"; _email.Text = "grace@example.com"; ValidateFields(); }, "FillValid"),
            Command("Show help", (s, e) => Help.ShowPopup(_name, _help.GetHelpString(_name) ?? string.Empty, _name.PointToScreen(new Point(0, _name.Height)))),
            Command("Balloon tip", (s, e) => { _balloons++; _balloon.Show("Balloon tool tips point at a control.", _email, 10, -40, 2500); NotifyCounts(); }),
        ]);
        int last = table.RowCount++;
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        table.Controls.Add(buttons, 0, last);
        table.SetColumnSpan(buttons, 2);
        box.Controls.Add(table);
        return box;
    }

    /// <summary>Validates the three fields; returns the number of errors.</summary>
    public int ValidateFields()
    {
        _name.Text = _name.Text.Trim();
        foreach (TextBox box in new[] { _name, _age, _email })
        {
            box.Focus();
        }

        ValidateChildren(ValidationConstraints.Enabled);
        int errors = new[] { _name, _age, _email }.Count(b => _errors.GetError(b).Length > 0);
        ShowResult(errors == 0 ? "All fields are valid" : $"{errors} field(s) with errors");
        return errors;
    }

    // Components -------------------------------------------------------------------------------------------------------

    private GroupBox CreateComponents()
    {
        GroupBox box = Section("NotifyIcon, Timer, BackgroundWorker", DockStyle.Fill);
        FlowLayoutPanel flow = new() { Dock = DockStyle.Fill, AutoScroll = true };
        _notify.Icon = SystemIcons.Information;
        _notifyMenu.Items.Add("Show the window", null, (s, e) => FindForm()?.Activate());
        _notifyMenu.Items.Add("Hide the icon", null, (s, e) => _notify.Visible = false);
        _notify.ContextMenuStrip = _notifyMenu;
        _notify.BalloonTipClicked += (s, e) => Context.Log("Balloon clicked");
        _notify.MouseClick += (s, e) => Context.Log("Tray icon clicked");
        CheckBox tray = new() { Text = "Tray icon", AutoSize = true, Name = "TrayToggle", Margin = new Padding(6, 6, 2, 2) };
        tray.CheckedChanged += (s, e) => { _notify.Visible = tray.Checked; NotifyCounts(); };
        _timer.Tick += (s, e) => TimerTick();
        int delay = Context.Live ? 20 : 1;
        _worker.DoWork += (s, e) =>
        {
            BackgroundWorker worker = (BackgroundWorker)s!;
            for (int i = 1; i <= 100; i++)
            {
                if (worker.CancellationPending)
                {
                    e.Cancel = true;
                    return;
                }

                Thread.Sleep(delay);
                worker.ReportProgress(i);
            }

            e.Result = "42 orders exported";
        };
        _worker.ProgressChanged += (s, e) => { _workerBar.Value = e.ProgressPercentage; _workerLabel.Text = $"{e.ProgressPercentage} %"; };
        _worker.RunWorkerCompleted += (s, e) => ShowResult(e.Cancelled ? "Worker cancelled" : "Worker: " + e.Result);
        flow.Controls.AddRange(
        [
            tray,
            Command("Balloon", (s, e) => ShowBalloon(), "TrayBalloon"),
            new Label { Text = string.Empty, Width = 1 },
            Command("Start timer", (s, e) => StartTimer(), "StartTimer"),
            Command("Stop", (s, e) => _timer.Stop()),
            _timerBar, _timerLabel,
            Command("Run worker", (s, e) => { if (!_worker.IsBusy) _worker.RunWorkerAsync(); }, "RunWorker"),
            Command("Cancel", (s, e) => _worker.CancelAsync()),
            _workerBar, _workerLabel,
        ]);
        flow.SetFlowBreak(flow.Controls[2], true);
        flow.SetFlowBreak(_timerLabel, true);
        box.Controls.Add(flow);
        return box;
    }

    public void ShowBalloon()
    {
        _notify.Visible = true;
        _notify.ShowBalloonTip(3000, "Export finished", "12 files were written to the temporary folder.", ToolTipIcon.Info);
        _balloons++;
        NotifyCounts();
    }

    public void StartTimer()
    {
        _ticks = 0;
        _timerBar.Value = 0;
        _timer.Start();
    }

    private void TimerTick()
    {
        _ticks++;
        _timerBar.Value = Math.Min(_timerBar.Maximum, _ticks);
        _timerLabel.Text = $"{_ticks * _timer.Interval / 1000.0:0.0} s";
        if (_ticks >= _timerBar.Maximum)
        {
            _timer.Stop();
            ShowResult("Timer finished");
        }
    }

    // Animations -------------------------------------------------------------------------------------------------------

    private GroupBox CreateAnimations()
    {
        GroupBox box = Section("Animator and animations", DockStyle.Fill);
        FlowLayoutPanel flow = new() { Dock = DockStyle.Fill, AutoScroll = true };
        foreach (Animation animation in Animations.All)
        {
            _animation.Items.Add(animation.Name);
        }

        _animation.SelectedItem = "bounce";
        _animator.SetHoverAnimation(_hover, "pulse 600ms ease-in-out");
        _animator.SetClickAnimation(_click, "shake 400ms");
        Panel card = new() { Size = new Size(160, 60), BackColor = Color.FromArgb(79, 70, 229), Name = "AnimatedCard" };
        card.Controls.Add(new Label { Text = "Show / hide animations", ForeColor = Color.White, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter });
        _animator.SetShowAnimation(card, "fade-in 300ms ease-out");
        _animator.SetHideAnimation(card, "fade-out 200ms");
        flow.Controls.AddRange(
        [
            _animation, Command("Play", (s, e) => PlayAnimation(), "PlayAnimation"), _animated,
            _hover, _click,
            Command("Toggle card", (s, e) => card.Visible = !card.Visible), card,
            Command("Width 60 ↔ 220", (s, e) => _animated.AnimateTo("Width", _animated.Width < 150 ? 220 : 60, TimeSpan.FromMilliseconds(300))),
        ]);
        flow.SetFlowBreak(_animated, true);
        box.Controls.Add(flow);
        return box;
    }

    public AnimationHandle PlayAnimation()
    {
        Animation animation = Animations.All.First(a => a.Name == (string)_animation.SelectedItem!);
        Context.Log("Animation: " + animation.Name);
        return _animated.Animate(animation);
    }

    // Windows ----------------------------------------------------------------------------------------------------------

    private GroupBox CreateWindows()
    {
        GroupBox box = Section("Windows: MDI, custom title bar, tool window", DockStyle.Fill);
        FlowLayoutPanel flow = new() { Dock = DockStyle.Fill, AutoScroll = true };
        TrackBar opacity = new() { Minimum = 30, Maximum = 100, Value = 100, Width = 140, TickFrequency = 10 };
        Form? tool = null;
        opacity.ValueChanged += (s, e) =>
        {
            if (tool is { IsDisposed: false })
            {
                tool.Opacity = opacity.Value / 100.0;
            }
        };
        flow.Controls.AddRange(
        [
            Command("MDI demo (windows)...", (s, e) => DemoForms.ShowMdi(FindForm(), tabs: false), "MdiWindows"),
            Command("MDI demo (tabs)...", (s, e) => DemoForms.ShowMdi(FindForm(), tabs: true), "MdiTabs"),
            Command("Custom title bar...", (s, e) => DemoForms.ShowWindowChrome(FindForm()), "WindowChrome"),
            Command("Tool window...", (s, e) => tool = ShowToolWindow(opacity.Value), "ToolWindow"),
            Caption("Tool window opacity:"), opacity,
        ]);
        box.Controls.Add(flow);
        return box;
    }

    public Form ShowToolWindow(int opacity)
    {
        Form tool = new()
        {
            Text = "Tool window",
            FormBorderStyle = FormBorderStyle.SizableToolWindow,
            ShowInTaskbar = false,
            TopMost = true,
            Opacity = opacity / 100.0,
            ClientSize = new Size(260, 180),
            StartPosition = FormStartPosition.CenterParent,
            MinimumSize = new Size(180, 120),
            MaximumSize = new Size(600, 400),
        };
        ListBox list = new() { Dock = DockStyle.Fill, IntegralHeight = false };
        list.Items.AddRange([.. Enumerable.Range(1, 30).Select(i => $"Layer {i}")]);
        tool.Controls.Add(list);
        tool.Show(FindForm());
        return tool;
    }

    // Smoke ------------------------------------------------------------------------------------------------------------

    /// <summary>Runs <paramref name="show"/> (a modal dialog) and closes the dialog it opens with <paramref name="result"/>.</summary>
    private static T ShowAndClose<T>(Func<T> show, DialogResult result = DialogResult.Cancel, Action<Form>? inspect = null)
    {
        int before = Application.OpenForms.Count;
        bool closed = false;
        System.Windows.Forms.Timer timer = new() { Interval = 30 };
        timer.Tick += (s, e) =>
        {
            Form? dialog = Application.OpenForms.Cast<Form>().LastOrDefault(f => f.Modal);
            if (dialog is not null)
            {
                inspect?.Invoke(dialog);
                dialog.DialogResult = result;
                dialog.Close();
                closed = true;
                timer.Stop();
            }
        };
        timer.Start();
        try
        {
            T value = show();
            Smoke.Check(closed, "a modal dialog was shown and closed");
            return value;
        }
        finally
        {
            timer.Dispose();
        }
    }

    public override void RunSmoke(Smoke smoke)
    {
        smoke.Step("common dialogs open and cancel", () =>
        {
            Smoke.Equal(DialogResult.Cancel, ShowAndClose(OpenFiles), "open");
            Smoke.Equal(DialogResult.Cancel, ShowAndClose(SaveFile), "save");
            Smoke.Equal(DialogResult.Cancel, ShowAndClose(ChooseFolder), "folder");
            Smoke.Equal(DialogResult.Cancel, ShowAndClose(ChooseColor), "color");
            Smoke.Equal(DialogResult.Cancel, ShowAndClose(ChooseFont), "font");
        });
        smoke.Step("message box, task dialog, exception dialog, modal form", () =>
        {
            _buttons.SelectedItem = nameof(MessageBoxButtons.YesNo);
            Smoke.Equal(DialogResult.No, ShowAndClose(ShowMessage, DialogResult.No), "message box");
            ShowAndClose(ShowTaskDialog);
            ShowAndClose(() => { ShowException(); return 0; });
            Smoke.Equal(DialogResult.Cancel, ShowAndClose(ShowContactDialog), "contact dialog");
            Smoke.Check(_result.Text.StartsWith("Contact", StringComparison.Ordinal), "result shown");
        });
        smoke.Step("validation with the error provider", () =>
        {
            _name.Text = string.Empty;
            _age.Text = "200";
            _email.Text = "nobody";
            Smoke.Equal(3, ValidateFields(), "three errors");
            _name.Text = "Grace Hopper";
            _age.Text = "85";
            _email.Text = "grace@example.com";
            Smoke.Equal(0, ValidateFields(), "no error");
            Smoke.Check(_help.GetHelpString(_name)!.Length > 0, "help string");
            Smoke.Check(_tips.GetToolTip(_email)?.Length > 0, "tool tip");
        });
        smoke.Step("timer, worker, notify icon", () =>
        {
            StartTimer();
            for (int i = 0; i < 60; i++)
            {
                TimerTick();
            }

            Smoke.Check(!_timer.Enabled && _ticks >= 50, "the timer finished");
            _worker.RunWorkerAsync();
            DateTime until = DateTime.UtcNow.AddSeconds(20);
            while (_worker.IsBusy && DateTime.UtcNow < until)
            {
                Application.DoEvents();
                Thread.Sleep(10);
            }

            Application.DoEvents();
            Smoke.Equal(100, _workerBar.Value, "worker progress");
            ShowBalloon();
            Smoke.Check(_notify.Visible, "tray icon visible");
            _notify.Visible = false;
        });
        smoke.Step("animations", () =>
        {
            foreach (string name in new[] { "bounce", "fade-in", "shake" })
            {
                _animation.SelectedItem = name;
                PlayAnimation();
                Application.DoEvents();
            }

            _animated.StopAnimations();
            Smoke.Check(_animator.GetHoverAnimation(_hover).Length > 0 && _animator.GetClickAnimation(_click).Length > 0, "the extender animations are set");
            _click.PerformClick();
            Application.DoEvents();
        });
        smoke.Step("MDI, custom title bar and tool window", () =>
        {
            Form mdi = DemoForms.ShowMdi(FindForm(), tabs: true);
            Application.DoEvents();
            Smoke.Check(mdi.MdiChildren.Length == 3, $"three MDI children ({mdi.MdiChildren.Length})");
            Smoke.Check(mdi.Controls.OfType<MdiClient>().Count() == 1, "the MdiClient");
            mdi.LayoutMdi(MdiLayout.TileVertical);
            mdi.MdiDisplayMode = MdiDisplayMode.Windows;
            Application.DoEvents();
            mdi.Close();
            Form chrome = DemoForms.ShowWindowChrome(FindForm());
            Application.DoEvents();
            Smoke.Check(chrome.WindowChrome is not null, "window chrome");
            chrome.Close();
            Form tool = ShowToolWindow(80);
            Application.DoEvents();
            Smoke.Equal(0.8, Math.Round(tool.Opacity, 2), "opacity");
            tool.Close();
        });
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _notify.Visible = false;
            _notify.Dispose();
            _notifyMenu.Dispose();
            _timer.Dispose();
            _worker.Dispose();
            _errors.Dispose();
            _help.Dispose();
            _tips.Dispose();
            _balloon.Dispose();
            _animator.Dispose();
        }

        base.Dispose(disposing);
    }
}
