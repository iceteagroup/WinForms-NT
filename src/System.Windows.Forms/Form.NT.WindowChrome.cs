// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms;

// WindowChrome (WPF's custom title bars): the client area covers the caption and borders, the theme draws the border,
// corners and caption buttons over the content, and the hit test of the window follows the chrome rules
// (NTFormChrome.HitTestChrome). See docs/WINDOWCHROME.md.
public partial class Form
{
    private WindowChrome? _ntWindowChrome;
    private Dictionary<NTFormChrome.Part, AccessibleObject>? _ntCaptionButtonObjects;

    /// <summary>
    ///  The custom chrome of the form (WPF's WindowChrome): the client area extends over the caption and the borders,
    ///  the theme keeps drawing the border, the corners and the caption buttons. <see langword="null"/> (the default):
    ///  the normal themed frame. Setting it keeps <see cref="Control.Size"/>; <see cref="Form.ClientSize"/> grows.
    /// </summary>
    [SRCategory(nameof(SR.CatWindowStyle))]
    [Description("The custom chrome of the form: the client area covers the caption and borders (null: the normal frame).")]
    [RefreshProperties(RefreshProperties.All)]
    public WindowChrome? WindowChrome
    {
        get => _ntWindowChrome;
        set
        {
            if (_ntWindowChrome == value)
            {
                return;
            }

            _ntWindowChrome?.Detach(this);
            _ntWindowChrome = value;
            value?.Attach(this);
            NTOnWindowChromeChanged();
        }
    }

    private bool ShouldSerializeWindowChrome() => _ntWindowChrome is not null;

    private void ResetWindowChrome() => WindowChrome = null;

    /// <summary>
    ///  The chrome that applies now: none for a tabbed or minimized MDI child (their own layouts) and on Android and iOS,
    ///  where forms have no window frame to replace, and for the form that is the platform's surface (a web page:
    ///  <see cref="NTIsSurface"/>), which has no frame either.
    /// </summary>
    internal WindowChrome? NTActiveWindowChrome
        => _ntWindowChrome is { } chrome && !NTIsSurface && !NTIsMdiTab && !NTFormChrome.IsMinimizedMdiChild(this) && !NTWindowChromeUnsupported ? chrome : null;

    /// <summary>Android and iOS ignore <see cref="WindowChrome"/>.</summary>
    internal static bool NTWindowChromeUnsupported => NTPlatform.IsInitialized && NTPlatform.Current.Name is "Android" or "iOS";

    /// <summary>The chrome or one of its properties changed: the client area, the hit test and the painting follow (the size stays).</summary>
    internal void NTOnWindowChromeChanged()
    {
        _chromeHot = NTFormChrome.Part.None;
        _chromePressed = NTFormChrome.Part.None;
        NTUpdateNonClient();
        if (IsHandleCreated)
        {
            PerformLayout();
        }

        NTInvalidateNonClient();
        if (NTTopLevel is { } window && TopLevel)
        {
            window.InvalidateAll();
        }
    }

    /// <summary>A child form with a chrome draws its border and caption buttons over its children (a top-level form in the window overlay).</summary>
    internal override bool NTPaintsAfterChildren => !TopLevel && NTActiveWindowChrome is not null;

    internal override void NTPaintAfterChildren(PaintEventArgs e)
    {
        if (TopLevel || NTActiveWindowChrome is null)
        {
            return;
        }

        Rectangle client = NTClientRectangleInWindow;
        e.Graphics.TranslateTransform(-client.X, -client.Y);
        NTFormChrome.PaintChromeOverlay(this, e.Graphics, _chromeHot, _chromePressed, surface: false);
    }

    /// <summary>The frame material of <see cref="WindowChrome.GlassFrameThickness"/> under the content.</summary>
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        base.OnPaintBackground(e);
        if (NTActiveWindowChrome is { } chrome)
        {
            NTFormChrome.PaintGlass(this, chrome, e.Graphics);
        }
    }

    /// <summary>Repaints the theme caption buttons (hover and press): only their area with a chrome.</summary>
    private void NTInvalidateCaptionButtons()
    {
        if (NTActiveWindowChrome is null)
        {
            NTInvalidateNonClient();
            return;
        }

        foreach ((NTFormChrome.Part _, Rectangle bounds) in NTFormChrome.GetButtons(this))
        {
            NTInvalidateWindow(bounds);
        }
    }

    /// <summary>The mouse left the caption buttons for the client area (with a chrome they are drawn over it).</summary>
    internal override void NTOnMouseMove(Point location)
    {
        if (_chromeHot != NTFormChrome.Part.None && NTActiveWindowChrome is not null)
        {
            _chromeHot = NTFormChrome.Part.None;
            NTInvalidateCaptionButtons();
        }

        base.NTOnMouseMove(location);
    }

    /// <summary>
    ///  Routes the mouse through the chrome of the forms that contain <paramref name="target"/> (the deepest control
    ///  under <paramref name="surfacePoint"/>): in the caption band, over the caption buttons, on the resize border and
    ///  over controls marked as caption, the form takes the press as non-client input (drag, double click, system
    ///  menu, the buttons), so the controls there do not get it. The outermost form that claims the point wins.
    /// </summary>
    internal static Control NTRouteThroughChrome(Control target, Point surfacePoint, ref bool inClient)
    {
        Control result = target;
        for (Control? c = target; c is not null; c = c.ParentInternal)
        {
            if (c is not Form form || form.NTActiveWindowChrome is null)
            {
                continue;
            }

            NTFormChrome.ChromeHit hit = NTFormChrome.HitTestChrome(form, form.NTSurfaceToWindow(surfacePoint), target);
            if (hit.Target is null)
            {
                result = form;
                inClient = false;
            }
        }

        return result;
    }

    /// <summary>The accessible objects of the theme caption buttons drawn over the content (after the controls).</summary>
    internal List<AccessibleObject> NTCaptionButtonAccessibleObjects()
    {
        List<AccessibleObject> objects = [];
        if (NTActiveWindowChrome is null)
        {
            return objects;
        }

        _ntCaptionButtonObjects ??= [];
        foreach ((NTFormChrome.Part part, Rectangle _) in NTFormChrome.GetButtons(this))
        {
            if (!_ntCaptionButtonObjects.TryGetValue(part, out AccessibleObject? obj))
            {
                obj = new NTCaptionButtonAccessibleObject(this, part);
                _ntCaptionButtonObjects[part] = obj;
            }

            objects.Add(obj);
        }

        return objects;
    }

    /// <summary>A caption button of the theme drawn by a <see cref="WindowChrome"/>: a push button of the form.</summary>
    private sealed class NTCaptionButtonAccessibleObject(Form form, NTFormChrome.Part part) : AccessibleObject
    {
        public override AccessibleRole Role => AccessibleRole.PushButton;

        public override string? Name => part switch
        {
            NTFormChrome.Part.Close => Strip(SR.NTSystemMenu_Close),
            NTFormChrome.Part.Minimize => Strip(SR.NTSystemMenu_Minimize),
            NTFormChrome.Part.Maximize => Strip(form.WindowState == FormWindowState.Maximized ? SR.NTSystemMenu_Restore : SR.NTSystemMenu_Maximize),
            _ => "Help",
        };

        public override string? DefaultAction => SR.AccessibleActionPress;

        public override AccessibleObject? Parent => form.AccessibilityObject;

        public override AccessibleStates State
        {
            get
            {
                bool enabled = part switch
                {
                    NTFormChrome.Part.Minimize => form.MinimizeBox,
                    NTFormChrome.Part.Maximize => form.MaximizeBox,
                    _ => true,
                };

                return enabled ? AccessibleStates.Focusable : AccessibleStates.Unavailable;
            }
        }

        public override Rectangle Bounds
        {
            get
            {
                foreach ((NTFormChrome.Part p, Rectangle bounds) in NTFormChrome.GetButtons(form))
                {
                    if (p == part)
                    {
                        Rectangle physical = form.NTIsMirrored ? new Rectangle(form.Width - bounds.Right, bounds.Y, bounds.Width, bounds.Height) : bounds;
                        return new Rectangle(NTSystemMenu.WindowToScreen(form, physical.Location), physical.Size);
                    }
                }

                return Rectangle.Empty;
            }
        }

        public override void DoDefaultAction()
        {
            switch (part)
            {
                case NTFormChrome.Part.Close:
                    SystemCommands.CloseWindow(form);
                    break;
                case NTFormChrome.Part.Minimize when form.MinimizeBox:
                    SystemCommands.MinimizeWindow(form);
                    break;
                case NTFormChrome.Part.Maximize when form.MaximizeBox:
                    form.WindowState = form.WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized;
                    break;
                case NTFormChrome.Part.Help:
                    form.OnHelpButtonClicked(new CancelEventArgs());
                    break;
            }
        }

        private static string Strip(string text) => text.Replace("&", string.Empty, StringComparison.Ordinal);
    }
}
