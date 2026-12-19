// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms;

/// <summary>
///  On Windows Forms, the OLE site of the ActiveX control wrapped by <see cref="WebBrowserBase"/>. WinForms-NT hosts no
///  ActiveX control: the type is kept for source compatibility (classes derived from
///  <see cref="WebBrowser.WebBrowserSite"/> still compile) and is never called by the engine.
/// </summary>
public class WebBrowserSiteBase : IDisposable
{
    internal WebBrowserSiteBase(WebBrowserBase host) => Host = host ?? throw new ArgumentNullException(nameof(host));

    internal WebBrowserBase Host { get; }

    public void Dispose() => Dispose(true);

    protected virtual void Dispose(bool disposing)
    {
    }
}
