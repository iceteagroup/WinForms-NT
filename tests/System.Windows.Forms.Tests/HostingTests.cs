// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace System.Windows.Forms.Tests;

/// <summary>WinForms NT on the .NET generic host (System.Windows.Forms.Hosting).</summary>
public sealed class HostingTests : HeadlessTest
{
    public sealed class Greeter
    {
        public string Greet(string name) => "Hello, " + name;
    }

    public sealed class Recorder : IHostedService
    {
        public List<string> Events { get; } = [];

        public Task StartAsync(CancellationToken cancellationToken)
        {
            Events.Add("start");
            return Task.CompletedTask;
        }

        public Task StopAsync(CancellationToken cancellationToken)
        {
            Events.Add("stop");
            return Task.CompletedTask;
        }
    }

    public sealed class InjectedForm : Form
    {
        public static string? Text0;

        public InjectedForm(Greeter greeter, Recorder recorder, IHostApplicationLifetime lifetime)
        {
            Text0 = greeter.Greet("Ada") + " " + string.Join(",", recorder.Events);
            // Closing through the host: stopping it ends the message loop.
            Shown += (_, _) => BeginInvoke(lifetime.StopApplication);
        }
    }

    [Fact]
    public void RunsTheMainFormFromTheContainerInsideTheHost()
    {
        HostApplicationBuilder builder = Host.CreateApplicationBuilder([]);
        builder.Services.AddSingleton<Greeter>();
        builder.Services.AddSingleton<Recorder>();
        builder.Services.AddHostedService(s => s.GetRequiredService<Recorder>());
        builder.UseWinFormsNT<InjectedForm>(o => o.EnableVisualStyles = false);
        using IHost host = builder.Build();

        int exitCode = host.RunWinFormsNT();

        Assert.Equal(0, exitCode);
        Assert.Equal("Hello, Ada start", InjectedForm.Text0);
        Assert.Equal(["start", "stop"], host.Services.GetRequiredService<Recorder>().Events);
    }

    [Fact]
    public void RunWithoutUseWinFormsNTExplains()
    {
        using IHost host = Host.CreateApplicationBuilder([]).Build();
        InvalidOperationException e = Assert.Throws<InvalidOperationException>(() => host.RunWinFormsNT());
        Assert.Contains("UseWinFormsNT", e.Message);
    }
}
