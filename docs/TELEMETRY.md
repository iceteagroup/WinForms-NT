# Telemetry

WinForms NT publishes its painting numbers and the application's startup through the .NET diagnostics APIs, so
OpenTelemetry, `dotnet-counters` and `dotnet-trace` see them without any WinForms NT-specific code. Both are named
`WinFormsNT` (`System.Windows.Forms.ApplicationTelemetry.Name`). Nothing is measured until a listener subscribes.

| Instrument | Kind | Unit | What |
| --- | --- | --- | --- |
| `ui.frame.duration` | histogram | ms | Time to paint the invalid area of a window and present it. |
| `ui.startup.duration` | histogram | ms | Process start to the first frame presented. |
| `ui.frames` | counter | {frame} | Window frames presented. |
| `ui.pixels.painted` | counter | {pixel} | Pixels painted (the invalid areas). |

The activity source has one activity, `startup`: from the process start to the first frame on the screen.

```csharp
builder.Services.AddOpenTelemetry()
    .WithMetrics(m => m.AddMeter("WinFormsNT").AddOtlpExporter())
    .WithTracing(t => t.AddSource("WinFormsNT").AddOtlpExporter());
```

```sh
dotnet-counters monitor --name MyApp --counters WinFormsNT
```

WPF NT (`WpfNt`) and MAUI NT (`MauiNt`) publish the same instruments under their names, so one dashboard fits all three.
