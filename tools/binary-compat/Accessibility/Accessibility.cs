using System;
using System.Runtime.InteropServices;

namespace Accessibility;

public enum AnnoScope
{
    ANNO_THIS = 0,
    ANNO_CONTAINER = 1,
}

public struct __MIDL_IWinTypes_0009
{
    public int hInproc;
    public int hRemote;
}

public struct _RemotableHandle
{
    public int fContext;
    public __MIDL_IWinTypes_0009 u;
}

[Guid("618736E0-3C3D-11CF-810C-00AA00389B71")]
public interface IAccessible
{
    object get_accParent();
    int get_accChildCount();
    object get_accChild(object varChild);
    string get_accName(object varChild);
    string get_accValue(object varChild);
    string get_accDescription(object varChild);
    object get_accRole(object varChild);
    object get_accState(object varChild);
    string get_accHelp(object varChild);
    int get_accHelpTopic(out string pszHelpFile, object varChild);
    string get_accKeyboardShortcut(object varChild);
    object get_accFocus();
    object get_accSelection();
    string get_accDefaultAction(object varChild);
    void accSelect(int flagsSelect, object varChild);
    void accLocation(out int pxLeft, out int pyTop, out int pcxWidth, out int pcyHeight, object varChild);
    object accNavigate(int navDir, object varStart);
    object accHitTest(int xLeft, int yTop);
    void accDoDefaultAction(object varChild);
    void set_accName(object varChild, string pszName);
    void set_accValue(object varChild, string pszValue);
}

[Guid("03022430-ABC4-11D0-BDE2-00AA001A1953")]
public interface IAccessibleHandler
{
    void AccessibleObjectFromID(int hwnd, int lObjectID, out IAccessible pIAccessible);
}

[Guid("7852B78D-1CFD-41C1-A615-9C0C85960B5F")]
public interface IAccIdentity
{
    void GetIdentityString(uint dwIDChild, IntPtr ppIDString, out uint pdwIDStringLen);
}

[Guid("76C0DBBB-15E0-4E7B-B61B-20EEEA2001E0")]
public interface IAccPropServer
{
    void GetPropValue(ref byte pIDString, uint dwIDStringLen, Guid idProp, out object pvarValue, out int pfHasProp);
}

[Guid("6E26E776-04F0-495D-80E4-3330352E3169")]
public interface IAccPropServices
{
    void SetPropValue(ref byte pIDString, uint dwIDStringLen, Guid idProp, object var);
    void SetPropServer(ref byte pIDString, uint dwIDStringLen, ref Guid paProps, int cProps, IAccPropServer pServer, AnnoScope AnnoScope);
    void ClearProps(ref byte pIDString, uint dwIDStringLen, ref Guid paProps, int cProps);
    void SetHwndProp(ref _RemotableHandle hwnd, uint idObject, uint idChild, Guid idProp, object var);
    void SetHwndPropStr(ref _RemotableHandle hwnd, uint idObject, uint idChild, Guid idProp, string str);
    void SetHwndPropServer(ref _RemotableHandle hwnd, uint idObject, uint idChild, ref Guid paProps, int cProps, IAccPropServer pServer, AnnoScope AnnoScope);
    void ClearHwndProps(ref _RemotableHandle hwnd, uint idObject, uint idChild, ref Guid paProps, int cProps);
    void ComposeHwndIdentityString(ref _RemotableHandle hwnd, uint idObject, uint idChild, IntPtr ppIDString, out uint pdwIDStringLen);
    void DecomposeHwndIdentityString(ref byte pIDString, uint dwIDStringLen, IntPtr phwnd, out uint pidObject, out uint pidChild);
    void SetHmenuProp(ref _RemotableHandle hmenu, uint idChild, Guid idProp, object var);
    void SetHmenuPropStr(ref _RemotableHandle hmenu, uint idChild, Guid idProp, string str);
    void SetHmenuPropServer(ref _RemotableHandle hmenu, uint idChild, ref Guid paProps, int cProps, IAccPropServer pServer, AnnoScope AnnoScope);
    void ClearHmenuProps(ref _RemotableHandle hmenu, uint idChild, ref Guid paProps, int cProps);
    void ComposeHmenuIdentityString(ref _RemotableHandle hmenu, uint idChild, IntPtr ppIDString, out uint pdwIDStringLen);
    void DecomposeHmenuIdentityString(ref byte pIDString, uint dwIDStringLen, IntPtr phmenu, out uint pidChild);
}

[Guid("6E26E776-04F0-495D-80E4-3330352E3169")]
public interface CAccPropServices : IAccPropServices
{
}

/// <summary>The MSAA annotation service: a Windows COM class. Here every call throws PlatformNotSupportedException.</summary>
public class CAccPropServicesClass : IAccPropServices, CAccPropServices
{
    private static PlatformNotSupportedException NotSupported() => new("MSAA (Accessibility.CAccPropServices) is a Windows COM service.");

    public virtual void SetPropValue(ref byte pIDString, uint dwIDStringLen, Guid idProp, object var) => throw NotSupported();
    public virtual void SetPropServer(ref byte pIDString, uint dwIDStringLen, ref Guid paProps, int cProps, IAccPropServer pServer, AnnoScope AnnoScope) => throw NotSupported();
    public virtual void ClearProps(ref byte pIDString, uint dwIDStringLen, ref Guid paProps, int cProps) => throw NotSupported();
    public virtual void SetHwndProp(ref _RemotableHandle hwnd, uint idObject, uint idChild, Guid idProp, object var) => throw NotSupported();
    public virtual void SetHwndPropStr(ref _RemotableHandle hwnd, uint idObject, uint idChild, Guid idProp, string str) => throw NotSupported();
    public virtual void SetHwndPropServer(ref _RemotableHandle hwnd, uint idObject, uint idChild, ref Guid paProps, int cProps, IAccPropServer pServer, AnnoScope AnnoScope) => throw NotSupported();
    public virtual void ClearHwndProps(ref _RemotableHandle hwnd, uint idObject, uint idChild, ref Guid paProps, int cProps) => throw NotSupported();
    public virtual void ComposeHwndIdentityString(ref _RemotableHandle hwnd, uint idObject, uint idChild, IntPtr ppIDString, out uint pdwIDStringLen) => throw NotSupported();
    public virtual void DecomposeHwndIdentityString(ref byte pIDString, uint dwIDStringLen, IntPtr phwnd, out uint pidObject, out uint pidChild) => throw NotSupported();
    public virtual void SetHmenuProp(ref _RemotableHandle hmenu, uint idChild, Guid idProp, object var) => throw NotSupported();
    public virtual void SetHmenuPropStr(ref _RemotableHandle hmenu, uint idChild, Guid idProp, string str) => throw NotSupported();
    public virtual void SetHmenuPropServer(ref _RemotableHandle hmenu, uint idChild, ref Guid paProps, int cProps, IAccPropServer pServer, AnnoScope AnnoScope) => throw NotSupported();
    public virtual void ClearHmenuProps(ref _RemotableHandle hmenu, uint idChild, ref Guid paProps, int cProps) => throw NotSupported();
    public virtual void ComposeHmenuIdentityString(ref _RemotableHandle hmenu, uint idChild, IntPtr ppIDString, out uint pdwIDStringLen) => throw NotSupported();
    public virtual void DecomposeHmenuIdentityString(ref byte pIDString, uint dwIDStringLen, IntPtr phmenu, out uint pidChild) => throw NotSupported();
}
