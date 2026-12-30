// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform.WebKit;

namespace System.Windows.Forms.Tests;

/// <summary>
///  The switch of WebKit's sandbox (<see cref="NativeUI.WebViewSandbox"/>) and its test before WebKit starts
///  (docs/WEBBROWSER.md, "WebKit's sandbox").
/// </summary>
public class WebKitSandboxTests
{
    private static Func<string, string?> Environment(params string[] variables)
        => name => variables.FirstOrDefault(v => v.StartsWith(name + "=", StringComparison.Ordinal))?[(name.Length + 1)..];

    [Fact]
    public void TheSandbox_IsOffByDefault() => Assert.False(NativeUI.WebViewSandbox);

    [Theory]
    [InlineData(true)]
    [InlineData(true, "WEBKIT_DISABLE_SANDBOX_THIS_IS_DANGEROUS=0")]
    [InlineData(false, "WEBKIT_DISABLE_SANDBOX_THIS_IS_DANGEROUS=1")]
    [InlineData(true, "SNAP=/snap/x")]
    [InlineData(false, "SNAP=/snap/x", "SNAP_NAME=x", "SNAP_REVISION=1")]
    public void UsesBubblewrap_AsWebKitDecides(bool expected, params string[] variables)
        => Assert.Equal(expected, WebKitSandbox.UsesBubblewrap(Environment(variables), _ => false));

    [Theory]
    [InlineData("/.flatpak-info")]
    [InlineData("/run/.containerenv")]
    public void UsesBubblewrap_NotInFlatpakOrPodman(string file)
        => Assert.False(WebKitSandbox.UsesBubblewrap(Environment(), f => f == file));

    [Theory]
    [InlineData(true)]
    [InlineData(true, "DISPLAY=:0")]
    [InlineData(false, "DISPLAY=localhost:10.0")]
    [InlineData(false, "DISPLAY=:0", "WEBKIT_INSPECTOR_SERVER=127.0.0.1:5000")]
    public void Arguments_IsolateTheNetworkWhenWebKitDoes(bool expected, params string[] variables)
        => Assert.Equal(expected, WebKitSandbox.Arguments(Environment(variables)).Contains("--unshare-net"));

    [Fact]
    public void Describe_NamesTheProfileOnlyWhereAppArmorRestricts()
    {
        const string Error = "bwrap: setting up uid map: Permission denied";
        string restricted = WebKitSandbox.Describe(Error, restrictedByAppArmor: true);
        Assert.Contains(Error, restricted);
        Assert.Contains("bwrap-userns-restrict", restricted);
        Assert.Contains("NativeUI.WebViewSandbox", restricted);

        string other = WebKitSandbox.Describe(Error, restrictedByAppArmor: false);
        Assert.Contains(Error, other);
        Assert.DoesNotContain("AppArmor", other);
    }
}
