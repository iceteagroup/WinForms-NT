// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing.Drawing2D;
using System.Windows.Forms.Animation;
using Anim = System.Windows.Forms.Animation.Animation;

namespace AnimatedDialog;

/// <summary>
///  A sign-in dialog in which everything that moves is a WinForms-NT animation (docs/ANIMATIONS.md): the window opens and
///  closes, the controls arrive one after the other, a wrong password shakes the window, the right one turns the
///  avatar's ring into a check mark.
/// </summary>
public sealed class SignInDialog : Form
{
    private readonly RingAvatar Avatar = new() { Bounds = new(120, 34, 140, 140) };
    private readonly Label User = Line("Nancy Davolio", 17f, FontStyle.Bold, 186, 30);
    private readonly Label Hint = Line("Enter your password to unlock", 9.5f, FontStyle.Regular, 218, 22);
    private readonly TextBox Password = new() { UseSystemPasswordChar = true, Bounds = new(80, 262, 220, 28), Font = new("Inter", 11f), PlaceholderText = "Password" };
    private readonly Label Error = Line("Incorrect password. Try again.", 9f, FontStyle.Regular, 296, 20);
    private readonly Button SignIn = new() { Text = "Sign In", Bounds = new(195, 334, 105, 32), Font = new("Inter", 9.5f) };
    private readonly Button Cancel = new() { Text = "Cancel", Bounds = new(80, 334, 105, 32), Font = new("Inter", 9.5f) };
    private readonly Animator _animator = new();
    private bool _signingIn;

    public SignInDialog()
    {
        Text = "Sign In";
        Font = new("Inter", 9f);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new(380, 400);
        AcceptButton = SignIn;
        CancelButton = Cancel;
        Hint.ForeColor = Color.FromArgb(0x9A, 0x9A, 0x9A);
        Error.ForeColor = Color.FromArgb(0xFF, 0x6B, 0x62);
        Error.Visible = false;
        Controls.AddRange([Avatar, User, Hint, Password, Error, Cancel, SignIn]);

        Anim.ParseKeyframes("""
            @keyframes mac-open  { from { opacity: 0; transform: translateY(46px) scale(.72); } to { opacity: 1; transform: none; } }
            """);
        Anim.ParseKeyframes("""
            @keyframes mac-close { from { opacity: 1; transform: none; } to { opacity: 0; transform: translateY(-34px) scale(.8); } }
            """);
        _animator.SetShowAnimation(this, "mac-open 520ms cubic-bezier(.16, 1, .3, 1)");
        _animator.SetHideAnimation(this, "mac-close 340ms cubic-bezier(.5, 0, .8, .3) forwards");
        _animator.SetShowAnimation(Avatar, "pop-in 620ms 180ms backwards");
        _animator.SetShowAnimation(User, "slide-in-up-subtle 420ms 300ms backwards");
        _animator.SetShowAnimation(Hint, "slide-in-up-subtle 420ms 370ms backwards");
        _animator.SetShowAnimation(Password, "slide-in-up-subtle 420ms 440ms backwards");
        _animator.SetShowAnimation(Cancel, "slide-in-up-subtle 420ms 510ms backwards");
        _animator.SetShowAnimation(SignIn, "slide-in-up-subtle 420ms 560ms backwards");
        _animator.SetShowAnimation(Error, "fade-in 260ms");

        SignIn.Click += async (_, _) => await SignInAsync();
        Cancel.Click += (_, _) => Close();
        Password.TextChanged += (_, _) => { if (Password.TextLength > 0) Error.Visible = false; };
    }

    /// <summary>The only password that the dialog accepts.</summary>
    public const string RightPassword = "northwind";

    private async Task SignInAsync()
    {
        if (_signingIn)
            return;

        if (Password.Text != RightPassword)
        {
            Password.Clear();
            Password.Focus();
            Error.Visible = true;
            this.Animate("shake 550ms");                 // the whole native window moves
            return;
        }

        _signingIn = true;
        foreach (Control c in new Control[] { Password, Cancel, SignIn, Hint }) c.Animate("slide-out-down-subtle 220ms");
        this.AnimateTo("Bounds", new Rectangle(Left, Top + 65, Width, Height - 130), TimeSpan.FromMilliseconds(520), Easing.CubicBezier(.3, 0, .1, 1));
        try
        {
            await Avatar.SpinAsync();
            User.Text = "Welcome back, Nancy";
            User.Animate("slide-in-up-subtle 380ms");
            await Avatar.CheckAsync();
            await Task.Delay(1200);
            Close();
        }
        catch (OperationCanceledException)
        {
            // The dialog was closed meanwhile, which cancels its animations.
        }
    }

    private static Label Line(string text, float size, FontStyle style, int y, int h) => new()
    {
        Text = text, Font = new("Inter", size, style), Bounds = new(10, y, 360, h), TextAlign = ContentAlignment.MiddleCenter,
    };

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _animator.Dispose();
        base.Dispose(disposing);
    }
}

/// <summary>An avatar with a progress ring that turns into a check mark.</summary>
internal sealed class RingAvatar : Control
{
    private float _sweep, _turn, _done, _check;
    public RingAvatar() => SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);

    private Task To(Func<float> get, Action<float> set, float to, int ms, Easing easing, string key)
        => this.AnimateTo(get, v => { set(v); Invalidate(); }, to, TimeSpan.FromMilliseconds(ms), (a, b, t) => (float)(a + (b - a) * t), easing, key).Completion;

    public async Task SpinAsync()
    {
        _turn = 0; _sweep = 0.02f;
        _ = To(() => _turn, v => _turn = v, 2.25f, 1300, Easing.EaseInOut, "turn");
        await To(() => _sweep, v => _sweep = v, 1f, 1300, Easing.EaseInOut, "sweep");
    }

    public async Task CheckAsync()
    {
        this.Animate("pulse 520ms 1");
        _ = To(() => _done, v => _done = v, 1f, 260, Easing.EaseOut, "done");
        await To(() => _check, v => _check = v, 1f, 460, Easing.EaseInOut, "check");
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float s = Width / 140f;
        g.ScaleTransform(s, s);
        RectangleF disc = new(20, 20, 100, 100), ring = new(9, 9, 122, 122);
        using (LinearGradientBrush b = new(new PointF(20, 20), new PointF(120, 120), Color.FromArgb(0x5E, 0x9C, 0xFF), Color.FromArgb(0xB4, 0x5C, 0xFF))) g.FillEllipse(b, disc);
        using (Font f = new("Inter", 27f, FontStyle.Bold))
        using (StringFormat sf = new() { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
        using (SolidBrush w = new(Color.FromArgb((int)(255 * (1 - _done)), Color.White)))
            g.DrawString("ND", f, w, new RectangleF(20, 22, 100, 100), sf);
        if (_done > 0)
        {
            using LinearGradientBrush b = new(new PointF(20, 20), new PointF(120, 120), Color.FromArgb((int)(255 * _done), 0x3D, 0xDC, 0x84), Color.FromArgb((int)(255 * _done), 0x12, 0xA8, 0x6B));
            g.FillEllipse(b, disc);
        }

        if (_sweep > 0)
        {
            Color c = Mix(Color.FromArgb(0x0A, 0x84, 0xFF), Color.FromArgb(0x30, 0xD1, 0x58), _done);
            using Pen track = new(Color.FromArgb(40, 255, 255, 255), 5f), p = new(c, 5f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawEllipse(track, ring);
            if (_sweep >= 1) g.DrawEllipse(p, ring); else g.DrawArc(p, ring, -90 + _turn * 360, _sweep * 360);
        }

        if (_check > 0)
        {
            PointF a = new(49, 71), b = new(64, 86), c = new(92, 56);
            using Pen p = new(Color.White, 8f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            float t = _check * 3;
            if (t <= 1) g.DrawLine(p, a, Lerp(a, b, t)); else g.DrawLines(p, [a, b, Lerp(b, c, (t - 1) / 2)]);
        }
    }

    private static PointF Lerp(PointF a, PointF b, float t) => new(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);
    private static Color Mix(Color a, Color b, float t) => Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
}
