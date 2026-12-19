// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Threading;
using global::Android.App;
using global::Android.Content.PM;
using Rational = Android.Util.Rational;
using Size = System.Drawing.Size;

namespace System.Windows.Forms.Platform.Android;

/// <summary>
/// The picture-in-picture mode of the activity (Android 8+, docs/MEDIA.md): <c>enterPictureInPictureMode</c> with the
/// video's aspect ratio; <see cref="MediaPlayerView"/> fills the window and hides its transport bar meanwhile, so that
/// the small window shows only the video. The activity must allow it (<c>SupportsPictureInPicture = true</c> in its
/// <c>[Activity]</c> attribute); <see cref="WinFormsActivity"/> reports the changes.
/// </summary>
internal sealed class AndroidPictureInPicture : IPlatformPictureInPicture
{
    private readonly AndroidPlatform _platform;
    private bool _active;

    internal AndroidPictureInPicture(AndroidPlatform platform) => _platform = platform;

    /// <inheritdoc/>
    public event Action<bool>? Changed;

    /// <inheritdoc/>
    public bool IsSupported
        => AndroidDevice.SdkInt >= 26 && _platform.Activity.PackageManager?.HasSystemFeature(PackageManager.FeaturePictureInPicture) == true;

    /// <inheritdoc/>
    public bool IsActive => _active;

    /// <inheritdoc/>
    public bool Enter(Size aspectRatio)
    {
        if (!IsSupported)
        {
            return false;
        }

        // Android accepts ratios between 1:2.39 and 2.39:1.
        double ratio = Math.Clamp((double)aspectRatio.Width / Math.Max(1, aspectRatio.Height), 1 / 2.39, 2.39);
        Rational rational = new((int)Math.Round(ratio * 1000), 1000);
        Activity activity = _platform.Activity;
        bool entered = false;
        using ManualResetEventSlim done = new();
        activity.RunOnUiThread(() =>
        {
            try
            {
                PictureInPictureParams parameters = new PictureInPictureParams.Builder().SetAspectRatio(rational)!.Build()!;
                entered = activity.EnterPictureInPictureMode(parameters);
            }
            catch (Java.Lang.IllegalStateException)
            {
                // The activity does not support picture in picture (no SupportsPictureInPicture).
            }
            catch (Java.Lang.IllegalArgumentException)
            {
            }
            finally
            {
                done.Set();
            }
        });
        done.Wait(TimeSpan.FromSeconds(2));
        if (entered)
        {
            _active = true;
        }

        return entered;
    }

    /// <summary>The activity went into or left picture in picture (main thread): to the UI thread.</summary>
    internal void OnModeChanged(bool active)
    {
        _platform.Post(() =>
        {
            if (_active != active)
            {
                _active = active;
                Changed?.Invoke(active);
            }
        });
    }
}
