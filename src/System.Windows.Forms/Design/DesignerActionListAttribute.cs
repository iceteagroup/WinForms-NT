// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Design;

/// <summary>
///  WinForms-NT: adds a property of a control or component to its quick actions (the smart tag) in the WinForms-NT
///  Designer, without a designer class. The item shows the property's display name, description, values and editor, as
///  the property grid does. A property that is not browsable is not shown.
/// </summary>
/// <example>
///  <code>
///  [DesignerActionList]
///  public string Url { get; set; }
///  </code>
/// </example>
[AttributeUsage(AttributeTargets.Property, AllowMultiple = false, Inherited = true)]
public sealed class DesignerActionListAttribute : Attribute
{
}
