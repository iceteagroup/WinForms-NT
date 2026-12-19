// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform.Win32;

namespace System.Windows.Forms.Win32.Tests;

/// <summary>The Win32 platform of a test, on the test's STA thread: one per process (Win32Platform).</summary>
internal static class TestPlatforms
{
    /// <summary>
    ///  Creates the platform of a test. Code that runs after a test reset the platform (a form disposed late, a timer)
    ///  makes NTPlatform create a default one, which nothing disposes: without this, every later test failed with "A
    ///  Win32 platform already exists".
    /// </summary>
    public static Win32Platform Create()
    {
        if (NTPlatform.IsInitialized && NTPlatform.Current is IDisposable leftover)
        {
            NTPlatform.Reset(null);
            leftover.Dispose();
        }

        return new Win32Platform();
    }
}
