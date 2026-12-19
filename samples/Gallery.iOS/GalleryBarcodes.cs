// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
using System.Runtime.InteropServices;
using System.Windows.Forms.Devices;
using CoreGraphics;
using CoreImage;
using Foundation;
using UIKit;

namespace GalleryMobile;

/// <summary>QR code pictures for the Device page (Core Image's QR generator); iOS reads codes with the system, no decoder.</summary>
internal static class GalleryBarcodes
{
    /// <summary>No application decoder: iOS reads codes with AVFoundation and Vision.</summary>
    internal static IBarcodeDecoder? Decoder => null;

    /// <summary>Writes a QR code of <paramref name="text"/> as a PNG file (black modules on white, with a quiet zone).</summary>
    internal static void CreateQrPng(string text, string path, int size = 360)
    {
        using CIFilter filter = CIFilter.FromName("CIQRCodeGenerator")!;
        filter.SetValueForKey(NSData.FromString(text, NSStringEncoding.UTF8), new NSString("inputMessage"));
        filter.SetValueForKey(new NSString("M"), new NSString("inputCorrectionLevel"));
        CIImage code = filter.OutputImage!;
        double scale = Math.Floor(size / (double)code.Extent.Width);
        CIImage scaled = code.ImageByApplyingTransform(CGAffineTransform.MakeScale((NFloat)scale, (NFloat)scale));
        using CIContext context = CIContext.Create();
        using CGImage image = context.CreateCGImage(scaled, scaled.Extent)!;

        // A white margin of a tenth of the size (the quiet zone).
        double margin = size / 10.0;
        CGSize canvas = new(image.Width + 2 * margin, image.Height + 2 * margin);
        UIGraphicsImageRenderer renderer = new(canvas, new UIGraphicsImageRendererFormat { Scale = 1, Opaque = true });
        UIImage png = renderer.CreateImage(c =>
        {
            UIColor.White.SetFill();
            c.FillRect(new CGRect(0, 0, canvas.Width, canvas.Height));
            UIImage qr = new(image);
            qr.Draw(new CGRect(margin, margin, image.Width, image.Height));
        });
        png.AsPNG()!.Save(path, atomically: true);
    }
}
