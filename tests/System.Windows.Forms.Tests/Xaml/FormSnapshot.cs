// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections;
using System.ComponentModel;
using System.Globalization;
using System.Reflection;

namespace System.Windows.Forms.Tests.Xaml;

/// <summary>
///  Everything a form holds as text lines: its fields, the z-order, the serialized properties and collections, the data
///  bindings, the values of the extender providers and the handlers of the events.
/// </summary>
internal sealed class FormSnapshot
{
    private const BindingFlags Declared = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    private readonly Control _root;
    private readonly List<string> _lines = [];
    private readonly HashSet<object> _visited = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<object, string> _names = new(ReferenceEqualityComparer.Instance);

    private FormSnapshot(Control root) => _root = root;

    public static void AssertEqual(Control expected, Control actual)
    {
        List<string> before = Take(expected);
        List<string> after = Take(actual);
        string[] missing = [.. before.Except(after)];
        string[] added = [.. after.Except(before)];
        Assert.True(missing.Length == 0 && added.Length == 0, $"Expected:\n{string.Join('\n', missing)}\n\nActual:\n{string.Join('\n', added)}");
        Assert.Equal(before, after);
        Assert.True(before.Count > 100, $"Only {before.Count} values were compared.");
    }

    public static List<string> Take(Control root)
    {
        FormSnapshot snapshot = new(root);
        snapshot._names[root] = "this";
        List<object> fields = [];
        for (Type? type = root.GetType(); type is not null && type.Assembly != typeof(Control).Assembly; type = type.BaseType)
        {
            foreach (FieldInfo field in type.GetFields(Declared).OrderBy(f => f.Name, StringComparer.Ordinal))
            {
                object? value = field.GetValue(root);
                if (value is IComponent)
                {
                    snapshot._names[value] = field.Name;
                    fields.Add(value);
                }
                else if (typeof(IComponent).IsAssignableFrom(field.FieldType))
                {
                    snapshot._lines.Add($"field {field.Name} null");
                }
            }
        }

        snapshot.Add("this", root);
        foreach (object field in fields)
        {
            snapshot.Add(snapshot._names[field], field);
        }

        foreach (IExtenderProvider provider in fields.OfType<IExtenderProvider>().Concat(snapshot._visited.OfType<IExtenderProvider>()).Distinct())
        {
            snapshot.AddExtender(provider);
        }

        return snapshot._lines;
    }

    private void Add(string path, object instance)
    {
        if (!_visited.Add(instance))
        {
            return;
        }

        if (instance is Control control)
        {
            _lines.Add($"{path}.Controls = {string.Join(", ", control.Controls.Cast<Control>().Select(Describe))}");
            _lines.Add($"{path}.Bounds = {control.Bounds}");
            foreach ((Control child, int index) in control.Controls.Cast<Control>().Select((c, i) => (c, i)))
            {
                Add(_names.GetValueOrDefault(child, $"{path}[{index}]"), child);
            }
        }

        foreach (PropertyDescriptor property in TypeDescriptor.GetProperties(instance).Sort())
        {
            if (property.SerializationVisibility == DesignerSerializationVisibility.Hidden || property.Name == "Controls"
                || (property.IsReadOnly && property.SerializationVisibility != DesignerSerializationVisibility.Content))
            {
                continue;
            }

            object? value;
            try
            {
                value = property.GetValue(instance);
            }
            catch (Exception e)
            {
                value = $"({(e.InnerException ?? e).GetType().Name})";
            }

            AddValue($"{path}.{property.Name}", value, property.SerializationVisibility == DesignerSerializationVisibility.Content);
        }

        AddEvents(path, instance);
    }

    private void AddValue(string path, object? value, bool content)
    {
        if (value is ControlBindingsCollection bindings)
        {
            foreach (Binding b in bindings)
            {
                _lines.Add($"{path} = {b.PropertyName} {Describe(b.DataSource)}.{b.BindingMemberInfo.BindingMember} {b.FormattingEnabled} {b.DataSourceUpdateMode} {b.ControlUpdateMode} [{b.NullValue}] [{b.FormatString}]");
            }

            return;
        }

        if (value is IEnumerable items and not string and not IComponent and not Image)
        {
            foreach ((object? item, int index) in items.Cast<object?>().Select((o, i) => (o, i)))
            {
                _lines.Add($"{path}[{index}] = {Describe(item)}");
                if (item is not null and not string and not Type and not Image && !item.GetType().IsValueType)
                {
                    Add(_names.GetValueOrDefault(item, $"{path}[{index}]"), item);
                }
            }

            return;
        }

        _lines.Add($"{path} = {Describe(value)}");
        if ((content || value is DataGridViewCellStyle) && value is not null && !_names.ContainsKey(value) && !value.GetType().IsValueType)
        {
            Add(path, value);
        }
    }

    private string Describe(object? value) => value switch
    {
        null => "null",
        _ when _names.TryGetValue(value, out string? name) => name,
        Type type => type.Name,
        Image image => $"Image {image.Width}x{image.Height}",
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        string text => text,
        Font font => font.ToString(),
        Control control => $"{control.GetType().Name} {control.Name}",
        ValueType => value.ToString()!,
        _ => value.GetType().Name,
    };

    /// <summary>The handlers of the form's own methods, in the EventHandlerList or in the fields of the events.</summary>
    private void AddEvents(string path, object instance)
    {
        if (instance is not IComponent)
        {
            return;
        }

        List<string> handlers = [];
        for (Type? type = instance.GetType(); type is not null; type = type.BaseType)
        {
            foreach (FieldInfo field in type.GetFields(Declared).Where(f => !f.IsStatic && typeof(Delegate).IsAssignableFrom(f.FieldType)))
            {
                AddHandlers(field.GetValue(instance) as Delegate);
            }

            foreach (PropertyInfo property in type.GetProperties(Declared).Where(p => p.PropertyType == typeof(EventHandlerList)))
            {
                object? entry = typeof(EventHandlerList).GetField("_head", Declared)!.GetValue(property.GetValue(instance));
                while (entry is not null)
                {
                    AddHandlers(entry.GetType().GetField("_handler", Declared)!.GetValue(entry) as Delegate);
                    entry = entry.GetType().GetField("_next", Declared)!.GetValue(entry);
                }
            }
        }

        handlers.Sort(StringComparer.Ordinal);
        _lines.AddRange(handlers.Distinct());

        void AddHandlers(Delegate? handler) => handlers.AddRange((handler?.GetInvocationList() ?? [])
            .Where(d => d.Method.DeclaringType!.IsInstanceOfType(_root) && d.Method.DeclaringType.Assembly != typeof(Control).Assembly)
            .Select(d => $"event {path} {handler!.GetType().Name} {d.Method.Name}"));
    }

    private void AddExtender(IExtenderProvider provider)
    {
        foreach (ProvidePropertyAttribute attribute in provider.GetType().GetCustomAttributes<ProvidePropertyAttribute>(true))
        {
            MethodInfo? getter = provider.GetType().GetMethods().FirstOrDefault(m => m.Name == "Get" + attribute.PropertyName && m.GetParameters().Length == 1);
            foreach ((object target, string name) in _names.Where(n => getter is not null && getter.GetParameters()[0].ParameterType.IsInstanceOfType(n.Key) && provider.CanExtend(n.Key)))
            {
                AddValue($"{Describe(provider)}.Get{attribute.PropertyName}({name})", getter!.Invoke(provider, [target]), false);
            }
        }
    }
}
