// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Xml.Linq;

namespace System.Windows.Forms;

/// <summary>
/// Finds the types and the members named in the XAML.
/// </summary>
internal sealed class XamlTypes
{
    /// <summary>The namespace of x:Name, x:Class, x:Reference, etc.</summary>
    public static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";

    private const BindingFlags Declared = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    // namespaces of the default XML namespace. The designer (XamlNames) has the same list.
    private static readonly string[] _namespaces = { "System.Windows.Forms" };

    // x:String, x:Int32, etc.
    private static readonly Dictionary<string, Type> _primitives = new[]
    {
        typeof(object), typeof(string), typeof(bool), typeof(char), typeof(byte), typeof(short), typeof(int), typeof(long),
        typeof(float), typeof(double), typeof(decimal), typeof(DateTime), typeof(TimeSpan), typeof(Guid)
    }.ToDictionary(t => t.Name);

    private readonly Assembly _assembly;

    public XamlTypes(Assembly assembly) => _assembly = assembly;

    /// <summary>
    /// Returns the type of the element, or null when it doesn't exist.
    /// </summary>
    public Type FindType(XNamespace xmlns, string name)
    {
        // nested classes: ListViewItem.ListViewSubItem.
        name = name.Replace('.', '+');

        if (xmlns == X)
            return _primitives.TryGetValue(name, out var primitive) ? primitive : null;

        if (xmlns == XamlLoader.XmlNamespace)
        {
            var framework = typeof(Control).Assembly;
            return _namespaces
                .Select(n => framework.GetType(n + "." + name))
                .FirstOrDefault(t => t != null && t.IsVisible);
        }

        ParseNamespace(xmlns.NamespaceName, out var clrNamespace, out var assemblyName);
        var assembly = assemblyName == null ? _assembly : LoadAssembly(assemblyName);
        var type = assembly.GetType(clrNamespace.Length == 0 ? name : clrNamespace + "." + name);

        return type != null && (type.IsVisible || type.Assembly == _assembly) ? type : null;
    }

    // clr-namespace:Acme.Controls;assembly=Acme
    private static void ParseNamespace(string text, out string clrNamespace, out string assemblyName)
    {
        const string prefix = "clr-namespace:";
        const string assemblyPrefix = "assembly=";

        clrNamespace = null;
        assemblyName = null;

        var parts = text.Split(';');
        if (parts[0].StartsWith(prefix, StringComparison.Ordinal))
        {
            clrNamespace = parts[0].Substring(prefix.Length).Trim();
            foreach (var part in parts.Skip(1).Select(p => p.Trim()))
            {
                if (part.StartsWith(assemblyPrefix, StringComparison.Ordinal))
                    assemblyName = part.Substring(assemblyPrefix.Length).Trim();
            }
        }

        if (clrNamespace == null)
        {
            throw new FormatException(text.Length == 0
                ? $"The default XML namespace is missing: add xmlns=\"{XamlLoader.XmlNamespace}\" to the root element."
                : $"Unknown XML namespace \"{text}\". Use \"{XamlLoader.XmlNamespace}\" or \"clr-namespace:MyNamespace;assembly=MyAssembly\".");
        }
    }

    private Assembly LoadAssembly(string name)
    {
        if (name == _assembly.GetName().Name)
            return _assembly;

        // use the exact reference of the project, when there is one.
        var assemblyName = _assembly.GetReferencedAssemblies().FirstOrDefault(a => a.Name == name) ?? new AssemblyName(name);
#if NETCOREAPP
        // the application may be loaded in its own context.
        var context = System.Runtime.Loader.AssemblyLoadContext.GetLoadContext(_assembly);
        return context != null ? context.LoadFromAssemblyName(assemblyName) : Assembly.Load(assemblyName);
#else
        return Assembly.Load(assemblyName);
#endif
    }

    /// <summary>
    /// Finds a public property; when hidden, the most derived. The class can use its own protected properties.
    /// </summary>
    public static PropertyInfo FindProperty(Type type, string name, bool includeProtected = false)
    {
        PropertyInfo property = null;
        for (var t = type; t != null; t = t.BaseType)
        {
            var candidate = t.GetProperties(Declared).FirstOrDefault(p => p.Name == name && p.GetIndexParameters().Length == 0 && IsAccessible(p));
            if (candidate == null)
                continue;

            property ??= candidate;

            // an override may define only the getter: the setter is in the base class.
            var getter = candidate.GetGetMethod(true);
            if (candidate.CanWrite || getter == null || getter.GetBaseDefinition() == getter)
            {
                if (candidate.CanWrite && candidate.PropertyType == property.PropertyType)
                    property = candidate;
                break;
            }
        }
        return property;

        bool IsAccessible(PropertyInfo p)
            => (p.GetGetMethod(true) ?? p.GetSetMethod(true)) is MethodInfo m && (m.IsPublic || (includeProtected && (m.IsFamily || m.IsFamilyOrAssembly)));
    }

    /// <summary>
    /// Returns true when the setter of the property can be used.
    /// </summary>
    public static bool CanWrite(PropertyInfo property, bool includeProtected)
        => property.GetSetMethod(true) is MethodInfo setter && (setter.IsPublic || (includeProtected && (setter.IsFamily || setter.IsFamilyOrAssembly)));

    /// <summary>
    /// Finds a public event; when hidden, the most derived.
    /// </summary>
    public static EventInfo FindEvent(Type type, string name)
    {
        for (var t = type; t != null; t = t.BaseType)
        {
            var candidate = t.GetEvent(name, Declared);
            if (candidate?.GetAddMethod(true)?.IsPublic == true)
                return candidate;
        }
        return null;
    }

    /// <summary>
    /// Finds the method that handles the event, declared by the class or accessible in its base classes.
    /// </summary>
    /// <param name="type">Class that owns the XAML.</param>
    /// <param name="name">Name of the method.</param>
    /// <param name="handlerType">Type of the event handler.</param>
    /// <param name="exists">Returns whether there is a method with this name.</param>
    public static MethodInfo FindHandler(Type type, string name, Type handlerType, out bool exists)
    {
        exists = false;
        var invoke = handlerType.GetMethod("Invoke");
        var arguments = invoke.GetParameters();

        for (var t = type; t != null; t = t.BaseType)
        {
            foreach (var method in t.GetMethods(Declared | BindingFlags.Static).Where(m => m.Name == name))
            {
                if (t != type && !IsInheritable(method.Attributes, t.Assembly, type.Assembly))
                    continue;

                exists = true;
                var parameters = method.GetParameters();
                if (parameters.Length == arguments.Length
                    && !method.IsGenericMethodDefinition
                    && parameters.Zip(arguments, (p, a) => IsCompatible(p.ParameterType, a.ParameterType)).All(c => c)
                    && IsCompatible(invoke.ReturnType, method.ReturnType))
                {
                    return method;
                }
            }
        }
        return null;

        // value types are not converted by delegates.
        bool IsCompatible(Type to, Type from)
            => to == from || (!from.IsValueType && !to.IsValueType && to.IsAssignableFrom(from));
    }

    /// <summary>
    /// Finds the field, or the VB WithEvents property, declared by the class.
    /// </summary>
    public static XamlMember FindOwnMember(Type type, string name)
    {
        var field = type.GetField(name, Declared);
        if (field != null)
            return new XamlMember(field);

        var property = FindWithEvents(type, name);
        return property != null ? new XamlMember(property) : null;
    }

    /// <summary>
    /// Finds a component declared by the base classes.
    /// </summary>
    /// <param name="type">Class that owns the XAML.</param>
    /// <param name="name">Name of the component.</param>
    /// <param name="inaccessible">Returns the base class that declares the component but doesn't let the derived classes use it.</param>
    public static XamlMember FindInheritedMember(Type type, string name, out Type inaccessible)
    {
        inaccessible = null;
        for (var t = type.BaseType; t != null; t = t.BaseType)
        {
            var field = t.GetField(name, Declared);
            var property = field == null ? FindWithEvents(t, name) : null;

            // other members may have the same name: only components are inherited.
            if (field != null && !IsComponentType(field.FieldType))
                continue;

            if (field == null && property == null)
                continue;

            var accessible = field != null
                ? IsInheritable((MethodAttributes)(int)(field.Attributes & FieldAttributes.FieldAccessMask), t.Assembly, type.Assembly)
                : IsInheritable(property.GetGetMethod(true).Attributes, t.Assembly, type.Assembly);

            if (accessible)
            {
                inaccessible = null;
                return field != null ? new XamlMember(field) : new XamlMember(property);
            }

            inaccessible ??= t;
        }
        return null;
    }

    private static bool IsComponentType(Type type)
        => type.IsInterface || typeof(IComponent).IsAssignableFrom(type) || !type.IsValueType && type != typeof(string);

    // Friend WithEvents Button1 As Button: the compiler creates the property Button1 and the field _Button1.
    private static PropertyInfo FindWithEvents(Type type, string name)
    {
        var field = type.GetField("_" + name, Declared);
        return field?.GetCustomAttribute<AccessedThroughPropertyAttribute>()?.PropertyName == name
            ? type.GetProperty(name, Declared)
            : null;
    }

    // The accessibility flags of fields and methods have the same values.
    private static bool IsInheritable(MethodAttributes attributes, Assembly declaring, Assembly derived)
    {
        switch (attributes & MethodAttributes.MemberAccessMask)
        {
            case MethodAttributes.Public:
            case MethodAttributes.Family:
            case MethodAttributes.FamORAssem:
                return true;

            case MethodAttributes.Assembly:
            case MethodAttributes.FamANDAssem:
                return declaring == derived || IsFriend(declaring, derived);

            default:
                return false;
        }
    }

    private static bool IsFriend(Assembly declaring, Assembly derived)
        => declaring
            .GetCustomAttributes<InternalsVisibleToAttribute>()
            .Any(a => new AssemblyName(a.AssemblyName).Name == derived.GetName().Name);
}
