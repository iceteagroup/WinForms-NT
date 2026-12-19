// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

namespace System.Windows.Forms;

#pragma warning disable format

/// <summary>
///  Specifies the display and layout information for text strings.
/// </summary>
[Flags]
public enum TextFormatFlags
{
    Bottom                              = 0x8,
    EndEllipsis                         = 0x8000,
    ExpandTabs                          = 0x40,
    ExternalLeading                     = 0x200,
    Default                             = default,
    HidePrefix                          = 0x100000,
    HorizontalCenter                    = 0x1,
    Internal                            = 0x1000,

    /// <remarks>
    ///  <para>This is the default.</para>
    /// </remarks>
    Left                                = 0x0,

    [Obsolete("ModifyString mutates strings and should be avoided. It will be blocked in a future release.")]
    ModifyString                        = 0x10000,
    NoClipping                          = 0x100,
    NoPrefix                            = 0x800,
    NoFullWidthCharacterBreak           = 0x80000,
    PathEllipsis                        = 0x4000,
    PrefixOnly                          = 0x200000,
    Right                               = 0x2,
    RightToLeft                         = 0x20000,
    SingleLine                          = 0x20,
    TextBoxControl                      = 0x2000,

    /// <remarks>
    ///  <para>This is the default.</para>
    /// </remarks>
    Top                                 = 0x0,

    VerticalCenter                      = 0x4,
    WordBreak                           = 0x10,
    WordEllipsis                        = 0x40000,

    /// The following flags are exclusive of TextRenderer (no Windows native flags)
    /// and apply to methods receiving a Graphics as the IDeviceContext object, and
    /// specify whether to reapply clipping and coordinate transformations to the hdc
    /// obtained from the Graphics object, which returns a clean hdc.
    ///
    /// These get stripped off by TextExtensions before we call DrawText or MeasureText
    /// (see: GdiUnsupportedFlagMask).

    PreserveGraphicsClipping            = 0x0100_0000,
    PreserveGraphicsTranslateTransform  = 0x0200_0000,

    /// <summary>
    ///  Adds padding related to the drawing binding box, computed according to the font size.
    ///  Match the System.Internal.GDI.TextPaddingOptions.
    /// </summary>
    GlyphOverhangPadding                = 0x0000_0000,
    NoPadding                           = 0x1000_0000,
    LeftAndRightPadding                 = 0x2000_0000
}

#pragma warning restore format
