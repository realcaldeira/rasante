using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace Rasante.Hands.Interop;

// As interfaces de UIAutomationClient.h, na ordem do cabeçalho: cada método ocupa um lugar fixo na tabela, e um fora do lugar
// chamaria outra função. Os que o app não usa ficam sem parâmetros, só para guardar o lugar, e nunca podem ser chamados.
// Todas devolvem o HRESULT em vez de lançar exceção: numa janela que está mudando, elemento que some é rotina.

[Flags] internal enum TreeScope { Element = 1, Children = 2, Descendants = 4, Subtree = 7 }

/// <summary>None: só o que veio na leitura. Full: também uma ligação com o elemento de verdade, para clicar nele depois.</summary>
internal enum AutomationElementMode { None = 0, Full = 1 }

[GeneratedComInterface, Guid("30CBE57D-D9D0-452A-AB13-7AC5AC4825EE")]
internal partial interface IUIAutomation
{
    [PreserveSig] int CompareElements(IUIAutomationElement first, IUIAutomationElement second, out int areSame);
    [PreserveSig] int CompareRuntimeIds();
    [PreserveSig] int GetRootElement();
    [PreserveSig] int ElementFromHandle();
    [PreserveSig] int ElementFromPoint(POINT point, [MarshalUsing(typeof(UniqueComInterfaceMarshaller<IUIAutomationElement>))] out IUIAutomationElement? element);
    [PreserveSig] int GetFocusedElement([MarshalUsing(typeof(UniqueComInterfaceMarshaller<IUIAutomationElement>))] out IUIAutomationElement? element);
    [PreserveSig] int GetRootElementBuildCache();
    [PreserveSig] int ElementFromHandleBuildCache(nint window, IUIAutomationCacheRequest request, [MarshalUsing(typeof(UniqueComInterfaceMarshaller<IUIAutomationElement>))] out IUIAutomationElement? element);
    [PreserveSig] int ElementFromPointBuildCache(POINT point, IUIAutomationCacheRequest request, [MarshalUsing(typeof(UniqueComInterfaceMarshaller<IUIAutomationElement>))] out IUIAutomationElement? element);
    [PreserveSig] int GetFocusedElementBuildCache();
    [PreserveSig] int CreateTreeWalker();
    [PreserveSig] int ControlViewWalker(out IUIAutomationTreeWalker? walker);
    [PreserveSig] int ContentViewWalker();
    [PreserveSig] int RawViewWalker(out IUIAutomationTreeWalker? walker);
    [PreserveSig] int RawViewCondition();
    [PreserveSig] int ControlViewCondition(out IUIAutomationCondition? condition);
    [PreserveSig] int ContentViewCondition();
    [PreserveSig] int CreateCacheRequest(out IUIAutomationCacheRequest? request);
    [PreserveSig] int CreateTrueCondition();
    [PreserveSig] int CreateFalseCondition();
    [PreserveSig] int CreatePropertyCondition(int property, ComVariant value, out IUIAutomationCondition? condition);
    [PreserveSig] int CreatePropertyConditionEx();
    [PreserveSig] int CreateAndCondition(IUIAutomationCondition first, IUIAutomationCondition second, out IUIAutomationCondition? condition);
    [PreserveSig] int CreateAndConditionFromArray();
    [PreserveSig] int CreateAndConditionFromNativeArray();
    [PreserveSig] int CreateOrCondition();
    [PreserveSig] int CreateOrConditionFromArray();
    [PreserveSig] int CreateOrConditionFromNativeArray();
    [PreserveSig] int CreateNotCondition();
    [PreserveSig] int AddAutomationEventHandler();
    [PreserveSig] int RemoveAutomationEventHandler();
    [PreserveSig] int AddPropertyChangedEventHandlerNativeArray();
    [PreserveSig] int AddPropertyChangedEventHandler();
    [PreserveSig] int RemovePropertyChangedEventHandler();
    [PreserveSig] int AddStructureChangedEventHandler();
    [PreserveSig] int RemoveStructureChangedEventHandler();
    [PreserveSig] int AddFocusChangedEventHandler();
    [PreserveSig] int RemoveFocusChangedEventHandler();
    [PreserveSig] int RemoveAllEventHandlers();
    [PreserveSig] int IntNativeArrayToSafeArray();
    [PreserveSig] int IntSafeArrayToNativeArray();
    [PreserveSig] int RectToVariant();
    [PreserveSig] int VariantToRect();
    [PreserveSig] int SafeArrayToRectNativeArray();
    [PreserveSig] int CreateProxyFactoryEntry();
    [PreserveSig] int ProxyFactoryMapping();
    [PreserveSig] int GetPropertyProgrammaticName();
    [PreserveSig] int GetPatternProgrammaticName();
    [PreserveSig] int PollForPotentialSupportedPatterns();
    [PreserveSig] int PollForPotentialSupportedProperties();
    [PreserveSig] int CheckNotSupported();
    [PreserveSig] int ReservedNotSupportedValue();
    [PreserveSig] int ReservedMixedAttributeValue();
    [PreserveSig] int ElementFromIAccessible();
    [PreserveSig] int ElementFromIAccessibleBuildCache();
}

[GeneratedComInterface, Guid("34723AFF-0C9D-49D0-9896-7AB52DF8CD8A")]
internal partial interface IUIAutomation2 : IUIAutomation
{
    [PreserveSig] int AutoSetFocus();
    [PreserveSig] int SetAutoSetFocus(int isOn);
    [PreserveSig] int ConnectionTimeout();
    [PreserveSig] int SetConnectionTimeout(uint milliseconds);
    [PreserveSig] int TransactionTimeout();
    [PreserveSig] int SetTransactionTimeout(uint milliseconds);
}

[GeneratedComInterface, Guid("B32A92B5-BC25-4078-9C08-D7EE95C48E03")]
internal partial interface IUIAutomationCacheRequest
{
    [PreserveSig] int AddProperty(int property);
    [PreserveSig] int AddPattern();
    [PreserveSig] int Clone();
    [PreserveSig] int TreeScope();
    [PreserveSig] int SetTreeScope(TreeScope scope);
    [PreserveSig] int TreeFilter();
    [PreserveSig] int SetTreeFilter(IUIAutomationCondition filter);
    [PreserveSig] int AutomationElementMode();
    [PreserveSig] int SetAutomationElementMode(AutomationElementMode mode);
}

[GeneratedComInterface, Guid("D22108AA-8AC5-49A5-837B-37BBB3D7591E")]
internal partial interface IUIAutomationElement
{
    [PreserveSig] int SetFocus();
    [PreserveSig] int GetRuntimeId();
    [PreserveSig] int FindFirst();
    [PreserveSig] int FindAll();
    [PreserveSig] int FindFirstBuildCache();
    [PreserveSig] int FindAllBuildCache(TreeScope scope, IUIAutomationCondition condition, IUIAutomationCacheRequest request, [MarshalUsing(typeof(UniqueComInterfaceMarshaller<IUIAutomationElementArray>))] out IUIAutomationElementArray? found);
    [PreserveSig] int BuildUpdatedCache();
    [PreserveSig] int GetCurrentPropertyValue();
    [PreserveSig] int GetCurrentPropertyValueEx(int property, int ignoresDefault, out ComVariant value);
    [PreserveSig] int GetCachedPropertyValue();
    [PreserveSig] int GetCachedPropertyValueEx(int property, int ignoresDefault, out ComVariant value);
    [PreserveSig] int GetCurrentPatternAs();
    [PreserveSig] int GetCachedPatternAs();
    [PreserveSig] int GetCurrentPattern(int pattern, [MarshalUsing(typeof(UniqueComInterfaceMarshaller<object>))] out object? provider);
    [PreserveSig] int GetCachedPattern();
    [PreserveSig] int GetCachedParent();
    [PreserveSig] int GetCachedChildren([MarshalUsing(typeof(UniqueComInterfaceMarshaller<IUIAutomationElementArray>))] out IUIAutomationElementArray? children);
    [PreserveSig] int CurrentProcessId(out int process);
    [PreserveSig] int CurrentControlType();
    [PreserveSig] int CurrentLocalizedControlType();
    [PreserveSig] int CurrentName();
    [PreserveSig] int CurrentAcceleratorKey();
    [PreserveSig] int CurrentAccessKey();
    [PreserveSig] int CurrentHasKeyboardFocus(out int hasFocus);
    [PreserveSig] int CurrentIsKeyboardFocusable();
    [PreserveSig] int CurrentIsEnabled();
    [PreserveSig] int CurrentAutomationId();
    [PreserveSig] int CurrentClassName();
    [PreserveSig] int CurrentHelpText();
    [PreserveSig] int CurrentCulture();
    [PreserveSig] int CurrentIsControlElement();
    [PreserveSig] int CurrentIsContentElement();
    [PreserveSig] int CurrentIsPassword(out int isPassword);
    [PreserveSig] int CurrentNativeWindowHandle();
    [PreserveSig] int CurrentItemType();
    [PreserveSig] int CurrentIsOffscreen(out int isOffscreen);
    [PreserveSig] int CurrentOrientation();
    [PreserveSig] int CurrentFrameworkId();
    [PreserveSig] int CurrentIsRequiredForForm();
    [PreserveSig] int CurrentItemStatus();
    [PreserveSig] int CurrentBoundingRectangle(out RECT area);
    [PreserveSig] int CurrentLabeledBy();
    [PreserveSig] int CurrentAriaRole();
    [PreserveSig] int CurrentAriaProperties([MarshalAs(UnmanagedType.BStr)] out string? properties);
    [PreserveSig] int CurrentIsDataValidForForm();
    [PreserveSig] int CurrentControllerFor();
    [PreserveSig] int CurrentDescribedBy();
    [PreserveSig] int CurrentFlowsTo();
    [PreserveSig] int CurrentProviderDescription();
    [PreserveSig] int CachedProcessId();
    [PreserveSig] int CachedControlType(out int type);
    [PreserveSig] int CachedLocalizedControlType();
    [PreserveSig] int CachedName([MarshalAs(UnmanagedType.BStr)] out string? name);
    [PreserveSig] int CachedAcceleratorKey();
    [PreserveSig] int CachedAccessKey();
    [PreserveSig] int CachedHasKeyboardFocus();
    [PreserveSig] int CachedIsKeyboardFocusable(out int isFocusable);
    [PreserveSig] int CachedIsEnabled(out int isEnabled);
    [PreserveSig] int CachedAutomationId();
    [PreserveSig] int CachedClassName();
    [PreserveSig] int CachedHelpText([MarshalAs(UnmanagedType.BStr)] out string? help);
    [PreserveSig] int CachedCulture();
    [PreserveSig] int CachedIsControlElement();
    [PreserveSig] int CachedIsContentElement();
    [PreserveSig] int CachedIsPassword(out int isPassword);
    [PreserveSig] int CachedNativeWindowHandle();
    [PreserveSig] int CachedItemType();
    [PreserveSig] int CachedIsOffscreen(out int isOffscreen);
    [PreserveSig] int CachedOrientation();
    [PreserveSig] int CachedFrameworkId([MarshalAs(UnmanagedType.BStr)] out string? framework);
    [PreserveSig] int CachedIsRequiredForForm();
    [PreserveSig] int CachedItemStatus();
    [PreserveSig] int CachedBoundingRectangle(out RECT area);
    [PreserveSig] int CachedLabeledBy();
    [PreserveSig] int CachedAriaRole();
    [PreserveSig] int CachedAriaProperties();
    [PreserveSig] int CachedIsDataValidForForm();
    [PreserveSig] int CachedControllerFor();
    [PreserveSig] int CachedDescribedBy();
    [PreserveSig] int CachedFlowsTo();
    [PreserveSig] int CachedProviderDescription();
    [PreserveSig] int GetClickablePoint();
}

[GeneratedComInterface, Guid("14314595-B4BC-4055-95F2-58F2E42C9855")]
internal partial interface IUIAutomationElementArray
{
    [PreserveSig] int Length(out int length);
    [PreserveSig] int GetElement(int index, [MarshalUsing(typeof(UniqueComInterfaceMarshaller<IUIAutomationElement>))] out IUIAutomationElement? element);
}

[GeneratedComInterface, Guid("352FFBA8-0973-437C-A61F-F64CAFD81DF9")]
internal partial interface IUIAutomationCondition;

[GeneratedComInterface, Guid("4042C624-389C-4AFC-A630-9DF854A541FC")]
internal partial interface IUIAutomationTreeWalker
{
    [PreserveSig] int GetParentElement(IUIAutomationElement element, [MarshalUsing(typeof(UniqueComInterfaceMarshaller<IUIAutomationElement>))] out IUIAutomationElement? parent);
    [PreserveSig] int GetFirstChildElement();
    [PreserveSig] int GetLastChildElement();
    [PreserveSig] int GetNextSiblingElement();
    [PreserveSig] int GetPreviousSiblingElement();
    [PreserveSig] int NormalizeElement();
    [PreserveSig] int GetParentElementBuildCache(IUIAutomationElement element, IUIAutomationCacheRequest request, [MarshalUsing(typeof(UniqueComInterfaceMarshaller<IUIAutomationElement>))] out IUIAutomationElement? parent);
    [PreserveSig] int GetFirstChildElementBuildCache(IUIAutomationElement element, IUIAutomationCacheRequest request, [MarshalUsing(typeof(UniqueComInterfaceMarshaller<IUIAutomationElement>))] out IUIAutomationElement? child);
    [PreserveSig] int GetLastChildElementBuildCache(IUIAutomationElement element, IUIAutomationCacheRequest request, [MarshalUsing(typeof(UniqueComInterfaceMarshaller<IUIAutomationElement>))] out IUIAutomationElement? child);
}

[GeneratedComInterface, Guid("FB377FBE-8EA6-46D5-9C73-6499642D3059")]
internal partial interface IUIAutomationInvokePattern
{
    [PreserveSig] int Invoke();
}

[GeneratedComInterface, Guid("94CF8058-9B8D-4AB9-8BFD-4CD0A33C8C70")]
internal partial interface IUIAutomationTogglePattern
{
    [PreserveSig] int Toggle();
    [PreserveSig] int CurrentToggleState();
    [PreserveSig] int CachedToggleState();
}

[GeneratedComInterface, Guid("A8EFA66A-0FDA-421A-9194-38021F3578EA")]
internal partial interface IUIAutomationSelectionItemPattern
{
    [PreserveSig] int Select();
    [PreserveSig] int AddToSelection();
    [PreserveSig] int RemoveFromSelection();
    [PreserveSig] int CurrentIsSelected();
    [PreserveSig] int CurrentSelectionContainer();
    [PreserveSig] int CachedIsSelected();
    [PreserveSig] int CachedSelectionContainer();
}

[GeneratedComInterface, Guid("619BE086-1F4E-4EE4-BAFA-210128738730")]
internal partial interface IUIAutomationExpandCollapsePattern
{
    [PreserveSig] int Expand();
    [PreserveSig] int Collapse();
    [PreserveSig] int CurrentExpandCollapseState(out int state);
    [PreserveSig] int CachedExpandCollapseState();
}

[GeneratedComInterface, Guid("A94CD8B1-0844-4CD6-9D2D-640537AB39E9")]
internal partial interface IUIAutomationValuePattern
{
    [PreserveSig] int SetValue([MarshalAs(UnmanagedType.BStr)] string value);
    [PreserveSig] int CurrentValue([MarshalAs(UnmanagedType.BStr)] out string? value);
    [PreserveSig] int CurrentIsReadOnly();
    [PreserveSig] int CachedValue();
    [PreserveSig] int CachedIsReadOnly();
}

[GeneratedComInterface, Guid("59213F4F-7346-49E5-B120-80555987A148")]
internal partial interface IUIAutomationRangeValuePattern
{
    [PreserveSig] int SetValue();
    [PreserveSig] int CurrentValue(out double value);
}

[GeneratedComInterface, Guid("32EBA289-3583-42C9-9C59-3B6D9A1E9B6A")]
internal partial interface IUIAutomationTextPattern
{
    [PreserveSig] int RangeFromPoint();
    [PreserveSig] int RangeFromChild();
    [PreserveSig] int GetSelection();
    [PreserveSig] int GetVisibleRanges();
    [PreserveSig] int DocumentRange(out IUIAutomationTextRange? range);
}

[GeneratedComInterface, Guid("A543CC6A-F4AE-494B-8239-C814481187A8")]
internal partial interface IUIAutomationTextRange
{
    [PreserveSig] int Clone();
    [PreserveSig] int Compare();
    [PreserveSig] int CompareEndpoints();
    [PreserveSig] int ExpandToEnclosingUnit();
    [PreserveSig] int FindAttribute();
    [PreserveSig] int FindText();
    [PreserveSig] int GetAttributeValue();
    [PreserveSig] int GetBoundingRectangles();
    [PreserveSig] int GetEnclosingElement();
    [PreserveSig] int GetText(int longest, [MarshalAs(UnmanagedType.BStr)] out string? text);
}
