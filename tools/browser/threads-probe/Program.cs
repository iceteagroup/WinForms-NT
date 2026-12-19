// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.JavaScript;

// A "message loop" that blocks on the thread of Main (a web worker with WasmEnableThreads) until the page posts
// events, the way ShowDialog would block the WinForms thread. See ThreadsProbe.csproj. Three ways for the page to
// reach the blocked loop: a synchronous [JSExport], an asynchronous one, and a counter in shared WebAssembly memory
// written with Atomics by the page and polled by the loop.
Console.WriteLine($"PROBE start: managed thread {Environment.CurrentManagedThreadId}, processors {Environment.ProcessorCount}");
unsafe
{
    int* counter = (int*)NativeMemory.AllocZeroed(4);
    Probe.Ready((int)counter);
    Stopwatch wait = Stopwatch.StartNew();
    int received = 0;
    while (wait.ElapsedMilliseconds < 4000 && received < 3)
    {
        if (Probe.Queue.TryTake(out string? message, 1))
        {
            received++;
            Console.WriteLine($"PROBE export event '{message}' after {wait.ElapsedMilliseconds} ms");
        }
    }

    Console.WriteLine($"PROBE exports reached the blocked loop: {received} of 6 calls");
    int seen = 0;
    wait.Restart();
    while (wait.ElapsedMilliseconds < 4000 && seen < 3)
    {
        int now = Volatile.Read(ref *counter);
        if (now != seen)
        {
            seen = now;
            Console.WriteLine($"PROBE shared memory event {seen} after {wait.ElapsedMilliseconds} ms");
        }

        Thread.Sleep(1);
    }

    Console.WriteLine($"PROBE shared memory reached the blocked loop: {seen} of 3 events");
}

// A present: a synchronous call into the page's JavaScript, which runs on the browser's main thread.
Stopwatch calls = Stopwatch.StartNew();
for (int i = 0; i < 200; i++)
{
    Probe.Present(i);
}

Console.WriteLine($"PROBE synchronous call to the page: {calls.Elapsed.TotalMilliseconds / 200:F3} ms each");
Console.WriteLine("PROBE-DONE");

internal static partial class Probe
{
    internal static readonly BlockingCollection<string> Queue = [];

    [JSExport]
    internal static void Post(string message) => Queue.Add(message);

    [JSExport]
    internal static Task PostAsync(string message)
    {
        Queue.Add(message);
        return Task.CompletedTask;
    }

    [JSImport("globalThis.probeReady")]
    internal static partial void Ready(int counter);

    [JSImport("globalThis.probePresent")]
    internal static partial void Present(int frame);
}
