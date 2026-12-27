# Your first app on Linux

[![Watch the video](images/linux-video.jpg)](videos/linux.mp4)

[Watch the video](videos/linux.mp4) · [All targets](README.md)

## What you need

- The [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)

## Build and run

```bash
dotnet new install IceTeaGroup.WinForms-NT.Templates
dotnet new winforms-nt -n FirstApp
cd FirstApp
```

Now add [the two screens](README.md#the-code-of-the-two-screens). Then start the app:

```bash
dotnet run
```

![The app running](images/linux-order.png)

## Give it to others

```bash
dotnet publish -c Release -r linux-x64 --self-contained
```

The app is in `bin/Release/net10.0/linux-x64/publish`. Zip that folder and send it. People start `FirstApp`, and they do not
need to install .NET.
