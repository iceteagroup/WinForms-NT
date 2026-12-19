using System;
using System.IO;
using System.IO.Pipes;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Microsoft.VisualBasic.ApplicationServices;

/// <summary>
///  Single-instance applications (My.Application.IsSingleInstance): the first instance listens on a named pipe (a
///  Unix domain socket outside Windows) named after the application; a later instance sends its command line there
///  and ends, and the first one raises StartupNextInstance on its UI thread.
/// </summary>
internal static class SingleInstance
{
    private static NamedPipeServerStream? s_server;
    private static CancellationTokenSource? s_cancel;

    private static string PipeName()
    {
        Assembly? entry = Assembly.GetEntryAssembly();
        string identity = (entry?.GetCustomAttribute<GuidAttribute>()?.Value ?? entry?.GetName().Name ?? "application")
            + "|" + entry?.GetName().Version + "|" + Environment.UserName;
        return "vbapp-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity)), 0, 12);
    }

    /// <summary>True when this is the first instance; false when the command line was handed to it.</summary>
    public static bool TryBecomeFirst(WindowsFormsApplicationBase application, string[] commandLine)
    {
        string name = PipeName();
        try
        {
            s_server = Create(name);
        }
        catch (IOException)
        {
            return !Send(name, commandLine);
        }
        catch (UnauthorizedAccessException)
        {
            return !Send(name, commandLine);
        }

        s_cancel = new CancellationTokenSource();
        CancellationToken token = s_cancel.Token;
        _ = Task.Run(async () =>
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    NamedPipeServerStream server = s_server!;
                    await server.WaitForConnectionAsync(token).ConfigureAwait(false);
                    string[] arguments = Read(server);
                    server.Dispose();
                    s_server = Create(name);
                    if (application.ApplicationContext.MainForm is { IsDisposed: false, IsHandleCreated: true } form)
                    {
                        form.BeginInvoke(() => application.RaiseStartupNextInstance(arguments));
                    }
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException)
                {
                    return;
                }
            }
        }, token);
        return true;
    }

    public static void Stop()
    {
        s_cancel?.Cancel();
        s_server?.Dispose();
        s_server = null;
    }

    private static NamedPipeServerStream Create(string name)
        => new(name, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

    private static bool Send(string name, string[] commandLine)
    {
        try
        {
            using var client = new NamedPipeClientStream(".", name, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            client.Connect(2500);
            using var writer = new BinaryWriter(client, Encoding.UTF8);
            writer.Write(commandLine.Length);
            foreach (string argument in commandLine)
            {
                writer.Write(argument);
            }

            writer.Flush();
            return true;
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException)
        {
            // A stale pipe: run as the only instance, without listening.
            return false;
        }
    }

    private static string[] Read(Stream stream)
    {
        using var reader = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
        int count = reader.ReadInt32();
        if (count < 0 || count > 4096)
        {
            return [];
        }

        string[] arguments = new string[count];
        for (int i = 0; i < count; i++)
        {
            arguments[i] = reader.ReadString();
        }

        return arguments;
    }
}
