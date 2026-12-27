# Your first app on macOS

[All targets](README.md)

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

## Give it to others

```bash
dotnet publish -c Release -r osx-arm64 --self-contained
```

The app is in `bin/Release/net10.0/osx-arm64/publish`. Zip that folder and send it. People start `FirstApp`, and they do not
need to install .NET. Use `osx-x64` for Macs with an Intel processor.

The app is not signed, so macOS warns the people who download it. To avoid that, sign and notarize it with an Apple
developer account.
