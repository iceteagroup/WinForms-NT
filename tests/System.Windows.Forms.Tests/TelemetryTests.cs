// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Diagnostics.Metrics;

namespace System.Windows.Forms.Tests;

/// <summary>The WinFormsNT meter (ApplicationTelemetry).</summary>
public sealed class TelemetryTests : HeadlessTest
{
    [Fact]
    public void TheMeterRecordsFramesForListeners()
    {
        List<double> durations = [];
        long frames = -1;
        using MeterListener listener = new();
        listener.InstrumentPublished = (instrument, l) =>
        {
            if (instrument.Meter.Name == ApplicationTelemetry.Name && instrument.Name is "ui.frame.duration" or "ui.frames")
            {
                l.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<double>((_, value, _, _) => durations.Add(value));
        listener.SetMeasurementEventCallback<long>((_, value, _, _) => frames = value);
        listener.Start();

        using Form form = new() { ClientSize = new Size(200, 100) };
        form.Controls.Add(new Label { Text = "Telemetry", AutoSize = true });
        form.Show();
        DoEvents();
        listener.RecordObservableInstruments();

        Assert.NotEmpty(durations);
        Assert.All(durations, d => Assert.True(d >= 0));
        Assert.True(frames > 0);
        Assert.Equal("WinFormsNT", ApplicationTelemetry.ActivitySource.Name);
    }
}
