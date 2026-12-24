// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#pragma warning disable CS0169, CS0649, IDE0051 // The fields are assigned by XamlLoader.

namespace System.Windows.Forms.Tests.Xaml.Errors;

// Forms with a mistake in their XAML (XamlLoaderTests.Errors).

public class ChangesInheritedType : Design.BaseForm
{
    public ChangesInheritedType() => XamlLoader.Load(this, typeof(ChangesInheritedType));
}

public class ChangesActualType : Design.BaseForm
{
    public ChangesActualType() => XamlLoader.Load(this, typeof(ChangesActualType));
}

public class UsesPrivateControl : Design.BaseForm
{
    public UsesPrivateControl() => XamlLoader.Load(this, typeof(UsesPrivateControl));
}

public class UnknownElement : Form
{
    public UnknownElement() => XamlLoader.Load(this, typeof(UnknownElement));

    private Button? button1;
}

public class UnknownProperty : Form
{
    public UnknownProperty() => XamlLoader.Load(this, typeof(UnknownProperty));

    private Button? button1;
}

public class UnknownHandler : Form
{
    public UnknownHandler() => XamlLoader.Load(this, typeof(UnknownHandler));

    private Button? button1;
}

public class WrongHandler : Form
{
    public WrongHandler() => XamlLoader.Load(this, typeof(WrongHandler));

    private Button? button1;

    private void WrongHandler_Click(object? sender, int e)
    {
    }
}

public class InvalidValue : Form
{
    public InvalidValue() => XamlLoader.Load(this, typeof(InvalidValue));

    private Button? button1;
}

public class WrongFieldType : Form
{
    public WrongFieldType() => XamlLoader.Load(this, typeof(WrongFieldType));

    private Button? button1;
}

public class DuplicateName : Form
{
    public DuplicateName() => XamlLoader.Load(this, typeof(DuplicateName));

    private Button? button1;
}

public class MissingReference : Form
{
    public MissingReference() => XamlLoader.Load(this, typeof(MissingReference));

    private Button? button1;
}

public class ComponentAsChild : Form
{
    public ComponentAsChild() => XamlLoader.Load(this, typeof(ComponentAsChild));

    private Button? button1;
}

public class MissingResource : Form
{
    public MissingResource() => XamlLoader.Load(this, typeof(MissingResource));

    private Button? button1;
}

public class SetterFails : Form
{
    public SetterFails() => XamlLoader.Load(this, typeof(SetterFails));

    private Button? button1;
}

public class InvalidXml : Form
{
    public InvalidXml() => XamlLoader.Load(this, typeof(InvalidXml));

    private Button? button1;
}

public class WrongClass : Form
{
    public WrongClass() => XamlLoader.Load(this, typeof(WrongClass));
}

public class NoDesign : Form
{
    public NoDesign() => XamlLoader.Load(this, typeof(NoDesign));
}
