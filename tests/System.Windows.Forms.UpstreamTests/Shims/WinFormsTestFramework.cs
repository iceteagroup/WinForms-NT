// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows.Forms.Platform.Headless;
using Xunit.v3;

[assembly: CollectionBehavior(DisableTestParallelization = true)]
[assembly: System.Windows.Forms.UpstreamTests.HeadlessReset]

namespace System.Windows.Forms.UpstreamTests
{
    /// <summary>
    ///  The headless platform shared by the tests (WinForms-NT has one UI thread per process: tests run sequentially).
    /// </summary>
    internal static class UpstreamTestEnvironment
    {
        internal static HeadlessPlatform Platform { get; } = new(new Size(1280, 800));

        [ModuleInitializer]
        internal static void Initialize()
        {
            // As upstream (System.Windows.Forms.Tests ModuleInitializer): exceptions in event handlers are not swallowed.
            AppContext.SetSwitch("System.Windows.Forms.DoNotCatchUnhandledExceptions", isEnabled: true);
            NTPlatform.Reset(Platform);
            Application.EnableVisualStyles();

            // The AutoComplete lists (URL history, recently used files) of the tests are not the user's.
            AutoCompleteHistory.NTFilePathOverride = Path.Combine(Path.GetTempPath(), $"winforms-nt-upstream-tests-{Environment.ProcessId}", "AutoCompleteHistory.json");
        }

        /// <summary>Resets the platform, the dispatcher and the application state, like HeadlessTest.</summary>
        internal static void Reset()
        {
            NTPlatform.Reset(Platform);
            NTDispatcher.Reset();
            NTDispatcher.EnsureUIThread();
            Platform.MouseButtons = MouseButtons.None;
            Platform.ModifierKeys = Keys.None;
            Platform.PrefersOverlayScrollBars = false;
            Platform.WindowScale = 1f;
        }
    }

    /// <summary>Gives every test a fresh WinForms-NT state (the UI thread is the thread of the test).</summary>
    [AttributeUsage(AttributeTargets.Assembly)]
    internal sealed class HeadlessResetAttribute : BeforeAfterTestAttribute
    {
        private static readonly TraceListener? s_throwingListener = (TraceListener?)typeof(HeadlessResetAttribute).Assembly
            .GetType("System.ThrowingTraceListener")?.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static)?.GetValue(null);

        public override void Before(MethodInfo methodUnderTest, IXunitTest test)
        {
            // As upstream (Common/tests/TestUtilities/ModuleInitializer.cs): Debug.Assert throws through
            // ThrowingTraceListener, which NoAssertContext suspends. xUnit v3 installs its own listener for this.
            foreach (TraceListener listener in Trace.Listeners.Cast<TraceListener>().ToArray())
            {
                if (listener.GetType().Name is "TraceAssertOverrideListener" or "DefaultTraceListener")
                {
                    Trace.Listeners.Remove(listener);
                }
            }

            // System.ThrowingTraceListener comes from the generated upstream sources (absent before tools/upstream-tests/sync.sh).
            if (s_throwingListener is not null && !Trace.Listeners.Contains(s_throwingListener))
            {
                Trace.Listeners.Add(s_throwingListener);
            }

            UpstreamTestEnvironment.Reset();
        }

        public override void After(MethodInfo methodUnderTest, IXunitTest test)
        {
            Application.ResetForTests();
            NTDispatcher.Reset();
        }
    }
}

namespace Xunit
{
    // Xunit.StaFact attributes used by the upstream tests. Upstream runs each test on an STA thread with a Windows
    // Forms synchronization context; WinForms-NT runs it on the test thread, which becomes the UI thread (see
    // HeadlessResetAttribute).

    public class WinFormsFactAttribute : FactAttribute
    {
        public WinFormsFactAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
            : base(sourceFilePath, sourceLineNumber)
        {
        }
    }

    public class WinFormsTheoryAttribute : TheoryAttribute
    {
        public WinFormsTheoryAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
            : base(sourceFilePath, sourceLineNumber)
        {
        }
    }

    public class StaFactAttribute : FactAttribute
    {
        public StaFactAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
            : base(sourceFilePath, sourceLineNumber)
        {
        }
    }

    public class StaTheoryAttribute : TheoryAttribute
    {
        public StaTheoryAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
            : base(sourceFilePath, sourceLineNumber)
        {
        }
    }
}
