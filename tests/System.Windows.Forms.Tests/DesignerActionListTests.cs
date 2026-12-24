// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Windows.Forms.Design;

namespace System.Windows.Forms.Tests;

/// <summary>The properties marked with <c>[DesignerActionList]</c>: the quick actions of the built-in controls in the designer.</summary>
public class DesignerActionListTests
{
    [Theory]
    [InlineData(typeof(Button), "Image, Text")]
    [InlineData(typeof(LinkLabel), "Image, Text")]
    [InlineData(typeof(CheckBox), "Checked, Image, Text")]
    [InlineData(typeof(TextBox), "Text")]
    [InlineData(typeof(NumericUpDown), "Maximum, Minimum, Value")]
    [InlineData(typeof(HScrollBar), "Maximum, Minimum, Value")]
    [InlineData(typeof(SaveFileDialog), "FileName, Filter")]
    [InlineData(typeof(ChipGroup), "Items")]
    [InlineData(typeof(DropZone), "HintText")]
    // The designer has lists of its own for these.
    [InlineData(typeof(ComboBox), "")]
    [InlineData(typeof(MaskedTextBox), "")]
    [InlineData(typeof(Panel), "")]
    public void MarkedProperties(Type type, string expected)
        => Assert.Equal(expected, string.Join(", ", TypeDescriptor.GetProperties(type, [BrowsableAttribute.Yes, new DesignerActionListAttribute()])
            .Cast<PropertyDescriptor>().Select(p => p.Name).Order(StringComparer.Ordinal)));
}
