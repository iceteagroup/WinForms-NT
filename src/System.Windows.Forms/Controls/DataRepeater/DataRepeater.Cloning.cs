// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Reflection;

namespace System.Windows.Forms;

// The items are clones of the item template: an instance of the template's type whose properties, child controls,
// event handlers and extender properties are copied from the template, as a designer would serialize them (the
// properties that are visible to the serializer and not at their default value).
public partial class DataRepeater
{
    private DataRepeaterItem CreateRepeaterItem(IExtenderProvider[] extenderProviders)
    {
        DataRepeaterItem item;
        DataRepeaterItem template = ItemTemplate;

        DataRepeaterItemCloneEventArgs args = new(template);
        OnItemCloning(args);

        if (!args.Handled || args.Target is null)
        {
            item = (DataRepeaterItem)Activator.CreateInstance(template.GetType());
            item.TemplateParent = this;
            try
            {
                // The controls of the template are placed (and anchored) in a template of that size.
                item.Size = template.Size;
                CopyIComponent(template, item, item);
                CopyExtenders(extenderProviders, item);
            }
            finally
            {
                item.TemplateParent = null;
            }
        }
        else
        {
            item = args.Target;
            BuildDataBindingsOfTree(template, item, item);
        }

        item.ItemIndex = -1;
        item.Visible = false;
        item.RightToLeftLayout = RightToLeftLayout;
        item.HookDescendants();

        UpdatingItems = true;
        try
        {
            Controls.Add(item);
        }
        finally
        {
            UpdatingItems = false;
        }

        OnItemCloned(new DataRepeaterItemEventArgs(item));

        _items.Add(item);
        return item;
    }

    // An item the application created itself (ItemCloning with Handled): the bindings of the template's controls
    // apply to the controls of the same name.
    private void BuildDataBindingsOfTree(Control source, Control target, DataRepeaterItem repeaterItem)
    {
        BuildDataBindings(source, target, repeaterItem);
        foreach (Control child in source.Controls)
        {
            if (!string.IsNullOrEmpty(child.Name) && target.Controls[child.Name] is { } clone && clone.GetType() == child.GetType())
            {
                BuildDataBindingsOfTree(child, clone, repeaterItem);
            }
        }
    }

    private void BuildDataBindings(Control source, Control target, DataRepeaterItem repeaterItem)
    {
        if (source is null || target is null || repeaterItem is null || source is DataRepeaterItem)
        {
            return;
        }

        if (!VirtualMode)
        {
            if (DataManager is DataDataManager)
            {
                foreach (Binding binding in source.DataBindings)
                {
                    repeaterItem.DataRepeaterBindings.Add(new DataRepeaterBinding(this, target, binding, repeaterItem));
                }
            }
        }
        else if (source.DataBindings.Count == 0)
        {
            // Bind the default binding property when the template's control does not specify any binding.
            if (TypeDescriptor.GetAttributes(source)[typeof(DefaultBindingPropertyAttribute)] is DefaultBindingPropertyAttribute { Name.Length: > 0 } attribute
                && TypeDescriptor.GetProperties(target).Find(attribute.Name, ignoreCase: true) is not null)
            {
                repeaterItem.DataRepeaterBindings.Add(new VirtualDataRepeaterBinding(this, target, attribute.Name, repeaterItem));
            }
        }
        else
        {
            foreach (Binding binding in source.DataBindings)
            {
                repeaterItem.DataRepeaterBindings.Add(new VirtualDataRepeaterBinding(this, target, binding, repeaterItem));
            }
        }
    }

    private void CopyExtenders(IExtenderProvider[] extenderProviders, DataRepeaterItem item)
    {
        if (extenderProviders is null || extenderProviders.Length == 0 || !ItemTemplate.HasChildren)
        {
            return;
        }

        List<Control> controls = [];
        Flatten(ItemTemplate, controls);
        foreach (IExtenderProvider extender in extenderProviders)
        {
            CopyExtenderProperties(extender, controls, extender, item.Controls, item);
        }

        static void Flatten(Control parent, List<Control> list)
        {
            foreach (Control child in parent.Controls)
            {
                list.Add(child);
                Flatten(child, list);
            }
        }
    }

    private void CopyIComponent(IComponent source, IComponent target, DataRepeaterItem repeaterItem)
    {
        Control control = target as Control;
        control?.SuspendLayout();
        try
        {
            // The handlers last: copying the properties changes them, and the handlers of the application are not
            // called for an item that is being put together (it has no parent and no record yet).
            CopyProperties(source, target, repeaterItem);
            CopyExtender(source as Control, target as Control);
            BuildDataBindings(source as Control, target as Control, repeaterItem);
            CopyEvents(source, target);
        }
        finally
        {
            control?.ResumeLayout(false);
        }
    }

    // The extender providers (ToolTip, ErrorProvider, HelpProvider...) of the containers the repeater is in: the
    // components of their "components" container, as the designer declares it.
    private IExtenderProvider[] EnumExtenders()
    {
        List<IExtenderProvider> list = null;

        for (Control container = Parent; container is not null; container = container.Parent)
        {
            FieldInfo field = container.GetType().GetField("components", BindingFlags.Instance | BindingFlags.NonPublic);
            if (field?.GetValue(container) is IContainer { Components.Count: > 0 } components)
            {
                foreach (object component in components.Components)
                {
                    if (component is IExtenderProvider provider)
                    {
                        list ??= [];
                        list.Add(provider);
                    }
                }
            }
        }

        return list?.ToArray();
    }

    private void CopyIList(object source, object target, PropertyDescriptor property, DataRepeaterItem repeaterItem)
    {
        if (property.GetValue(source) is not IList sourceList || property.GetValue(target) is not IList targetList || targetList.Count != 0)
        {
            return;
        }

        // The items of a list of objects (ComboBox.Items, ListBox.Items) are the data of the application: every item
        // of the repeater shows the same objects, so that a bound SelectedItem finds its value.
        bool shareValues = targetList.GetType().GetProperty("Item", [typeof(int)])?.PropertyType == typeof(object);

        foreach (object value in sourceList)
        {
            if (value is IComponent sourceComponent)
            {
                if (Activator.CreateInstance(sourceComponent.GetType()) is IComponent targetComponent)
                {
                    CopyIComponent(sourceComponent, targetComponent, repeaterItem);
                    targetList.Add(targetComponent);
                }
            }
            else if (value is null)
            {
                targetList.Add(null);
            }
            else
            {
                Type type = value.GetType();
                if (type.IsPrimitive || type.IsValueType || value is string or Drawing.Font || shareValues)
                {
                    targetList.Add(value);
                    continue;
                }

                if (value is ICloneable cloneable)
                {
                    targetList.Add(cloneable.Clone());
                    continue;
                }

                // An object of a typed collection (a ColumnStyle...) belongs to one owner: a copy, or the object itself
                // when it cannot be copied.
                try
                {
                    object clone = Activator.CreateInstance(type);
                    CopyProperties(value, clone, repeaterItem);
                    targetList.Add(clone);
                }
                catch (Exception ex) when (!ex.IsCriticalException())
                {
                    try
                    {
                        targetList.Add(value);
                    }
                    catch (Exception inner) when (!inner.IsCriticalException())
                    {
                    }
                }
            }
        }
    }

    private void CopyProperties(object source, object target, DataRepeaterItem repeaterItem)
    {
        foreach (PropertyDescriptor p in TypeDescriptor.GetProperties(source))
        {
            if (p.SerializationVisibility == DesignerSerializationVisibility.Hidden || !ShouldCopy(p, source))
            {
                continue;
            }

            if (p.SerializationVisibility == DesignerSerializationVisibility.Visible)
            {
                CopyPropertyValue(source, target, p);
            }
            else if (typeof(IList).IsAssignableFrom(p.PropertyType))
            {
                CopyIList(source, target, p, repeaterItem);
            }
            else if (typeof(IComponent).IsAssignableFrom(p.PropertyType))
            {
                if (p.GetValue(source) is IComponent sourceValue && p.GetValue(target) is IComponent targetValue)
                {
                    CopyIComponent(sourceValue, targetValue, repeaterItem);
                }
            }
            else if (p.GetValue(source) is { } sourceValue && p.GetValue(target) is { } targetValue && !ReferenceEquals(sourceValue, targetValue))
            {
                CopyProperties(sourceValue, targetValue, repeaterItem);
            }
        }

        static bool ShouldCopy(PropertyDescriptor property, object source)
        {
            try
            {
                return property.ShouldSerializeValue(source);
            }
            catch (Exception ex) when (!ex.IsCriticalException())
            {
                return false;
            }
        }
    }

    private void CopyPropertyValue(object source, object target, PropertyDescriptor property)
    {
        if (property.IsReadOnly)
        {
            return;
        }

        if (source is Control sourceControl && target is Control targetControl)
        {
            switch (property.Name)
            {
                case nameof(Visible):
                    // The template is not shown while the application runs: copy what was asked for, not what is.
                    if (!sourceControl.DesiredVisibility)
                    {
                        targetControl.Visible = false;
                    }

                    return;

                case nameof(Size) or nameof(Location) or nameof(Name) when source is DataRepeaterItem:
                    // The repeater places and names its items.
                    return;
            }
        }

        object value = property.GetValue(source);
        if (value is not null)
        {
            if (value is ICloneable cloneable and not string and not Drawing.Font)
            {
                value = cloneable.Clone();
            }
            else if (IsDataSource(property, value))
            {
                // Each item gets its own position in a list that is the data source of one of its controls.
                value = new BindingSource(value is BindingSource source1 ? source1.List : value, null);
            }
        }

        try
        {
            property.SetValue(target, value);
        }
        catch (Exception ex) when (!ex.IsCriticalException())
        {
            // A property that cannot take the template's value keeps its own.
        }
    }

    private bool IsDataSource(PropertyDescriptor property, object value)
    {
        if (value is not (IListSource or IList) || ReferenceEquals(value, DataSource))
        {
            return false;
        }

        return property.Name == nameof(DataSource)
            || property.Attributes[typeof(AttributeProviderAttribute)] is AttributeProviderAttribute { TypeName: { } typeName } && typeName.StartsWith("System.ComponentModel.IListSource", StringComparison.Ordinal);
    }

    private static void CopyEvents(IComponent source, IComponent target)
    {
        CopyEventFields(source, target);
        CopyEventHandlerList(source, target);
    }

    // Events declared as fields (public event EventHandler Changed;).
    private static void CopyEventFields(IComponent source, IComponent target)
    {
        foreach (EventInfo e in source.GetType().GetEvents(BindingFlags.Public | BindingFlags.Instance | BindingFlags.FlattenHierarchy))
        {
            FieldInfo eventField = e.DeclaringType?.GetField(e.Name, BindingFlags.NonPublic | BindingFlags.Instance);
            if (eventField?.GetValue(source) is not Delegate eventHandler)
            {
                continue;
            }

            foreach (Delegate handler in eventHandler.GetInvocationList())
            {
                if (ShouldCloneHandler(source, handler))
                {
                    e.AddEventHandler(target, handler);
                }
            }
        }
    }

    private static readonly PropertyInfo s_componentEvents = typeof(Component).GetProperty("Events", BindingFlags.Instance | BindingFlags.NonPublic);

    // Events kept in the EventHandlerList of the component (every event of the Windows Forms controls).
    private static void CopyEventHandlerList(IComponent source, IComponent target)
    {
        if (source is not Component || target is not Component
            || s_componentEvents?.GetValue(source) is not EventHandlerList sourceEvents
            || s_componentEvents.GetValue(target) is not EventHandlerList targetEvents)
        {
            return;
        }

        if (!EventListReader.IsSupported)
        {
            // The entries of the list cannot be read (a trimmed runtime): every handler is copied.
            targetEvents.AddHandlers(sourceEvents);
            return;
        }

        foreach ((object key, Delegate eventHandler) in EventListReader.Entries(sourceEvents))
        {
            foreach (Delegate handler in eventHandler.GetInvocationList())
            {
                if (ShouldCloneHandler(source, handler))
                {
                    targetEvents.AddHandler(key, handler);
                }
            }
        }
    }

    // The handlers of the application are cloned: those of the form, and those of a class derived from DataRepeater.
    // Not cloned: the handlers of the DataRepeater itself, and the handlers a control of the template attached to
    // another control of the template (a UserControl to its own children), which the clone attaches again itself.
    private static bool ShouldCloneHandler(IComponent source, Delegate handler)
    {
        if (handler.Target is not Control target)
        {
            // A static handler, or the handler of an object that is not a control.
            return handler.Target is not (DataRepeaterBindingBase or Binding or ControlBindingsCollection);
        }

        if (target == source)
        {
            return false;
        }

        if (target is DataRepeater)
        {
            return handler.Method.DeclaringType != typeof(DataRepeater);
        }

        for (Control parent = target; parent is not null; parent = parent.Parent)
        {
            if (parent is DataRepeaterItem)
            {
                return false;
            }
        }

        return true;
    }

    // The entries of an EventHandlerList (a private linked list: key, handler, next).
    private static class EventListReader
    {
        private static readonly FieldInfo s_head = Field(typeof(EventHandlerList), "_head", "head");
        private static readonly FieldInfo s_key = Field(s_head?.FieldType, "_key", "key");
        private static readonly FieldInfo s_handler = Field(s_head?.FieldType, "_handler", "handler");
        private static readonly FieldInfo s_next = Field(s_head?.FieldType, "_next", "next");

        internal static bool IsSupported => s_head is not null && s_key is not null && s_handler is not null && s_next is not null;

        private static FieldInfo Field(Type type, params string[] names)
        {
            foreach (string name in names)
            {
                if (type?.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public) is { } field)
                {
                    return field;
                }
            }

            return null;
        }

        internal static List<(object Key, Delegate Handler)> Entries(EventHandlerList list)
        {
            List<(object, Delegate)> entries = [];
            for (object entry = s_head.GetValue(list); entry is not null; entry = s_next.GetValue(entry))
            {
                if (s_key.GetValue(entry) is { } key && s_handler.GetValue(entry) is Delegate handler)
                {
                    entries.Add((key, handler));
                }
            }

            // The list is a stack: the handlers come back in the order they were added.
            entries.Reverse();
            return entries;
        }
    }

    // A control of the template that is itself an extender provider for its children.
    private static void CopyExtender(Control source, Control target)
    {
        if (source is IExtenderProvider sourceExtender && target is IExtenderProvider targetExtender && source.HasChildren && target.HasChildren)
        {
            List<Control> children = [];
            foreach (Control child in source.Controls)
            {
                children.Add(child);
            }

            CopyExtenderProperties(sourceExtender, children, targetExtender, target.Controls, null);
        }
    }

    // owner: the item whose controls an extender provider of the form now holds values for; they are removed from the
    // provider when the item is disposed (a ToolTip keeps every control it has a text for).
    private static void CopyExtenderProperties(IExtenderProvider sourceExtender, IEnumerable<Control> sourceControls, IExtenderProvider targetExtender, ControlCollection targetControls, DataRepeaterItem owner)
    {
        Type providerType = sourceExtender.GetType();
        foreach (Attribute attribute in TypeDescriptor.GetAttributes(sourceExtender))
        {
            if (attribute is not ProvidePropertyAttribute { PropertyName: { } name })
            {
                continue;
            }

            MethodInfo getter = providerType.GetMethod("Get" + name);
            MethodInfo setter = providerType.GetMethod("Set" + name);
            if (getter is null || setter is null)
            {
                continue;
            }

            MethodInfo shouldSerialize = providerType.GetMethod("ShouldSerialize" + name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            DefaultValueAttribute defaultValue = getter.GetCustomAttribute<DefaultValueAttribute>();

            foreach (Control child in sourceControls)
            {
                try
                {
                    if (string.IsNullOrEmpty(child.Name)
                        || targetControls.Find(child.Name, searchAllChildren: true) is not [Control clone, ..]
                        || !targetExtender.CanExtend(clone)
                        || (shouldSerialize is not null && !Equals(true, shouldSerialize.Invoke(sourceExtender, [child]))))
                    {
                        continue;
                    }

                    object value = getter.Invoke(sourceExtender, [child]);
                    if (defaultValue is null || !Equals(value, defaultValue.Value))
                    {
                        setter.Invoke(targetExtender, [clone, value]);
                        if (owner is not null)
                        {
                            Type valueType = setter.GetParameters()[1].ParameterType;
                            object reset = defaultValue?.Value ?? (valueType.IsValueType ? Activator.CreateInstance(valueType) : null);
                            owner.Cleanups.Add(() => setter.Invoke(targetExtender, [clone, reset]));
                        }
                    }
                }
                catch (Exception ex) when (!ex.IsCriticalException())
                {
                    // The extender does not support this control.
                }
            }
        }
    }
}
