// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;

namespace System.Windows.Forms;

/// <summary>
///  Implements a timer that raises an event at user-defined intervals, on the UI thread. It is driven by the
///  WinForms-NT dispatcher (Windows Forms uses WM_TIMER).
/// </summary>
[DefaultProperty(nameof(Interval))]
[DefaultEvent(nameof(Tick))]
[ToolboxItemFilter("System.Windows.Forms")]
[SRDescription(nameof(SR.DescriptionTimer))]
public class Timer : Component
{
    private int _interval = 100;
    private bool _enabled;
    internal EventHandler? _onTimer;
    private NTTimer? _timer;
    private readonly object _lock = new();

    public Timer() : base()
    {
    }

    public Timer(IContainer container) : this()
    {
        ArgumentNullException.ThrowIfNull(container);
        container.Add(this);
    }

    [SRCategory(nameof(SR.CatData))]
    [Localizable(false)]
    [Bindable(true)]
    [SRDescription(nameof(SR.ControlTagDescr))]
    [DefaultValue(null)]
    [TypeConverter(typeof(StringConverter))]
    public object? Tag { get; set; }

    [SRCategory(nameof(SR.CatBehavior))]
    [SRDescription(nameof(SR.TimerTimerDescr))]
    public event EventHandler Tick
    {
        add => _onTimer += value;
        remove => _onTimer -= value;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Enabled = false;
        }

        base.Dispose(disposing);
    }

    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(false)]
    [SRDescription(nameof(SR.TimerEnabledDescr))]
    [Design.DesignerActionList]
    public virtual bool Enabled
    {
        get => _enabled;
        set
        {
            lock (_lock)
            {
                if (_enabled == value)
                {
                    return;
                }

                _enabled = value;
                if (DesignMode)
                {
                    return;
                }

                if (value)
                {
                    NTDispatcher.EnsureUIThread();
                    _timer ??= new NTTimer(() => OnTick(EventArgs.Empty));
                    _timer.Interval = _interval;
                    _timer.Start();
                }
                else
                {
                    _timer?.Stop();
                }
            }
        }
    }

    [SRCategory(nameof(SR.CatBehavior))]
    [DefaultValue(100)]
    [SRDescription(nameof(SR.TimerIntervalDescr))]
    [Design.DesignerActionList]
    public int Interval
    {
        get => _interval;
        set
        {
            lock (_lock)
            {
                ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
                if (_interval != value)
                {
                    _interval = value;
                    if (Enabled && !DesignMode && _timer is not null)
                    {
                        // Changing the interval restarts the timer, as SetTimer does.
                        _timer.Interval = value;
                        _timer.Start();
                    }
                }
            }
        }
    }

    protected virtual void OnTick(EventArgs e) => _onTimer?.Invoke(this, e);

    public void Start() => Enabled = true;

    public void Stop() => Enabled = false;

    public override string ToString() => $"{base.ToString()}, Interval: {Interval}";
}
