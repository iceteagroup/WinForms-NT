// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using CoreGraphics;
using Foundation;
using UIKit;

namespace System.Windows.Forms.Platform.iOS;

/// <summary>
///  The root view controller of a WinForms-NT application (created by <see cref="WinFormsApplicationDelegate"/>): its
///  view is the <see cref="WinFormsView"/> that shows the forms. It reports the status bar style and visibility of
///  <see cref="Devices.Device.StatusBar"/>, supports every orientation, follows the keyboard frame (the forms shrink above
///  it) and the light/dark mode, turns the left edge swipe into Back (closes the open popup or the top dialog), and
///  presents the system sheets and pickers of the device features.
/// </summary>
[Register("WinFormsViewController")]
public class WinFormsViewController : UIViewController
{
    private NSObject? _keyboardObserver;
    private NSObject? _keyboardHideObserver;

    /// <summary>Creates the controller and its view.</summary>
    public WinFormsViewController()
    {
        WinFormsView = new WinFormsView(UIScreen.MainScreen.Bounds);
    }

    /// <summary>The view that shows the forms.</summary>
    public WinFormsView WinFormsView { get; }

    internal IOSPlatform? Platform => WinFormsView.Platform;

    /// <inheritdoc/>
    public override void LoadView() => View = WinFormsView;

    /// <inheritdoc/>
    public override void ViewDidLoad()
    {
        base.ViewDidLoad();

        // The back gesture: a swipe from the left edge.
        UIScreenEdgePanGestureRecognizer back = new(OnEdgeSwipe) { Edges = UIRectEdge.Left, CancelsTouchesInView = true };
        WinFormsView.AddGestureRecognizer(back);

        _keyboardObserver = UIKeyboard.Notifications.ObserveWillChangeFrame((s, e) => OnKeyboardFrame(e.FrameEnd));
        _keyboardHideObserver = UIKeyboard.Notifications.ObserveWillHide((s, e) => Platform?.OnKeyboardHeightChanged(0));
    }

    private void OnEdgeSwipe(UIScreenEdgePanGestureRecognizer recognizer)
    {
        if (recognizer.State == UIGestureRecognizerState.Recognized)
        {
            Platform?.OnBack();
        }
    }

    /// <summary>The keyboard will cover <paramref name="frame"/> (screen coordinates): the forms shrink above it.</summary>
    private void OnKeyboardFrame(CGRect frame)
    {
        if (Platform is null || WinFormsView.Window is null)
        {
            return;
        }

        CGRect local = WinFormsView.ConvertRectFromView(frame, null);
        CGRect bounds = WinFormsView.Bounds;
        System.Runtime.InteropServices.NFloat covered = local.Y >= bounds.Bottom || local.Width < 1 ? 0 : bounds.Bottom - local.Y;
        Platform.OnKeyboardHeightChanged(covered < 0 ? 0 : covered);
    }

    /// <inheritdoc/>
    public override UIStatusBarStyle PreferredStatusBarStyle() => Platform?.StatusBarStyle ?? UIStatusBarStyle.Default;

    /// <inheritdoc/>
    public override bool PrefersStatusBarHidden() => Platform is { StatusBarVisible: false };

    /// <inheritdoc/>
    public override UIInterfaceOrientationMask GetSupportedInterfaceOrientations()
        => UIDevice.CurrentDevice.UserInterfaceIdiom == UIUserInterfaceIdiom.Phone ? UIInterfaceOrientationMask.AllButUpsideDown : UIInterfaceOrientationMask.All;

    /// <inheritdoc/>
    public override void TraitCollectionDidChange(UITraitCollection? previousTraitCollection)
    {
        base.TraitCollectionDidChange(previousTraitCollection);
        Platform?.OnTraitsChanged(TraitCollection);
    }

    /// <summary>Presents a system view controller (sheet, picker) above the forms, or above the one already presented.</summary>
    internal void Present(UIViewController controller)
    {
        UIViewController top = this;
        while (top.PresentedViewController is { IsBeingDismissed: false } presented)
        {
            top = presented;
        }

        // On iPad, popovers (share sheet) need an anchor: the center of the view.
        if (controller.PopoverPresentationController is { } popover)
        {
            popover.SourceView = WinFormsView;
            CGRect bounds = WinFormsView.Bounds;
            popover.SourceRect = new CGRect(bounds.GetMidX(), bounds.GetMidY(), 1, 1);
            popover.PermittedArrowDirections = 0;
        }

        top.PresentViewController(controller, true, null);
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _keyboardObserver?.Dispose();
            _keyboardHideObserver?.Dispose();
        }

        base.Dispose(disposing);
    }
}
