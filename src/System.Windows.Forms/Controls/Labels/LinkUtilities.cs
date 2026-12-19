// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Drawing;
using System.Globalization;

namespace System.Windows.Forms;

internal static class LinkUtilities
{
    // IE fonts and colors
    private static Color s_ielinkColor = Color.Empty;
    private static Color s_ieactiveLinkColor = Color.Empty;
    private static Color s_ievisitedLinkColor = Color.Empty;

    private const string IESettingsRegPath = "Software\\Microsoft\\Internet Explorer\\Settings";
    public const string IEMainRegPath = "Software\\Microsoft\\Internet Explorer\\Main";
    private const string IEAnchorColor = "Anchor Color";
    private const string IEAnchorColorVisited = "Anchor Color Visited";
    private const string IEAnchorColorHover = "Anchor Color Hover";

    /// <summary>
    ///  Retrieves a named IE color from the registry. There are constants at the top
    ///  of this file of the valid names to retrieve.
    /// </summary>
    private static Color GetIEColor(string name)
    {
        // NT: no Internet Explorer settings in the registry: the IE defaults.
        if (string.Equals(name, IEAnchorColor, StringComparison.OrdinalIgnoreCase))
        {
            return Color.Blue;
        }
        else if (string.Equals(name, IEAnchorColorVisited, StringComparison.OrdinalIgnoreCase))
        {
            return Color.Purple;
        }
        else if (string.Equals(name, IEAnchorColorHover, StringComparison.OrdinalIgnoreCase))
        {
            return Color.Red;
        }
        else
        {
            return Color.Red;
        }
    }

    public static Color IELinkColor
    {
        get
        {
            if (s_ielinkColor.IsEmpty)
            {
                s_ielinkColor = GetIEColor(IEAnchorColor);
            }

            return s_ielinkColor;
        }
    }

    public static Color IEActiveLinkColor
    {
        get
        {
            if (s_ieactiveLinkColor.IsEmpty)
            {
                s_ieactiveLinkColor = GetIEColor(IEAnchorColorHover);
            }

            return s_ieactiveLinkColor;
        }
    }

    public static Color IEVisitedLinkColor
    {
        get
        {
            if (s_ievisitedLinkColor.IsEmpty)
            {
                s_ievisitedLinkColor = GetIEColor(IEAnchorColorVisited);
            }

            return s_ievisitedLinkColor;
        }
    }

    /// <summary>
    ///  NT: whether the default link colors are those of dark backgrounds: dark mode (<see cref="Application.SetColorMode"/>)
    ///  or a dark theme (<see cref="Application.SetTheme(string)"/>). With a dark theme alone, the links were the blue and
    ///  purple of Internet Explorer on the dark background, hard to read.
    /// </summary>
    internal static bool NTDarkLinks => Application.IsDarkModeEnabled || NTTheme.IsDark;

    /// <summary>
    ///  Gets a light blue link color suitable for dark mode backgrounds.
    /// </summary>
    public static Color DarkModeLinkColor => Color.FromArgb(102, 178, 255);

    /// <summary>
    ///  Gets a light red active link color suitable for dark mode backgrounds.
    /// </summary>
    public static Color DarkModeActiveLinkColor => Color.FromArgb(255, 128, 128);

    /// <summary>
    ///  Gets a light purple visited link color suitable for dark mode backgrounds.
    /// </summary>
    public static Color DarkModeVisitedLinkColor => Color.FromArgb(200, 162, 255);

    /// Produces a color for visited links using SystemColors
    public static Color GetVisitedLinkColor()
    {
        int r = (SystemColors.Window.R + SystemColors.WindowText.R + 1) / 2;
        int g = SystemColors.WindowText.G;
        int b = (SystemColors.Window.B + SystemColors.WindowText.B + 1) / 2;

        return Color.FromArgb(r, g, b);
    }

    /// <summary>
    ///  Retrieves the IE settings for link behavior from the registry.
    /// </summary>
    public static LinkBehavior GetIELinkBehavior()
    {
        // NT: no Internet Explorer settings in the registry ("Anchor Underline"): the IE default.
        return LinkBehavior.AlwaysUnderline;
    }

    public static void EnsureLinkFonts(
        Font baseFont,
        LinkBehavior link,
        [AllowNull] ref Font linkFont,
        [AllowNull] ref Font hoverLinkFont)
    {
        if (linkFont is not null && hoverLinkFont is not null)
        {
            return;
        }

        bool underlineLink = true;
        bool underlineHover = true;

        if (link == LinkBehavior.SystemDefault)
        {
            link = GetIELinkBehavior();
        }

        switch (link)
        {
            case LinkBehavior.AlwaysUnderline:
                underlineLink = true;
                underlineHover = true;
                break;
            case LinkBehavior.HoverUnderline:
                underlineLink = false;
                underlineHover = true;
                break;
            case LinkBehavior.NeverUnderline:
                underlineLink = false;
                underlineHover = false;
                break;
        }

        Font f = baseFont;

        // We optimize for the "same" value (never & always) to avoid creating an extra font object.
        if (underlineHover == underlineLink)
        {
            FontStyle style = f.Style;
            if (underlineHover)
            {
                style |= FontStyle.Underline;
            }
            else
            {
                style &= ~FontStyle.Underline;
            }

            hoverLinkFont = new Font(f, style);
            linkFont = hoverLinkFont;
        }
        else
        {
            FontStyle hoverStyle = f.Style;
            if (underlineHover)
            {
                hoverStyle |= FontStyle.Underline;
            }
            else
            {
                hoverStyle &= ~FontStyle.Underline;
            }

            hoverLinkFont = new Font(f, hoverStyle);

            FontStyle linkStyle = f.Style;
            if (underlineLink)
            {
                linkStyle |= FontStyle.Underline;
            }
            else
            {
                linkStyle &= ~FontStyle.Underline;
            }

            linkFont = new Font(f, linkStyle);
        }
    }
}
