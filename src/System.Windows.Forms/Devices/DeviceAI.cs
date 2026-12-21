// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using Microsoft.Extensions.AI;
using System.Windows.Forms.Platform;

namespace System.Windows.Forms.Devices;

/// <summary>
///  The on-device language model: Gemini Nano on Android (through Microsoft.Maui.Essentials.AI and ML Kit), Apple
///  Intelligence on iOS (Foundation Models). No cloud service is used. The model is exposed as a
///  <c>Microsoft.Extensions.AI</c> <see cref="IChatClient"/> (<see cref="ChatClient"/>), so that the code written for it
///  also works with any other chat client.
/// </summary>
/// <remarks>
///  <para>
///  Check <see cref="GetStatusAsync"/> before offering a feature that needs the model: the device may not be eligible,
///  the user may have turned the model off, or (Android) the model may still have to be downloaded with
///  <see cref="DownloadModelAsync"/>. Generating never downloads the model.
///  </para>
///  <para>
///  Android needs API 26 or later and a device with AICore; iOS needs iOS 26 or later and a device with Apple
///  Intelligence turned on. On other platforms and older systems <see cref="IsSupported"/> is
///  <see langword="false"/> and <see cref="ChatClient"/> throws <see cref="PlatformNotSupportedException"/>.
///  </para>
///  <para>
///  Android supports text and image input, streaming, structured responses, and tool calling on capable models. The iOS
///  client supports text and streaming, with the conversation's system instructions, temperature and maximum output
///  tokens; tools, structured responses and images are not supported there yet.
///  </para>
/// </remarks>
public sealed class DeviceAI
{
    internal DeviceAI()
    {
    }

    private static IPlatformAI? Native => Device.Native?.AI;

    private static IPlatformAI Required => Native ?? throw Device.NotSupported(nameof(Device.AI));

    /// <summary>Whether the platform has an on-device language model (the device may still not be eligible: see <see cref="GetStatusAsync"/>).</summary>
    public bool IsSupported => Native is not null;

    /// <summary>The name of the model ("Gemini Nano", "Apple Intelligence"), or <see langword="null"/> when not supported.</summary>
    public string? ModelName => Native?.ModelName;

    /// <summary>
    ///  The chat client of the on-device model. Its methods can be called from any thread and complete on the thread
    ///  pool (await them from the UI thread as usual).
    /// </summary>
    /// <exception cref="PlatformNotSupportedException">The platform has no on-device model (<see cref="IsSupported"/>).</exception>
    public IChatClient ChatClient => Required.ChatClient;

    /// <summary>
    ///  Whether the model can be used now, and what it can do. Completes on the UI thread; without platform support,
    ///  with <see cref="AIModelAvailability.NotSupported"/>.
    /// </summary>
    public Task<AIModelStatus> GetStatusAsync(CancellationToken cancellationToken = default)
        => Native is { } native
            ? NTDeviceTasks.OnUIThread(native.GetStatusAsync(cancellationToken), AIModelStatus.Unknown)
            : Task.FromResult(AIModelStatus.NotSupported);

    /// <summary>
    ///  Downloads the model when its status is <see cref="AIModelAvailability.Downloadable"/> (Android), reporting the
    ///  progress from 0 to 1. Completes on the UI thread with whether the model is now available; with
    ///  <see langword="false"/> when cancelled. Start it only after an explicit decision of the application or of the
    ///  user: the model is large. On iOS the system manages the model, and this only reports whether it is available.
    /// </summary>
    public Task<bool> DownloadModelAsync(IProgress<double>? progress = null, CancellationToken cancellationToken = default)
        => NTDeviceTasks.OnUIThread(Required.DownloadModelAsync(progress, cancellationToken), false);

    /// <summary>
    ///  Sends <paramref name="prompt"/> (with optional system <paramref name="instructions"/>) to the model and completes
    ///  on the UI thread with the text of its answer, or with <see langword="null"/> when cancelled. For a conversation,
    ///  streaming, tools or structured responses, use <see cref="ChatClient"/>.
    /// </summary>
    public Task<string?> AskAsync(string prompt, string? instructions = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(prompt);
        IChatClient client = ChatClient;
        List<ChatMessage> messages = [];
        if (!string.IsNullOrEmpty(instructions))
        {
            messages.Add(new ChatMessage(ChatRole.System, instructions));
        }

        messages.Add(new ChatMessage(ChatRole.User, prompt));
        Task<string?> answer = Task.Run(async () => (string?)(await client.GetResponseAsync(messages, cancellationToken: cancellationToken).ConfigureAwait(false)).Text, cancellationToken);
        return NTDeviceTasks.OnUIThread(answer, null);
    }
}

/// <summary>Whether the on-device language model can be used (<see cref="DeviceAI.GetStatusAsync"/>).</summary>
public enum AIModelAvailability
{
    /// <summary>The status could not be read.</summary>
    Unknown,

    /// <summary>The model is ready.</summary>
    Available,

    /// <summary>The model is not on the device yet; <see cref="DeviceAI.DownloadModelAsync"/> downloads it (Android).</summary>
    Downloadable,

    /// <summary>The model is being downloaded or prepared by the system.</summary>
    Downloading,

    /// <summary>The device can run the model, but the user turned it off (iOS: Apple Intelligence is not enabled).</summary>
    NotEnabled,

    /// <summary>The device cannot run the model (hardware, region, or a missing system component such as AICore).</summary>
    DeviceNotEligible,

    /// <summary>The platform or the system version has no on-device model.</summary>
    NotSupported,
}

/// <summary>What the on-device language model can do.</summary>
[Flags]
public enum AIModelCapabilities
{
    /// <summary>Nothing known.</summary>
    None = 0,

    /// <summary>Text generation.</summary>
    Text = 1,

    /// <summary>Streamed responses (<see cref="IChatClient.GetStreamingResponseAsync"/>).</summary>
    Streaming = 2,

    /// <summary>Images in the prompt.</summary>
    ImageInput = 4,

    /// <summary>Tool (function) calling.</summary>
    ToolCalling = 8,

    /// <summary>Responses that follow a JSON schema.</summary>
    StructuredOutput = 16,

    /// <summary>A reasoning (thinking) mode.</summary>
    Reasoning = 32,
}

/// <summary>The status of the on-device language model (<see cref="DeviceAI.GetStatusAsync"/>).</summary>
/// <param name="Availability">Whether the model can be used now.</param>
/// <param name="Capabilities">What the model (and the client of the platform) can do.</param>
public sealed record AIModelStatus(AIModelAvailability Availability, AIModelCapabilities Capabilities)
{
    internal static AIModelStatus NotSupported { get; } = new(AIModelAvailability.NotSupported, AIModelCapabilities.None);

    internal static AIModelStatus Unknown { get; } = new(AIModelAvailability.Unknown, AIModelCapabilities.None);

    /// <summary>Whether <see cref="Availability"/> is <see cref="AIModelAvailability.Available"/>.</summary>
    public bool IsAvailable => Availability == AIModelAvailability.Available;
}
