// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.iOS;
using Foundation;
using UIKit;
using WinFormsNT.Samples.iOS;

namespace GalleryMobile;

/// <summary>
///  The smoke run of drag and drop (the Drag and drop page): a drop of another app (text, an image and a file in
///  NSItemProviders made by UIKit) through the drop interaction's path, the items of a drag of this app (its own
///  NSItemProviders) loaded back by a drop, and a drag inside the app driven by touches (long press, move, release). A
///  script cannot make UIKit lift a drag in the simulator: the lift itself is not covered.
/// </summary>
internal static class DragDropSmoke
{
    internal static async Task RunAsync(Form main)
    {
        Smoke.Find<Button>(main, "Drag and drop ›").PerformClick();
        bool opened = await Smoke.WaitFor(() => System.Windows.Forms.Application.OpenForms.Cast<Form>().Any(f => f is DragDropPage), 3000);
        Smoke.Check(opened, "the Drag and drop page did not open");
        if (System.Windows.Forms.Application.OpenForms.Cast<Form>().FirstOrDefault(f => f is DragDropPage) is not DragDropPage page)
        {
            return;
        }

        await Smoke.Delay(600);
        Control zone = page.Controls.Find("DropZone", searchAllChildren: true)[0];
        Control card = page.Controls.Find("TextCard", searchAllChildren: true)[0];
        Point to = Smoke.Center(zone);
        Point from = new(to.X, Math.Max(0, to.Y - 200));
        Smoke.Log($"drag and drop: drop zone at {to}, text card at {Smoke.Center(card)}");

        // 1. Another app drops text, an image and a file (providers made by UIKit, as other apps' items are).
        string file = Path.Combine(Path.GetTempPath(), "smoke-dropped.pdf");
        File.WriteAllText(file, "%PDF-1.4 a dropped file");
        using UIImage image = UIImage.GetSystemImage("star.fill")!.ApplyTintColor(UIColor.SystemOrange, UIImageRenderingMode.AlwaysOriginal);
        NSItemProvider[] providers =
        [
            new NSItemProvider(new NSString("Text dropped by another app")),
            new NSItemProvider(image),
            // Apps that share files (Files, Mail) name the item; without a name UIKit calls it by its type
            // ("PDF document") on iOS 26, and so does the copy it hands to the drop.
            new NSItemProvider(NSUrl.FromFilename(file)) { SuggestedName = Path.GetFileName(file) },
        ];
        Smoke.Log($"provider types: {string.Join(" | ", providers.Select(p => string.Join(",", p.RegisteredTypeIdentifiers ?? [])))}");
        UIDropOperation proposal = Smoke.Platform.SimulateDrop(from, to, providers);
        Smoke.Check(proposal == UIDropOperation.Copy, $"the drop zone proposed {proposal} for another app's drag");
        bool dropped = await Smoke.WaitFor(() => page.LastDrop.Contains("Text dropped by another app", StringComparison.Ordinal), 5000);
        Smoke.Log($"external drop: {page.LastDrop.Replace('\n', ' ')}");
        Smoke.Check(dropped, "the text of another app's drop did not arrive");
        Smoke.Check(page.DroppedImage is not null, "the image of another app's drop did not arrive");
        Smoke.Check(page.LastDrop.Contains("smoke-dropped.pdf", StringComparison.Ordinal), "the file of another app's drop did not arrive");
        await Smoke.Shot("dragdrop-external", system: false);

        // 2. The items this app gives other apps: text, HTML and PNG representations, loaded back by a drop.
        using Bitmap bitmap = new(40, 30);
        using (Graphics g = Graphics.FromImage(bitmap))
        {
            g.Clear(Color.MediumSeaGreen);
        }

        using MemoryStream png = new();
        bitmap.Save(png, System.Drawing.Imaging.ImageFormat.Png);
        NSItemProvider[] own = IOSPlatform.CreateItemProviders(new PlatformDataContent { Text = "Round trip", Html = "<b>Round</b> trip", Png = png.ToArray() });
        Smoke.Log($"own item types: {string.Join(",", own[0].RegisteredTypeIdentifiers ?? [])}");
        Smoke.Platform.SimulateDrop(from, to, own);
        bool roundTrip = await Smoke.WaitFor(() => page.LastDrop.Contains("Round trip", StringComparison.Ordinal), 5000);
        Smoke.Log($"round trip: {page.LastDrop.Replace('\n', ' ')}");
        Smoke.Check(roundTrip && page.LastDrop.Contains("HTML", StringComparison.Ordinal) && page.DroppedImage?.Width == 40,
            "the text, HTML and image of this app's drag items did not come back");

        // 3. A drag inside the app: hold the text card, move to the drop zone, release.
        Smoke.Platform.SimulateDrag(Smoke.Center(card), to, holdMilliseconds: 700, moveMilliseconds: 500);
        bool inApp = await Smoke.WaitFor(() => page.LastDragResult is not null, 5000);
        Smoke.Log($"in-app drag: DoDragDrop returned {page.LastDragResult}; drop: {page.LastDrop.Replace('\n', ' ')}");
        Smoke.Check(inApp && page.LastDragResult == DragDropEffects.Copy, $"the drag inside the app returned {page.LastDragResult}");
        Smoke.Check(page.LastDrop.Contains(DragDropPage.CardText, StringComparison.Ordinal), "the text card was not dropped on the drop zone");
        Smoke.Check(!Smoke.Platform.IsDragging, "the drag did not end");
        await Smoke.Shot("dragdrop-in-app", system: false);

        page.Close();
        await Smoke.Delay(300);
    }
}
