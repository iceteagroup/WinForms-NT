// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.ComponentModel.Design;

/// <summary>
///  Edits an array in the collection editor's dialog: the elements are listed, added, removed and reordered, and OK
///  returns a new array of the same element type. An element that is a plain value (a number, a string, an
///  enumeration value) is edited as Value in the property grid. WinForms-NT: written for this assembly.
/// </summary>
public class ArrayEditor : CollectionEditor
{
    public ArrayEditor(Type type)
        : base(type)
    {
    }
}
