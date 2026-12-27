# Your first app on a server, shown in a browser

[![Watch the video](images/remote-video.jpg)](videos/remote.mp4)

[Watch the video](videos/remote.mp4) · [All targets](README.md)

## What you need

- The [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- The WinForms-NT runner:

```bash
dotnet tool install -g IceTeaGroup.WinForms-NT.Runner --prerelease
```

## Build and run

Remote runs the desktop app on a server and shows it in a web browser. The app needs no change.

```bash
dotnet new install IceTeaGroup.WinForms-NT.Templates
dotnet new winforms-nt -n FirstApp
cd FirstApp
```

Now add [the two screens](README.md#the-code-of-the-two-screens). Then build the app and serve it:

```bash
dotnet build
winforms-nt serve bin/Debug/net10.0/FirstApp.dll
```

Open http://127.0.0.1:8080/. Every browser that opens it gets its own copy of the app.

![The app running](images/remote-order.png)

## Give it to others

Copy the published app to your server and serve it there, with a certificate:

```bash
dotnet publish -c Release
winforms-nt serve --host 0.0.0.0 --token auto --cert site.pfx bin/Release/net10.0/publish/FirstApp.dll
```

The command prints the address, with its token. Send that address to people. More about it in
[Remote backend](../docs/REMOTE.md).
