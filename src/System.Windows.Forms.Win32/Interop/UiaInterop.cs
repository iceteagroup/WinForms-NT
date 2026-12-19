// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace System.Windows.Forms.Platform.Win32.Interop;

// The UI Automation provider interfaces (UIAutomationCore.idl) the backend implements, as source-generated COM
// interfaces: the vtable slots follow the IDL declaration order (property getters included), every method keeps its
// HRESULT ([PreserveSig]) and takes blittable arguments (interface pointers as nint, VARIANT and SAFEARRAY as pointers,
// BOOL as int), so the generated stubs marshal nothing.

/// <summary>IRawElementProviderSimple: ProviderOptions 3, GetPatternProvider 4, GetPropertyValue 5, HostRawElementProvider 6.</summary>
[GeneratedComInterface]
[Guid("d6dd68d1-86fd-4332-8666-9abedea2d24c")]
internal unsafe partial interface IRawElementProviderSimple
{
    [PreserveSig]
    int get_ProviderOptions(int* options);

    [PreserveSig]
    int GetPatternProvider(int patternId, nint* provider);

    [PreserveSig]
    int GetPropertyValue(int propertyId, VARIANT* value);

    [PreserveSig]
    int get_HostRawElementProvider(nint* provider);
}

/// <summary>IRawElementProviderFragment.</summary>
[GeneratedComInterface]
[Guid("f7063da8-8359-439c-9297-bbc5299a7d87")]
internal unsafe partial interface IRawElementProviderFragment
{
    [PreserveSig]
    int Navigate(int direction, nint* fragment);

    [PreserveSig]
    int GetRuntimeId(nint* runtimeId);

    [PreserveSig]
    int get_BoundingRectangle(UiaRect* rect);

    [PreserveSig]
    int GetEmbeddedFragmentRoots(nint* roots);

    [PreserveSig]
    int SetFocus();

    [PreserveSig]
    int get_FragmentRoot(nint* root);
}

/// <summary>IRawElementProviderFragmentRoot.</summary>
[GeneratedComInterface]
[Guid("620ce2a5-ab8f-40a9-86cb-de3c75599b58")]
internal unsafe partial interface IRawElementProviderFragmentRoot
{
    [PreserveSig]
    int ElementProviderFromPoint(double x, double y, nint* fragment);

    [PreserveSig]
    int GetFocus(nint* fragment);
}

/// <summary>IInvokeProvider.</summary>
[GeneratedComInterface]
[Guid("54fcb24b-e18e-47a2-b4d3-eccbe77599a2")]
internal partial interface IInvokeProvider
{
    [PreserveSig]
    int Invoke();
}

/// <summary>IToggleProvider.</summary>
[GeneratedComInterface]
[Guid("56d00bd0-c4f4-433c-a836-1a52a57e0892")]
internal unsafe partial interface IToggleProvider
{
    [PreserveSig]
    int Toggle();

    [PreserveSig]
    int get_ToggleState(int* state);
}

/// <summary>IValueProvider.</summary>
[GeneratedComInterface]
[Guid("c7935180-6fb3-4201-b174-7df73adbf64a")]
internal unsafe partial interface IValueProvider
{
    [PreserveSig]
    int SetValue(char* value);

    [PreserveSig]
    int get_Value(nint* bstr);

    [PreserveSig]
    int get_IsReadOnly(int* readOnly);
}

/// <summary>IExpandCollapseProvider.</summary>
[GeneratedComInterface]
[Guid("d847d3a5-cab0-4a98-8c32-ecb45c59ad24")]
internal unsafe partial interface IExpandCollapseProvider
{
    [PreserveSig]
    int Expand();

    [PreserveSig]
    int Collapse();

    [PreserveSig]
    int get_ExpandCollapseState(int* state);
}

/// <summary>ISelectionItemProvider.</summary>
[GeneratedComInterface]
[Guid("2acad808-b2d4-452d-a407-91ff1ad167b2")]
internal unsafe partial interface ISelectionItemProvider
{
    [PreserveSig]
    int Select();

    [PreserveSig]
    int AddToSelection();

    [PreserveSig]
    int RemoveFromSelection();

    [PreserveSig]
    int get_IsSelected(int* selected);

    [PreserveSig]
    int get_SelectionContainer(nint* container);
}

/// <summary>ISelectionProvider.</summary>
[GeneratedComInterface]
[Guid("fb8b03af-3bdf-48d4-bd36-1a65793be168")]
internal unsafe partial interface ISelectionProvider
{
    [PreserveSig]
    int GetSelection(nint* selection);

    [PreserveSig]
    int get_CanSelectMultiple(int* multiple);

    [PreserveSig]
    int get_IsSelectionRequired(int* required);
}

/// <summary>IRangeValueProvider.</summary>
[GeneratedComInterface]
[Guid("36dc7aef-33e6-4691-afe1-2be7274b3d33")]
internal unsafe partial interface IRangeValueProvider
{
    [PreserveSig]
    int SetValue(double value);

    [PreserveSig]
    int get_Value(double* value);

    [PreserveSig]
    int get_IsReadOnly(int* readOnly);

    [PreserveSig]
    int get_Maximum(double* value);

    [PreserveSig]
    int get_Minimum(double* value);

    [PreserveSig]
    int get_LargeChange(double* value);

    [PreserveSig]
    int get_SmallChange(double* value);
}

/// <summary>IScrollProvider.</summary>
[GeneratedComInterface]
[Guid("b38b8077-1fc3-42a5-8cae-d40c2215055a")]
internal unsafe partial interface IScrollProvider
{
    [PreserveSig]
    int Scroll(int horizontalAmount, int verticalAmount);

    [PreserveSig]
    int SetScrollPercent(double horizontalPercent, double verticalPercent);

    [PreserveSig]
    int get_HorizontalScrollPercent(double* value);

    [PreserveSig]
    int get_VerticalScrollPercent(double* value);

    [PreserveSig]
    int get_HorizontalViewSize(double* value);

    [PreserveSig]
    int get_VerticalViewSize(double* value);

    [PreserveSig]
    int get_HorizontallyScrollable(int* value);

    [PreserveSig]
    int get_VerticallyScrollable(int* value);
}

/// <summary>IScrollItemProvider.</summary>
[GeneratedComInterface]
[Guid("2360c714-4bf1-4b26-ba65-9b21316127eb")]
internal partial interface IScrollItemProvider
{
    [PreserveSig]
    int ScrollIntoView();
}

/// <summary>UiaRect (left, top, width, height in physical screen pixels).</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct UiaRect
{
    public double left;
    public double top;
    public double width;
    public double height;
}

/// <summary>
///  VARIANT (oaidl.h): the type, three reserved words and a pointer-sized union of two pointers (16 bytes on 32-bit
///  Windows, 24 on 64-bit). Only the scalar, BSTR and IUnknown members are used.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct VARIANT
{
    public ushort vt;
    public ushort reserved1;
    public ushort reserved2;
    public ushort reserved3;
    public nint data1;
    public nint data2;

    public const ushort VT_EMPTY = 0;
    public const ushort VT_I4 = 3;
    public const ushort VT_R8 = 5;
    public const ushort VT_BSTR = 8;
    public const ushort VT_BOOL = 11;
    public const ushort VT_UNKNOWN = 13;
    public const ushort VT_ARRAY = 0x2000;

    public static VARIANT Empty => default;

    public static VARIANT FromInt(int value) => new() { vt = VT_I4, data1 = (nint)(uint)value };

    public static VARIANT FromBool(bool value) => new() { vt = VT_BOOL, data1 = value ? 0xFFFF : 0 };

    public static unsafe VARIANT FromDouble(double value)
    {
        VARIANT v = new() { vt = VT_R8 };
        *(double*)&v.data1 = value;
        return v;
    }

    /// <summary>A BSTR variant (the caller owns the string: UI Automation frees it with VariantClear).</summary>
    public static VARIANT FromString(string? value)
        => value is null ? default : new() { vt = VT_BSTR, data1 = Marshal.StringToBSTR(value) };

    /// <summary>An IUnknown variant (an AddRef'ed pointer, released by VariantClear).</summary>
    public static VARIANT FromUnknown(nint unknown) => unknown == 0 ? default : new() { vt = VT_UNKNOWN, data1 = unknown };
}

/// <summary>The UI Automation constants used by the provider (UIAutomationCoreApi.h, UIAutomationClient.h).</summary>
internal static class Uia
{
    public const int UiaRootObjectId = -25;
    public const int UiaAppendRuntimeId = 3;
    public const int ProviderOptions_ServerSideProvider = 0x2;

    public const int UIA_E_ELEMENTNOTENABLED = unchecked((int)0x80040200);
    public const int UIA_E_ELEMENTNOTAVAILABLE = unchecked((int)0x80040201);
    public const int UIA_E_INVALIDOPERATION = unchecked((int)0x80131509);
    public const int E_INVALIDARG = unchecked((int)0x80070057);
    public const int S_OK = 0;

    // Patterns
    public const int InvokePattern = 10000;
    public const int SelectionPattern = 10001;
    public const int ValuePattern = 10002;
    public const int RangeValuePattern = 10003;
    public const int ScrollPattern = 10004;
    public const int ExpandCollapsePattern = 10005;
    public const int SelectionItemPattern = 10010;
    public const int TogglePattern = 10015;
    public const int ScrollItemPattern = 10017;

    // Properties
    public const int RuntimeIdProperty = 30000;
    public const int BoundingRectangleProperty = 30001;
    public const int ProcessIdProperty = 30002;
    public const int ControlTypeProperty = 30003;
    public const int NameProperty = 30005;
    public const int AcceleratorKeyProperty = 30006;
    public const int AccessKeyProperty = 30007;
    public const int HasKeyboardFocusProperty = 30008;
    public const int IsKeyboardFocusableProperty = 30009;
    public const int IsEnabledProperty = 30010;
    public const int AutomationIdProperty = 30011;
    public const int ClassNameProperty = 30012;
    public const int HelpTextProperty = 30013;
    public const int IsControlElementProperty = 30016;
    public const int IsContentElementProperty = 30017;
    public const int LabeledByProperty = 30018;
    public const int IsPasswordProperty = 30019;
    public const int ControllerForProperty = 30104;
    public const int IsOffscreenProperty = 30022;
    public const int FrameworkIdProperty = 30024;
    public const int ValueValueProperty = 30045;
    public const int ValueIsReadOnlyProperty = 30046;
    public const int RangeValueValueProperty = 30047;
    public const int ScrollHorizontalScrollPercentProperty = 30053;
    public const int ScrollVerticalScrollPercentProperty = 30055;
    public const int ExpandCollapseStateProperty = 30070;
    public const int SelectionItemIsSelectedProperty = 30079;
    public const int ToggleStateProperty = 30086;
    public const int PositionInSetProperty = 30152;
    public const int SizeOfSetProperty = 30153;
    public const int LevelProperty = 30154;
    public const int FullDescriptionProperty = 30159;

    // Events
    public const int StructureChangedEvent = 20002;
    public const int AutomationFocusChangedEvent = 20005;
    public const int Invoke_InvokedEvent = 20009;
    public const int SelectionItem_ElementSelectedEvent = 20012;
    public const int SystemAlertEvent = 20023;
    public const int LiveRegionChangedEvent = 20024;

    // NavigateDirection
    public const int NavigateParent = 0;
    public const int NavigateNextSibling = 1;
    public const int NavigatePreviousSibling = 2;
    public const int NavigateFirstChild = 3;
    public const int NavigateLastChild = 4;

    // StructureChangeType
    public const int ChildrenInvalidated = 2;

    // ScrollAmount
    public const int LargeDecrement = 0;
    public const int SmallDecrement = 1;
    public const int NoAmount = 2;
    public const int LargeIncrement = 3;
    public const int SmallIncrement = 4;

    // NotificationKind / NotificationProcessing
    public const int NotificationKind_Other = 4;
    public const int NotificationProcessing_ImportantAll = 0;
    public const int NotificationProcessing_All = 2;
}

internal static unsafe partial class UiaCore
{
    private const string Lib = "UIAutomationCore.dll";

    [LibraryImport(Lib)]
    public static partial nint UiaReturnRawElementProvider(nint hwnd, nint wParam, nint lParam, nint provider);

    [LibraryImport(Lib)]
    public static partial int UiaHostProviderFromHwnd(nint hwnd, nint* provider);

    [LibraryImport(Lib)]
    public static partial int UiaRaiseAutomationEvent(nint provider, int eventId);

    [LibraryImport(Lib)]
    public static partial int UiaRaiseAutomationPropertyChangedEvent(nint provider, int propertyId, VARIANT oldValue, VARIANT newValue);

    [LibraryImport(Lib)]
    public static partial int UiaRaiseStructureChangedEvent(nint provider, int structureChangeType, int* runtimeId, int runtimeIdLength);

    [LibraryImport(Lib)]
    public static partial int UiaClientsAreListening();

    [LibraryImport(Lib)]
    public static partial int UiaDisconnectProvider(nint provider);

    /// <summary>UiaRaiseNotificationEvent (Windows 10 1709 and later): resolved at run time.</summary>
    public static int RaiseNotificationEvent(nint provider, int kind, int processing, string text, string activityId)
    {
        if (s_notification == null)
        {
            nint module = NativeLibrary.TryLoad(Lib, out nint handle) ? handle : 0;
            s_notification = module != 0 && NativeLibrary.TryGetExport(module, "UiaRaiseNotificationEvent", out nint export)
                ? (delegate* unmanaged[Stdcall]<nint, int, int, nint, nint, int>)export
                : (delegate* unmanaged[Stdcall]<nint, int, int, nint, nint, int>)(nint)(-1);
        }

        if ((nint)s_notification == -1)
        {
            return -1;
        }

        nint display = Marshal.StringToBSTR(text);
        nint activity = Marshal.StringToBSTR(activityId);
        try
        {
            return s_notification(provider, kind, processing, display, activity);
        }
        finally
        {
            Marshal.FreeBSTR(display);
            Marshal.FreeBSTR(activity);
        }
    }

    private static delegate* unmanaged[Stdcall]<nint, int, int, nint, nint, int> s_notification;
}

internal static unsafe partial class OleAut32
{
    private const string Lib = "oleaut32.dll";

    public const ushort VT_I4 = 3;
    public const ushort VT_UNKNOWN = 13;
    public const ushort VT_ARRAY = 0x2000;

    [LibraryImport(Lib)]
    public static partial nint SafeArrayCreateVector(ushort vt, int lowerBound, uint count);

    [LibraryImport(Lib)]
    public static partial int SafeArrayPutElement(nint array, int* index, void* value);
}
