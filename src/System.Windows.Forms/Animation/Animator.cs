// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace System.Windows.Forms.Animation;

/// <summary>
///  Adds animations to controls from the designer, like <see cref="ToolTip"/> adds tips: the extender properties
///  <c>ShowAnimation</c>, <c>HideAnimation</c>, <c>HoverAnimation</c> and <c>ClickAnimation</c> take the CSS
///  <c>animation</c> shorthand ("fade-in 200ms", "zoom-in", "shake 400ms"; see <see cref="Animation.Parse(string)"/>).
/// </summary>
/// <remarks>
///  <para>
///   <c>ShowAnimation</c> plays when the control becomes visible (<see cref="Control.Visible"/> set to
///   <see langword="true"/>, <see cref="Form.Show()"/>; a form starts its first frame animated). <c>HideAnimation</c>
///   delays the real hide (<see cref="Control.Visible"/> = <see langword="false"/>, <see cref="Form.Hide"/>,
///   <see cref="Form.Close"/> after <see cref="Form.FormClosing"/>) until it completes; modal dialogs close at once.
///   <c>HoverAnimation</c> plays on <see cref="Control.MouseEnter"/> (an infinite one stops on
///   <see cref="Control.MouseLeave"/>) and <c>ClickAnimation</c> on <see cref="Control.Click"/>.
///  </para>
///  <para>
///   An empty string (the default) plays nothing. Invalid strings are ignored at run time (and reported by
///   <see cref="Animation.TryParse(string?, out Animation?)"/>). With reduced motion the animations complete at once.
///  </para>
/// </remarks>
[ProvideProperty("ShowAnimation", typeof(Control))]
[ProvideProperty("HideAnimation", typeof(Control))]
[ProvideProperty("HoverAnimation", typeof(Control))]
[ProvideProperty("ClickAnimation", typeof(Control))]
[ToolboxItemFilter("System.Windows.Forms")]
[Description("Adds CSS-style show, hide, hover and click animations to controls.")]
public sealed class Animator : Component, IExtenderProvider
{
    private static readonly ConditionalWeakTable<Control, Entry> s_entries = [];
    private readonly List<Control> _controls = [];

    public Animator()
    {
    }

    public Animator(IContainer container)
        : this()
    {
        ArgumentNullException.ThrowIfNull(container);
        container.Add(this);
    }

    /// <summary>Whether the animations of this animator play (<see langword="true"/> by default).</summary>
    [DefaultValue(true)]
    [Category("Behavior")]
    [Description("Whether the animations play.")]
    public bool Enabled { get; set; } = true;

    public bool CanExtend(object extendee) => extendee is Control;

    [DefaultValue("")]
    [Category("Appearance")]
    [Description("The animation played when the control is shown (CSS animation shorthand, e.g. \"fade-in 200ms\").")]
    [Localizable(false)]
    public string GetShowAnimation(Control control) => Find(control)?.Show ?? string.Empty;

    public void SetShowAnimation(Control control, string? value) => Set(control, e => e.Show = Normalize(value));

    [DefaultValue("")]
    [Category("Appearance")]
    [Description("The animation played before the control is hidden or the form closed (e.g. \"fade-out 150ms\").")]
    [Localizable(false)]
    public string GetHideAnimation(Control control) => Find(control)?.Hide ?? string.Empty;

    public void SetHideAnimation(Control control, string? value) => Set(control, e => e.Hide = Normalize(value));

    [DefaultValue("")]
    [Category("Appearance")]
    [Description("The animation played when the mouse enters the control (e.g. \"pulse\").")]
    [Localizable(false)]
    public string GetHoverAnimation(Control control) => Find(control)?.Hover ?? string.Empty;

    public void SetHoverAnimation(Control control, string? value) => Set(control, e => e.Hover = Normalize(value));

    [DefaultValue("")]
    [Category("Appearance")]
    [Description("The animation played when the control is clicked (e.g. \"shake 400ms\").")]
    [Localizable(false)]
    public string GetClickAnimation(Control control) => Find(control)?.Click ?? string.Empty;

    public void SetClickAnimation(Control control, string? value) => Set(control, e => e.Click = Normalize(value));

    private static string Normalize(string? value) => value?.Trim() ?? string.Empty;

    private Entry? Find(Control control)
    {
        ArgumentNullException.ThrowIfNull(control);
        return s_entries.TryGetValue(control, out Entry? entry) && entry.Owner == this ? entry : null;
    }

    private void Set(Control control, Action<Entry> set)
    {
        ArgumentNullException.ThrowIfNull(control);
        if (!s_entries.TryGetValue(control, out Entry? entry) || entry.Owner != this)
        {
            if (entry is not null)
            {
                entry.Owner._controls.Remove(control);
                entry.Unhook(control);
            }

            entry = new Entry(this);
            s_entries.AddOrUpdate(control, entry);
            InUse = true;
            _controls.Add(control);
            entry.Hook(control);
        }

        set(entry);
        if (entry.IsEmpty)
        {
            entry.Unhook(control);
            s_entries.Remove(control);
            _controls.Remove(control);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            foreach (Control control in _controls.ToArray())
            {
                if (s_entries.TryGetValue(control, out Entry? entry) && entry.Owner == this)
                {
                    entry.Unhook(control);
                    s_entries.Remove(control);
                }
            }

            _controls.Clear();
        }

        base.Dispose(disposing);
    }

    /// <summary>Starts the animation described by <paramref name="css"/>, or returns <see langword="null"/> when it is empty or invalid.</summary>
    private static AnimationHandle? Play(Control control, string css)
        => css.Length > 0 && !css.Equals("none", StringComparison.OrdinalIgnoreCase) && Animation.TryParseList(css, out IReadOnlyList<Animation>? animations)
            ? control.Animate(animations)
            : null;

    // ---------------------------------------------------------------------------------------------------------
    // Hooks called by the controls
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>Whether an animator ever extended a control (the hooks of the controls do nothing before).</summary>
    internal static bool InUse { get; private set; }

    /// <summary>The ShowAnimation of a top-level control about to be shown, or <see langword="null"/>.</summary>
    internal static string? GetShowAnimationOf(Control control)
        => s_entries.TryGetValue(control, out Entry? entry) && entry.Owner.Enabled && entry.Show.Length > 0 ? entry.Show : null;

    /// <summary>
    ///  Starts the ShowAnimation of a top-level control before its window is shown; returns its handle, or
    ///  <see langword="null"/> when none started.
    /// </summary>
    internal static AnimationHandle? NTAnimateTopLevelShow(Control control)
        => GetShowAnimationOf(control) is { } css ? Play(control, css) : null;

    /// <summary>
    ///  The control is being hidden: with a HideAnimation, it plays first and the control is hidden when it completes.
    ///  Returns whether the hide is deferred (the caller does nothing now).
    /// </summary>
    internal static bool NTDeferHide(Control control, Action hide)
    {
        if (!s_entries.TryGetValue(control, out Entry? entry) || !entry.Owner.Enabled || entry.Hide.Length == 0
            || control.IsDisposed || !control.IsHandleCreated || !control.Visible)
        {
            return false;
        }

        if (entry.Releasing)
        {
            // The animation completed: this is the real hide.
            return false;
        }

        if (entry.Hiding)
        {
            // Already playing: the hide happens when it completes.
            return true;
        }

        if (control is Form { Modal: true })
        {
            return false;
        }

        AnimationHandle? handle = Play(control, entry.Hide);
        if (handle is null)
        {
            return false;
        }

        if (!handle.IsActive)
        {
            // Completed at once (reduced motion): hide now, without the values it holds.
            control.StopAnimations();
            return false;
        }

        entry.Hiding = true;
        handle.Completed += (_, _) =>
        {
            entry.Releasing = true;
            try
            {
                if (!control.IsDisposed)
                {
                    hide();
                    control.StopAnimations();
                }
            }
            finally
            {
                entry.Releasing = false;
                entry.Hiding = false;
            }
        };
        return true;
    }

    /// <summary>Whether <paramref name="control"/> has a HideAnimation (it wins over the close animation of the theme).</summary>
    internal static bool NTHasHideAnimation(Control control)
        => s_entries.TryGetValue(control, out Entry? entry) && entry.Owner.Enabled && entry.Hide.Length > 0;

    /// <summary>Whether the HideAnimation of <paramref name="control"/> is playing (a second Close does nothing).</summary>
    internal static bool NTIsHiding(Control control) => s_entries.TryGetValue(control, out Entry? entry) && entry.Hiding;

    /// <summary>The extender values of one control and the event handlers that play them.</summary>
    private sealed class Entry
    {
        private AnimationHandle? _hover;

        internal Entry(Animator owner) => Owner = owner;

        internal Animator Owner { get; }

        internal string Show { get; set; } = string.Empty;

        internal string Hide { get; set; } = string.Empty;

        internal string Hover { get; set; } = string.Empty;

        internal string Click { get; set; } = string.Empty;

        internal bool Hiding { get; set; }

        /// <summary>The HideAnimation completed and the control is being hidden for real.</summary>
        internal bool Releasing { get; set; }

        internal bool IsEmpty => Show.Length == 0 && Hide.Length == 0 && Hover.Length == 0 && Click.Length == 0;

        internal void Hook(Control control)
        {
            control.VisibleChanged += OnVisibleChanged;
            control.MouseEnter += OnMouseEnter;
            control.MouseLeave += OnMouseLeave;
            control.Click += OnClick;
        }

        internal void Unhook(Control control)
        {
            control.VisibleChanged -= OnVisibleChanged;
            control.MouseEnter -= OnMouseEnter;
            control.MouseLeave -= OnMouseLeave;
            control.Click -= OnClick;
        }

        private void OnVisibleChanged(object? sender, EventArgs e)
        {
            if (sender is not Control control || !Owner.Enabled || !control.Visible || Show.Length == 0 || !control.IsHandleCreated)
            {
                return;
            }

            if (control.ParentInternal is null)
            {
                // Top-level: started before the window was shown (NTAnimateTopLevelShow).
                return;
            }

            Play(control, Show);
        }

        private void OnMouseEnter(object? sender, EventArgs e)
        {
            if (sender is Control control && Owner.Enabled && Hover.Length > 0 && _hover is not { IsActive: true })
            {
                _hover = Play(control, Hover);
            }
        }

        private void OnMouseLeave(object? sender, EventArgs e)
        {
            if (_hover is { IsActive: true } hover && double.IsPositiveInfinity(hover.Animation?.IterationCount ?? 0))
            {
                hover.Cancel();
            }
        }

        private void OnClick(object? sender, EventArgs e)
        {
            if (sender is Control control && Owner.Enabled && Click.Length > 0)
            {
                Play(control, Click);
            }
        }
    }
}
