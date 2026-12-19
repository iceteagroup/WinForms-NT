// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Drawing;

namespace System.Windows.Forms;

/// <summary>
///  Represents an icon that can be shown in the main area of a task dialog
///  (by setting the <see cref="TaskDialogPage.Icon"/> property) or in the
///  footnote of a task dialog (by setting the <see cref="TaskDialogFootnote.Icon"/>
///  property).
/// </summary>
/// <remarks>
///  <para>
///   The task dialog currently supports two icon types: Standard icons that are
///   stored in static fields of class <see cref="TaskDialogIcon"/>, and custom icons
///   created from an <see cref="Icon"/> instance (or an icon handle).
///  </para>
///  <para>
///   Some standard icons play a typical system sound when used as the main icon of
///   the task dialog.
///  </para>
///  <para>
///   Note that while a task dialog is shown, you can only update an icon if the
///   new icon is of the same type (standard icon or custom icon) as the previous
///   one.
///  </para>
/// </remarks>
public class TaskDialogIcon : IDisposable
{
#pragma warning disable IDE1006 // Naming Styles
    /// <summary>
    ///  Gets a standard <see cref="TaskDialogIcon"/> instance where the task dialog
    ///  does not display an icon.
    /// </summary>
    public static readonly TaskDialogIcon None = new(TaskDialogStandardIcon.None);

    /// <summary>
    ///  Gets a standard <see cref="TaskDialogIcon"/> instance where the task dialog
    ///  contains a symbol consisting of a lowercase letter i in a circle.
    /// </summary>
    public static readonly TaskDialogIcon Information = new(TaskDialogStandardIcon.Information);

    /// <summary>
    ///  Gets a standard <see cref="TaskDialogIcon"/> instance where the task dialog
    ///  contains an icon consisting of an exclamation point in a triangle with a yellow background.
    /// </summary>
    public static readonly TaskDialogIcon Warning = new(TaskDialogStandardIcon.Warning);

    /// <summary>
    ///  Gets a standard <see cref="TaskDialogIcon"/> instance where the task dialog
    ///  contains an icon consisting of white X in a circle with a red background.
    /// </summary>
    public static readonly TaskDialogIcon Error = new(TaskDialogStandardIcon.Error);

    /// <summary>
    ///  Gets a standard <see cref="TaskDialogIcon"/> instance where the task dialog
    ///  contains an icon consisting of an user account control (UAC) shield.
    /// </summary>
    public static readonly TaskDialogIcon Shield = new(TaskDialogStandardIcon.Shield);

    /// <summary>
    ///  Gets a standard <see cref="TaskDialogIcon"/> instance where the task dialog
    ///  contains an icon consisting of an user account control (UAC) shield and shows a blue bar around the icon.
    /// </summary>
    public static readonly TaskDialogIcon ShieldBlueBar = new(TaskDialogStandardIcon.ShieldBlueBar);

    /// <summary>
    ///  Gets a standard <see cref="TaskDialogIcon"/> instance where the task dialog
    ///  contains an icon consisting of an user account control (UAC) shield and shows a gray bar around the icon.
    /// </summary>
    public static readonly TaskDialogIcon ShieldGrayBar = new(TaskDialogStandardIcon.ShieldGrayBar);

    /// <summary>
    ///  Gets a standard <see cref="TaskDialogIcon"/> instance where the task dialog
    ///  contains an icon consisting of an exclamation point in a yellow shield and shows a yellow bar around the icon.
    /// </summary>
    public static readonly TaskDialogIcon ShieldWarningYellowBar = new(TaskDialogStandardIcon.ShieldWarningYellowBar);

    /// <summary>
    ///  Gets a standard <see cref="TaskDialogIcon"/> instance where the task dialog
    ///  contains an icon consisting of white X in a red shield and shows a red bar around the icon.
    /// </summary>
    public static readonly TaskDialogIcon ShieldErrorRedBar = new(TaskDialogStandardIcon.ShieldErrorRedBar);

    /// <summary>
    ///  Gets a standard <see cref="TaskDialogIcon"/> instance where the task dialog
    ///  contains an icon consisting of white tick in a green shield and shows a green bar around the icon.
    /// </summary>
    public static readonly TaskDialogIcon ShieldSuccessGreenBar = new(TaskDialogStandardIcon.ShieldSuccessGreenBar);
#pragma warning restore IDE1006

    private readonly TaskDialogStandardIcon? _standardIcon;
    private readonly Icon? _ownedIcon;
    private readonly Icon? _icon;
    private readonly Bitmap? _image;
    private readonly IntPtr? _iconHandle;

    /// <summary>
    ///  Initializes a new instance of the <see cref="TaskDialogIcon" /> class from a <see cref="Bitmap"/> instance.
    /// </summary>
    public TaskDialogIcon(Bitmap image)
    {
        // WinForms-NT: there are no icon handles; the dialog draws a copy of the bitmap.
        _image = new Bitmap(image.OrThrowIfNull());
    }

    /// <summary>
    ///  Initializes a new instance of the <see cref="TaskDialogIcon" /> class from an <see cref="Icon"/> instance.
    /// </summary>
    public TaskDialogIcon(Icon icon)
    {
        _icon = icon.OrThrowIfNull();
    }

    /// <summary>
    ///  Initializes a new instance of the <see cref="TaskDialogIcon" /> class from an icon handle.
    /// </summary>
    /// <remarks>
    ///  <para>WinForms-NT: icon handles only exist on Windows (<see cref="Icon.FromHandle(IntPtr)"/>); elsewhere the
    ///  dialog shows no icon.</para>
    /// </remarks>
    public TaskDialogIcon(IntPtr iconHandle)
    {
        _iconHandle = iconHandle;
        try
        {
            _ownedIcon = Icon.FromHandle(iconHandle);
        }
        catch (Exception ex) when (ex is PlatformNotSupportedException or ArgumentException)
        {
        }
    }

    private TaskDialogIcon(TaskDialogStandardIcon standardIcon)
    {
        _standardIcon = standardIcon;
    }

    /// <summary>
    ///  Releases all resources used by this <see cref="TaskDialogIcon"/>.
    /// </summary>
    public void Dispose()
    {
        _ownedIcon?.Dispose();
        _image?.Dispose();
    }

    /// <summary>
    ///  The icon handle (<c>HICON</c>) that is represented by this <see cref="TaskDialogIcon"/> instance.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    ///  This instance was not created using a constructor that takes an icon or icon handle.
    /// </exception>
    public IntPtr IconHandle => _iconHandle ?? _icon?.Handle ?? throw new InvalidOperationException();

    internal TaskDialogStandardIcon StandardIcon => _standardIcon ?? throw new InvalidOperationException();

    internal bool IsStandardIcon => _standardIcon is not null;

    internal bool IsHandleIcon => _iconHandle is not null || _icon is not null || _image is not null;

    /// <summary>The image to draw at <paramref name="size"/> (a new bitmap), or <see langword="null"/>.</summary>
    internal Bitmap? NTGetImage(int size)
    {
        if (_standardIcon is { } standard)
        {
            return TaskDialog.NTGetStandardIconImage(standard, size);
        }

        if (_image is not null)
        {
            return new Bitmap(_image, size, size);
        }

        Icon? icon = _icon ?? _ownedIcon;
        if (icon is null)
        {
            return null;
        }

        using Icon sized = new(icon, size, size);
        return sized.ToBitmap();
    }
}
