// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections;
using System.ComponentModel;
using System.Dynamic;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace System.Windows.Forms;

/// <summary>
///  Finds the members of list items that <see cref="TypeDescriptor"/> doesn't: the keys of dictionaries, the members
///  that an interface inherits, and paths such as <c>Address.City</c>.
/// </summary>
internal static class ItemMembers
{
    // The columns come from the keys of the first items only: the properties are asked for often.
    private const int ItemsWithKeys = 100;

    /// <summary>
    ///  Finds <paramref name="name"/>, a member name or a path, for items that have <paramref name="properties"/> and are
    ///  of <paramref name="itemType"/>.
    /// </summary>
    public static PropertyDescriptor? Find(PropertyDescriptorCollection properties, Type? itemType, string? name)
    {
        if (string.IsNullOrEmpty(name))
        {
            return null;
        }

        if (properties.Find(name, ignoreCase: true) is { } property)
        {
            return property;
        }

        if (itemType is { IsInterface: true } && !HasKeys(itemType))
        {
            foreach (Type inherited in itemType.GetInterfaces())
            {
                if (TypeDescriptor.GetProperties(inherited).Find(name, ignoreCase: true) is { } inheritedProperty)
                {
                    return inheritedProperty;
                }
            }
        }

        int dot = name.IndexOf('.');
        if (dot > 0 && dot < name.Length - 1
            && Find(properties, itemType, name[..dot]) is { } parent
            && !typeof(IList).IsAssignableFrom(parent.PropertyType)
            && Find(GetProperties(parent.PropertyType), parent.PropertyType, name[(dot + 1)..]) is { } child)
        {
            return new PathDescriptor(name, parent, child);
        }

        // Any key: the items that have it may come later.
        return itemType is not null && HasKeys(itemType) ? new KeyDescriptor(name, typeof(object)) : null;
    }

    /// <summary>
    ///  Whether <paramref name="list"/> can sort by the members that <see cref="Find"/> finds: a
    ///  <see cref="BindingView{T}"/>.
    /// </summary>
    public static bool SupportsMembers(IList? list) => list switch
    {
        BindingSource source => source.List != source && SupportsMembers(source.List),
        null => false,
        _ => list.GetType() is { IsGenericType: true } type && type.GetGenericTypeDefinition() == typeof(BindingView<>),
    };

    /// <summary>
    ///  Gets the list that a member such as <c>Customers.Name</c> or <c>Customers.Address.City</c> belongs to.
    /// </summary>
    /// <param name="context">The binding context.</param>
    /// <param name="source">The data source.</param>
    /// <param name="member">The member.</param>
    /// <param name="field">The part of the member after the lists: a name, or a path of the items.</param>
    public static CurrencyManager GetListManager(BindingContext context, object source, BindingMemberInfo member, out string field)
    {
        field = member.BindingField;
        string path = member.BindingPath;
        if (path.Length > 0 && context[source] is CurrencyManager manager)
        {
            int start = 0;
            while (start < path.Length)
            {
                int end = path.IndexOf('.', start);
                end = end < 0 ? path.Length : end;
                PropertyDescriptorCollection properties = manager.GetItemProperties();
                PropertyDescriptor? property = properties.Find(path[start..end], ignoreCase: true);
                if (property is not null && typeof(IList).IsAssignableFrom(property.PropertyType)
                    && context[source, path[..end]] is CurrencyManager related)
                {
                    manager = related;
                    start = end + 1;
                    continue;
                }

                string rest = member.BindingMember[start..];
                if (Find(properties, GetItemType(manager.List), rest) is not null)
                {
                    field = rest;
                    return manager;
                }

                break;
            }
        }

        return (CurrencyManager)context[source, path];
    }

    /// <summary>Gets the type of the items of a list, as <see cref="ListBindingHelper"/> does.</summary>
    public static Type? GetItemType(IList? list)
        => list is BindingSource source ? source.ItemType : ListBindingHelper.GetListItemType(list);

    /// <summary>
    ///  Gets a property for each key of the items of <paramref name="list"/>, whose type <see cref="HasKeys"/>. A list
    ///  without items has none.
    /// </summary>
    public static PropertyDescriptorCollection GetKeyProperties(IEnumerable list)
    {
        if (list is not IList items)
        {
            return new(null);
        }

        List<string> names = [];
        Dictionary<string, Type?> types = [];
        for (int i = 0; i < items.Count && i < ItemsWithKeys; i++)
        {
            foreach (string key in GetKeys(items[i]))
            {
                if (!types.TryGetValue(key, out Type? type))
                {
                    names.Add(key);
                }

                Type? valueType = GetValue(items[i], key)?.GetType();
                types[key] = type is null || type == valueType ? valueType : valueType is null ? type : typeof(object);
            }
        }

        return new([.. names.Select(name => new KeyDescriptor(name, types[name] ?? typeof(object)))]);
    }

    private static PropertyDescriptorCollection GetProperties(Type type) => TypeDescriptor.GetProperties(type);

    /// <summary>
    ///  Whether the items of a type are dictionaries with text keys, <see cref="ExpandoObject"/>s or JSON objects. Only
    ///  for the types of .NET: another type that is a dictionary too has properties of its own.
    /// </summary>
    public static bool HasKeys(Type type)
        => type == typeof(ExpandoObject)
            || type == typeof(JsonObject)
            || type == typeof(JsonNode)
            || (type.Namespace?.StartsWith("System.Collections", StringComparison.Ordinal) == true && IsTextDictionary(type));

    [UnconditionalSuppressMessage("Trimming", "IL2070", Justification = "An interface that is trimmed isn't used.")]
    private static bool IsTextDictionary(Type type)
        => IsTextDictionaryInterface(type) || type.GetInterfaces().Any(IsTextDictionaryInterface);

    private static bool IsTextDictionaryInterface(Type type)
        => type.IsGenericType && type.GetGenericTypeDefinition() is var definition
            && (definition == typeof(IDictionary<,>) || definition == typeof(IReadOnlyDictionary<,>))
            && type.GetGenericArguments()[0] == typeof(string);

    private static IEnumerable<string> GetKeys(object? item) => item switch
    {
        IDictionary<string, object?> values => values.Keys,
        JsonObject json => json.Select(pair => pair.Key),
        IDictionary values => values.Keys.OfType<string>(),
        _ => [],
    };

    private static object? GetValue(object? item, string key) => item switch
    {
        IDictionary<string, object?> values => values.TryGetValue(key, out object? value) ? value : null,
        JsonObject json => json.TryGetPropertyValue(key, out JsonNode? node) ? GetJsonValue(node) : null,
        IDictionary values => values.Contains(key) ? values[key] : null,
        _ => null,
    };

    private static object? GetJsonValue(JsonNode? node)
    {
        if (node is not JsonValue value)
        {
            return node;
        }

        object content = value.GetValue<object>();
        return content is not JsonElement element ? content : element.ValueKind switch
        {
            JsonValueKind.String => element.GetString(),
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Number => element.TryGetDecimal(out decimal number) ? number : element.GetDouble(),
            JsonValueKind.Null => null,
            _ => element.ToString(),
        };
    }

    private static void SetValue(object? item, string key, object? value)
    {
        if (value is DBNull)
        {
            value = null;
        }

        switch (item)
        {
            case IDictionary<string, object?> values:
                values[key] = value;
                break;
            case JsonObject json:
                json[key] = ToJson(value);
                break;
            case IDictionary values:
                values[key] = value;
                break;
        }
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Values of other types are written as text.")]
    private static JsonNode? ToJson(object? value) => value switch
    {
        null => null,
        JsonNode { Parent: null } node => node,
        JsonNode node => node.DeepClone(),
        string text => JsonValue.Create(text),
        bool flag => JsonValue.Create(flag),
        int number => JsonValue.Create(number),
        long number => JsonValue.Create(number),
        decimal number => JsonValue.Create(number),
        double number => JsonValue.Create(number),
        float number => JsonValue.Create(number),
        DateTime time => JsonValue.Create(time),
        DateTimeOffset time => JsonValue.Create(time),
        Guid id => JsonValue.Create(id),
        _ => JsonValue.Create(Convert.ToString(value, CultureInfo.InvariantCulture)),
    };

    /// <summary>A key of a dictionary, as a property.</summary>
    private sealed class KeyDescriptor(string name, Type type) : PropertyDescriptor(name, null)
    {
        public override Type ComponentType => typeof(object);
        public override Type PropertyType { get; } = type;
        public override bool IsReadOnly => false;
        public override bool SupportsChangeEvents => true;
        public override bool CanResetValue(object component) => false;
        public override void ResetValue(object component) { }
        public override bool ShouldSerializeValue(object component) => false;

        // An item without the key has no value for it.
        public override object? GetValue(object? component) => ItemMembers.GetValue(component, Name);

        public override void SetValue(object? component, object? value)
        {
            ItemMembers.SetValue(component, Name, value);
            if (component is not null and not INotifyPropertyChanged)
            {
                OnValueChanged(component, EventArgs.Empty);
            }
        }

        public override void AddValueChanged(object component, EventHandler handler)
        {
            if (component is INotifyPropertyChanged notify && GetValueChangedHandler(component) is null)
            {
                notify.PropertyChanged += Component_PropertyChanged;
            }

            base.AddValueChanged(component, handler);
        }

        public override void RemoveValueChanged(object component, EventHandler handler)
        {
            base.RemoveValueChanged(component, handler);
            if (component is INotifyPropertyChanged notify && GetValueChangedHandler(component) is null)
            {
                notify.PropertyChanged -= Component_PropertyChanged;
            }
        }

        private void Component_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (sender is not null && (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == Name))
            {
                OnValueChanged(sender, e);
            }
        }
    }

    /// <summary>
    ///  A path, as a property. Without an object on the way, its value is <see langword="null"/>.
    /// </summary>
    private sealed class PathDescriptor(string path, PropertyDescriptor parent, PropertyDescriptor child)
        : PropertyDescriptor(path, null)
    {
        public override Type ComponentType => parent.ComponentType;
        public override Type PropertyType => child.PropertyType;
        public override TypeConverter Converter => child.Converter;
        public override string DisplayName => child.DisplayName;
        public override bool IsReadOnly => child.IsReadOnly || (parent.PropertyType.IsValueType && parent.IsReadOnly);
        public override bool CanResetValue(object component) => false;
        public override void ResetValue(object component) { }
        public override bool ShouldSerializeValue(object component) => false;

        public override object? GetValue(object? component)
        {
            object? owner = component is null ? null : parent.GetValue(component);
            return owner is null or DBNull ? null : child.GetValue(owner);
        }

        public override void SetValue(object? component, object? value)
        {
            object? owner = component is null ? null : parent.GetValue(component);
            if (owner is null or DBNull)
            {
                throw new InvalidOperationException($"'{Name}' cannot be set because '{parent.Name}' is null.");
            }

            child.SetValue(owner, value);
            if (owner is ValueType)
            {
                parent.SetValue(component, owner);
            }
        }
    }
}
