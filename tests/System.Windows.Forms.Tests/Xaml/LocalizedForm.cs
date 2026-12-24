// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#pragma warning disable CS0169, CS0649, IDE0051 // The fields are assigned by XamlLoader.

namespace System.Windows.Forms.Tests.Xaml.Design;

/// <summary>
///  <see cref="Localization.LocalizedForm"/> designed in XAML with x:Localizable, with a copy of its resources.
/// </summary>
public class LocalizedForm : Form
{
    private Label? labelName;
    private TextBox? textName;
    private CheckBox? checkNewsletter;
    private GroupBox? groupPayment;
    private RadioButton? radioInvoice;
    private RadioButton? radioCard;
    private Button? buttonOK;
    private Button? buttonCancel;

    public LocalizedForm()
    {
        XamlLoader.Load(this, typeof(LocalizedForm));
    }
}
