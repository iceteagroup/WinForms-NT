# WinForms NT on the .NET generic host

`System.Windows.Forms.Hosting` runs a WinForms NT application on the
[.NET generic host](https://learn.microsoft.com/dotnet/core/extensions/generic-host): dependency injection,
configuration (appsettings.json, environment variables, command line), logging and hosted services, the way ASP.NET
Core and MAUI applications are set up. The main form comes from the container, so its constructor gets its services.

```csharp
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddSingleton<ICustomerStore, SqlCustomerStore>();
builder.Services.AddTransient<CustomerViewModel>();
builder.Services.AddTransient<OrderForm>();             // forms opened later can be services too
builder.Services.AddHostedService<SyncService>();       // runs beside the UI
builder.UseWinFormsNT<MainForm>(o =>
{
    o.Theme = "Fluent";
    o.EnableMcp = builder.Environment.IsDevelopment();
});
return builder.Build().RunWinFormsNT();

public sealed class MainForm(CustomerViewModel model, IServiceProvider services) : Form { ... }
```

`RunWinFormsNT` sets the high DPI mode and visual styles, applies the theme, starts the host's services, runs the main
form's message loop on the calling thread and stops the host when the main form closes. Stopping the host
(`IHostApplicationLifetime.StopApplication`, Ctrl+C in a console) closes the forms. With `LogUnhandledExceptions`
(the default) an exception on the UI thread that no handler took is logged through `ILogger` and ends the application
with exit code 1, instead of showing the ThreadExceptionDialog.

| Option | Default |
| --- | --- |
| `Theme` | none (the application's own) |
| `EnableVisualStyles` | true |
| `HighDpiMode` | `PerMonitorV2` |
| `EnableMcp` | false |
| `LogUnhandledExceptions` | true |

The assembly is separate from System.Windows.Forms so that an application without the host doesn't carry
Microsoft.Extensions.Hosting. It isn't in the WinForms-NT NuGet package yet: it's meant to ship as its own package
(`WinForms-NT.Hosting`), depending on WinForms-NT and Microsoft.Extensions.Hosting.
