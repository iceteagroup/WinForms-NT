// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Platform.Headless;

/// <summary>
///  The headless platform's system media controls (docs/MEDIA.md): a recorder of the sessions and their states, which
///  sends commands as the system would (<see cref="HeadlessMediaSession.Send"/>).
/// </summary>
public sealed class HeadlessSystemMediaControls : IPlatformSystemMediaControls
{
    private readonly object _lock = new();
    private readonly List<HeadlessMediaSession> _sessions = new();

    /// <summary>Gets the open sessions (the latest last).</summary>
    public IReadOnlyList<HeadlessMediaSession> Sessions
    {
        get
        {
            lock (_lock)
            {
                return _sessions.ToArray();
            }
        }
    }

    /// <summary>Gets the session the system shows: the latest that plays, else the latest.</summary>
    public HeadlessMediaSession? Current
    {
        get
        {
            lock (_lock)
            {
                return _sessions.FindLast(static s => s.State?.Status == PlatformMediaPlaybackStatus.Playing) ?? (_sessions.Count > 0 ? _sessions[^1] : null);
            }
        }
    }

    /// <inheritdoc/>
    public IPlatformMediaSession CreateSession(IPlatformMediaSessionClient client, IPlatformWindow? window)
    {
        HeadlessMediaSession session = new(this, client, window);
        lock (_lock)
        {
            _sessions.Add(session);
        }

        return session;
    }

    internal void Remove(HeadlessMediaSession session)
    {
        lock (_lock)
        {
            _sessions.Remove(session);
        }
    }
}

/// <summary>A session of <see cref="HeadlessSystemMediaControls"/>.</summary>
public sealed class HeadlessMediaSession : IPlatformMediaSession
{
    private readonly HeadlessSystemMediaControls _owner;
    private readonly IPlatformMediaSessionClient _client;
    private readonly List<PlatformMediaSessionState> _history = new();

    internal HeadlessMediaSession(HeadlessSystemMediaControls owner, IPlatformMediaSessionClient client, IPlatformWindow? window)
    {
        _owner = owner;
        _client = client;
        Window = window;
    }

    /// <summary>Gets the window the session was created for.</summary>
    public IPlatformWindow? Window { get; }

    /// <summary>Gets the last state shown.</summary>
    public PlatformMediaSessionState? State { get; private set; }

    /// <summary>Gets every state shown, in order.</summary>
    public IReadOnlyList<PlatformMediaSessionState> History => _history;

    /// <summary>Gets whether the session was disposed.</summary>
    public bool IsDisposed { get; private set; }

    /// <inheritdoc/>
    public void Update(PlatformMediaSessionState state)
    {
        State = state;
        _history.Add(state);
    }

    /// <summary>Sends a command as the system would (a media key, a button of the overlay).</summary>
    public void Send(PlatformMediaCommand command, TimeSpan position = default) => _client.OnCommand(command, position);

    /// <inheritdoc/>
    public void Dispose()
    {
        IsDisposed = true;
        _owner.Remove(this);
    }
}
