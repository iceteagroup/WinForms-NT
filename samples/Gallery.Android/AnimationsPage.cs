// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
using System.Drawing;
using System.Windows.Forms;
using System.Windows.Forms.Animation;
using Anim = System.Windows.Forms.Animation.Animation;

namespace GalleryMobile;

/// <summary>
///  The animations (docs/ANIMATIONS.md), shared by the desktop Gallery and the Android and iOS galleries: a tile per
///  preset (tap or click to play it), a custom <c>@keyframes</c> animation, a sidebar collapsed and expanded with
///  <c>AnimateTo</c> (the layout follows), an <see cref="Animator"/> with hover and click animations, a form shown with
///  zoom-in and closed with fade-out, and the reduce motion and theme animation switches.
/// </summary>
internal sealed class AnimationsPage : Form
{
    private readonly Label _status = new();

    /// <summary>A custom animation from a CSS keyframes rule (registered: "wobble" can be used by name afterwards).</summary>
    internal static readonly Anim Wobble = Anim.ParseKeyframes("""
        @keyframes wobble {
          from { transform: none; }
          15%  { transform: translateX(-25%) rotate(-5deg); }
          30%  { transform: translateX(20%) rotate(3deg); }
          45%  { transform: translateX(-15%) rotate(-3deg); }
          60%  { transform: translateX(10%) rotate(2deg); }
          75%  { transform: translateX(-5%) rotate(-1deg); }
          to   { transform: none; }
        }
        """) with { Duration = TimeSpan.FromSeconds(1) };

    public AnimationsPage(bool mobile)
    {
        Text = "Animations";
        Animator = new Animator();
        if (mobile)
        {
            FormBorderStyle = FormBorderStyle.None;
        }
        else
        {
            ClientSize = new Size(900, 640);
            StartPosition = FormStartPosition.CenterParent;
        }

        Panel header = new() { Dock = DockStyle.Top, Height = 48, BackColor = Color.FromArgb(0, 99, 177) };
        Button back = new() { Text = mobile ? "‹ Back" : "Close", AutoSize = true, Location = new Point(6, 8), ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
        back.FlatAppearance.BorderSize = 0;
        back.Click += (s, e) => Close();
        Label title = new() { Text = "Animations", AutoSize = true, Location = new Point(100, 14), ForeColor = Color.White, Font = new Font(Font.FontFamily, 11f, FontStyle.Bold) };
        header.Controls.AddRange([back, title]);

        // The sidebar: AnimateTo("Width") goes through the layout, the content follows.
        Panel sidebar = new() { Dock = DockStyle.Left, Width = mobile ? 120 : 170, BackColor = Color.FromArgb(235, 240, 248), Padding = new Padding(8) };
        Label sideText = new() { Text = "Sidebar\n\nAnimateTo(\"Width\") resizes it at every frame: the docked content follows.", Dock = DockStyle.Fill };
        sidebar.Controls.Add(sideText);

        FlowLayoutPanel flow = new() { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(8) };

        // Switches.
        CheckBox reduce = new() { Text = "Reduce motion", AutoSize = true, Margin = new Padding(6), Checked = AnimationSettings.IsReducedMotion };
        reduce.CheckedChanged += (s, e) => AnimationSettings.ReduceMotion = reduce.Checked ? true : null;
        CheckBox themed = new() { Text = "Theme animations (menus, forms)", AutoSize = true, Margin = new Padding(6), Checked = AnimationSettings.ThemeAnimationsEnabled };
        themed.CheckedChanged += (s, e) => AnimationSettings.ThemeAnimationsEnabled = themed.Checked;
        Button toggleSidebar = new() { Text = "Collapse sidebar", AutoSize = true, Margin = new Padding(6) };
        int sidebarWidth = sidebar.Width;
        toggleSidebar.Click += (s, e) =>
        {
            bool collapse = sidebar.Width > 0 && toggleSidebar.Text.StartsWith("Collapse", StringComparison.Ordinal);
            sidebar.AnimateTo("Width", collapse ? 0 : sidebarWidth, TimeSpan.FromMilliseconds(250), Easing.EaseInOut);
            toggleSidebar.Text = collapse ? "Expand sidebar" : "Collapse sidebar";
        };
        Button openForm = new() { Text = mobile ? "Open a page (slides in)" : "Open a form (zoom-in / fade-out)", AutoSize = true, Margin = new Padding(6) };
        openForm.Click += (s, e) => ShowAnimatedForm(mobile);
        Button wobble = new() { Text = "Custom @keyframes (wobble)", AutoSize = true, Margin = new Padding(6) };
        wobble.Click += (s, e) => Play(wobble, Wobble);
        Button hover = new() { Text = "Animator: hover pulses, click shakes", AutoSize = true, Margin = new Padding(6) };
        Animator.SetHoverAnimation(hover, "pulse 800ms");
        Animator.SetClickAnimation(hover, "shake 400ms");
        flow.Controls.AddRange([reduce, themed, toggleSidebar, openForm, wobble, hover]);
        flow.SetFlowBreak(hover, true);

        // A tile per preset: click (tap) to play it; exits come back after they end.
        Font tileFont = new(Font.FontFamily, 9f, FontStyle.Regular);
        int index = 0;
        foreach (Anim preset in Animations.All)
        {
            Color color = Color.FromArgb(255, 40 + (index * 5 % 160), 110 + (index * 7 % 100), 200 - (index * 4 % 120));
            Panel tile = new() { Size = mobile ? new Size(150, 64) : new Size(150, 70), Margin = new Padding(6), BackColor = color, Cursor = Cursors.Hand, Tag = preset };
            Label name = new() { Text = preset.Name, Dock = DockStyle.Fill, ForeColor = Color.White, TextAlign = ContentAlignment.MiddleCenter, Font = tileFont };
            name.Click += (s, e) => PlayPreset(tile, preset);
            tile.Click += (s, e) => PlayPreset(tile, preset);
            tile.Controls.Add(name);
            flow.Controls.Add(tile);
            index++;
        }

        _status.Dock = DockStyle.Bottom;
        _status.Height = 28;
        _status.TextAlign = ContentAlignment.MiddleLeft;
        _status.Padding = new Padding(8, 0, 0, 0);
        _status.Text = "Click a tile to play its animation.";

        Controls.Add(flow);
        Controls.Add(sidebar);
        Controls.Add(header);
        Controls.Add(_status);
    }

    /// <summary>The extender of the hover/click button (and of the forms opened by the page).</summary>
    internal Animator Animator { get; }

    private void PlayPreset(Control tile, Anim preset)
    {
        // Infinite presets toggle; the others restart.
        if (double.IsPositiveInfinity(preset.IterationCount) && tile.GetAnimations().Count > 0)
        {
            tile.StopAnimations();
            _status.Text = $"{preset.Name}: stopped";
            return;
        }

        tile.StopAnimations();
        AnimationHandle handle = Play(tile, preset);
        if (preset.FillMode is AnimationFillMode.Forwards or AnimationFillMode.Both)
        {
            // Exits hold their end (hidden, collapsed): the tile comes back a moment later.
            handle.Completed += (s, e) =>
            {
                System.Windows.Forms.Timer timer = new() { Interval = 700 };
                timer.Tick += (s2, e2) =>
                {
                    timer.Dispose();
                    if (!tile.IsDisposed && handle.State == AnimationState.Finished)
                    {
                        tile.StopAnimations();
                    }
                };
                timer.Start();
            };
        }
    }

    private AnimationHandle Play(Control control, Anim animation)
    {
        AnimationHandle handle = control.Animate(animation);
        _status.Text = $"{animation.Name}: {animation.Duration.TotalMilliseconds:0} ms, {animation.Easing}{(AnimationSettings.IsReducedMotion ? " (reduced motion: jumps to the end)" : string.Empty)}";
        return handle;
    }

    private void ShowAnimatedForm(bool mobile)
    {
        Form form = new()
        {
            Text = "Animated form",
            StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(360, 200),
            BackColor = Color.FromArgb(250, 250, 252),
        };
        if (mobile)
        {
            form.FormBorderStyle = FormBorderStyle.None;
        }

        Label text = new() { Text = mobile ? "This page slid in (slide-in-up) and slides out when closed." : "This form zoomed in (zoom-in) and fades out when closed (fade-out): Animator.ShowAnimation and HideAnimation.", Dock = DockStyle.Fill, Padding = new Padding(12) };
        Button close = new() { Text = "Close", Dock = DockStyle.Bottom, Height = 36 };
        close.Click += (s, e) => form.Close();
        form.Controls.Add(text);
        form.Controls.Add(close);
        Animator.SetShowAnimation(form, mobile ? "slide-in-up 300ms" : "zoom-in 250ms");
        Animator.SetHideAnimation(form, mobile ? "slide-out-down 250ms" : "fade-out 200ms");
        form.FormClosed += (s, e) => _status.Text = "The form closed after its hide animation.";
        form.Show(this);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Animator.Dispose();
        }

        base.Dispose(disposing);
    }
}
