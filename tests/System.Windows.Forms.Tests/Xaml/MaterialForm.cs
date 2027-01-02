// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Tests.Xaml.Design;

public class MaterialForm : Form
{
    internal Button button1 = null!;
    internal Panel panel1 = null!;

    public MaterialForm() => XamlLoader.Load(this, typeof(MaterialForm));
}
