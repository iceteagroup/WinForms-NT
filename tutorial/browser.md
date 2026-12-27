# Your first app in the browser

[![Watch the video](images/browser-video.jpg)](videos/browser.mp4)

[Watch the video](videos/browser.mp4) · [All targets](README.md)

## What you need

- The [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- The browser tools of .NET, and a small web server to try the page:

```bash
dotnet workload install wasm-tools
dotnet tool install -g dotnet-serve
```

## Build and run

```bash
dotnet new install IceTeaGroup.WinForms-NT.Templates
dotnet new winforms-nt -n FirstApp --browser
cd FirstApp
```

Now add [the two screens](README.md#the-code-of-the-two-screens) to the inner `FirstApp` folder.
Then build the page and open it:

```bash
dotnet publish FirstApp.Browser -c Release
dotnet serve -o -p 8081 -d FirstApp.Browser/bin/Release/net10.0/publish/wwwroot
```

The whole app runs inside the page, as WebAssembly. There is no server behind it.

For Safari, Firefox and every browser on an iPhone, the last line of `Main` in `FirstApp/Program.cs` must be
`Application.RunAsync(new MainForm());`. If yours says `Application.Run`, change it. Chrome and Edge work with both.

![The app running](images/browser-order.png)

## Give it to others

Upload the `wwwroot` folder to any web host with HTTPS. It is only static files.
