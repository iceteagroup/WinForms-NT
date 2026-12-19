// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace Microsoft.Web.WebView2.Core;

/// <summary>The error status of a navigation (<see cref="CoreWebView2NavigationCompletedEventArgs.WebErrorStatus"/>).</summary>
public enum CoreWebView2WebErrorStatus
{
    Unknown = 0,
    CertificateCommonNameIsIncorrect = 1,
    CertificateExpired = 2,
    ClientCertificateContainsErrors = 3,
    CertificateRevoked = 4,
    CertificateIsInvalid = 5,
    ServerUnreachable = 6,
    Timeout = 7,
    ErrorHttpInvalidServerResponse = 8,
    ConnectionAborted = 9,
    ConnectionReset = 10,
    Disconnected = 11,
    CannotConnect = 12,
    HostNameNotResolved = 13,
    OperationCanceled = 14,
    RedirectFailed = 15,
    UnexpectedError = 16,
    ValidAuthenticationCredentialsRequired = 17,
    ValidProxyAuthenticationRequired = 18,
}

/// <summary>The image format of <see cref="CoreWebView2.CapturePreviewAsync"/>.</summary>
public enum CoreWebView2CapturePreviewImageFormat
{
    Png = 0,
    Jpeg = 1,
}

/// <summary>The kind of a permission request (<see cref="CoreWebView2.PermissionRequested"/>).</summary>
public enum CoreWebView2PermissionKind
{
    UnknownPermission = 0,
    Microphone = 1,
    Camera = 2,
    Geolocation = 3,
    Notifications = 4,
    OtherSensors = 5,
    ClipboardRead = 6,
    MultipleAutomaticDownloads = 7,
    FileReadWrite = 8,
    Autoplay = 9,
    LocalFonts = 10,
    MidiSystemExclusiveMessages = 11,
    WindowManagement = 12,
}

/// <summary>The answer to a permission request.</summary>
public enum CoreWebView2PermissionState
{
    Default = 0,
    Allow = 1,
    Deny = 2,
}

/// <summary>The kind of a navigation (<see cref="CoreWebView2NavigationStartingEventArgs.NavigationKind"/>).</summary>
public enum CoreWebView2NavigationKind
{
    Reload = 0,
    BackOrForward = 1,
    NewDocument = 2,
}

/// <summary>How the files of a virtual host name are accessed (<see cref="CoreWebView2.SetVirtualHostNameToFolderMapping"/>).</summary>
public enum CoreWebView2HostResourceAccessKind
{
    Deny = 0,
    Allow = 1,
    DenyCors = 2,
}

/// <summary>The kind of a process failure (<see cref="CoreWebView2.ProcessFailed"/>).</summary>
public enum CoreWebView2ProcessFailedKind
{
    BrowserProcessExited = 0,
    RenderProcessExited = 1,
    RenderProcessUnresponsive = 2,
    FrameRenderProcessExited = 3,
    UtilityProcessExited = 4,
    SandboxHelperProcessExited = 5,
    GpuProcessExited = 6,
    PpapiPluginProcessExited = 7,
    PpapiBrokerProcessExited = 8,
    UnknownProcessExited = 9,
}

/// <summary>The reason of a process failure.</summary>
public enum CoreWebView2ProcessFailedReason
{
    Unexpected = 0,
    Unresponsive = 1,
    Terminated = 2,
    Crashed = 3,
    LaunchFailed = 4,
    OutOfMemory = 5,
    ProfileDeleted = 6,
}

/// <summary>The kind of an item of the context menu.</summary>
public enum CoreWebView2ContextMenuItemKind
{
    Command = 0,
    CheckBox = 1,
    Radio = 2,
    Separator = 3,
    Submenu = 4,
}

/// <summary>The kind of the element under a context menu request.</summary>
public enum CoreWebView2ContextMenuTargetKind
{
    Page = 0,
    Image = 1,
    SelectedText = 2,
    Audio = 3,
    Video = 4,
}
