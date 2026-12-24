// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System;
using System.ComponentModel;

namespace System.Windows.Forms;

/// <summary>
/// The exception that is thrown when <see cref="XamlLoader" /> cannot create a component from its XAML design.
/// </summary>
/// <remarks>
/// The <see cref="Exception.Message" /> starts with the name of the XAML resource and the position of the
/// element or attribute that caused the error.
/// </remarks>
public class XamlLoadException : Exception
{
    /// <summary>
    /// Initializes a new instance of <see cref="XamlLoadException" />.
    /// </summary>
    /// <param name="message">Description of the error.</param>
    /// <param name="resourceName">Name of the embedded XAML resource.</param>
    /// <param name="lineNumber">Line of the error, starting from 1; or 0 when not available.</param>
    /// <param name="linePosition">Position in the line, starting from 1; or 0 when not available.</param>
    /// <param name="innerException">The exception that caused the error.</param>
    public XamlLoadException(string message, string resourceName, int lineNumber = 0, int linePosition = 0, Exception innerException = null)
        : base(FormatMessage(message, resourceName, lineNumber, linePosition), innerException)
    {
        this.ResourceName = resourceName;
        this.LineNumber = lineNumber;
        this.LinePosition = linePosition;
    }

    /// <summary>
    /// Returns the name of the embedded XAML resource.
    /// </summary>
    public string ResourceName { get; }

    /// <summary>
    /// Returns the line of the error, starting from 1; or 0 when not available.
    /// </summary>
    public int LineNumber { get; }

    /// <summary>
    /// Returns the position of the error in the line, starting from 1; or 0 when not available.
    /// </summary>
    public int LinePosition { get; }

    private static string FormatMessage(string message, string resourceName, int lineNumber, int linePosition)
    {
        return lineNumber > 0
            ? $"{resourceName}({lineNumber},{linePosition}): {message}"
            : $"{resourceName}: {message}";
    }
}
