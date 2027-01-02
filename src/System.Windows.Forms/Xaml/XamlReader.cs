// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml;
using System.Xml.Linq;

namespace System.Windows.Forms;

/// <summary>
/// Reads the XAML design of a class and resolves all the types, properties, events and values.
/// </summary>
internal sealed class XamlReader
{
    private static readonly XNamespace X = XamlTypes.X;
    private static readonly XNamespace MC = "http://schemas.openxmlformats.org/markup-compatibility/2006";

    private readonly Type _type;
    private readonly string _resourceName;
    private readonly XamlTypes _types;
    private readonly XamlDocument _document;
    private readonly HashSet<string> _ignorable = new HashSet<string>();
    private bool _localizable;

    // all the named elements, including the ones that have not been read yet.
    private readonly Dictionary<string, NamedElement> _names = new Dictionary<string, NamedElement>();

    private sealed class NamedElement
    {
        public XElement Element;
        public XamlNode Node;
    }

    private XamlReader(Type type, string resourceName)
    {
        _type = type;
        _resourceName = resourceName;
        _types = new XamlTypes(type.Assembly);
        _document = new XamlDocument { Type = type, ResourceName = resourceName };
    }

    #region Resources

    /// <summary>
    /// Reads the design of the specified <paramref name="type" />.
    /// </summary>
    public static XamlDocument Read(Type type)
    {
        var fileName = GetFileName(type);
        var names = type.Assembly.GetManifestResourceNames();

        // the usual name of the resource, unless the namespace is different from the folder.
        var exactName = $"{type.Namespace}.{fileName}".TrimStart('.');
        var name = names.FirstOrDefault(n => n == exactName);
        if (name != null)
        {
            var root = Load(type, name);
            if (root.Attribute(X + "Class") == null || GetClass(root) == type.FullName)
                return new XamlReader(type, name).ReadRoot(root);
        }

        var candidates = names
            .Where(n => n == fileName || n.EndsWith("." + fileName, StringComparison.Ordinal) || n.EndsWith("/" + fileName, StringComparison.Ordinal))
            .ToArray();

        foreach (var candidate in candidates)
        {
            var root = Load(type, candidate);
            var className = GetClass(root);
            // x:Class can be omitted when no other class has the same name: the source of a VB class
            // doesn't have the root namespace.
            if (className == type.FullName || (className == null && candidates.Length == 1))
                return new XamlReader(type, candidate).ReadRoot(root);
        }

        throw new XamlLoadException(
            candidates.Length == 0
                ? $"The assembly {type.Assembly.GetName().Name} doesn't contain the design of {type.FullName}. Set the Build Action of {fileName} to Embedded Resource."
                : $"The design of {type.FullName} was not found. Set x:Class=\"{type.FullName}\" in the root element of its XAML.",
            fileName);
    }

    private static string GetFileName(Type type)
    {
        var name = type.Name;
        var generic = name.IndexOf('`');
        return (generic < 0 ? name : name.Substring(0, generic)) + ".Designer.xaml";
    }

    private static string GetClass(XElement root)
        => root.Attribute(X + "Class")?.Value.Trim();

    private static XElement Load(Type type, string resourceName)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        try
        {
            using (var stream = type.Assembly.GetManifestResourceStream(resourceName))
            using (var reader = XmlReader.Create(stream, settings))
                return XDocument.Load(reader, LoadOptions.SetLineInfo).Root;
        }
        catch (XmlException ex)
        {
            throw new XamlLoadException(ex.Message, resourceName, ex.LineNumber, ex.LinePosition, ex);
        }
    }

    #endregion

    #region Elements

    private XamlDocument ReadRoot(XElement element)
    {
        foreach (var prefix in ((string)element.Attribute(MC + "Ignorable") ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var ignored = element.GetNamespaceOfPrefix(prefix);
            if (ignored != null)
                _ignorable.Add(ignored.NamespaceName);
        }

        var className = GetClass(element);
        if (className != null && className != _type.FullName.Split('`')[0] && className != _type.FullName)
            throw Error(element, $"x:Class is {className} but the class that loads this XAML is {_type.FullName}.");

        var elementType = GetType(element);
        if (!elementType.IsAssignableFrom(_type))
            throw Error(element, $"{_type.Name} doesn't derive from {elementType.Name}.");

        _localizable = GetBoolean(element, X + "Localizable");
        FindNames(element);

        var root = CreateNode(element, _type, null);
        root.IsRoot = true;
        root.Name = (string)element.Attribute(X + "Name");
        _document.Root = root;
        if (root.Name != null)
            _names[root.Name].Node = root;

        if (_localizable)
            AddOperation(root, element, new XamlApplyResources { Key = "$this" });
        if (element.Attribute("Name") == null)
            AddName(root, element, root.Name ?? _type.Name.Split('`')[0]);

        ReadMembers(element, root, root);
        return _document;
    }

    // Extenders and references can use names that are declared later.
    private void FindNames(XElement root)
    {
        foreach (var element in root.DescendantsAndSelf())
        {
            var name = element.Attribute(X + "Name");
            if (name == null || IsIgnored(element.Name))
                continue;

            if (string.IsNullOrWhiteSpace(name.Value))
                throw Error(name, "x:Name is empty.");
            if (_names.ContainsKey(name.Value))
                throw Error(name, $"The name {name.Value} is used more than once.");

            _names.Add(name.Value, new NamedElement { Element = element });
        }
    }

    private XamlNode CreateNode(XElement element, Type type, XamlNode parent)
    {
        var node = new XamlNode
        {
            Index = _document.NodeCount++,
            Type = type,
            Parent = parent,
            Description = Describe(element)
        };
        SetPosition(node, element);
        return node;
    }

    /// <summary>
    /// Reads an element that represents an object.
    /// </summary>
    /// <param name="element">The element to read.</param>
    /// <param name="parent">The object that contains it.</param>
    /// <param name="owner">The component that is initialized before this object.</param>
    private XamlNode ReadObject(XElement element, XamlNode parent, XamlNode owner)
    {
        var type = GetType(element);
        var node = CreateNode(element, type, parent);
        node.Name = (string)element.Attribute(X + "Name");
        node.IsComponent = typeof(Control).IsAssignableFrom(type) || (node.Name != null && typeof(IComponent).IsAssignableFrom(type));

        if (element.Attribute(X + "ChildIndex") is XAttribute childIndex)
        {
            if (!int.TryParse(childIndex.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var index))
                throw Error(childIndex, "x:ChildIndex must be a number.");
            node.ChildIndex = index;
        }

        if (node.Name != null)
        {
            _names[node.Name].Node = node;
            FindMember(node, element);
        }

        if (!node.IsInherited)
            FindConstructor(node, element);

        if (node.IsComponent || node.Name != null)
            _document.Created.Add(node);
        if (node.IsComponent)
            owner?.Descendants.Add(node);

        if (_localizable && node.Name != null)
            AddOperation(node, element, new XamlApplyResources { Key = node.Name });
        if (node.Name != null && !node.IsInherited && element.Attribute("Name") == null && typeof(IComponent).IsAssignableFrom(type))
            AddName(node, element, node.Name);

        ReadMembers(element, node, node.IsComponent ? node : owner);
        return node;
    }

    // Finds the field of a new component, or the inherited component.
    private void FindMember(XamlNode node, XElement element)
    {
        node.Member = XamlTypes.FindOwnMember(_type, node.Name);
        if (node.Member != null)
        {
            if (!node.Member.MemberType.IsAssignableFrom(node.Type))
                throw Error(element, $"{node.Name} is declared as a {node.Member.MemberType.Name} in {_type.Name} and cannot be a {node.Type.Name}.");
            return;
        }

        node.Member = XamlTypes.FindInheritedMember(_type, node.Name, out var inaccessible);
        if (node.Member != null)
        {
            node.IsInherited = true;

            // the actual type is verified again when the component is loaded.
            var memberType = node.Member.MemberType;
            if (!memberType.IsInterface && !node.Type.IsInterface && !memberType.IsAssignableFrom(node.Type) && !node.Type.IsAssignableFrom(memberType))
                throw Error(element, $"{node.Name} is a {memberType.Name} inherited from {node.Member.DeclaringType.Name} and cannot become a {node.Type.Name}.");
        }
        else if (inaccessible != null)
        {
            throw Error(element, $"{node.Name} is not accessible: it's private or internal in {inaccessible.Name}. Change it to protected in {inaccessible.Name}, or use a different name.");
        }
    }

    private void FindConstructor(XamlNode node, XElement element)
    {
        var type = node.Type;
        if (type.IsAbstract)
            throw Error(element, $"{type.Name} is abstract and cannot be created.");

        if (typeof(IComponent).IsAssignableFrom(type) && (node.IsComponent || node.Name != null))
            node.ContainerConstructor = type.GetConstructor(new[] { typeof(IContainer) });

        if (node.ContainerConstructor == null && !type.IsValueType && type.GetConstructor(Type.EmptyTypes) == null)
            throw Error(element, $"{type.Name} doesn't have a public constructor without arguments.");
    }

    private void AddName(XamlNode node, XElement element, string name)
    {
        var property = XamlTypes.FindProperty(node.Type, "Name");
        if (property?.PropertyType == typeof(string) && XamlTypes.CanWrite(property, false))
            AddOperation(node, element, new XamlSetProperty { Key = "Name", Property = property, Value = new XamlConstant(name) });
    }

    // Reads the attributes and the child elements.
    private void ReadMembers(XElement element, XamlNode node, XamlNode owner)
    {
        foreach (var attribute in element.Attributes())
        {
            if (IsXmlAttribute(attribute) || attribute.Name.Namespace == MC || IsIgnored(attribute.Name))
                continue;

            if (attribute.Name.Namespace == X)
                CheckDirective(attribute, node);
            else
                ReadAttribute(attribute, node);
        }

        var children = new List<XElement>();
        foreach (var child in element.Elements().Where(e => !IsIgnored(e.Name)))
        {
            if (!ReadPropertyElement(child, node, owner))
                children.Add(child);
        }

        if (children.Count > 0)
            ReadChildren(children, node, owner);
        else if (GetText(element).Length > 0 && !element.HasElements)
            throw Error(element, $"{node.Type.Name} doesn't accept text. Use <{element.Name.LocalName}.Text>.");

        // the same order of the designer; OrderBy() is stable.
        var sorted = node.Operations.OrderBy(o => o.Order).ThenBy(o => o.Order == 1 ? o.Key : null, StringComparer.OrdinalIgnoreCase).ToArray();
        node.Operations.Clear();
        node.Operations.AddRange(sorted);
    }

    // xmlns, xml:space: they are about the document and not about the object.
    private static bool IsXmlAttribute(XAttribute attribute)
        => attribute.IsNamespaceDeclaration || attribute.Name.Namespace == XNamespace.Xml;

    private void CheckDirective(XAttribute attribute, XamlNode node)
    {
        switch (attribute.Name.LocalName)
        {
            case "Name":
            case "ChildIndex" when !node.IsRoot && node.ContentProperty == null:
            case "Class" when node.IsRoot:
            case "Localizable" when node.IsRoot:
                return;

            default:
                throw Error(attribute, $"x:{attribute.Name.LocalName} is not valid here.");
        }
    }

    // Child elements that are not in a property element are child controls.
    private void ReadChildren(List<XElement> children, XamlNode node, XamlNode owner)
    {
        if (!typeof(Control).IsAssignableFrom(node.Type))
            throw Error(children[0], $"{node.Type.Name} doesn't have child controls. Place the element in a property element, for example <{node.Type.Name}.Items>.");

        foreach (var child in children)
        {
            var type = GetType(child);
            if (!typeof(Control).IsAssignableFrom(type))
            {
                throw Error(child, typeof(IComponent).IsAssignableFrom(type)
                    ? $"{type.Name} is not a control. Place components in <{_document.Root.Type.BaseType.Name}.Components>, and items in their property element, for example <{node.Type.Name}.Items>."
                    : $"{type.Name} is not a control. Place it in a property element, for example <{node.Type.Name}.Items>.");
            }
        }

        AddItems(children[0], XamlTypes.FindProperty(node.Type, "Controls"), children, node, owner);
    }

    /// <summary>
    /// Reads &lt;ListView.Columns&gt; or &lt;toolTip1.ToolTip&gt;.
    /// </summary>
    /// <returns>False when the element is an object.</returns>
    private bool ReadPropertyElement(XElement element, XamlNode node, XamlNode owner)
    {
        var name = element.Name.LocalName;
        var dot = name.LastIndexOf('.');
        if (dot < 1)
            return false;

        var prefix = name.Substring(0, dot);
        name = name.Substring(dot + 1);

        // a property of this object: the prefix is its class or a base class.
        var type = _names.ContainsKey(prefix) ? null : FindType(element, element.Name.Namespace, prefix);
        if (type != null && type.IsAssignableFrom(node.Type))
        {
            if (node.IsRoot && name == "Components")
            {
                ReadComponents(element, node);
                return true;
            }

            var property = XamlTypes.FindProperty(node.Type, name, node.IsRoot);
            if (property == null)
            {
                if (type.GetNestedType(name) != null)
                    return false;

                throw Error(element, $"{node.Type.Name} doesn't have the property {name}.");
            }

            ReadPropertyElement(element, property, node, owner);
            return true;
        }

        // a property provided by another component.
        var provider = FindProvider(prefix, type, node);
        if (provider != null)
        {
            var operation = CreateExtender(element, prefix, name, provider, node);
            operation.Value = ReadValue(element, operation.Setter.GetParameters()[1].ParameterType, null, node, owner);
            AddOperation(node, element, operation);
            return true;
        }

        // a nested class.
        return false;
    }

    private void ReadPropertyElement(XElement element, PropertyInfo property, XamlNode node, XamlNode owner)
    {
        var children = element.Elements().Where(e => !IsIgnored(e.Name)).ToList();
        var hasAttributes = element.Attributes().Any(a => !IsXmlAttribute(a) && a.Name != X + "Clear" && !IsIgnored(a.Name));
        var canWrite = XamlTypes.CanWrite(property, node.IsRoot);
        var isCollection = !property.PropertyType.IsArray && IsCollection(property.PropertyType);

        // <ListView.Columns>
        if (isCollection && !hasAttributes && !(canWrite && children.Count == 1 && property.PropertyType.IsAssignableFrom(FindElementType(children[0]) ?? typeof(void))))
        {
            AddItems(element, property, children, node, owner);
            return;
        }

        // <Panel.Font>, <DataGridView.DefaultCellStyle>, <Form.Accelerators>
        if (canWrite && !hasAttributes)
        {
            AddSetProperty(node, element, property, ReadValue(element, property.PropertyType, property, node, owner));
            return;
        }

        // <SplitContainer.Panel1>, <TextBox.Label Position="Left">
        if (property.PropertyType.IsValueType || property.PropertyType == typeof(string))
            throw Error(element, $"{node.Type.Name}.{property.Name} is read-only.");

        var content = CreateNode(element, property.PropertyType, node);
        content.ContentProperty = property;
        ReadMembers(element, content, owner);
        AddOperation(node, element, new XamlSetContent { Key = property.Name, Content = content });

        if (content.HasChildControls)
            (owner ?? node).LayoutPanels.Add(content);
    }

    private void ReadComponents(XElement element, XamlNode root)
    {
        foreach (var child in element.Elements().Where(e => !IsIgnored(e.Name)))
        {
            var type = GetType(child);
            if (!typeof(IComponent).IsAssignableFrom(type))
                throw Error(child, $"{type.Name} is not a component.");
            if (child.Attribute(X + "Name") == null)
                throw Error(child, $"{Describe(child)} needs an x:Name.");

            _document.Components.Add(ReadObject(child, root, null));
        }
    }

    /// <summary>
    /// Adds the elements to a collection.
    /// </summary>
    private void AddItems(XElement element, PropertyInfo collection, List<XElement> children, XamlNode node, XamlNode owner)
    {
        var isControls = typeof(Control.ControlCollection).IsAssignableFrom(collection.PropertyType);
        var operation = new XamlAddItems
        {
            Key = collection.Name,
            Property = collection,
            Clear = GetBoolean(element, X + "Clear")
        };

        if (operation.Clear && !typeof(IList).IsAssignableFrom(collection.PropertyType))
            throw Error(element, $"{collection.Name} cannot be cleared.");

        // the designer suspends the layout of a ToolStrip too.
        var suspendsLayout = isControls || typeof(ToolStripItemCollection).IsAssignableFrom(collection.PropertyType);

        foreach (var child in children)
        {
            var value = ReadElement(child, typeof(object), node, owner);
            if ((value as XamlNodeValue)?.Node is XamlNode item)
            {
                node.HasChildControls |= suspendsLayout;

                if (item.ChildIndex != null)
                {
                    if (!isControls)
                        throw Error(child, "x:ChildIndex is valid only for controls.");
                    operation.Reordered.Add(item);
                }

                // an inherited component keeps its parent, unless it's placed in a container created here.
                if (item.IsInherited && !node.IsNew)
                    continue;
            }
            operation.Items.Add(value);
        }

        if (children.Count == 0 && GetText(element).Length > 0)
            operation.Items.Add(ReadText(element, GetText(element), typeof(object), null));

        AddOperation(node, element, operation);
    }

    /// <summary>
    /// Reads the content of a property element.
    /// </summary>
    private XamlValue ReadValue(XElement element, Type type, PropertyInfo property, XamlNode node, XamlNode owner)
    {
        var children = element.Elements().Where(e => !IsIgnored(e.Name)).ToList();
        if (children.Count == 0)
            return ReadText(element, GetText(element), type, property);

        if (type.IsArray)
        {
            var itemType = type.GetElementType();
            return new XamlArray(itemType, children.Select(c => ReadElement(c, itemType, node, owner)).ToArray());
        }

        if (children.Count > 1)
            throw Error(children[1], $"<{element.Name.LocalName}> accepts one element.");

        return ReadElement(children[0], type, node, owner);
    }

    /// <summary>
    /// Reads an element used as a value: an object, a primitive value, or a markup extension.
    /// </summary>
    private XamlValue ReadElement(XElement element, Type type, XamlNode parent, XamlNode owner)
    {
        var text = GetText(element);

        // <Resource>button1.Image</Resource>, <x:Reference>button1</x:Reference>, <x:Null/>.
        if (IsMarkupName(element.Name.Namespace, element.Name.LocalName) && element.Name.LocalName != "Binding")
        {
            var markup = new XamlMarkupExtension { Name = element.Name.LocalName };
            if (text.Length > 0)
                markup.Positional.Add(text);
            return ReadMarkup(element, markup, element.Name.Namespace, type);
        }

        var elementType = GetType(element);
        if (type != typeof(object) && !type.IsAssignableFrom(elementType))
            throw Error(element, $"A {elementType.Name} cannot be used as a {type.Name}.");

        // <x:String>text</x:String>
        if (!element.HasElements && element.Attributes().All(IsXmlAttribute) && (text.Length > 0 || elementType == typeof(string)))
            return ReadText(element, text, elementType, null);

        return new XamlNodeValue(ReadObject(element, parent, owner));
    }

    #endregion

    #region Attributes

    private void ReadAttribute(XAttribute attribute, XamlNode node)
    {
        var name = attribute.Name.LocalName;
        var dot = name.LastIndexOf('.');
        if (dot > 0)
        {
            ReadDottedAttribute(attribute, name.Substring(0, dot), name.Substring(dot + 1), node);
            return;
        }

        if (attribute.Name.Namespace != XNamespace.None)
            throw Error(attribute, $"Unknown attribute {attribute.Name.LocalName}.");

        var property = XamlTypes.FindProperty(node.Type, name, node.IsRoot);
        if (property != null)
        {
            if (IsBinding(attribute))
                AddBinding(attribute, property, node);
            else
                AddSetProperty(node, attribute, property, ReadText(attribute, attribute.Value, property.PropertyType, property));
            return;
        }

        var eventInfo = XamlTypes.FindEvent(node.Type, name);
        if (eventInfo != null)
        {
            AddHandler(attribute, eventInfo, node);
            return;
        }

        throw Error(attribute, $"{node.Type.Name} doesn't have the property or event {name}.");
    }

    // Label.Position="Left", toolTip1.ToolTip="Save", TableLayoutPanel.Row="1", or animation1.Animation.Name="fadeIn".
    private void ReadDottedAttribute(XAttribute attribute, string prefix, string name, XamlNode node)
    {
        var first = prefix.Split('.')[0];
        if (!_names.ContainsKey(first) && attribute.Name.Namespace == XNamespace.None)
        {
            var property = XamlTypes.FindProperty(node.Type, first, node.IsRoot);
            if (property != null)
            {
                ReadContentAttribute(attribute, prefix.Split('.'), name, node);
                return;
            }
        }

        // the provider is a component of this class or of a base class.
        if (first != prefix && FindProvider(first, null, node) != null)
        {
            ReadExtenderContent(attribute, first, prefix.Substring(first.Length + 1), name, node);
            return;
        }

        var xmlns = attribute.Name.Namespace == XNamespace.None ? attribute.Parent.GetDefaultNamespace() : attribute.Name.Namespace;
        var provider = FindProvider(prefix, _names.ContainsKey(prefix) ? null : FindType(attribute, xmlns, prefix), node);
        if (provider == null)
            throw Error(attribute, $"{prefix} is not a property of {node.Type.Name}, a component of {_type.Name}, or the class of a container of this element.");

        var operation = CreateExtender(attribute, prefix, name, provider, node);
        operation.Value = ReadText(attribute, attribute.Value, operation.Setter.GetParameters()[1].ParameterType, null);
        AddOperation(node, attribute, operation);
    }

    // Changes a property of the object returned by another property.
    private void ReadContentAttribute(XAttribute attribute, string[] path, string name, XamlNode node)
    {
        var target = node;
        foreach (var part in path)
        {
            var property = XamlTypes.FindProperty(target.Type, part, target.IsRoot)
                ?? throw Error(attribute, $"{target.Type.Name} doesn't have the property {part}.");

            if (property.PropertyType.IsValueType || property.PropertyType == typeof(string))
                throw Error(attribute, $"{part} is a value and its properties cannot be changed. Set {part}.");

            var content = new XamlNode
            {
                Index = _document.NodeCount++,
                Type = property.PropertyType,
                Parent = target,
                ContentProperty = property
            };
            Position(content, attribute, node);
            AddOperation(target, attribute, new XamlSetContent { Key = property.Name, Content = content });
            target = content;
        }

        var targetProperty = XamlTypes.FindProperty(target.Type, name)
            ?? throw Error(attribute, $"{target.Type.Name} doesn't have the property {name}.");
        AddSetProperty(target, attribute, targetProperty, ReadText(attribute, attribute.Value, targetProperty.PropertyType, targetProperty));
    }

    private void AddSetProperty(XamlNode node, XObject source, PropertyInfo property, XamlValue value)
    {
        if (!XamlTypes.CanWrite(property, node.IsRoot))
            throw Error(source, $"{node.Type.Name}.{property.Name} is read-only.");

        // a panel can be collapsed only after its size is set.
        var last = typeof(SplitContainer).IsAssignableFrom(node.Type)
            && (property.Name == nameof(SplitContainer.Panel1Collapsed) || property.Name == nameof(SplitContainer.Panel2Collapsed));

        AddOperation(node, source, new XamlSetProperty(last) { Key = property.Name, Property = property, Value = value });
    }

    private void AddHandler(XAttribute attribute, EventInfo eventInfo, XamlNode node)
    {
        var name = attribute.Value.Trim();
        var method = XamlTypes.FindHandler(_type, name, eventInfo.EventHandlerType, out var exists);
        if (method == null)
        {
            var arguments = string.Join(", ", eventInfo.EventHandlerType.GetMethod("Invoke").GetParameters().Select(p => $"{p.ParameterType.Name} {p.Name}"));
            throw Error(attribute, exists
                ? $"The arguments of {_type.Name}.{name} don't match the event {eventInfo.Name}: {name}({arguments})."
                : $"{_type.Name} doesn't have the method {name}({arguments}).");
        }
        AddOperation(node, attribute, new XamlAddHandler { Key = eventInfo.Name, Event = eventInfo, Method = method });
    }

    private void AddOperation(XamlNode node, XObject source, XamlOperation operation)
    {
        Position(operation, source, node);
        node.Operations.Add(operation);
    }

    #endregion

    #region Extenders

    // Finds the component that provides a property: by its name, or the closest container of the specified class.
    private Tuple<Type, XamlValue> FindProvider(string prefix, Type type, XamlNode node)
    {
        if (_names.TryGetValue(prefix, out var named))
        {
            var providerType = named.Element.Parent == null ? _type : GetType(named.Element);
            return Tuple.Create(providerType, (XamlValue)new XamlReference(() => named.Node));
        }

        var member = XamlTypes.FindInheritedMember(_type, prefix, out _);
        if (member != null)
            return Tuple.Create(member.MemberType, (XamlValue)new XamlReference(member));

        // a static class that adds properties to every control: Nt.Material="Glass".
        if (type != null && type.IsAbstract && type.IsSealed)
            return Tuple.Create(type, (XamlValue)new XamlConstant(null));

        if (type != null)
        {
            for (var parent = node.Parent; parent != null; parent = parent.Parent)
            {
                var container = parent;
                if (type.IsAssignableFrom(container.Type))
                    return Tuple.Create(parent.Type, (XamlValue)new XamlReference(() => container));
            }
        }
        return null;
    }

    private XamlSetExtender CreateExtender(XObject source, string prefix, string name, Tuple<Type, XamlValue> provider, XamlNode node)
    {
        var isStatic = provider.Item1.IsAbstract && provider.Item1.IsSealed;
        var setter = provider.Item1
            .GetMethods((isStatic ? BindingFlags.Static : BindingFlags.Instance) | BindingFlags.Public)
            .Where(m => m.Name == "Set" + name && m.GetParameters().Length == 2 && m.GetParameters()[0].ParameterType.IsAssignableFrom(node.Type))
            .OrderBy(m => m.GetParameters()[0].ParameterType == typeof(object) ? 1 : 0)
            .FirstOrDefault();

        if (setter == null)
            throw Error(source, $"{prefix} ({provider.Item1.Name}) doesn't provide the property {name} to a {node.Type.Name}.");

        return new XamlSetExtender { Key = name, Provider = provider.Item2, Setter = setter };
    }

    // Changes a property of the object that the provider keeps for the control: this.animation1.GetAnimation(this.button1).Name = "fadeIn".
    private void ReadExtenderContent(XAttribute attribute, string prefix, string name, string contentName, XamlNode node)
    {
        var provider = FindProvider(prefix, null, node);
        var getter = provider.Item1
            .GetMethods(BindingFlags.Instance | BindingFlags.Public)
            .FirstOrDefault(m => m.Name == "Get" + name && m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType.IsAssignableFrom(node.Type))
            ?? throw Error(attribute, $"{prefix} ({provider.Item1.Name}) doesn't provide the property {name} to a {node.Type.Name}.");

        var property = XamlTypes.FindProperty(getter.ReturnType, contentName);
        if (property == null || getter.ReturnType.IsValueType || !XamlTypes.CanWrite(property, false))
            throw Error(attribute, $"{prefix}.{name} doesn't have the property {contentName}, or it's read-only.");

        AddOperation(node, attribute, new XamlSetExtenderContent
        {
            Key = name + "." + contentName,
            Provider = provider.Item2,
            Getter = getter,
            Property = property,
            Value = ReadText(attribute, attribute.Value, property.PropertyType, property)
        });
    }

    #endregion

    #region Values

    /// <summary>
    /// Converts the text of an attribute or of an element.
    /// </summary>
    private XamlValue ReadText(XObject source, string text, Type type, PropertyInfo property)
    {
        if (XamlMarkupExtension.IsMarkup(text))
        {
            var markup = ParseMarkup(source, text);
            return ReadMarkup(source, markup, GetMarkupNamespace(source, markup), type);
        }

        return ConvertText(source, XamlMarkupExtension.Unescape(text), type, property);
    }

    private XamlValue ConvertText(XObject source, string text, Type type, PropertyInfo property)
    {
        if (type == typeof(string) || type == typeof(object))
            return new XamlConstant(text);

        try
        {
            if (type.IsArray)
                return ConvertArray(source, text, type.GetElementType());

            var valueType = Nullable.GetUnderlyingType(type) ?? type;
            if (text.Length == 0 && valueType != type)
                return new XamlConstant(null);

            if (valueType.IsEnum)
                return new XamlConstant(Enum.Parse(valueType, text));

            // theme colors: the converter accepts them only in quotes.
            if (valueType == typeof(Color) && text.StartsWith("@", StringComparison.Ordinal))
                return new XamlConstant(Color.FromName(text));

            var converter = GetConverter(property, valueType);
            if (converter.CanConvertFrom(typeof(string)))
            {
                var value = converter.ConvertFromString(null, CultureInfo.InvariantCulture, text);
                if (value == null || type.IsInstanceOfType(value))
                {
                    return value == null || valueType.IsValueType || value is CultureInfo
                        ? (XamlValue)new XamlConstant(value)
                        : new XamlConvertedText(converter, text);
                }
            }
        }
        catch (Exception ex) when (!(ex is XamlLoadException))
        {
            throw Error(source, $"\"{text}\" is not a valid {type.Name}. {ex.Message}", ex);
        }

        var hint = "";
        if (type == typeof(Type))
            hint = $" Use {{x:Type {text}}}.";
        else if (typeof(IComponent).IsAssignableFrom(type) || type.IsInterface)
            hint = $" To use a component, write {{x:Reference {text}}}.";
        else if (typeof(Image).IsAssignableFrom(type))
            hint = " Use {Resource name} or {x:Static resource}.";

        throw Error(source, $"\"{text}\" cannot be converted to a {type.Name}.{hint}");
    }

    private static TypeConverter GetConverter(PropertyInfo property, Type type)
    {
        // the property may define its own converter.
        var converter = property == null ? null : TypeDescriptor.GetProperties(property.ReflectedType)[property.Name]?.Converter;
        return converter != null && converter.CanConvertFrom(typeof(string)) ? converter : TypeDescriptor.GetConverter(type);
    }

    // Comma separated values; strings that contain a comma are written in single quotes.
    private XamlValue ConvertArray(XObject source, string text, Type itemType)
    {
        if (itemType != typeof(string) && !itemType.IsPrimitive && !itemType.IsEnum && itemType != typeof(decimal) && itemType != typeof(DateTime) && itemType != typeof(TimeSpan))
            throw Error(source, $"Use a property element to define an array of {itemType.Name}.");

        var items = new List<XamlValue>();
        for (var pos = 0; pos < text.Length;)
        {
            while (pos < text.Length && char.IsWhiteSpace(text[pos]))
                pos++;

            string item;
            if (pos < text.Length && text[pos] == '\'')
            {
                var end = text.IndexOf('\'', pos + 1);
                if (end < 0)
                    throw new FormatException("The closing quote is missing.");
                item = text.Substring(pos + 1, end - pos - 1);
                pos = end + 1;
                while (pos < text.Length && char.IsWhiteSpace(text[pos]))
                    pos++;
                if (pos < text.Length && text[pos] != ',')
                    throw new FormatException("A comma is missing after the closing quote.");
            }
            else
            {
                var end = text.IndexOf(',', pos);
                if (end < 0)
                    end = text.Length;
                item = text.Substring(pos, end - pos).Trim();
                pos = end;
            }
            pos++;
            items.Add(ConvertArrayItem(source, item, itemType));
        }
        return new XamlArray(itemType, items.ToArray());
    }

    // Control+S: an item combines the flags with a plus since the comma separates the items.
    private XamlValue ConvertArrayItem(XObject source, string item, Type itemType)
        => ConvertText(source, itemType.IsEnum ? item.Replace('+', ',') : item, itemType, null);

    #endregion

    #region Markup Extensions

    private bool IsBinding(XAttribute attribute)
        => XamlMarkupExtension.IsMarkup(attribute.Value) && ParseMarkup(attribute, attribute.Value).Name == "Binding";

    private XamlMarkupExtension ParseMarkup(XObject source, string text)
    {
        try
        {
            return XamlMarkupExtension.Parse(text);
        }
        catch (FormatException ex)
        {
            throw Error(source, ex.Message, ex);
        }
    }

    // Splits the prefix from the name.
    private XNamespace GetMarkupNamespace(XObject source, XamlMarkupExtension markup)
        => GetNamespace(source, ref markup.Name);

    private XNamespace GetNamespace(XObject source, ref string name)
    {
        var element = source as XElement ?? source.Parent;
        var colon = name.IndexOf(':');
        if (colon < 0)
            return element.GetDefaultNamespace();

        var prefix = name.Substring(0, colon);
        name = name.Substring(colon + 1);
        return element.GetNamespaceOfPrefix(prefix) ?? throw Error(source, $"The prefix {prefix} is not declared.");
    }

    private static bool IsMarkupName(XNamespace xmlns, string name)
    {
        return xmlns == X
            ? name == "Reference" || name == "Static" || name == "Type" || name == "Null"
            : xmlns == XamlLoader.XmlNamespace && (name == "Resource" || name == "Binding");
    }

    private XamlValue ReadMarkup(XObject source, XamlMarkupExtension markup, XNamespace xmlns, Type type)
    {
        if (!IsMarkupName(xmlns, markup.Name))
            throw Error(source, $"Unknown markup extension {{{markup.Name}}}. To use a value that starts with a brace, write {{}} before it.");
        if (markup.Name == "Binding")
            throw Error(source, "{Binding} can be used only in the attributes of a control, to bind one of its properties.");

        if (markup.Name == "Null")
        {
            if (type.IsValueType && Nullable.GetUnderlyingType(type) == null)
                throw Error(source, $"A {type.Name} cannot be null.");
            return new XamlConstant(null);
        }

        if (markup.Positional.Count != 1 || markup.Named.Count > 0 || !(markup.Positional[0] is string argument) || argument.Length == 0)
            throw Error(source, $"{{{markup.Name}}} needs one name.");

        switch (markup.Name)
        {
            case "Resource":
                return new XamlResource(argument, type);

            case "Static":
                return ReadStatic(source, argument, type);

            case "Type":
                if (!type.IsAssignableFrom(typeof(Type)))
                    throw Error(source, $"A type cannot be used as a {type.Name}.");
                return new XamlConstant(ReadType(source, argument));

            default:
                return ReadReference(source, argument, type);
        }
    }

    private Type ReadType(XObject source, string name)
    {
        var fullName = name;
        var xmlns = GetNamespace(source, ref name);
        return FindType(source, xmlns, name) ?? throw Error(source, $"Unknown type {fullName}.");
    }

    private XamlValue ReadStatic(XObject source, string name, Type type)
    {
        var dot = name.LastIndexOf('.');
        if (dot < 1)
            throw Error(source, "{x:Static} needs a type and a member: {x:Static properties:Resources.logo}.");

        var owner = ReadType(source, name.Substring(0, dot));
        var memberName = name.Substring(dot + 1);

        // the resources of the project are internal.
        var flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.FlattenHierarchy;
        if (owner.Assembly == _type.Assembly)
            flags |= BindingFlags.NonPublic;

        var member = (MemberInfo)owner.GetProperty(memberName, flags) ?? owner.GetField(memberName, flags);
        if (member == null)
            throw Error(source, $"{owner.Name} doesn't have the static property or field {memberName}.");

        return new XamlStatic(member, type);
    }

    private XamlValue ReadReference(XObject source, string name, Type type)
    {
        var parts = name.Split('.');
        Type valueType;
        XamlMember member = null;
        Func<XamlNode> node = null;

        if (_names.TryGetValue(parts[0], out var named))
        {
            valueType = named.Element.Parent == null ? _type : GetType(named.Element);
            node = () => named.Node;
        }
        else if (parts[0] == _type.Name)
        {
            valueType = _type;
            node = () => _document.Root;
        }
        else
        {
            member = XamlTypes.FindInheritedMember(_type, parts[0], out _)
                ?? throw Error(source, $"There is no component with the name {parts[0]}.");
            valueType = member.MemberType;
        }

        // splitContainer1.Panel1
        var path = new List<PropertyInfo>();
        foreach (var part in parts.Skip(1))
        {
            var property = XamlTypes.FindProperty(valueType, part) ?? throw Error(source, $"{valueType.Name} doesn't have the property {part}.");
            path.Add(property);
            valueType = property.PropertyType;
        }

        if (!type.IsAssignableFrom(valueType) && !valueType.IsAssignableFrom(type) && !valueType.IsInterface)
            throw Error(source, $"{name} is a {valueType.Name} and cannot be used as a {type.Name}.");

        return node != null
            ? new XamlReference(node, path.ToArray())
            : new XamlReference(member, path.ToArray());
    }

    /// <summary>
    /// Text="{Binding Name, Source={x:Reference bindingSource1}, FormatString='N2'}"
    /// </summary>
    private void AddBinding(XAttribute attribute, PropertyInfo property, XamlNode node)
    {
        var markup = ParseMarkup(attribute, attribute.Value);
        if (GetMarkupNamespace(attribute, markup) != XamlLoader.XmlNamespace)
            throw Error(attribute, $"Unknown markup extension {{{markup.Name}}}.");

        var dataBindings = XamlTypes.FindProperty(node.Type, "DataBindings");
        if (dataBindings == null || !typeof(ControlBindingsCollection).IsAssignableFrom(dataBindings.PropertyType))
            throw Error(attribute, $"{node.Type.Name} doesn't support data binding.");

        var binding = new XamlAddBinding { Key = "DataBindings", DataBindings = dataBindings, PropertyName = property.Name };

        var arguments = markup.Named.ToList();
        if (markup.Positional.Count > 1)
            throw Error(attribute, "{Binding} accepts only one name without an equal sign: the data member.");
        if (markup.Positional.Count == 1)
            arguments.Insert(0, new KeyValuePair<string, object>("Path", markup.Positional[0]));

        foreach (var argument in arguments)
        {
            switch (argument.Key)
            {
                case "Path":
                    binding.DataMember = argument.Value as string ?? throw Error(attribute, "The data member of {Binding} must be a name.");
                    break;
                case "Source":
                    if (!(argument.Value is XamlMarkupExtension))
                        throw Error(attribute, $"The Source of {{Binding}} must be a component: Source={{x:Reference {argument.Value}}}.");
                    binding.Source = ReadArgument(attribute, argument.Value, typeof(object));
                    break;
                case "FormattingEnabled":
                    binding.FormattingEnabled = ReadConstant<bool>(attribute, argument);
                    break;
                case "DataSourceUpdateMode":
                    binding.DataSourceUpdateMode = ReadConstant<DataSourceUpdateMode>(attribute, argument);
                    break;
                case "ControlUpdateMode":
                    binding.ControlUpdateMode = ReadConstant<ControlUpdateMode>(attribute, argument);
                    break;
                case "FormatString":
                    binding.FormatString = ReadConstant<string>(attribute, argument);
                    break;
                case "NullValue":
                    binding.NullValue = ReadArgument(attribute, argument.Value, property.PropertyType);
                    break;
                case "DataSourceNullValue":
                    binding.DataSourceNullValue = ReadArgument(attribute, argument.Value, typeof(object));
                    break;
                case "FormatInfo":
                    binding.FormatInfo = argument.Value is string culture
                        ? new XamlConstant(CultureInfo.GetCultureInfo(culture))
                        : ReadArgument(attribute, argument.Value, typeof(IFormatProvider));
                    break;
                default:
                    throw Error(attribute, $"{{Binding}} doesn't have the argument {argument.Key}.");
            }
        }

        if (binding.Source == null)
            throw Error(attribute, "{Binding} needs a Source, for example Source={x:Reference bindingSource1}. Binding to a view model without a Source is not supported yet.");

        AddOperation(node, attribute, binding);
    }

    private XamlValue ReadArgument(XAttribute attribute, object value, Type type)
    {
        return value is XamlMarkupExtension markup
            ? ReadMarkup(attribute, markup, GetMarkupNamespace(attribute, markup), type)
            : ConvertText(attribute, (string)value, type, null);
    }

    private T ReadConstant<T>(XAttribute attribute, KeyValuePair<string, object> argument)
    {
        if (argument.Value is string text)
            return (T)ConvertText(attribute, text, typeof(T), null).GetValue(null);

        throw Error(attribute, $"{argument.Key} must be a {typeof(T).Name}.");
    }

    #endregion

    #region Utilities

    private Type GetType(XElement element)
        => FindElementType(element) ?? throw Error(element, $"Unknown element <{GetTagName(element)}>.");

    private Type FindElementType(XElement element)
        => FindType(element, element.Name.Namespace, element.Name.LocalName);

    private Type FindType(XObject source, XNamespace xmlns, string name)
    {
        try
        {
            return _types.FindType(xmlns, name);
        }
        catch (Exception ex) when (ex is FormatException || ex is IOException || ex is BadImageFormatException)
        {
            throw Error(source, ex.Message, ex);
        }
    }

    private static bool IsCollection(Type type)
        => typeof(IList).IsAssignableFrom(type)
            || (typeof(IEnumerable).IsAssignableFrom(type) && type != typeof(string) && !typeof(Control).IsAssignableFrom(type) && type.GetMethods().Any(m => m.Name == "Add" && m.GetParameters().Length == 1));

    private bool IsIgnored(XName name)
        => _ignorable.Contains(name.NamespaceName);

    private bool GetBoolean(XElement element, XName name)
    {
        var attribute = element.Attribute(name);
        if (attribute == null)
            return false;

        return bool.TryParse(attribute.Value, out var value) ? value : throw Error(attribute, $"x:{name.LocalName} must be True or False.");
    }

    // The text of the element, without the indentation unless xml:space is "preserve".
    private static string GetText(XElement element)
    {
        var text = string.Concat(element.Nodes().OfType<XText>().Select(t => t.Value));
        var space = element.AncestorsAndSelf().Select(e => e.Attribute(XNamespace.Xml + "space")).FirstOrDefault(a => a != null);
        return space?.Value == "preserve" ? text : text.Trim();
    }

    private static string GetTagName(XElement element)
    {
        var prefix = element.GetPrefixOfNamespace(element.Name.Namespace);
        return string.IsNullOrEmpty(prefix) ? element.Name.LocalName : prefix + ":" + element.Name.LocalName;
    }

    private static string Describe(XElement element)
    {
        var name = (string)element.Attribute(X + "Name");
        return name == null ? $"<{GetTagName(element)}>" : $"<{GetTagName(element)} x:Name=\"{name}\">";
    }

    private static void Position(XamlItem item, XObject source, XamlNode node)
    {
        SetPosition(item, source);
        item.Description = source is XAttribute attribute ? $"{node.Name ?? node.Type.Name}.{attribute.Name.LocalName}" : Describe((XElement)source);
    }

    private static void SetPosition(XamlItem item, IXmlLineInfo position)
    {
        item.LineNumber = position.LineNumber;
        item.LinePosition = position.LinePosition;
    }

    private XamlLoadException Error(IXmlLineInfo position, string message, Exception innerException = null)
        => new XamlLoadException(message, _resourceName, position.LineNumber, position.LinePosition, innerException);

    #endregion
}
