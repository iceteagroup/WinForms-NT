// Copyright (c) Ice Tea Group LLC.
// Licensed under the MIT license.

using System.ComponentModel;
using System.Windows.Forms;
using NT.Reactor;

// The NT Reactor source generator writes Badge(), .Count(), .Caption() and .OnCountChanged() for this control.
[assembly: ReactorWrapper(typeof(ReactorSample.Badge))]

namespace ReactorSample;

/// <summary>An application's own control: a label that shows a caption and a count.</summary>
public class Badge : Label
{
    public Badge()
    {
        AutoSize = true;
        Update();
    }

    /// <summary>The count.</summary>
    [DefaultValue(0)]
    public int Count
    {
        get;
        set
        {
            if (field == value)
                return;
            field = value;
            Update();
            CountChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>The caption before the count.</summary>
    [DefaultValue("Badge")]
    public string Caption
    {
        get;
        set { field = value; Update(); }
    } = "Badge";

    /// <summary>Raised when <see cref="Count"/> changes.</summary>
    public event EventHandler? CountChanged;

    private new void Update() => Text = $"{Caption}: {Count}";
}
