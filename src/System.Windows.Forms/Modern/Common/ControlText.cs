// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

namespace System.Windows.Forms;

/// <summary>
///  The built-in texts of the modern controls. <see cref="Get(string, string)"/> returns the override set on the
///  control, or the default text <c>key</c>: the resource string <c>NTModern_&lt;key&gt;</c> of SR.resx in the current
///  UI culture (translated in the satellite assemblies, see docs/LOCALIZATION.md).
/// </summary>
internal static class ControlText
{
    #region Methods

    internal static string Get(string key, string value) => value ?? SR.GetResourceString("NTModern_" + key, key);

    #endregion
}
