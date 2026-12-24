// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform.Win32;

namespace System.Windows.Forms.Win32.Tests;

/// <summary>The Win32 platform of a test, on the test's STA thread: one per process (Win32Platform).</summary>
internal static class TestPlatforms
{
    /// <summary>Creates the platform of a test, after disposing a leftover one (<see cref="DisposeLeftover"/>).</summary>
    public static Win32Platform Create()
    {
        DisposeLeftover();
        return new Win32Platform();
    }

    /// <summary>
    ///  Code that runs after a test reset the platform (a form disposed late, a timer) makes NTPlatform create a default
    ///  one, which nothing disposes. A test must call this before it sets its own platform, also a headless one:
    ///  replacing the leftover without disposing it made every later test fail with "A Win32 platform already exists".
    /// </summary>
    public static void DisposeLeftover()
    {
        if (NTPlatform.IsInitialized && NTPlatform.Current is IDisposable leftover)
        {
            NTPlatform.Reset(null);
            leftover.Dispose();
        }
    }
}
