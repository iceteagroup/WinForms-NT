// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms.Rendering.Button;

namespace System.Windows.Forms;

// The .NET 11 modern combo box (VisualStylesMode.Net11): the metrics of ComboBox.Modern.cs and the painting of
// ComboBox.ModernComboAdapter.cs. NT: the combo box is managed, so there is no native baseline to capture and adjust:
// the layout (NTButtonRectangle, NTEditRectangle) uses the modern metrics directly, and the colors come from the
// theme (field and accent colors, dark mode, the "Field.*" palette).
public partial class ComboBox
{
    /// <summary>Whether the modern field is drawn (Net11 or later; FlatStyle.System stays native).</summary>
    internal bool UsesModernComboAdapter
        => EffectiveVisualStylesMode >= VisualStylesMode.Net11
            && FlatStyle != FlatStyle.System;

    private int ModernPreferredHeight
    {
        get
        {
            // An owner-drawn combo box with the default item height is as high as the others (dotnet/winforms#15538).
            if (DrawMode != DrawMode.Normal && ItemHeight != FontHeight + 2)
            {
                return ItemHeight
                    + (2 * SystemInformation.FixedFrameBorderSize.Height);
            }

            SystemVisualSettings settings = Application.SystemVisualSettings;

            return ModernControlVisualStyles.GetSingleLineTextBoxPreferredHeight(
                fontHeight: FontHeight,
                borderStyle: BorderStyle.Fixed3D,
                focusBorderMetrics: settings.FocusBorderMetrics,
                textScaleFactor: settings.TextScaleFactor,
                deviceDpi: DeviceDpiInternal);
        }
    }

    /// <summary>The width of the modern drop-down button: the scroll bar arrow width plus the extra width.</summary>
    private int ModernButtonWidth
        => SystemInformation.GetHorizontalScrollBarArrowWidthForDpi(DeviceDpiInternal)
            + ScaleHelper.ScaleToDpi(ModernControlVisualStyles.ComboBoxButtonExtraWidth, DeviceDpiInternal);

    private Padding GetModernChromeInsets()
    {
        // Keep only horizontal insets for rounded-corner arc clearance. Vertical insets stay zero
        // so the edit keeps its full text height.
        int horizontalInset = ScaleHelper.ScaleToDpi(
            ModernControlVisualStyles.BorderThickness
                + ModernControlVisualStyles.ComboBoxStyleInset
                + ModernControlVisualStyles.ComboBoxFieldArcClearance,
            DeviceDpiInternal);

        return new Padding(
            left: horizontalInset,
            top: 0,
            right: horizontalInset,
            bottom: 0);
    }

    private Padding GetModernFieldPadding()
    {
        Padding horizontalSource = GetModernChromeInsets();

        if (DropDownStyle == ComboBoxStyle.DropDownList)
        {
            int verticalInset = ScaleHelper.ScaleToDpi(
                ModernControlVisualStyles.BorderThickness,
                DeviceDpiInternal);

            return new Padding(
                left: horizontalSource.Left + Padding.Left,
                top: verticalInset + Padding.Top,
                right: horizontalSource.Right + Padding.Right,
                bottom: verticalInset + Padding.Bottom);
        }

        SystemVisualSettings settings = Application.SystemVisualSettings;

        int styleInset = ScaleHelper.ScaleToDpi(
            ModernControlVisualStyles.ComboBoxStyleInset,
            DeviceDpiInternal);

        // Editable DropDown / Simple keep the classic-derived vertical model so the edit text metrics
        // remain stable. Horizontal clearance uses minimal modern inset.
        Padding verticalSource = ModernControlVisualStyles.GetFieldPadding(
            BorderStyle.Fixed3D,
            Padding + new Padding(styleInset),
            settings.FocusBorderMetrics,
            settings.TextScaleFactor,
            DeviceDpiInternal);

        return new Padding(
            left: horizontalSource.Left + Padding.Left,
            top: verticalSource.Top,
            right: horizontalSource.Right + Padding.Right,
            bottom: verticalSource.Bottom);
    }

    /// <summary>The modern drop-down button: the full height of the field at the trailing edge.</summary>
    private Rectangle ModernButtonRectangle
    {
        get
        {
            Rectangle client = ClientRectangle;
            int buttonWidth = Math.Min(ModernButtonWidth, client.Width);
            return new Rectangle(
                RightToLeft == RightToLeft.Yes ? client.Left : Math.Max(client.Left, client.Right - buttonWidth),
                client.Top,
                buttonWidth,
                client.Height);
        }
    }

    /// <summary>The edit field (or the selected item of a drop-down list) inside the modern field padding.</summary>
    private Rectangle ModernEditRectangle
    {
        get
        {
            Rectangle client = DropDownStyle == ComboBoxStyle.Simple
                ? new Rectangle(0, 0, ClientSize.Width, NTSimpleEditHeight)
                : ClientRectangle;
            Padding padding = GetModernFieldPadding();
            Rectangle button = DropDownStyle == ComboBoxStyle.Simple ? Rectangle.Empty : ModernButtonRectangle;
            int left = RightToLeft == RightToLeft.Yes && !button.IsEmpty ? button.Right + padding.Left : client.Left + padding.Left;
            int right = RightToLeft == RightToLeft.Yes || button.IsEmpty ? client.Right - padding.Right : button.Left - padding.Right;
            return new Rectangle(
                left,
                client.Top + padding.Top,
                Math.Max(0, right - left),
                Math.Max(0, client.Height - padding.Vertical));
        }
    }

    /// <summary>
    ///  Paints the modern field: the surface, the selected item of a drop-down list or the edit, the drop-down button
    ///  with its chevron and the frame of the flat style (ModernComboAdapter.DrawFlatCombo).
    /// </summary>
    private void NTPaintModern(Graphics graphics, Rectangle clip)
    {
        Rectangle clientBounds = ClientRectangle;
        if (DropDownStyle == ComboBoxStyle.Simple)
        {
            clientBounds.Height = Math.Min(clientBounds.Height, NTSimpleEditHeight);
        }

        if (clientBounds.Width <= 1 || clientBounds.Height <= 1)
        {
            return;
        }

        Rectangle borderBounds = clientBounds;
        borderBounds.Width--;
        borderBounds.Height--;

        GraphicsState state = graphics.Save();
        if (FlatStyle != FlatStyle.Flat)
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
        }

        // NT: the parent shows in the rounded corners, and the field (surface, text and button) is clipped to the
        // rounded shape, instead of cutting the corners out of a rectangular field afterwards.
        using GraphicsPath fieldPath = FlatStyle == FlatStyle.Flat ? new() : CreateModernFieldPath(borderBounds);
        if (FlatStyle == FlatStyle.Flat)
        {
            fieldPath.AddRectangle(clientBounds);
        }
        else
        {
            ParentBackgroundRenderer.Paint(this, graphics, clientBounds, ParentInternal?.BackColor ?? SystemColors.Control);
        }

        GraphicsState fieldState = graphics.Save();
        graphics.SetClip(fieldPath, CombineMode.Intersect);
        if (DropDownStyle != ComboBoxStyle.DropDownList || DrawMode == DrawMode.Normal)
        {
            graphics.FillRectangle(NTThemeBrushes.Brush(GetModernFieldColor()), clientBounds);
        }

        if (DropDownStyle == ComboBoxStyle.DropDownList)
        {
            if (DrawMode == DrawMode.Normal)
            {
                DrawModernDropDownListText(graphics, clientBounds);
            }
            else
            {
                NTPaintSelectedItem(graphics);
            }
        }
        else
        {
            graphics.SmoothingMode = SmoothingMode.None;
            NTPaintEdit(graphics, clip);
        }

        DrawModernDropDownButton(graphics);
        graphics.Restore(fieldState);

        switch (FlatStyle)
        {
            case FlatStyle.Flat:
                if (borderBounds.Width > 0 && borderBounds.Height > 0)
                {
                    graphics.DrawRectangle(NTThemeBrushes.Pen(GetModernBorderColor(useAccent: false), GetModernBorderThickness()), borderBounds);
                }

                break;
            case FlatStyle.Popup:
                DrawModernRoundedBorder(graphics, borderBounds, GetModernBorderColor(useAccent: true));
                break;
            default:
                DrawModernRoundedBorder(graphics, borderBounds, GetModernBorderColor(useAccent: false));
                break;
        }

        graphics.Restore(state);
    }

    private void DrawModernDropDownButton(Graphics graphics)
    {
        if (DropDownStyle == ComboBoxStyle.Simple)
        {
            return;
        }

        Rectangle buttonBounds = ModernButtonRectangle;
        Color accent = Application.SystemVisualSettings.AccentColor;
        Color background = NTTheme.Get(KnownColor.Window);
        Color buttonColor = _ntButtonPressed || _ntDroppedDown
            ? PopupButtonColorMath.Blend(background, accent, 0.24f)
            : MouseIsOver || ContainsFocus
                ? PopupButtonColorMath.Blend(background, accent, 0.12f)
                : PopupButtonColorMath.TowardsContrast(background, 0.035f);

        if (!Enabled)
        {
            buttonColor = NTTheme.Resolve(ModernControlColorMath.GetDisabledSurfaceColor());
        }

        graphics.FillRectangle(NTThemeBrushes.Brush(buttonColor), buttonBounds);

        Color chevronColor = Enabled
            ? PopupButtonColorMath.GetReadableForeColor(buttonColor)
            : ModernControlColorMath.GetDisabledForeColor(buttonColor);
        int halfWidth = Math.Max(2, ScaleHelper.ScaleToDpi(3, DeviceDpiInternal));
        int halfHeight = Math.Max(1, ScaleHelper.ScaleToDpi(2, DeviceDpiInternal));
        int stroke = Math.Max(1, ScaleHelper.ScaleToDpi(ModernControlVisualStyles.BorderThickness, DeviceDpiInternal));
        Point center = new(
            buttonBounds.Left + (buttonBounds.Width / 2),
            buttonBounds.Top + (buttonBounds.Height / 2));
        Point[] points =
        [
            new(center.X - halfWidth, center.Y - halfHeight),
            new(center.X, center.Y + halfHeight),
            new(center.X + halfWidth, center.Y - halfHeight)
        ];
        graphics.DrawLines(NTThemeBrushes.Pen(chevronColor, stroke), points);
    }

    private void DrawModernDropDownListText(Graphics graphics, Rectangle clientBounds)
    {
        Rectangle buttonBounds = ModernButtonRectangle;
        Rectangle selectionBounds = clientBounds;
        if (RightToLeft == RightToLeft.Yes)
        {
            selectionBounds.X = buttonBounds.Right;
            selectionBounds.Width = Math.Max(0, clientBounds.Right - selectionBounds.X);
        }
        else
        {
            selectionBounds.Width = Math.Max(0, buttonBounds.Left - clientBounds.Left);
        }

        bool drawFocusedSelection = ContainsFocus && !_ntDroppedDown && Enabled;
        Color background = drawFocusedSelection
            ? NTTheme.Get(KnownColor.Highlight)
            : GetModernFieldColor();
        graphics.FillRectangle(NTThemeBrushes.Brush(background), selectionBounds);

        Rectangle textBounds = ModernEditRectangle;
        string text = Text;
        if (textBounds.Width <= 0 || textBounds.Height <= 0 || string.IsNullOrEmpty(text))
        {
            return;
        }

        Color textColor = drawFocusedSelection
            ? NTTheme.Get(KnownColor.HighlightText)
            : Enabled
                ? NTTheme.Resolve(ForeColor)
                : ModernControlColorMath.GetDisabledForeColor(background);

        TextFormatFlags flags = TextFormatFlags.SingleLine
            | TextFormatFlags.VerticalCenter
            | TextFormatFlags.EndEllipsis
            | TextFormatFlags.NoPrefix
            | TextFormatFlags.PreserveGraphicsClipping
            | TextFormatFlags.PreserveGraphicsTranslateTransform;
        if (RightToLeft == RightToLeft.Yes)
        {
            flags |= TextFormatFlags.Right | TextFormatFlags.RightToLeft;
        }

        TextRenderer.DrawText(graphics, text, Font, textBounds, textColor, background, flags);
        if (drawFocusedSelection && ShowFocusCues)
        {
            ControlPaint.DrawFocusRectangle(graphics, textBounds, textColor, background);
        }
    }

    private void DrawModernRoundedBorder(Graphics graphics, Rectangle bounds, Color borderColor)
    {
        using GraphicsPath path = CreateModernFieldPath(bounds);
        graphics.DrawPath(NTThemeBrushes.Pen(borderColor, GetModernBorderThickness()), path);
    }

    private Color GetModernBorderColor(bool useAccent)
    {
        if (!Enabled)
        {
            return ModernControlColorMath.GetDisabledBorderColor();
        }

        // Use a subdued field-derived stroke for the idle modern border.
        return useAccent
            ? Application.SystemVisualSettings.AccentColor
            : ModernControlColorMath.GetFieldStrokeStrong(GetModernFieldColor(), NTTheme.IsDark);
    }

    private int GetModernBorderThickness()
        => Math.Max(1, ScaleHelper.ScaleToDpi(ModernControlVisualStyles.BorderThickness, DeviceDpiInternal));

    private GraphicsPath CreateModernFieldPath(Rectangle bounds)
    {
        GraphicsPath path = new();
        int radius = Math.Clamp(
            ScaleHelper.ScaleToDpi(ModernControlVisualStyles.FieldCornerRadius, DeviceDpiInternal),
            1,
            Math.Max(1, Math.Min(bounds.Width, bounds.Height)));
        path.AddRoundedRectangle(bounds, new Size(radius, radius));
        return path;
    }

    /// <summary>
    ///  The field surface. A disabled ComboBox does not honor user-set <see cref="Control.BackColor"/> values and
    ///  uses the shared modern disabled surface instead.
    /// </summary>
    private Color GetModernFieldColor()
    {
        if (!Enabled)
        {
            return NTTheme.Resolve(ModernControlColorMath.GetDisabledSurfaceColor());
        }

        Color back = NTTheme.Resolve(BackColor);
        return back.A == byte.MaxValue
            ? back
            : NTTheme.Resolve(ParentInternal?.BackColor ?? SystemColors.Window);
    }

    /// <inheritdoc/>
    /// <remarks>
    ///  <para>
    ///   Net11 and later share ComboBox field metrics: crossing the modern/classic boundary changes the height and
    ///   the layout of the field. Modern-to-modern transitions only repaint. <see cref="FlatStyle.System"/> keeps
    ///   its look.
    ///  </para>
    /// </remarks>
    protected override VisualStylesModeChangeImpact GetVisualStylesModeChangeImpact(
        VisualStylesMode oldMode,
        VisualStylesMode newMode)
    {
        if (FlatStyle == FlatStyle.System)
        {
            return VisualStylesModeChangeImpact.None;
        }

        bool oldUsesModernMetrics = oldMode >= VisualStylesMode.Net11;
        bool newUsesModernMetrics = newMode >= VisualStylesMode.Net11;

        return oldUsesModernMetrics != newUsesModernMetrics
            ? VisualStylesModeChangeImpact.Metrics
            : VisualStylesModeChangeImpact.Repaint;
    }

    /// <inheritdoc/>
    protected override void OnVisualStylesModeChanged(EventArgs e)
    {
        Properties.RemoveValue(s_propFlatComboAdapter);
        ResetHeightCache();
        base.OnVisualStylesModeChanged(e);
        NTUpdateHeight();
        NTLayout();
        Invalidate();
    }
}
