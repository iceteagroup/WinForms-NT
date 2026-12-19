using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace WinApiProbe;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        if (args.Contains("/throw"))
        {
            // An exception that nothing handles: what the launcher reports with exit code 7.
            throw new InvalidOperationException("WinApiProbe was asked to fail.");
        }

        Application.Run(new ProbeForm());
        return 0;
    }
}

internal static class Native
{
    [DllImport("user32.dll")]
    public static extern int GetSystemMetrics(int index);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32", EntryPoint = "SetWindowLongPtrW")]
    public static extern IntPtr SetWindowLongPtr(IntPtr window, int index, IntPtr value);

    [DllImport("gdi32.dll")]
    public static extern int GetDeviceCaps(IntPtr hdc, int index);

    [DllImport("kernel32.dll")]
    public static extern ulong GetTickCount64();

    [DllImport("dwmapi.dll")]
    public static extern int DwmIsCompositionEnabled(out bool enabled);

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    public static extern int SetWindowTheme(IntPtr window, string? application, string? idList);

    [DllImport("shell32.dll")]
    public static extern int SHGetKnownFolderPath(ref Guid folder, uint flags, IntPtr token, out IntPtr path);
}

[ComImport, Guid("00021401-0000-0000-C000-000000000046")]
internal class ShellLink
{
}

/// <summary>A collection editor that calls a protected member of its base class.</summary>
internal sealed class ProbeCollectionEditor : System.ComponentModel.Design.CollectionEditor
{
    public ProbeCollectionEditor()
        : base(typeof(List<string>))
    {
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Type ItemType() => CreateCollectionItemType();
}

/// <summary>A control that names a designer of System.Windows.Forms.Design with typeof, as control libraries do.</summary>
[Designer(typeof(System.Windows.Forms.Design.ControlDesigner))]
internal sealed class DesignedLabel : Label
{
}

internal sealed class ProbeForm : Form
{
    private readonly ListBox resultList = new() { Name = "resultList", Dock = DockStyle.Fill, IntegralHeight = false };
    private readonly Label greetingLabel = new() { Name = "greetingLabel", Dock = DockStyle.Top, Height = 26, TextAlign = ContentAlignment.MiddleLeft };
    private readonly Label summaryLabel = new() { Name = "summaryLabel", Dock = DockStyle.Bottom, Height = 28, TextAlign = ContentAlignment.MiddleLeft };
    private int _failed;

    public ProbeForm()
    {
        Name = "ProbeForm";
        Text = "WinApiProbe";
        ClientSize = new Size(620, 330);
        Controls.Add(resultList);
        Controls.Add(summaryLabel);
        Controls.Add(greetingLabel);

        // The application's own satellite assembly (de/WinApiProbe.resources.dll) when the UI culture is German.
        greetingLabel.Text = new System.Resources.ResourceManager("WinApiProbe.Strings", typeof(ProbeForm).Assembly).GetString("Greeting");
        Load += (_, _) => RunProbes();
    }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams parameters = base.CreateParams;
            parameters.ExStyle |= 0x00000080; // WS_EX_TOOLWINDOW
            return parameters;
        }
    }

    protected override void WndProc(ref Message m)
    {
        const int WM_NCHITTEST = 0x0084;
        if (m.Msg == WM_NCHITTEST)
        {
            Text = "WinApiProbe (WndProc called)";
        }

        base.WndProc(ref m);
    }

    private void RunProbes()
    {
        Probe("user32 GetSystemMetrics", () => Native.GetSystemMetrics(0).ToString());
        Probe("user32 SendMessage", () => Native.SendMessage(Handle, 0x000C, IntPtr.Zero, IntPtr.Zero).ToString());
        Probe("gdi32 GetDeviceCaps", () => Native.GetDeviceCaps(IntPtr.Zero, 88).ToString());
        Probe("kernel32 GetTickCount64", () => (Native.GetTickCount64() > 0).ToString());
        Probe("dwmapi DwmIsCompositionEnabled", () => { Native.DwmIsCompositionEnabled(out bool enabled); return enabled.ToString(); });
        Probe("uxtheme SetWindowTheme", () => Native.SetWindowTheme(Handle, "Explorer", null).ToString());
        Probe("Graphics.FromHwnd", FromHwnd);
        Probe("CollectionEditor.CreateCollectionItemType", CollectionItemType);
        Probe("Designer attribute", DesignerAttribute);
        Probe("COM ShellLink", Com);
        Probe("WPF Thickness", Wpf);
        Probe("FontFamily of a missing font", () => new FontFamily("No Such Font 123").Name);
        Probe("Font of a missing font", () => new Font("No Such Font 123", 9).Name);
        summaryLabel.Text = $"{resultList.Items.Count} probes, {_failed} failed";
    }

    /// <summary>A handle-based member of System.Drawing: System.Drawing.Managed has it (a graphics that measures,
    /// outside Windows).</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private string FromHwnd()
    {
        using Graphics g = Graphics.FromHwnd(Handle);
        return g.DpiX.ToString();
    }

    /// <summary>A member that WinForms-NT does not have (a MissingMethodException): a protected member of the
    /// design-time CollectionEditor, called by a subclass, as custom collection editors do. (Until SDM 4.2 @ 96a4d518
    /// this probe was ToolboxBitmapAttribute.GetImage, which System.Drawing.Managed now has.)</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static string CollectionItemType() => new ProbeCollectionEditor().ItemType().Name;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static string DesignerAttribute()
    {
        using var label = new DesignedLabel();
        var attribute = (DesignerAttribute?)TypeDescriptor.GetAttributes(label)[typeof(DesignerAttribute)];
        return Type.GetType(attribute!.DesignerTypeName, throwOnError: true)!.Name;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static string Com() => new ShellLink().GetType().Name;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static string Wpf() => new System.Windows.Thickness(2).ToString();

    private void Probe(string name, Func<string> probe)
    {
        try
        {
            resultList.Items.Add($"{name}: {probe()}");
        }
        catch (Exception ex)
        {
            _failed++;
            resultList.Items.Add($"{name}: {ex.GetType().Name}");
        }
    }
}
