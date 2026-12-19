// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.
// Portions derived from Windows Forms (Licensed to the .NET Foundation under the MIT license).

using System.ComponentModel;

namespace System.Windows.Forms;

// Input Method Editor support. The platform performs IME composition (see IPlatformWindowSink.OnTextComposition);
// ImeMode is kept as a property: ImeMode.Disable and ImeMode.Off stop text composition for the focused control.
public partial class Control
{
    private static ImeMode s_propagatingImeMode = ImeMode.Inherit;

    internal ImeMode CachedImeMode
    {
        get
        {
            if (!Properties.TryGetValue(s_imeModeProperty, out ImeMode cachedImeMode))
            {
                cachedImeMode = DefaultImeMode;
            }

            if (cachedImeMode == ImeMode.Inherit)
            {
                cachedImeMode = ParentInternal is { } parent ? parent.CachedImeMode : ImeMode.NoControl;
            }

            return cachedImeMode;
        }
        set => Properties.AddValue(s_imeModeProperty, value);
    }

    /// <summary>Whether the IME can be enabled for this control.</summary>
    protected virtual bool CanEnableIme => ImeSupported;

    private bool ImeSupported => DefaultImeMode != ImeMode.Disable;

    protected virtual ImeMode DefaultImeMode => ImeMode.Inherit;

    [SRCategory(nameof(SR.CatBehavior))]
    [Localizable(true)]
    [AmbientValue(ImeMode.Inherit)]
    [SRDescription(nameof(SR.ControlIMEModeDescr))]
    public ImeMode ImeMode
    {
        get
        {
            ImeMode imeMode = ImeModeBase;
            return imeMode == ImeMode.OnHalf ? ImeMode.On : imeMode;
        }
        set => ImeModeBase = value;
    }

    [Browsable(false)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    protected virtual ImeMode ImeModeBase
    {
        get => CachedImeMode;
        set
        {
            SourceGenerated.EnumValidator.Validate(value);
            ImeMode oldImeMode = CachedImeMode;
            CachedImeMode = value;
            if (oldImeMode != value && ImeSupported)
            {
                OnImeModeChanged(EventArgs.Empty);
            }
        }
    }

    [WinCategory("Behavior")]
    [SRDescription(nameof(SR.ControlOnImeModeChangedDescr))]
    public event EventHandler ImeModeChanged
    {
        add => Events.AddHandler(s_imeModeChangedEvent, value);
        remove => Events.RemoveHandler(s_imeModeChangedEvent, value);
    }

    /// <summary>The IME mode propagated between controls when the focus moves.</summary>
    protected static ImeMode PropagatingImeMode
    {
        get => s_propagatingImeMode;
        private set
        {
            if (value is not (ImeMode.NoControl or ImeMode.Disable))
            {
                s_propagatingImeMode = value;
            }
        }
    }

    [EditorBrowsable(EditorBrowsableState.Advanced)]
    protected virtual void OnImeModeChanged(EventArgs e) => ((EventHandler?)Events[s_imeModeChangedEvent])?.Invoke(this, e);

    [EditorBrowsable(EditorBrowsableState.Never)]
    public void ResetImeMode() => ImeMode = DefaultImeMode;

    [EditorBrowsable(EditorBrowsableState.Never)]
    internal virtual bool ShouldSerializeImeMode()
        => Properties.TryGetValue(s_imeModeProperty, out ImeMode imeMode) && imeMode != DefaultImeMode;

    /// <summary>Called when the containing form is activated or deactivated.</summary>
    private protected virtual void OnFrameWindowActivate(bool fActivate)
    {
    }

    internal int ImeWmCharsToIgnore { get; set; }
}
