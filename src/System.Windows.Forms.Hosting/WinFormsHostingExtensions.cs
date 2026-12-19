// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Microsoft.Extensions.Hosting;

/// <summary>WinForms NT: what <see cref="WinFormsHostingExtensions.UseWinFormsNT{TMainForm}"/> sets up.</summary>
public sealed class WinFormsNTOptions
{
    /// <summary>The theme to apply before the main form is created (a built-in name such as <c>Fluent</c>), or null.</summary>
    public string? Theme { get; set; }

    /// <summary>Whether to call <see cref="Application.EnableVisualStyles"/> (default true).</summary>
    public bool EnableVisualStyles { get; set; } = true;

    /// <summary>The high DPI mode (default <see cref="HighDpiMode.PerMonitorV2"/>).</summary>
    public HighDpiMode HighDpiMode { get; set; } = HighDpiMode.PerMonitorV2;

    /// <summary>Whether to start the MCP agent so that an AI agent can see and drive the application (docs/MCP.md).</summary>
    public bool EnableMcp { get; set; }

    /// <summary>
    ///  Whether an exception on the UI thread that no handler took is logged and ends the application through the host
    ///  (default true), rather than showing the ThreadExceptionDialog.
    /// </summary>
    public bool LogUnhandledExceptions { get; set; } = true;
}

/// <summary>
///  WinForms NT on the .NET generic host: register the forms as services, configure the application, and run its
///  message loop on the main thread while the host's services run around it.
/// </summary>
/// <example>
///  <code>
///  var builder = Host.CreateApplicationBuilder(args);
///  builder.Services.AddSingleton&lt;ICustomerStore, SqlCustomerStore&gt;();
///  builder.Services.AddTransient&lt;CustomerViewModel&gt;();
///  builder.UseWinFormsNT&lt;MainForm&gt;(o =&gt; o.Theme = "Fluent");
///  builder.Build().RunWinFormsNT();   // MainForm's constructor gets its services injected
///  </code>
/// </example>
public static class WinFormsHostingExtensions
{
    /// <summary>
    ///  Registers <typeparamref name="TMainForm"/> (transient) as the main form and the WinForms NT options; the forms an
    ///  application opens later can be services too (<c>Services.AddTransient&lt;OrderForm&gt;()</c>, then
    ///  <see cref="ServiceProviderServiceExtensions.GetRequiredService{T}(IServiceProvider)"/>).
    /// </summary>
    public static IHostApplicationBuilder UseWinFormsNT<TMainForm>(this IHostApplicationBuilder builder, Action<WinFormsNTOptions>? configure = null)
        where TMainForm : Form
    {
        ArgumentNullException.ThrowIfNull(builder);
        var options = new WinFormsNTOptions();
        configure?.Invoke(options);
        builder.Services.AddSingleton(options);
        builder.Services.AddTransient<TMainForm>();
        builder.Services.AddSingleton(new MainFormType(typeof(TMainForm)));
        return builder;
    }

    /// <summary>
    ///  Starts the host's services, runs the main form's message loop on the calling thread (the UI thread) and stops the
    ///  host when the main form closes. Stopping the host (<see cref="IHostApplicationLifetime.StopApplication"/>,
    ///  Ctrl+C) closes the forms.
    /// </summary>
    /// <returns>The exit code: 0, or 1 when an unhandled exception ended the application.</returns>
    public static int RunWinFormsNT(this IHost host)
    {
        ArgumentNullException.ThrowIfNull(host);
        IServiceProvider services = host.Services;
        WinFormsNTOptions options = services.GetService<WinFormsNTOptions>() ?? new WinFormsNTOptions();
        Type mainFormType = services.GetService<MainFormType>()?.Type
            ?? throw new InvalidOperationException("No main form: call builder.UseWinFormsNT<TMainForm>() first.");
        ILogger logger = services.GetRequiredService<ILoggerFactory>().CreateLogger("System.Windows.Forms");
        IHostApplicationLifetime lifetime = services.GetRequiredService<IHostApplicationLifetime>();

        Application.SetHighDpiMode(options.HighDpiMode);
        if (options.EnableVisualStyles)
        {
            Application.EnableVisualStyles();
        }

        Application.SetCompatibleTextRenderingDefault(false);
        int exitCode = 0;
        ThreadExceptionEventHandler onException = (_, e) =>
        {
            logger.LogCritical(e.Exception, "Unhandled exception on the UI thread");
            exitCode = 1;
            Application.Exit();
        };
        if (options.LogUnhandledExceptions)
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += onException;
        }

        if (options.Theme is { Length: > 0 } theme)
        {
            Application.SetTheme(theme);
        }

        if (options.EnableMcp)
        {
            Application.EnableMcp();
        }

        Task.Run(() => host.StartAsync()).GetAwaiter().GetResult();
        try
        {
            var form = (Form)services.GetRequiredService(mainFormType);
            using CancellationTokenRegistration stopping = lifetime.ApplicationStopping.Register(() =>
            {
                if (!form.IsDisposed && form.IsHandleCreated)
                {
                    form.BeginInvoke(Application.Exit);
                }
            });
            logger.LogDebug("Running {Form}", mainFormType.Name);
            Application.Run(form);
        }
        finally
        {
            Application.ThreadException -= onException;
            lifetime.StopApplication();
            // Off the UI thread: the host's continuations must not wait for the UI thread's synchronization context.
            Task.Run(() => host.StopAsync()).GetAwaiter().GetResult();
        }

        return exitCode;
    }

    private sealed record MainFormType(Type Type);
}
