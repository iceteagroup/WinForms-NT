// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Reflection;

namespace System.Windows.Forms;

/// <summary>
/// A statement of InitializeComponent.
/// </summary>
internal abstract class XamlOperation : XamlItem
{
    /// <summary>
    /// Name of the property. The designer generates the statements of a component in alphabetical order.
    /// </summary>
    public string Key;

    /// <summary>
    /// Resources are applied before the properties, extenders and events after.
    /// </summary>
    public virtual int Order => 1;

    public abstract void Apply(XamlContext context, object instance);
}

/// <summary>
/// Assigns the localized resources: resources.ApplyResources(this.button1, "button1").
/// </summary>
internal sealed class XamlApplyResources : XamlOperation
{
    public override int Order => 0;

    public override void Apply(XamlContext context, object instance)
        => context.Resources.ApplyResources(instance, this.Key);
}

/// <summary>
/// Assigns a property: this.button1.Text = "OK".
/// </summary>
internal sealed class XamlSetProperty : XamlOperation
{
    public PropertyInfo Property;
    public XamlValue Value;
    private readonly int _order;

    public XamlSetProperty(bool last = false) => _order = last ? 2 : 1;

    public override int Order => _order;

    public override void Apply(XamlContext context, object instance)
        => this.Property.SetValue(instance, this.Value.GetValue(context));
}

/// <summary>
/// Changes the object returned by a read-only property: this.textBox1.Label.Position = LabelPosition.Left.
/// </summary>
internal sealed class XamlSetContent : XamlOperation
{
    public XamlNode Content;

    public override void Apply(XamlContext context, object instance)
        => context.Document.Apply(context, this.Content);
}

/// <summary>
/// Adds the objects to a collection: this.panel1.Controls.Add(this.button1).
/// </summary>
internal sealed class XamlAddItems : XamlOperation
{
    private static readonly ConcurrentDictionary<(Type, Type), MethodInfo> _addRange = new ConcurrentDictionary<(Type, Type), MethodInfo>();
    private static readonly ConcurrentDictionary<(Type, Type), MethodInfo> _add = new ConcurrentDictionary<(Type, Type), MethodInfo>();

    /// <summary>The property that returns the collection, or null when the instance is the collection.</summary>
    public PropertyInfo Property;

    /// <summary>Removes the inherited items first.</summary>
    public bool Clear;

    /// <summary>The items to add.</summary>
    public readonly List<XamlValue> Items = new List<XamlValue>();

    /// <summary>The components that have a new position, including inherited components that are not in <see cref="Items" />.</summary>
    public readonly List<XamlNode> Reordered = new List<XamlNode>();

    public override void Apply(XamlContext context, object instance)
    {
        var collection = this.Property == null ? instance : this.Property.GetValue(instance);
        if (collection == null)
            throw new InvalidOperationException("The collection is null.");

        if (this.Clear)
            ((IList)collection).Clear();

        var items = this.Items.Select(i => i.GetValue(context)).ToArray();
        if (collection is Control.ControlCollection controls)
        {
            foreach (Control control in items)
                controls.Add(control);
        }
        else if (items.Length > 0)
        {
            AddRange(collection, items);
        }

        foreach (var node in this.Reordered)
            ((Control.ControlCollection)collection).SetChildIndex((Control)context.GetInstance(node), node.ChildIndex.Value);
    }

    private static void AddRange(object collection, object[] items)
    {
        // AddRange() updates the control once.
        var itemType = GetCommonType(items);
        var addRange = _addRange.GetOrAdd((collection.GetType(), itemType), FindAddRange);
        if (addRange != null)
        {
            var array = Array.CreateInstance(addRange.GetParameters()[0].ParameterType.GetElementType(), items.Length);
            items.CopyTo(array, 0);
            addRange.Invoke(collection, new object[] { array });
            return;
        }

        foreach (var item in items)
        {
            var add = _add.GetOrAdd((collection.GetType(), item?.GetType() ?? typeof(object)), FindAdd);
            if (add != null)
                add.Invoke(collection, new[] { item });
            else if (collection is IList list)
                list.Add(item);
            else
                throw new InvalidOperationException($"{collection.GetType().Name} doesn't accept a {item?.GetType().Name ?? "null"}.");
        }
    }

    private static MethodInfo FindAddRange((Type Collection, Type Item) key)
        => FindMethod(key.Collection, "AddRange", key.Item, p => p.IsArray ? p.GetElementType() : null);

    private static MethodInfo FindAdd((Type Collection, Type Item) key)
        => FindMethod(key.Collection, "Add", key.Item, p => p);

    // Finds the overload with the most specific argument.
    private static MethodInfo FindMethod(Type type, string name, Type itemType, Func<Type, Type> getItemType)
    {
        MethodInfo best = null;
        Type bestType = null;
        foreach (var method in type.GetMethods(BindingFlags.Instance | BindingFlags.Public))
        {
            var parameters = method.GetParameters();
            if (method.Name != name || method.IsGenericMethodDefinition || parameters.Length != 1)
                continue;

            var candidate = getItemType(parameters[0].ParameterType);
            if (candidate != null && candidate.IsAssignableFrom(itemType)
                && (bestType == null || (candidate != bestType && bestType.IsAssignableFrom(candidate))))
            {
                best = method;
                bestType = candidate;
            }
        }
        return best;
    }

    private static Type GetCommonType(object[] items)
    {
        Type common = null;
        foreach (var item in items)
        {
            if (item == null)
                return typeof(object);

            var type = item.GetType();
            common ??= type;
            while (!common.IsAssignableFrom(type))
                common = common.BaseType;
        }
        return common;
    }
}

/// <summary>
/// Adds a data binding: this.textBox1.DataBindings.Add(new Binding("Text", this.bindingSource1, "Name")).
/// </summary>
internal sealed class XamlAddBinding : XamlOperation
{
    public PropertyInfo DataBindings;
    public string PropertyName;
    public string DataMember;
    public XamlValue Source;
    public bool FormattingEnabled;
    public DataSourceUpdateMode? DataSourceUpdateMode;
    public ControlUpdateMode? ControlUpdateMode;
    public string FormatString = string.Empty;
    public XamlValue NullValue;
    public XamlValue DataSourceNullValue;
    public XamlValue FormatInfo;

    public override void Apply(XamlContext context, object instance)
    {
        var bindings = (ControlBindingsCollection)this.DataBindings.GetValue(instance);
        var binding = new Binding(
            this.PropertyName,
            this.Source.GetValue(context) ?? throw new InvalidOperationException("The Source is null."),
            this.DataMember,
            this.FormattingEnabled,
            this.DataSourceUpdateMode ?? bindings.DefaultDataSourceUpdateMode,
            this.NullValue?.GetValue(context),
            this.FormatString,
            (IFormatProvider)this.FormatInfo?.GetValue(context));

        if (this.ControlUpdateMode != null)
            binding.ControlUpdateMode = this.ControlUpdateMode.Value;
        if (this.DataSourceNullValue != null)
            binding.DataSourceNullValue = this.DataSourceNullValue.GetValue(context);

        bindings.Add(binding);
    }
}

/// <summary>
/// Assigns an extended property: this.toolTip1.SetToolTip(this.button1, "Save").
/// </summary>
internal sealed class XamlSetExtender : XamlOperation
{
    public XamlValue Provider;
    public MethodInfo Setter;
    public XamlValue Value;

    public override int Order => 3;

    public override void Apply(XamlContext context, object instance)
        => this.Setter.Invoke(this.Provider.GetValue(context), new[] { instance, this.Value.GetValue(context) });
}

/// <summary>
/// Assigns a property of the object that an extender keeps for a control: this.animation1.GetAnimation(this.button1).Name = "fadeIn".
/// </summary>
internal sealed class XamlSetExtenderContent : XamlOperation
{
    public XamlValue Provider;
    public MethodInfo Getter;
    public PropertyInfo Property;
    public XamlValue Value;

    public override int Order => 3;

    public override void Apply(XamlContext context, object instance)
        => this.Property.SetValue(this.Getter.Invoke(this.Provider.GetValue(context), new[] { instance }), this.Value.GetValue(context));
}

/// <summary>
/// Attaches an event handler: this.button1.Click += new EventHandler(this.button1_Click).
/// </summary>
internal sealed class XamlAddHandler : XamlOperation
{
    public EventInfo Event;
    public MethodInfo Method;

    public override int Order => 4;

    public override void Apply(XamlContext context, object instance)
    {
        var method = this.Method;
        var target = method.IsStatic ? null : context.Component;

        // an override in the derived class receives the event, as in code.
        if (method.IsVirtual && !method.IsFinal)
            method = FindOverride(target.GetType(), method);

        this.Event.AddEventHandler(instance, Delegate.CreateDelegate(this.Event.EventHandlerType, target, method));
    }

    private static MethodInfo FindOverride(Type type, MethodInfo method)
    {
        var definition = method.GetBaseDefinition();
        for (; type != method.DeclaringType; type = type.BaseType)
        {
            var match = type
                .GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                .FirstOrDefault(m => m.Name == method.Name && m.IsVirtual && m.GetBaseDefinition() == definition);

            if (match != null)
                return match;
        }
        return method;
    }
}
