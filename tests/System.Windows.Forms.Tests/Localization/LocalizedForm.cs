// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;

namespace System.Windows.Forms.Tests.Localization;

/// <summary>
///  A form as the Windows Forms designer writes it with Localizable = true: every localizable property comes from
///  LocalizedForm.resx and its culture files (LocalizedForm.de.resx, LocalizedForm.ar.resx) through
///  <see cref="ComponentResourceManager.ApplyResources(object, string)"/>; the satellite assemblies
///  de/System.Windows.Forms.Tests.resources.dll and ar/... hold the translations, the German layout (wider controls)
///  and the Arabic right-to-left settings.
/// </summary>
public class LocalizedForm : Form
{
    public LocalizedForm()
    {
        InitializeComponent();
    }

    internal Label LabelName { get; private set; } = null!;

    internal TextBox TextName { get; private set; } = null!;

    internal CheckBox CheckNewsletter { get; private set; } = null!;

    internal GroupBox GroupPayment { get; private set; } = null!;

    internal RadioButton RadioInvoice { get; private set; } = null!;

    internal RadioButton RadioCard { get; private set; } = null!;

    internal Button ButtonOK { get; private set; } = null!;

    internal Button ButtonCancel { get; private set; } = null!;

    private void InitializeComponent()
    {
        ComponentResourceManager resources = new(typeof(LocalizedForm));
        LabelName = new Label();
        TextName = new TextBox();
        CheckNewsletter = new CheckBox();
        GroupPayment = new GroupBox();
        RadioInvoice = new RadioButton();
        RadioCard = new RadioButton();
        ButtonOK = new Button();
        ButtonCancel = new Button();
        GroupPayment.SuspendLayout();
        SuspendLayout();

        // labelName
        resources.ApplyResources(LabelName, "labelName");
        LabelName.Name = "labelName";

        // textName
        resources.ApplyResources(TextName, "textName");
        TextName.Name = "textName";

        // checkNewsletter
        resources.ApplyResources(CheckNewsletter, "checkNewsletter");
        CheckNewsletter.Name = "checkNewsletter";
        CheckNewsletter.UseVisualStyleBackColor = true;

        // groupPayment
        GroupPayment.Controls.Add(RadioInvoice);
        GroupPayment.Controls.Add(RadioCard);
        resources.ApplyResources(GroupPayment, "groupPayment");
        GroupPayment.Name = "groupPayment";
        GroupPayment.TabStop = false;

        // radioInvoice
        resources.ApplyResources(RadioInvoice, "radioInvoice");
        RadioInvoice.Checked = true;
        RadioInvoice.Name = "radioInvoice";
        RadioInvoice.TabStop = true;
        RadioInvoice.UseVisualStyleBackColor = true;

        // radioCard
        resources.ApplyResources(RadioCard, "radioCard");
        RadioCard.Name = "radioCard";
        RadioCard.UseVisualStyleBackColor = true;

        // buttonOK
        resources.ApplyResources(ButtonOK, "buttonOK");
        ButtonOK.DialogResult = DialogResult.OK;
        ButtonOK.Name = "buttonOK";
        ButtonOK.UseVisualStyleBackColor = true;

        // buttonCancel
        resources.ApplyResources(ButtonCancel, "buttonCancel");
        ButtonCancel.DialogResult = DialogResult.Cancel;
        ButtonCancel.Name = "buttonCancel";
        ButtonCancel.UseVisualStyleBackColor = true;

        // LocalizedForm
        AcceptButton = ButtonOK;
        resources.ApplyResources(this, "$this");
        AutoScaleMode = AutoScaleMode.Font;
        CancelButton = ButtonCancel;
        Controls.Add(ButtonCancel);
        Controls.Add(ButtonOK);
        Controls.Add(GroupPayment);
        Controls.Add(CheckNewsletter);
        Controls.Add(TextName);
        Controls.Add(LabelName);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        Name = "LocalizedForm";
        GroupPayment.ResumeLayout(false);
        GroupPayment.PerformLayout();
        ResumeLayout(false);
        PerformLayout();
    }
}
