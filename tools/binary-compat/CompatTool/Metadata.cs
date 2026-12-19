using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Text;

namespace WinFormsNT.BinaryCompat;

/// <summary>An assembly read with System.Reflection.Metadata: its identity, visible types and type forwards.</summary>
internal sealed class Asm
{
    private readonly PEReader _pe;
    private readonly Dictionary<TypeDefinitionHandle, TypeModel> _models = [];

    public Asm(string path)
    {
        Path = path;
        _pe = new PEReader(new MemoryStream(File.ReadAllBytes(path)));
        Md = _pe.GetMetadataReader();
        AssemblyDefinition definition = Md.GetAssemblyDefinition();
        Name = Md.GetString(definition.Name);
        Version = definition.Version;
        PublicKey = Md.GetBlobBytes(definition.PublicKey);

        foreach (TypeDefinitionHandle handle in Md.TypeDefinitions)
        {
            TypeDefinition type = Md.GetTypeDefinition(handle);
            if (IsVisible(type))
            {
                Types[FullName(handle)] = handle;
            }
        }

        foreach (ExportedTypeHandle handle in Md.ExportedTypes)
        {
            ExportedType exported = Md.GetExportedType(handle);
            if (!exported.IsForwarder)
            {
                continue;
            }

            // Nested forwarded types follow their top-level type.
            ExportedType top = exported;
            var names = new List<string> { Md.GetString(exported.Name) };
            while (top.Implementation.Kind == HandleKind.ExportedType)
            {
                top = Md.GetExportedType((ExportedTypeHandle)top.Implementation);
                names.Insert(0, Md.GetString(top.Name));
            }

            if (top.Implementation.Kind != HandleKind.AssemblyReference)
            {
                continue;
            }

            string ns = Md.GetString(top.Namespace);
            string fullName = (ns.Length > 0 ? ns + "." : "") + string.Join("+", names);
            Forwards[fullName] = Md.GetString(Md.GetAssemblyReference((AssemblyReferenceHandle)top.Implementation).Name);
        }
    }

    public string Path { get; }
    public string Name { get; }
    public Version Version { get; }
    public byte[] PublicKey { get; }
    public MetadataReader Md { get; }

    /// <summary>The visible (public, or nested public/protected in a visible type) types by full name ("Ns.Outer+Inner").</summary>
    public Dictionary<string, TypeDefinitionHandle> Types { get; } = new(StringComparer.Ordinal);

    /// <summary>The forwarded types: full name to the simple name of the assembly it is forwarded to.</summary>
    public Dictionary<string, string> Forwards { get; } = new(StringComparer.Ordinal);

    /// <summary>True for an assembly that only forwards types (a facade, generated or Microsoft's).</summary>
    public bool IsFacade => Types.Count == 0;

    public byte[] PublicKeyToken
    {
        get
        {
            if (PublicKey.Length == 0)
            {
                return [];
            }

#pragma warning disable CA5350 // The public key token is defined as the end of the SHA-1 of the public key.
            byte[] hash = System.Security.Cryptography.SHA1.HashData(PublicKey);
#pragma warning restore CA5350
            byte[] token = new byte[8];
            for (int i = 0; i < 8; i++)
            {
                token[i] = hash[hash.Length - 1 - i];
            }

            return token;
        }
    }

    public TypeModel Model(TypeDefinitionHandle handle)
    {
        if (!_models.TryGetValue(handle, out TypeModel? model))
        {
            _models[handle] = model = new TypeModel(this, handle);
        }

        return model;
    }

    private bool IsVisible(TypeDefinition type)
    {
        TypeAttributes visibility = type.Attributes & TypeAttributes.VisibilityMask;
        if (visibility == TypeAttributes.Public)
        {
            return true;
        }

        if (visibility is TypeAttributes.NestedPublic or TypeAttributes.NestedFamily or TypeAttributes.NestedFamORAssem)
        {
            return IsVisible(Md.GetTypeDefinition(type.GetDeclaringType()));
        }

        return false;
    }

    public string FullName(TypeDefinitionHandle handle)
    {
        TypeDefinition type = Md.GetTypeDefinition(handle);
        string name = Md.GetString(type.Name);
        TypeDefinitionHandle declaring = type.GetDeclaringType();
        if (!declaring.IsNil)
        {
            return FullName(declaring) + "+" + name;
        }

        string ns = Md.GetString(type.Namespace);
        return ns.Length > 0 ? ns + "." + name : name;
    }

    public string FullName(TypeReferenceHandle handle)
    {
        TypeReference type = Md.GetTypeReference(handle);
        string name = Md.GetString(type.Name);
        if (type.ResolutionScope.Kind == HandleKind.TypeReference)
        {
            return FullName((TypeReferenceHandle)type.ResolutionScope) + "+" + name;
        }

        string ns = Md.GetString(type.Namespace);
        return ns.Length > 0 ? ns + "." + name : name;
    }

    /// <summary>The simple name of the assembly a type reference points to (null: this assembly or a module).</summary>
    public string? Scope(TypeReferenceHandle handle)
    {
        TypeReference type = Md.GetTypeReference(handle);
        return type.ResolutionScope.Kind switch
        {
            HandleKind.TypeReference => Scope((TypeReferenceHandle)type.ResolutionScope),
            HandleKind.AssemblyReference => Md.GetString(Md.GetAssemblyReference((AssemblyReferenceHandle)type.ResolutionScope).Name),
            _ => null,
        };
    }
}

internal enum TypeKind
{
    Class,
    Struct,
    Interface,
    Enum,
    Delegate,
}

internal enum MemberKind
{
    Method,
    Field,
}

internal sealed record Member(
    MemberKind Kind,
    string Name,
    string Signature,
    bool IsPublic,
    bool IsStatic,
    bool IsOverridable,
    bool IsAbstract,
    bool IsLiteral,
    string? Constant)
{
    /// <summary>What the report prints: "static int Name(string, int&amp;)".</summary>
    public string Display => Signature;
}

/// <summary>The binary-compatibility view of a type: kind, base type, interfaces and its public and protected methods and fields.</summary>
internal sealed class TypeModel
{
    public TypeModel(Asm asm, TypeDefinitionHandle handle)
    {
        Asm = asm;
        MetadataReader md = asm.Md;
        TypeDefinition type = md.GetTypeDefinition(handle);
        FullName = asm.FullName(handle);
        Namespace = Namespace_(md, type);
        var provider = new SignatureNames(asm);

        IsSealed = (type.Attributes & TypeAttributes.Sealed) != 0;
        IsAbstract = (type.Attributes & TypeAttributes.Abstract) != 0;
        Base = type.BaseType.IsNil ? null : provider.TypeName(type.BaseType);
        Kind = (type.Attributes & TypeAttributes.Interface) != 0 ? TypeKind.Interface
            : Base == "System.Enum" ? TypeKind.Enum
            : Base == "System.ValueType" ? TypeKind.Struct
            : Base == "System.MulticastDelegate" ? TypeKind.Delegate
            : TypeKind.Class;

        foreach (InterfaceImplementationHandle implementation in type.GetInterfaceImplementations())
        {
            Interfaces.Add(provider.TypeName(md.GetInterfaceImplementation(implementation).Interface));
        }

        bool hasAccessibleConstructor = false;
        foreach (MethodDefinitionHandle methodHandle in type.GetMethods())
        {
            MethodDefinition method = md.GetMethodDefinition(methodHandle);
            MethodAttributes access = method.Attributes & MethodAttributes.MemberAccessMask;
            string name = md.GetString(method.Name);
            if (name == ".ctor" && access is MethodAttributes.Public or MethodAttributes.Family or MethodAttributes.FamORAssem)
            {
                hasAccessibleConstructor = true;
            }

            if (access is not (MethodAttributes.Public or MethodAttributes.Family or MethodAttributes.FamORAssem))
            {
                continue;
            }

            bool isStatic = (method.Attributes & MethodAttributes.Static) != 0;
            bool isVirtual = (method.Attributes & MethodAttributes.Virtual) != 0;
            bool isFinal = (method.Attributes & MethodAttributes.Final) != 0;
            MethodSignature<string> signature = method.DecodeSignature(provider, default);
            int arity = signature.GenericParameterCount;
            string text = (isStatic ? "static " : "")
                + signature.ReturnType + " " + name + (arity > 0 ? "<" + arity + ">" : "")
                + "(" + string.Join(", ", signature.ParameterTypes) + ")";
            Members.Add(new Member(
                MemberKind.Method,
                name,
                text,
                access == MethodAttributes.Public,
                isStatic,
                isVirtual && !isFinal,
                (method.Attributes & MethodAttributes.Abstract) != 0,
                false,
                null));
        }

        HasAccessibleConstructor = hasAccessibleConstructor;

        foreach (FieldDefinitionHandle fieldHandle in type.GetFields())
        {
            FieldDefinition field = md.GetFieldDefinition(fieldHandle);
            FieldAttributes access = field.Attributes & FieldAttributes.FieldAccessMask;
            string name = md.GetString(field.Name);
            if (Kind == TypeKind.Enum && name == "value__")
            {
                EnumType = field.DecodeSignature(provider, default);
                continue;
            }

            if (access is not (FieldAttributes.Public or FieldAttributes.Family or FieldAttributes.FamORAssem))
            {
                continue;
            }

            bool isStatic = (field.Attributes & FieldAttributes.Static) != 0;
            bool isLiteral = (field.Attributes & FieldAttributes.Literal) != 0;
            string? constant = null;
            ConstantHandle constantHandle = field.GetDefaultValue();
            if (!constantHandle.IsNil)
            {
                Constant value = md.GetConstant(constantHandle);
                BlobReader reader = md.GetBlobReader(value.Value);
                constant = value.TypeCode == ConstantTypeCode.NullReference ? "null" : Convert.ToString(reader.ReadConstant(value.TypeCode), System.Globalization.CultureInfo.InvariantCulture);
            }

            string text = (isStatic ? "static " : "") + field.DecodeSignature(provider, default) + " " + name;
            Members.Add(new Member(MemberKind.Field, name, text, access == FieldAttributes.Public, isStatic, false, false, isLiteral, constant));
        }

        GenericArity = type.GetGenericParameters().Count;
    }

    public Asm Asm { get; }
    public string FullName { get; }
    public string Namespace { get; }
    public TypeKind Kind { get; }
    public string? Base { get; }
    public string? EnumType { get; }
    public bool IsSealed { get; }
    public bool IsAbstract { get; }
    public bool HasAccessibleConstructor { get; }
    public int GenericArity { get; }
    public List<string> Interfaces { get; } = [];
    public List<Member> Members { get; } = [];

    private static string Namespace_(MetadataReader md, TypeDefinition type)
    {
        while (!type.GetDeclaringType().IsNil)
        {
            type = md.GetTypeDefinition(type.GetDeclaringType());
        }

        return md.GetString(type.Namespace);
    }

    /// <summary>"Ns.Type`1&lt;System.Int32&gt;" to "Ns.Type`1".</summary>
    public static string DefinitionName(string typeName)
    {
        // The generic arguments follow a name ("List`1<!0>", "Dictionary`2+Enumerator<!0,!1>"); a '<' that starts a name
        // is part of it (the fixed buffer type "LOGFONT+<_lfFaceName>e__FixedBuffer", compiler-generated "<>c").
        for (int index = typeName.IndexOf('<'); index >= 0; index = typeName.IndexOf('<', index + 1))
        {
            if (index > 0 && typeName[index - 1] is not ('+' or '.' or '<'))
            {
                return typeName[..index];
            }
        }

        return typeName;
    }
}

/// <summary>
///  Type names of signatures, without assemblies (a facade makes the assembly irrelevant): "int", "System.Drawing.Point",
///  "System.Collections.Generic.List`1&lt;!0&gt;", "!!0[]", "int&amp;". Generic parameters are positional (!n of the type,
///  !!n of the method), and custom modifiers are kept, since the runtime compares them when it binds a member reference.
/// </summary>
internal sealed class SignatureNames(Asm asm) : ISignatureTypeProvider<string, object?>
{
    public string TypeName(EntityHandle handle) => handle.Kind switch
    {
        HandleKind.TypeDefinition => asm.FullName((TypeDefinitionHandle)handle),
        HandleKind.TypeReference => asm.FullName((TypeReferenceHandle)handle),
        HandleKind.TypeSpecification => asm.Md.GetTypeSpecification((TypeSpecificationHandle)handle).DecodeSignature(this, null),
        _ => "?",
    };

    public string GetPrimitiveType(PrimitiveTypeCode typeCode) => typeCode switch
    {
        PrimitiveTypeCode.Boolean => "bool",
        PrimitiveTypeCode.Byte => "byte",
        PrimitiveTypeCode.SByte => "sbyte",
        PrimitiveTypeCode.Char => "char",
        PrimitiveTypeCode.Int16 => "short",
        PrimitiveTypeCode.UInt16 => "ushort",
        PrimitiveTypeCode.Int32 => "int",
        PrimitiveTypeCode.UInt32 => "uint",
        PrimitiveTypeCode.Int64 => "long",
        PrimitiveTypeCode.UInt64 => "ulong",
        PrimitiveTypeCode.Single => "float",
        PrimitiveTypeCode.Double => "double",
        PrimitiveTypeCode.IntPtr => "nint",
        PrimitiveTypeCode.UIntPtr => "nuint",
        PrimitiveTypeCode.Object => "object",
        PrimitiveTypeCode.String => "string",
        PrimitiveTypeCode.Void => "void",
        PrimitiveTypeCode.TypedReference => "System.TypedReference",
        _ => typeCode.ToString(),
    };

    public string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind) => Primitive(asm.FullName(handle));

    public string GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind) => Primitive(asm.FullName(handle));

    public string GetTypeFromSpecification(MetadataReader reader, object? genericContext, TypeSpecificationHandle handle, byte rawTypeKind)
        => reader.GetTypeSpecification(handle).DecodeSignature(this, genericContext);

    public string GetSZArrayType(string elementType) => elementType + "[]";

    public string GetArrayType(string elementType, ArrayShape shape) => elementType + "[" + new string(',', shape.Rank - 1) + "]";

    public string GetByReferenceType(string elementType) => elementType + "&";

    public string GetPointerType(string elementType) => elementType + "*";

    public string GetPinnedType(string elementType) => elementType;

    public string GetGenericInstantiation(string genericType, ImmutableArray<string> typeArguments)
        => genericType + "<" + string.Join(",", typeArguments) + ">";

    public string GetGenericTypeParameter(object? genericContext, int index) => "!" + index;

    public string GetGenericMethodParameter(object? genericContext, int index) => "!!" + index;

    public string GetModifiedType(string modifier, string unmodifiedType, bool isRequired)
        => unmodifiedType + (isRequired ? " modreq(" : " modopt(") + modifier + ")";

    public string GetFunctionPointerType(MethodSignature<string> signature)
        => "delegate*<" + string.Join(",", signature.ParameterTypes.Append(signature.ReturnType)) + ">";

    // System.IntPtr in a signature blob is ELEMENT_TYPE_I, but a type reference to System.Object or System.String (in a
    // base type or a generic argument written by an older compiler) means the same type as the primitive.
    private static string Primitive(string name) => name switch
    {
        "System.Object" => "object",
        "System.String" => "string",
        "System.IntPtr" => "nint",
        "System.UIntPtr" => "nuint",
        _ => name,
    };
}

/// <summary>A set of assemblies in which types are found by name, in priority order, following type forwards.</summary>
internal sealed class Universe
{
    private readonly Dictionary<string, Asm> _assemblies = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (Asm Asm, TypeDefinitionHandle Handle)> _types = new(StringComparer.Ordinal);

    public IEnumerable<Asm> Assemblies => _assemblies.Values;

    public Asm? Assembly(string name) => _assemblies.GetValueOrDefault(name);

    /// <summary>Adds the assemblies of a directory. Earlier directories win, for assemblies and for types.</summary>
    public void AddDirectory(string directory, Func<string, bool>? filter = null)
    {
        foreach (string path in Directory.GetFiles(directory, "*.dll").OrderBy(p => p, StringComparer.Ordinal))
        {
            if (filter is not null && !filter(System.IO.Path.GetFileNameWithoutExtension(path)))
            {
                continue;
            }

            Add(path);
        }
    }

    public Asm? Add(string path)
    {
        Asm asm;
        try
        {
            asm = new Asm(path);
        }
        catch (Exception ex) when (ex is BadImageFormatException or InvalidOperationException)
        {
            return null; // native library
        }

        if (!_assemblies.TryAdd(asm.Name, asm))
        {
            return null;
        }

        foreach ((string name, TypeDefinitionHandle handle) in asm.Types)
        {
            _types.TryAdd(name, (asm, handle));
        }

        return asm;
    }

    public TypeModel? Find(string fullName)
        => _types.TryGetValue(Unalias(TypeModel.DefinitionName(fullName)), out (Asm Asm, TypeDefinitionHandle Handle) found) ? found.Asm.Model(found.Handle) : null;

    public Asm? FindAssemblyOf(string fullName)
        => _types.TryGetValue(fullName, out (Asm Asm, TypeDefinitionHandle Handle) found) ? found.Asm : null;

    private static string Unalias(string name) => name switch
    {
        "object" => "System.Object",
        "string" => "System.String",
        "nint" => "System.IntPtr",
        "nuint" => "System.UIntPtr",
        _ => name,
    };

    /// <summary>The type, its base types and (for the interface checks) every interface they implement.</summary>
    public IEnumerable<TypeModel> Hierarchy(TypeModel type, bool withInterfaces)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var queue = new Queue<TypeModel>();
        queue.Enqueue(type);
        while (queue.Count > 0)
        {
            TypeModel current = queue.Dequeue();
            if (!seen.Add(current.FullName))
            {
                continue;
            }

            yield return current;
            if (current.Base is not null && Find(current.Base) is { } baseType)
            {
                queue.Enqueue(baseType);
            }

            if (withInterfaces || current.Kind == TypeKind.Interface)
            {
                foreach (string name in current.Interfaces)
                {
                    if (Find(name) is { } implemented)
                    {
                        queue.Enqueue(implemented);
                    }
                }
            }
        }
    }
}

internal static class Text
{
    public static string Hex(byte[] bytes)
    {
        var builder = new StringBuilder(bytes.Length * 2);
        foreach (byte b in bytes)
        {
            builder.Append(b.ToString("x2"));
        }

        return builder.ToString();
    }
}
