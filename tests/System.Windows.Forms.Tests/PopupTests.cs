// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms.Tests;

public class PopupTests : HeadlessTest
{
    private sealed class TestPopup : Control
    {
        public List<NTPopupCloseReason> CloseReasons { get; } = [];

        public List<Keys> Keys { get; } = [];

        internal override void NTOnPopupCloseRequested(NTPopupCloseReason reason)
        {
            CloseReasons.Add(reason);
            base.NTOnPopupCloseRequested(reason);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            Keys.Add(e.KeyCode);
            base.OnKeyDown(e);
        }
    }

    private static (Form Form, Panel Owner) CreateForm()
    {
        Form form = new() { ClientSize = new Size(300, 200), FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, Location = new Point(100, 100) };
        Panel owner = new() { Bounds = new Rectangle(10, 10, 80, 23) };
        form.Controls.Add(owner);
        form.Show();
        DoEvents();
        return (form, owner);
    }

    [Fact]
    public void Popup_ShowsAtScreenBounds_WithOwner_WithoutActivation()
    {
        (Form form, Panel owner) = CreateForm();
        using (form)
        using (TestPopup popup = new() { BackColor = Color.Orange })
        {
            Rectangle anchor = owner.RectangleToScreen(owner.ClientRectangle);
            Rectangle bounds = NTPopupManager.PlaceNear(anchor, new Size(120, 80));
            Assert.Equal(new Rectangle(110, 133, 120, 80), bounds);

            popup.NTShowPopup(owner, bounds, new NTPopupOptions { TakesKeyboard = true });
            DoEvents();

            HeadlessWindow window = WindowOf(popup);
            Assert.Equal(PlatformWindowKind.Popup, window.Options.Kind);
            Assert.Same(WindowOf(form), window.Options.Owner);
            Assert.Equal(bounds, window.Bounds);
            Assert.True(window.Visible);
            Assert.False(window.Active);
            Assert.True(WindowOf(form).Active);
            Assert.True(popup.NTIsPopupOpen);
            Assert.Same(popup.NTOwnWindow, NTWindowManager.KeyboardPopup);

            // Keys typed in the form go to the popup.
            WindowOf(form).KeyPress(Keys.Down);
            Assert.Contains(Keys.Down, popup.Keys);

            // An unhandled Escape closes it.
            WindowOf(form).KeyPress(Keys.Escape);
            Assert.Equal([NTPopupCloseReason.Keyboard], popup.CloseReasons);
            Assert.False(popup.Visible);
            Assert.False(popup.NTIsPopupOpen);
            Assert.Null(NTWindowManager.KeyboardPopup);
        }
    }

    [Fact]
    public void Popup_ClosesOnClickOutside_ButNotInside_OrInChildPopup()
    {
        (Form form, Panel owner) = CreateForm();
        using (form)
        using (TestPopup popup = new())
        using (TestPopup child = new())
        {
            Panel item = new() { Bounds = new Rectangle(0, 0, 50, 20) };
            popup.Controls.Add(item);
            popup.NTShowPopup(owner, new Rectangle(110, 140, 100, 100));
            child.NTShowPopup(item, new Rectangle(210, 140, 80, 80));
            DoEvents();

            // Inside the parent popup: both stay open... except the child, which is not an ancestor of the parent.
            WindowOf(popup).Click(5, 5);
            Assert.Empty(popup.CloseReasons);
            Assert.Equal([NTPopupCloseReason.AppClicked], child.CloseReasons);

            child.NTShowPopup(item, new Rectangle(210, 140, 80, 80));
            WindowOf(child).Click(5, 5);
            Assert.Empty(popup.CloseReasons);
            Assert.True(child.NTIsPopupOpen);

            // Outside: everything closes.
            int clicks = 0;
            owner.Click += (s, e) => clicks++;
            WindowOf(form).Click(20, 15);
            Assert.Equal([NTPopupCloseReason.AppClicked], popup.CloseReasons);
            Assert.Equal(2, child.CloseReasons.Count);
            Assert.False(popup.Visible);
            Assert.Equal(1, clicks); // not swallowed by default
        }
    }

    [Fact]
    public void Popup_ConsumeOutsideClick_AndExcludedArea_AndOwnerHidden()
    {
        (Form form, Panel owner) = CreateForm();
        using (form)
        using (TestPopup popup = new())
        {
            int clicks = 0;
            owner.Click += (s, e) => clicks++;
            Rectangle ownerScreen = owner.RectangleToScreen(owner.ClientRectangle);
            popup.NTShowPopup(owner, new Rectangle(110, 140, 100, 100), new NTPopupOptions { ConsumeOutsideClick = true });

            WindowOf(form).Click(200, 150);
            Assert.False(popup.Visible);

            popup.NTShowPopup(owner, new Rectangle(110, 140, 100, 100), new NTPopupOptions { ExcludedScreenArea = ownerScreen });
            WindowOf(form).Click(20, 15);
            Assert.True(popup.Visible);
            Assert.Equal(1, clicks);

            popup.NTShowPopup(owner, new Rectangle(110, 140, 100, 100), new NTPopupOptions { ConsumeOutsideClick = true });
            WindowOf(form).Click(20, 15);
            Assert.False(popup.Visible);
            Assert.Equal(1, clicks); // swallowed

            popup.NTShowPopup(owner, new Rectangle(110, 140, 100, 100));
            owner.Visible = false;
            Assert.Equal(NTPopupCloseReason.CloseCalled, popup.CloseReasons[^1]);
            Assert.False(popup.Visible);
        }
    }

    [Fact]
    public void Popup_ClosesWhenApplicationIsDeactivated()
    {
        (Form form, Panel owner) = CreateForm();
        using (form)
        using (TestPopup popup = new())
        {
            popup.NTShowPopup(owner, new Rectangle(110, 140, 100, 100));
            WindowOf(form).Hide();
            DoEvents();
            Assert.Equal([NTPopupCloseReason.AppFocusChange], popup.CloseReasons);
        }
    }

    [Fact]
    public void ToolStripDropDown_Opacity_ReachesThePlatformWindow()
    {
        (Form form, Panel owner) = CreateForm();
        using (form)
        using (ContextMenuStrip menu = new() { Opacity = 0.5 })
        {
            menu.Items.Add("One");
            menu.Show(owner, new Point(0, 0));
            DoEvents();
            Assert.Equal(0.5, WindowOf(menu).Opacity);

            menu.Opacity = 0.8;
            Assert.Equal(0.8, WindowOf(menu).Opacity);
            menu.Opacity = 1;
            Assert.Equal(1, WindowOf(menu).Opacity);
            menu.Close();
        }
    }

    [Fact]
    public void HelpPopup_TakesTheKeyboard_OnItsFirstShow()
    {
        (Form form, Panel owner) = CreateForm();
        using (form)
        {
            Help.ShowPopup(owner, "Some help", new Point(150, 150));
            DoEvents();
            Assert.NotNull(NTWindowManager.KeyboardPopup);
            Control popup = NTWindowManager.KeyboardPopup!.Root;
            Assert.True(popup.Visible);

            WindowOf(form).KeyPress(Keys.Escape);
            DoEvents();
            Assert.False(popup.Visible);
        }
    }
}
