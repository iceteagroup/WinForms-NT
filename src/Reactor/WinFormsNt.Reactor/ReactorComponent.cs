// Copyright (c) Ice Tea Group LLC.
// Licensed under the MIT license.

using NT.Reactor;

namespace System.Windows.Forms.Reactor;

/// <summary>
/// A component for WinForms NT. Its <see cref="Component.Render"/> builds nodes with the factory methods it inherits,
/// one per element (<c>Button()</c>, <c>TextBox()</c>, <c>Panel()</c>), which a <c>using System.Windows.Forms</c>
/// does not hide.
/// </summary>
public abstract partial class ReactorComponent : Component
{
}

/// <summary>A component for WinForms NT with state.</summary>
/// <typeparam name="TState">The state: read it in <see cref="Component.Render"/>, change it with <see cref="SetState(Action{TState})"/>.</typeparam>
public abstract class ReactorComponent<TState> : ReactorComponent where TState : class, new()
{
    private TState? _state;

    /// <summary>The state.</summary>
    public TState State => _state ??= new TState();

    /// <summary>Changes the state and renders the component again.</summary>
    protected void SetState(Action<TState> change)
    {
        change(State);
        Invalidate();
    }

    /// <summary>Replaces the state and renders the component again.</summary>
    protected void SetState(TState state)
    {
        _state = state;
        Invalidate();
    }

    protected override void TakeStateFrom(Component previous)
    {
        if (previous is ReactorComponent<TState> typed)
            _state = typed._state;
    }
}

/// <summary>A component for WinForms NT with state and properties given by its parent.</summary>
public abstract class ReactorComponent<TState, TProps> : ReactorComponent<TState>
    where TState : class, new()
    where TProps : class, new()
{
    private TProps? _props;

    /// <summary>The properties the parent gave: <c>new Details { Props = { Id = 3 } }</c>.</summary>
    public TProps Props
    {
        get => _props ??= new TProps();
        set => _props = value;
    }
}

public abstract partial class ReactorComponent
{
    /// <summary>A node for a control of any type, such as a third-party control: set its properties with
    /// <see cref="NodeExtensions.Set{T}(Node{T}, string, object?)"/>, or the generated methods of its base types.</summary>
    public static Node<T> Element<T>() where T : System.ComponentModel.Component, new() => new();
}
