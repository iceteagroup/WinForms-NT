// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Resources;

namespace System.Windows.Forms;

/// <summary>
/// The value of a property, or an item of a collection.
/// </summary>
internal abstract class XamlValue
{
    public abstract object GetValue(XamlContext context);

    /// <summary>
    /// Converts a value that is known only when the component is created.
    /// </summary>
    protected static object Cast(object value, Type type)
    {
        if (value == null)
        {
            if (type.IsValueType && Nullable.GetUnderlyingType(type) == null)
                throw new InvalidCastException($"A {type.Name} cannot be null.");
            return null;
        }

        if (type.IsInstanceOfType(value))
            return value;

        // i.e. ResourceImage => Image.
        var valueType = value.GetType();
        var cast = GetCast(valueType, valueType, type) ?? GetCast(type, valueType, type);
        if (cast != null)
            return cast.Invoke(null, new[] { value });

        throw new InvalidCastException($"A {valueType.Name} cannot be used as a {type.Name}.");
    }

    private static MethodInfo GetCast(Type owner, Type from, Type to)
        => owner
            .GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.FlattenHierarchy)
            .FirstOrDefault(m =>
                (m.Name == "op_Implicit" || m.Name == "op_Explicit")
                && to.IsAssignableFrom(m.ReturnType)
                && m.GetParameters()[0].ParameterType.IsAssignableFrom(from));
}

/// <summary>
/// An immutable value, shared by all the instances.
/// </summary>
internal sealed class XamlConstant : XamlValue
{
    private readonly object _value;
    public XamlConstant(object value) => _value = value;
    public override object GetValue(XamlContext context) => _value;
}

/// <summary>
/// A value that is created again for each component because it's mutable or disposable.
/// </summary>
internal sealed class XamlConvertedText : XamlValue
{
    private readonly TypeConverter _converter;
    private readonly string _text;

    public XamlConvertedText(TypeConverter converter, string text)
    {
        _converter = converter;
        _text = text;
    }

    public override object GetValue(XamlContext context)
        => _converter.ConvertFromString(null, CultureInfo.InvariantCulture, _text);
}

/// <summary>
/// An object declared by an element.
/// </summary>
internal sealed class XamlNodeValue : XamlValue
{
    public readonly XamlNode Node;
    public XamlNodeValue(XamlNode node) => this.Node = node;

    public override object GetValue(XamlContext context)
    {
        // objects are initialized before they are used, components after.
        if (!this.Node.IsComponent)
            context.Document.Apply(context, this.Node);

        return context.GetInstance(this.Node);
    }
}

/// <summary>
/// An array.
/// </summary>
internal sealed class XamlArray : XamlValue
{
    private readonly Type _elementType;
    private readonly XamlValue[] _items;

    public XamlArray(Type elementType, XamlValue[] items)
    {
        _elementType = elementType;
        _items = items;
    }

    public override object GetValue(XamlContext context)
    {
        var array = Array.CreateInstance(_elementType, _items.Length);
        for (var i = 0; i < _items.Length; i++)
            array.SetValue(Cast(_items[i].GetValue(context), _elementType), i);

        return array;
    }
}

/// <summary>
/// The object of a node, or an inherited component that is not in the XAML.
/// </summary>
internal sealed class XamlReference : XamlValue
{
    private readonly Func<XamlNode> _node;
    private readonly XamlMember _member;
    private readonly PropertyInfo[] _path;

    /// <summary>
    /// {x:Reference button1}, {x:Reference splitContainer1.Panel1}. The node may be read after the reference.
    /// </summary>
    public XamlReference(Func<XamlNode> node, params PropertyInfo[] path)
    {
        _node = node;
        _path = path;
    }

    /// <summary>
    /// A component declared by a base class.
    /// </summary>
    public XamlReference(XamlMember member, params PropertyInfo[] path)
    {
        _member = member;
        _path = path;
    }

    public override object GetValue(XamlContext context)
    {
        var value = _node != null ? context.GetInstance(_node()) : _member.GetValue(context.Component);
        foreach (var property in _path)
            value = property.GetValue(value);

        return value;
    }
}

/// <summary>
/// {Resource pictureBox1.Image}: resources.GetObject("pictureBox1.Image").
/// </summary>
internal sealed class XamlResource : XamlValue
{
    private readonly string _name;
    private readonly Type _type;

    public XamlResource(string name, Type type)
    {
        _name = name;
        _type = type;
    }

    public override object GetValue(XamlContext context)
    {
        object value;
        try
        {
            value = _type == typeof(string)
                ? context.Resources.GetString(_name)
                : context.Resources.GetObject(_name);
        }
        catch (MissingManifestResourceException)
        {
            throw new InvalidOperationException($"The resource \"{_name}\" was not found: {context.Document.Type.Name} doesn't have a .resx file.");
        }

        if (value == null)
            throw new InvalidOperationException($"The resource \"{_name}\" is not in the resources of {context.Document.Type.Name}.");

        return Cast(value, _type);
    }
}

/// <summary>
/// {x:Static properties:Resources.logo}.
/// </summary>
internal sealed class XamlStatic : XamlValue
{
    private readonly MemberInfo _member;
    private readonly Type _type;

    public XamlStatic(MemberInfo member, Type type)
    {
        _member = member;
        _type = type;
    }

    // read every time: the resources of the project depend on the current language.
    public override object GetValue(XamlContext context)
        => Cast(_member is FieldInfo field ? field.GetValue(null) : ((PropertyInfo)_member).GetValue(null), _type);
}
