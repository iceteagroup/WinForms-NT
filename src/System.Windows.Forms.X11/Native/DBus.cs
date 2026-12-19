// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Platform.X11.Native;

/// <summary>
///  The D-Bus type codes the session code of the backend reads and writes (<see cref="DBusReader"/>,
///  <see cref="DBusWriter"/>); the protocol itself is WinForms-NT's managed client of <c>src/Shared/Linux/DBus</c> (no
///  libdbus-1).
/// </summary>
internal static class DBus
{
    internal const int TypeInvalid = 0;
    internal const int TypeByte = 'y';
    internal const int TypeBoolean = 'b';
    internal const int TypeInt32 = 'i';
    internal const int TypeUInt32 = 'u';
    internal const int TypeString = 's';
    internal const int TypeObjectPath = 'o';
    internal const int TypeSignature = 'g';
    internal const int TypeArray = 'a';
    internal const int TypeVariant = 'v';
    internal const int TypeStruct = 'r';
    internal const int TypeDictEntry = 'e';
}
