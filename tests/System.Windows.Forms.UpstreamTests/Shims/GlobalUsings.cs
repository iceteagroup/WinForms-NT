// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

// The global usings of the upstream test projects (System.Windows.Forms.Tests, the test utilities). The Windows.Win32
// namespaces exist as empty shims (Win32Namespaces.cs): code that uses their types is excluded at compile time.

global using System.Diagnostics;
global using System.Diagnostics.CodeAnalysis;
global using System.Private.Windows;
global using System.Private.Windows.TestUtilities;
global using System.Windows.Forms;
global using FluentAssertions;
global using Windows.Win32;
global using Windows.Win32.Foundation;
global using Windows.Win32.Graphics.Gdi;
global using Windows.Win32.System.Memory;
global using Windows.Win32.UI.Controls;
global using Windows.Win32.UI.HiDpi;
global using Windows.Win32.UI.Shell;
global using Windows.Win32.UI.WindowsAndMessaging;
global using Xunit;
