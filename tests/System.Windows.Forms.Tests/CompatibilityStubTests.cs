// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#pragma warning disable WFDEV006 // The unsupported .NET Framework controls.

using System.ComponentModel;
using System.Reflection;

namespace System.Windows.Forms.Tests;

/// <summary>The binary compatibility surface: the unsupported .NET Framework controls and the native-only APIs.</summary>
public class CompatibilityStubTests : HeadlessTest
{
    public static TheoryData<Type> UnsupportedTypes =>
    [
        typeof(DataGrid), typeof(DataGridTableStyle), typeof(DataGridBoolColumn), typeof(DataGridTextBoxColumn),
        typeof(DataGridTextBox), typeof(ToolBar), typeof(ToolBarButton), typeof(StatusBar), typeof(StatusBarPanel),
        typeof(MainMenu), typeof(ContextMenu), typeof(MenuItem),
    ];

    [Theory]
    [MemberData(nameof(UnsupportedTypes))]
    public void UnsupportedControls_Throw_PlatformNotSupported(Type type)
    {
        // As upstream: obsolete (WFDEV006), hidden, and every constructor throws.
        ObsoleteAttribute obsolete = type.GetCustomAttribute<ObsoleteAttribute>()!;
        Assert.Equal("WFDEV006", obsolete.DiagnosticId);
        Assert.Equal(EditorBrowsableState.Never, type.GetCustomAttribute<EditorBrowsableAttribute>()!.State);
        Assert.False(type.GetCustomAttribute<BrowsableAttribute>()!.Browsable);

        ConstructorInfo ctor = type.GetConstructor(Type.EmptyTypes)!;
        TargetInvocationException e = Assert.Throws<TargetInvocationException>(() => ctor.Invoke(null));
        Assert.IsType<PlatformNotSupportedException>(e.InnerException);
    }

    [Fact]
    public void UnsupportedControls_DirectConstruction_Throws()
    {
        Assert.Throws<PlatformNotSupportedException>(() => new DataGrid());
        Assert.Throws<PlatformNotSupportedException>(() => new ToolBar());
        Assert.Throws<PlatformNotSupportedException>(() => new StatusBar());
        Assert.Throws<PlatformNotSupportedException>(() => new MainMenu());
        Assert.Throws<PlatformNotSupportedException>(() => new MenuItem("File"));
        Assert.Throws<PlatformNotSupportedException>(() => new DataGridCell(1, 2));
        Assert.Equal(MenuMerge.MergeItems, (MenuMerge)2);
    }

    [Fact]
    public void ControlAndForm_UnsupportedMembers_AreInert()
    {
        using Form form = new();
        Assert.Null(form.ContextMenu);
        Assert.Null(form.Menu);
        Assert.Null(form.MergedMenu);
        form.ContextMenuChanged += (s, e) => throw new InvalidOperationException();
    }

    private sealed class TestAxHost : AxHost
    {
        public TestAxHost() : base("8856F961-340A-11D0-A96B-00C04FD705A2")
        {
        }

        public static Color FromOle(uint color) => GetColorFromOleColor(color);
    }

    [Fact]
    public void AxHost_CannotBeCreated_HelpersWork()
    {
        Assert.Throws<PlatformNotSupportedException>(() => new TestAxHost());
        Assert.Equal(Color.FromArgb(255, 0, 0).ToArgb(), TestAxHost.FromOle(0x0000FF).ToArgb());
        Assert.NotNull(typeof(AxHost).GetCustomAttribute<ObsoleteAttribute>());
    }

    private sealed class TestNativeWindow : NativeWindow
    {
        public int HandleChanges { get; private set; }

        protected override void OnHandleChange() => HandleChanges++;
    }

    [Fact]
    public void NativeWindow_Identifiers_MapBack()
    {
        TestNativeWindow window = new();
        Assert.Equal(IntPtr.Zero, window.Handle);
        window.CreateHandle(new CreateParams());
        Assert.NotEqual(IntPtr.Zero, window.Handle);
        Assert.Same(window, NativeWindow.FromHandle(window.Handle));
        Assert.Null(Control.FromHandle(window.Handle));
        IntPtr handle = window.Handle;
        window.DestroyHandle();
        Assert.Equal(IntPtr.Zero, window.Handle);
        Assert.Null(NativeWindow.FromHandle(handle));
        Assert.Equal(2, window.HandleChanges);
    }

    [Fact]
    public void ImeContext_RoundTrips()
    {
        using TextBox box = new();
        nint handle = box.Handle;
        ImeContext.SetImeStatus(ImeMode.Hiragana, handle);
        Assert.True(ImeContext.IsOpen(handle));
        Assert.Equal(ImeMode.Hiragana, ImeContext.GetImeMode(handle));
        ImeContext.Disable(handle);
        Assert.Equal(ImeMode.Disable, ImeContext.GetImeMode(handle));
        Assert.Equal(8, ImeModeConversion.ImeModeConversionBits.Count);
    }

    [Fact]
    public void SendKeys_TypesIntoTheFocusedControl()
    {
        using Form form = new();
        TextBox box = new() { Width = 200 };
        form.Controls.Add(box);
        string? shortcut = null;
        form.KeyPreview = true;
        form.KeyDown += (s, e) =>
        {

            if (e.Control && e.KeyCode == Keys.K)
            {
                shortcut = "ctrl+k";
            }
        };
        form.Show();
        box.Focus();
        DoEvents();

        SendKeys.SendWait("Hi+a{!}{x 3}");
        Assert.Equal("HiA!xxx", box.Text);
        SendKeys.SendWait("{BS 2}");
        Assert.Equal("HiA!x", box.Text);
        SendKeys.Send("^k");
        Assert.Null(shortcut);
        SendKeys.Flush();
        Assert.Equal("ctrl+k", shortcut);
        Assert.Throws<ArgumentException>(() => SendKeys.Send("{NOPE}"));
    }

    [Fact]
    public void Form_ShowAsync_CompletesWhenClosed()
    {
        SynchronizationContext? previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        using Form form = new();
        Task task = form.ShowAsync();
        DoEvents();
        Assert.True(form.Visible);
        Assert.False(task.IsCompleted);
        form.Close();
        DoEvents();
        Assert.True(task.IsCompletedSuccessfully);
        SynchronizationContext.SetSynchronizationContext(previous);
    }
}
