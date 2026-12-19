// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms.Devices;
using ZXing;
using ZXing.Common;

namespace GalleryMobile;

/// <summary>
///  The barcode decoder of the Android gallery: Android has no barcode reader without Google Play Services, so the
///  application plugs one into <see cref="DeviceBarcodeScanner.Decoder"/>. This one is an adapter over ZXing.Net (a
///  managed port of ZXing, Apache 2.0), a dependency of the sample only.
/// </summary>
internal sealed class ZXingBarcodeDecoder : IBarcodeDecoder
{
    private static readonly (System.Windows.Forms.Devices.BarcodeFormat Ours, ZXing.BarcodeFormat Theirs)[] s_formats =
    [
        (System.Windows.Forms.Devices.BarcodeFormat.QrCode, ZXing.BarcodeFormat.QR_CODE),
        (System.Windows.Forms.Devices.BarcodeFormat.DataMatrix, ZXing.BarcodeFormat.DATA_MATRIX),
        (System.Windows.Forms.Devices.BarcodeFormat.Aztec, ZXing.BarcodeFormat.AZTEC),
        (System.Windows.Forms.Devices.BarcodeFormat.Pdf417, ZXing.BarcodeFormat.PDF_417),
        (System.Windows.Forms.Devices.BarcodeFormat.Ean13, ZXing.BarcodeFormat.EAN_13),
        (System.Windows.Forms.Devices.BarcodeFormat.Ean8, ZXing.BarcodeFormat.EAN_8),
        (System.Windows.Forms.Devices.BarcodeFormat.UpcA, ZXing.BarcodeFormat.UPC_A),
        (System.Windows.Forms.Devices.BarcodeFormat.UpcE, ZXing.BarcodeFormat.UPC_E),
        (System.Windows.Forms.Devices.BarcodeFormat.Code128, ZXing.BarcodeFormat.CODE_128),
        (System.Windows.Forms.Devices.BarcodeFormat.Code39, ZXing.BarcodeFormat.CODE_39),
        (System.Windows.Forms.Devices.BarcodeFormat.Code93, ZXing.BarcodeFormat.CODE_93),
        (System.Windows.Forms.Devices.BarcodeFormat.Codabar, ZXing.BarcodeFormat.CODABAR),
        (System.Windows.Forms.Devices.BarcodeFormat.Itf, ZXing.BarcodeFormat.ITF),
    ];

    public BarcodeResult? Decode(BarcodeLuminanceImage image, System.Windows.Forms.Devices.BarcodeFormat formats)
    {
        List<ZXing.BarcodeFormat> possible = [];
        foreach ((System.Windows.Forms.Devices.BarcodeFormat ours, ZXing.BarcodeFormat theirs) in s_formats)
        {
            if ((formats & ours) != 0)
            {
                possible.Add(theirs);
            }
        }

        BarcodeReaderGeneric reader = new()
        {
            AutoRotate = true,
            Options = new DecodingOptions { PossibleFormats = possible, TryHarder = true },
        };

        // The luminance plane of a camera frame (or of a picture): PlanarYUVLuminanceSource reads the Y bytes in place.
        PlanarYUVLuminanceSource source = new(image.Luminance, image.RowStride, image.Height, 0, 0, image.Width, image.Height, false);
        Result? result = reader.Decode(source);
        if (result is null)
        {
            return null;
        }

        System.Windows.Forms.Devices.BarcodeFormat format = System.Windows.Forms.Devices.BarcodeFormat.None;
        foreach ((System.Windows.Forms.Devices.BarcodeFormat ours, ZXing.BarcodeFormat theirs) in s_formats)
        {
            if (theirs == result.BarcodeFormat)
            {
                format = ours;
            }
        }

        return new BarcodeResult(result.Text, format, result.RawBytes);
    }
}

/// <summary>Creates QR code pictures for the Device page (ZXing.Net's encoder).</summary>
internal static class GalleryBarcodes
{
    /// <summary>The decoder to register (<see cref="DeviceBarcodeScanner.Decoder"/>).</summary>
    internal static IBarcodeDecoder? Decoder { get; } = new ZXingBarcodeDecoder();

    /// <summary>Writes a QR code of <paramref name="text"/> as a PNG file (black modules on white, with a quiet zone).</summary>
    internal static void CreateQrPng(string text, string path, int size = 360)
    {
        BitMatrix matrix = new ZXing.QrCode.QRCodeWriter().encode(text, ZXing.BarcodeFormat.QR_CODE, size, size);
        using Bitmap bitmap = new(matrix.Width, matrix.Height);
        using (Graphics g = Graphics.FromImage(bitmap))
        {
            g.Clear(Color.White);
            for (int y = 0; y < matrix.Height; y++)
            {
                // One rectangle per run of dark modules.
                for (int x = 0; x < matrix.Width;)
                {
                    if (!matrix[x, y])
                    {
                        x++;
                        continue;
                    }

                    int start = x;
                    while (x < matrix.Width && matrix[x, y])
                    {
                        x++;
                    }

                    g.FillRectangle(Brushes.Black, start, y, x - start, 1);
                }
            }
        }

        bitmap.Save(path, System.Drawing.Imaging.ImageFormat.Png);
    }
}
