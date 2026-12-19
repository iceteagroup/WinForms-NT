// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
///  A tooltip for the painted parts of a modern control (a heatmap day, a meter segment, a segmented option): the
///  control reports the text of the part under the mouse; the tip appears after the usual delay below the cursor and
///  hides when the part changes, the mouse leaves or a button is pressed.
/// </summary>
internal sealed class VisualToolTip : IDisposable
{
    private readonly Control _owner;
    private readonly Timer _timer;
    private ToolTip? _toolTip;
    private string? _text;
    private Point _location;
    private bool _shown;

    internal VisualToolTip(Control owner)
    {
        _owner = owner;
        _timer = new Timer { Interval = SystemInformation.MouseHoverTime };
        _timer.Tick += OnTick;
    }

    /// <summary>The text currently requested (null when no part with a tip is hovered).</summary>
    internal string? Text => _text;

    /// <summary>Whether the tip is visible.</summary>
    internal bool IsShown => _shown;

    /// <summary>Sets the tip of the hovered part; <paramref name="location"/> is in client coordinates.</summary>
    internal void Update(string? text, Point location)
    {
        if (string.IsNullOrEmpty(text))
        {
            Hide();
            return;
        }

        if (text == _text)
        {
            return;
        }

        Hide();
        _text = text;
        _location = location;
        _timer.Start();
    }

    /// <summary>Shows the current tip immediately (used for keyboard navigation and tests).</summary>
    internal void ShowNow(string? text, Point location)
    {
        Hide();
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        _text = text;
        _location = location;
        OnTick(null, EventArgs.Empty);
    }

    internal void Hide()
    {
        _timer.Stop();
        _text = null;
        if (_shown)
        {
            _shown = false;
            if (_toolTip is not null && !_owner.IsDisposed)
            {
                _toolTip.Hide(_owner);
            }
        }
    }

    private void OnTick(object? sender, EventArgs e)
    {
        _timer.Stop();
        if (_text is null || _owner.IsDisposed || !_owner.IsHandleCreated || !_owner.Visible)
        {
            return;
        }

        _toolTip ??= new ToolTip();
        _toolTip.Show(_text, _owner, _location.X, _location.Y + 20);
        _shown = true;
    }

    public void Dispose()
    {
        Hide();
        _timer.Dispose();
        _toolTip?.Dispose();
        _toolTip = null;
    }
}
