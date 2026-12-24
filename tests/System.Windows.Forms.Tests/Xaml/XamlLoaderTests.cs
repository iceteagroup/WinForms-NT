// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Globalization;
using System.Reflection;

namespace System.Windows.Forms.Tests.Xaml;

/// <summary>
///  A form designed in XAML (Form1.Designer.xaml, <see cref="XamlLoader"/>) must be equal to the form with the code the
///  designer generates, also with visual inheritance in either direction, and a mistake must name its line.
/// </summary>
public class XamlLoaderTests : HeadlessTest
{
    private sealed class DerivedMainForm : Design.MainForm
    {
        protected override void buttonCancel_Click(object? sender, EventArgs e) => Log += "derived;";

        public void Cancel() => buttonCancel.PerformClick();
    }

    private static T Rename<T>(T form) where T : Form
    {
        // The name of the class is the only difference.
        form.Name = "DerivedForm";
        return form;
    }

    private static T Field<T>(object form, string name)
        => (T)form.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(form)!;

    [Fact]
    public void Form_IsEqualToItsCode()
    {
        using Code.MainForm code = new();
        using Design.MainForm xaml = new();
        FormSnapshot.AssertEqual(code, xaml);
    }

    [Fact]
    public void ShownForm_IsEqualToItsCode()
    {
        using Code.MainForm code = new() { StartPosition = FormStartPosition.Manual };
        using Design.MainForm xaml = new() { StartPosition = FormStartPosition.Manual };
        code.Show();
        xaml.Show();
        DoEvents();
        FormSnapshot.AssertEqual(code, xaml);
        Assert.EndsWith("load;", xaml.Log);
        Assert.Equal(code.Log, xaml.Log);
    }

    [Fact]
    public void EachInstance_HasItsOwnObjects()
    {
        using Design.MainForm first = new();
        using Design.MainForm second = new();
        first.Controls["labelTitle"]!.Text = "changed";
        Assert.Equal("{0} customers", second.Controls["labelTitle"]!.Text);
    }

    [Fact]
    public void Events_CallTheMethodsAndOverridesOfTheForm()
    {
        using DerivedMainForm form = new();
        form.Show();
        form.Log = "";
        Field<Button>(form, typeof(Design.MainForm), "buttonSave").PerformClick();
        form.Cancel();
        Assert.Equal("save;derived;", form.Log);
    }

    private static T Field<T>(object form, Type type, string name)
        => (T)type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(form)!;

    [Fact]
    public void Components_AreDisposedWithTheForm()
    {
        Design.MainForm form = new();
        bool disposed = false;
        Field<Timer>(form, "timer1").Disposed += (s, e) => disposed = true;
        form.Dispose();
        Assert.True(disposed);
    }

    [Fact]
    public void BaseForm_IsEqualToItsCode()
    {
        using Code.BaseForm code = new();
        using Design.BaseForm xaml = new();
        FormSnapshot.AssertEqual(code, xaml);
    }

    [Theory]
    [InlineData(typeof(Design.XamlFromXaml))]
    [InlineData(typeof(Design.XamlFromCode))]
    [InlineData(typeof(Code.CodeFromXaml))]
    public void InheritedForm_IsEqualToItsCode(Type type)
    {
        using Code.DerivedForm code = Rename(new Code.DerivedForm());
        using Form other = Rename((Form)Activator.CreateInstance(type)!);
        FormSnapshot.AssertEqual(code, other);
    }

    [Fact]
    public void InheritedForm_AddsItsHandlerToTheOneOfTheBase()
    {
        using Design.XamlFromXaml form = new();
        form.Show();
        form.ClickOK();
        Assert.Equal("base;derived;", form.Log);
    }

    [Theory]
    [InlineData("en-US", "Cancel")]
    [InlineData("de-DE", "Abbrechen")]
    public void LocalizedForm_AppliesTheResourcesOfTheCulture(string culture, string cancel)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        using Localization.LocalizedForm code = new();
        using Design.LocalizedForm xaml = new();
        Assert.Equal(code.Text, xaml.Text);
        Assert.Equal(code.ClientSize, xaml.ClientSize);
        Assert.Equal(cancel, xaml.Controls["buttonCancel"]!.Text);
        Assert.Equal(cancel, xaml.Controls["buttonOK"]!.Tag);
        Assert.Equal(code.Controls.Cast<Control>().Select(c => (c.Name, c.Text, c.Bounds, c.TabIndex)), xaml.Controls.Cast<Control>().Select(c => (c.Name, c.Text, c.Bounds, c.TabIndex)));
    }

    [Theory]
    [InlineData(typeof(Errors.ChangesInheritedType), 4, "buttonOK", "Button", "BaseForm", "cannot become a LinkLabel")]
    [InlineData(typeof(Errors.ChangesActualType), 4, "buttonClose", "Button", "BaseForm", "cannot become a LinkLabel")]
    [InlineData(typeof(Errors.UsesPrivateControl), 4, "labelInfo", "private", "BaseForm")]
    [InlineData(typeof(Errors.UnknownElement), 4, "<Buton>")]
    [InlineData(typeof(Errors.UnknownProperty), 4, "Button", "Texxt")]
    [InlineData(typeof(Errors.UnknownHandler), 4, "missing_Click", "EventArgs")]
    [InlineData(typeof(Errors.WrongHandler), 4, "MouseMove", "MouseEventArgs")]
    [InlineData(typeof(Errors.InvalidValue), 6, "\"big\"", "Size")]
    [InlineData(typeof(Errors.WrongFieldType), 4, "button1", "Button", "Label")]
    [InlineData(typeof(Errors.DuplicateName), 5, "button1", "more than once")]
    [InlineData(typeof(Errors.MissingReference), 4, "menu1")]
    [InlineData(typeof(Errors.ComponentAsChild), 4, "ToolTip", "<Form.Components>")]
    [InlineData(typeof(Errors.MissingResource), 4, "none")]
    [InlineData(typeof(Errors.SetterFails), 4, "Maximum")]
    [InlineData(typeof(Errors.InvalidXml), 5, "Button")]
    [InlineData(typeof(Errors.WrongClass), 0, "WrongClass.Designer.xaml", "x:Class")]
    [InlineData(typeof(Errors.NoDesign), 0, "NoDesign.Designer.xaml", "Embedded Resource")]
    public void Mistake_IsReportedWithItsLine(Type type, int line, params string[] texts)
    {
        ConstructorInfo constructor = type.GetConstructor(Type.EmptyTypes)!;
        XamlLoadException e = Assert.Throws<XamlLoadException>(() => constructor.Invoke(BindingFlags.DoNotWrapExceptions, null, null, null));
        Assert.Equal(line, e.LineNumber);
        Assert.All(texts, t => Assert.Contains(t, e.Message));
    }
}
