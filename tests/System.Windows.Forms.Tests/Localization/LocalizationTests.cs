// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing.Printing;
using System.Globalization;

namespace System.Windows.Forms.Tests.Localization;

/// <summary>
///  End to end: a form localized with the designer's resources (satellite assemblies of the application) and the
///  built-in dialogs (satellite assemblies of System.Windows.Forms) in German and Arabic. The screenshots are saved
///  under bin/.../screenshots/localization-*.png.
/// </summary>
public class LocalizationTests : HeadlessTest
{
    private static IDisposable UseCulture(string name)
    {
        CultureInfo ui = CultureInfo.CurrentUICulture;
        CultureInfo culture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentUICulture = CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(name);
        return new Restore(() =>
        {
            CultureInfo.CurrentUICulture = ui;
            CultureInfo.CurrentCulture = culture;
        });
    }

    private sealed class Restore(Action action) : IDisposable
    {
        public void Dispose() => action();
    }

    private static LocalizedForm ShowForm()
    {
        LocalizedForm form = new() { StartPosition = FormStartPosition.Manual, Location = new Point(40, 40) };
        form.Show();
        DoEvents();
        return form;
    }

    [Fact]
    public void LocalizedForm_English_IsTheNeutralResources()
    {
        using IDisposable culture = UseCulture("en-US");
        using LocalizedForm form = ShowForm();
        Snapshot(form, "localization-form-en");
        Assert.Equal("Customer", form.Text);
        Assert.Equal("&Name:", form.LabelName.Text);
        Assert.Equal("Cancel", form.ButtonCancel.Text);
        Assert.Equal(new Size(400, 208), form.ClientSize);
        Assert.Equal(RightToLeft.No, form.RightToLeft);
    }

    [Fact]
    public void LocalizedForm_German_HasGermanTextsAndLayout()
    {
        using IDisposable culture = UseCulture("de-DE");
        using LocalizedForm form = ShowForm();
        Snapshot(form, "localization-form-de");
        Assert.Equal("Kunde", form.Text);
        Assert.Equal("Kunden&name:", form.LabelName.Text);
        Assert.Equal("&Newsletter abonnieren", form.CheckNewsletter.Text);
        Assert.Equal("Zahlungsart", form.GroupPayment.Text);
        Assert.Equal("Auf &Rechnung", form.RadioInvoice.Text);
        Assert.Equal("Abbrechen", form.ButtonCancel.Text);

        // The German layout: a wider form and wider buttons; the values the culture file does not set are the neutral ones.
        Assert.Equal(new Size(460, 208), form.ClientSize);
        Assert.Equal(new Rectangle(358, 170, 90, 26), form.ButtonCancel.Bounds);
        Assert.Equal(new Point(130, 12), form.TextName.Location);
        Assert.Equal(new Point(12, 74), form.GroupPayment.Location);
        Assert.True(form.CheckNewsletter.Right <= form.ClientSize.Width);
    }

    [Fact]
    public void LocalizedForm_Arabic_IsRightToLeftAndMirrored()
    {
        using IDisposable culture = UseCulture("ar-SA");
        using LocalizedForm form = ShowForm();
        Snapshot(form, "localization-form-ar");
        Assert.Equal("العميل", form.Text);
        Assert.Equal("إلغاء", form.ButtonCancel.Text);
        Assert.Equal(RightToLeft.Yes, form.RightToLeft);
        Assert.True(form.RightToLeftLayout);

        // The children inherit right to left; with RightToLeftLayout the form is mirrored (the label that is at the left
        // in English is drawn at the right: see the screenshot).
        Assert.Equal(RightToLeft.Yes, form.ButtonOK.RightToLeft);
        Assert.Equal(RightToLeft.Yes, form.RadioCard.RightToLeft);
        Assert.True(form.IsMirrored);
    }

    [Fact]
    public void BuiltInDialogs_German()
    {
        using IDisposable culture = UseCulture("de-DE");
        using Form owner = new() { Text = "Besitzer", ClientSize = new Size(600, 400), StartPosition = FormStartPosition.Manual, Location = new Point(20, 20) };
        owner.Show();
        DoEvents();

        // MessageBox: the buttons of the German Windows message box.
        string[] buttons = [];
        void OnMessageBox(object? sender, NTMessageBoxForm form) => form.Shown += (s, e) => form.BeginInvoke(() =>
        {
            Snapshot(form, "localization-messagebox-de");
            buttons = [.. form.Controls.OfType<Button>().Select(b => b.Text)];
            form.DialogResult = DialogResult.Cancel;
        });
        MessageBox.NTShowing += OnMessageBox;
        try
        {
            MessageBox.Show(owner, "Möchten Sie die Änderungen speichern?", "Kunde", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
        }
        finally
        {
            MessageBox.NTShowing -= OnMessageBox;
        }

        Assert.Contains("&Ja", buttons);
        Assert.Contains("&Nein", buttons);
        Assert.Contains("Abbrechen", buttons);

        // The file dialog.
        string folder = Path.Combine(Path.GetTempPath(), $"winforms-nt-localization-{Environment.ProcessId}");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "Rechnung.txt"), "1");
        File.WriteAllText(Path.Combine(folder, "Angebot.pdf"), "2");
        List<string> fileTexts = [];
        using (OpenFileDialog open = new() { InitialDirectory = folder, Filter = "Textdateien (*.txt)|*.txt|Alle Dateien (*.*)|*.*", FilterIndex = 2 })
        {
            fileTexts = Collect(() => open.ShowDialog(owner), "localization-openfiledialog-de");
        }

        Assert.Contains("Öffnen", fileTexts);
        Assert.Contains("Datei&name:", fileTexts);
        Assert.Contains("Bearbeitungsdatum", fileTexts); // The Wisej.NET translation.

        // The print dialog (the virtual printers of WinForms-NT).
        PrintingBackend.Register(new NTPrintingBackend());
        using PrintDocument document = new();
        document.PrinterSettings.PrinterName = NTPrintingBackend.PdfPrinterName;
        List<string> printTexts;
        using (PrintDialog print = new() { Document = document, AllowSomePages = true, UseEXDialog = true })
        {
            printTexts = Collect(() => print.ShowDialog(owner), "localization-printdialog-de");
        }

        Assert.Contains("Drucken", printTexts);
        Assert.Contains("Druckbereich", printTexts);
        Assert.Contains("Exemplare", printTexts);
        Assert.Contains("Bereit", printTexts);

        // The other dialogs, for the screenshots (their texts are checked by the pseudo-localization test).
        using (PageSetupDialog setup = new() { Document = document })
        {
            Assert.Contains("Seite einrichten", Collect(() => setup.ShowDialog(owner), "localization-pagesetupdialog-de"));
        }

        using (FontDialog font = new() { ShowColor = true, ShowApply = true })
        {
            Assert.Contains("Schriftart", Collect(() => font.ShowDialog(owner), "localization-fontdialog-de"));
        }

        using (ColorDialog color = new() { FullOpen = true })
        {
            Assert.Contains("Farbe", Collect(() => color.ShowDialog(owner), "localization-colordialog-de"));
        }
    }

    /// <summary>Shows a common dialog, saves its screenshot and its texts, and cancels it.</summary>
    private static List<string> Collect(Action show, string screenshot)
    {
        List<string> texts = [];
        void OnCommon(object? sender, Form form) => form.Shown += (s, e) => form.BeginInvoke(() =>
        {
            DoEvents();
            Snapshot(form, screenshot);
            texts.Add(form.Text);
            AddTexts(form, texts);
            form.DialogResult = DialogResult.Cancel;
        });
        CommonDialog.NTShowing += OnCommon;
        try
        {
            show();
        }
        finally
        {
            CommonDialog.NTShowing -= OnCommon;
        }

        return texts;
    }

    private static void AddTexts(Control control, List<string> texts)
    {
        foreach (Control child in control.Controls)
        {
            texts.Add(child.Text);
            if (child is ListView list)
            {
                texts.AddRange(list.Columns.Cast<ColumnHeader>().Select(c => c.Text));
            }

            AddTexts(child, texts);
        }
    }
}
