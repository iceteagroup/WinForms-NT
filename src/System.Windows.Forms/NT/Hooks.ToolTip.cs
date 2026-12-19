// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

// The ToolTip support of Control (upstream Control.cs, "IKeyboardToolTip implementation" and helpers).
public partial class Control : IKeyboardToolTip
{
    private readonly WeakReference<ToolStripControlHost?> _toolStripControlHostReference = new(null);

    /// <summary>The ToolStripControlHost hosting this control, if any.</summary>
    internal ToolStripControlHost? ToolStripControlHost
    {
        get
        {
            _toolStripControlHostReference.TryGetTarget(out ToolStripControlHost? value);
            return value;
        }
        set => _toolStripControlHostReference.SetTarget(value);
    }

    bool IKeyboardToolTip.CanShowToolTipsNow() =>
        IsHandleCreated && Visible && (ToolStripControlHost is not IKeyboardToolTip toolTip || toolTip.CanShowToolTipsNow());

    Rectangle IKeyboardToolTip.GetNativeScreenRectangle() => GetToolNativeScreenRectangle();

    IList<Rectangle> IKeyboardToolTip.GetNeighboringToolsRectangles() => GetNeighboringToolsRectangles();

    bool IKeyboardToolTip.IsHoveredWithMouse() => IsHoveredWithMouse();

    bool IKeyboardToolTip.HasRtlModeEnabled() =>
        TopLevelControlInternal is { } topLevelControl && topLevelControl.RightToLeft == RightToLeft.Yes && !IsMirrored;

    bool IKeyboardToolTip.AllowsToolTip() =>
        (ToolStripControlHost is not IKeyboardToolTip toolTip || toolTip.AllowsToolTip()) && AllowsKeyboardToolTip();

    IWin32Window IKeyboardToolTip.GetOwnerWindow() => this;

    void IKeyboardToolTip.OnHooked(ToolTip toolTip) => OnKeyboardToolTipHook(toolTip);

    void IKeyboardToolTip.OnUnhooked(ToolTip toolTip) => OnKeyboardToolTipUnhook(toolTip);

    string? IKeyboardToolTip.GetCaptionForTool(ToolTip toolTip) => GetCaptionForTool(toolTip);

    bool IKeyboardToolTip.ShowsOwnToolTip() =>
        (ToolStripControlHost is not IKeyboardToolTip toolTip || toolTip.ShowsOwnToolTip()) && ShowsOwnKeyboardToolTip();

    bool IKeyboardToolTip.IsBeingTabbedTo() => AreCommonNavigationalKeysDown();

    bool IKeyboardToolTip.AllowsChildrenToShowToolTips() => AllowsChildrenToShowToolTips();

    private protected virtual bool IsHoveredWithMouse() => ClientRectangle.Contains(PointToClient(MousePosition));

    private protected virtual string? GetCaptionForTool(ToolTip toolTip) =>
        ToolStripControlHost is IKeyboardToolTip host
            ? host.GetCaptionForTool(toolTip)
            : toolTip.GetCaptionForTool(this);

    private protected virtual IList<Rectangle> GetNeighboringToolsRectangles()
        => ((IKeyboardToolTip?)ToolStripControlHost)?.GetNeighboringToolsRectangles() ?? GetOwnNeighboringToolsRectangles();

    private IList<Rectangle> GetOwnNeighboringToolsRectangles()
    {
        Control? controlParent = ParentInternal;
        if (controlParent is null)
        {
            return Array.Empty<Rectangle>();
        }

        List<Rectangle> neighboringControlsRectangles = new(4);

        // Next and previous control which are accessible with Tab and Shift+Tab
        AddIfCreated(controlParent.GetNextSelectableControl(this, true, true, true, false));
        AddIfCreated(controlParent.GetNextSelectableControl(this, false, true, true, false));

        // Next and previous control which are accessible with arrow keys
        AddIfCreated(controlParent.GetNextSelectableControl(this, true, false, false, true));
        AddIfCreated(controlParent.GetNextSelectableControl(this, false, false, false, true));

        return neighboringControlsRectangles;

        void AddIfCreated(Control? control)
        {
            if (control?.IsHandleCreated ?? false)
            {
                neighboringControlsRectangles.Add(((IKeyboardToolTip)control).GetNativeScreenRectangle());
            }
        }
    }

    internal virtual bool ShowsOwnKeyboardToolTip() => true;

    internal virtual void OnKeyboardToolTipHook(ToolTip toolTip)
    {
    }

    internal virtual void OnKeyboardToolTipUnhook(ToolTip toolTip)
    {
    }

    /// <summary>The bounds of the control (with its non-client area) in screen coordinates (GetWindowRect).</summary>
    internal virtual Rectangle GetToolNativeScreenRectangle()
    {
        Point origin = PointToScreen(Point.Empty);
        Padding nc = NTNonClientPadding;
        return new Rectangle(origin.X - nc.Left, origin.Y - nc.Top, Width, Height);
    }

    internal virtual bool AllowsKeyboardToolTip() => true;

    /// <summary>Whether a key that moves the focus between controls is down.</summary>
    internal static bool AreCommonNavigationalKeysDown() => ToolTip.NTIsNavigationKeyDown;

    internal virtual bool AllowsChildrenToShowToolTips() => true;

    /// <summary>A ToolTip was set on this control (controls made of several parts forward it to their parts).</summary>
    internal virtual void SetToolTip(ToolTip toolTip)
    {
        // Control doesn't have a specific logic after a toolTip is set
    }

    /// <summary>The caption of a ToolTip set on this control changed (controls that forward it to their parts update them).</summary>
    internal virtual void NTToolTipCaptionChanged(ToolTip toolTip)
    {
    }

    /// <summary>A ToolTip was removed from this control.</summary>
    internal virtual void RemoveToolTip(ToolTip toolTip)
    {
        // Control doesn't have a specific logic after a toolTip is removed
    }

    /// <summary>
    ///  Whether the mouse tooltip of a <see cref="ToolTip"/> is shown for this control when the mouse is over
    ///  <paramref name="screenPoint"/> (controls that show their own tooltips per item override this).
    /// </summary>
    internal virtual bool NTShowsToolTipAt(Point screenPoint) => true;
}
