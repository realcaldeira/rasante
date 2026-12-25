using Rasante.Hands.Interop;

static partial class Slots
{
    private static void CallAll()
    {
        {
            var it = Cast<IUIAutomation>("30CBE57D-D9D0-452A-AB13-7AC5AC4825EE");
            Slot("IUIAutomation.CompareElements", 3, it.CompareElements(default!, default!, out _));
            Slot("IUIAutomation.CompareRuntimeIds", 4, it.CompareRuntimeIds());
            Slot("IUIAutomation.GetRootElement", 5, it.GetRootElement());
            Slot("IUIAutomation.ElementFromHandle", 6, it.ElementFromHandle());
            Slot("IUIAutomation.ElementFromPoint", 7, it.ElementFromPoint(default!, out _));
            Slot("IUIAutomation.GetFocusedElement", 8, it.GetFocusedElement(out _));
            Slot("IUIAutomation.GetRootElementBuildCache", 9, it.GetRootElementBuildCache());
            Slot("IUIAutomation.ElementFromHandleBuildCache", 10, it.ElementFromHandleBuildCache(default!, default!, out _));
            Slot("IUIAutomation.ElementFromPointBuildCache", 11, it.ElementFromPointBuildCache(default!, default!, out _));
            Slot("IUIAutomation.GetFocusedElementBuildCache", 12, it.GetFocusedElementBuildCache());
            Slot("IUIAutomation.CreateTreeWalker", 13, it.CreateTreeWalker());
            Slot("IUIAutomation.ControlViewWalker", 14, it.ControlViewWalker(out _));
            Slot("IUIAutomation.ContentViewWalker", 15, it.ContentViewWalker());
            Slot("IUIAutomation.RawViewWalker", 16, it.RawViewWalker(out _));
            Slot("IUIAutomation.RawViewCondition", 17, it.RawViewCondition());
            Slot("IUIAutomation.ControlViewCondition", 18, it.ControlViewCondition(out _));
            Slot("IUIAutomation.ContentViewCondition", 19, it.ContentViewCondition());
            Slot("IUIAutomation.CreateCacheRequest", 20, it.CreateCacheRequest(out _));
            Slot("IUIAutomation.CreateTrueCondition", 21, it.CreateTrueCondition());
            Slot("IUIAutomation.CreateFalseCondition", 22, it.CreateFalseCondition());
            Slot("IUIAutomation.CreatePropertyCondition", 23, it.CreatePropertyCondition(default!, default!, out _));
            Slot("IUIAutomation.CreatePropertyConditionEx", 24, it.CreatePropertyConditionEx());
            Slot("IUIAutomation.CreateAndCondition", 25, it.CreateAndCondition(default!, default!, out _));
            Slot("IUIAutomation.CreateAndConditionFromArray", 26, it.CreateAndConditionFromArray());
            Slot("IUIAutomation.CreateAndConditionFromNativeArray", 27, it.CreateAndConditionFromNativeArray());
            Slot("IUIAutomation.CreateOrCondition", 28, it.CreateOrCondition());
            Slot("IUIAutomation.CreateOrConditionFromArray", 29, it.CreateOrConditionFromArray());
            Slot("IUIAutomation.CreateOrConditionFromNativeArray", 30, it.CreateOrConditionFromNativeArray());
            Slot("IUIAutomation.CreateNotCondition", 31, it.CreateNotCondition());
            Slot("IUIAutomation.AddAutomationEventHandler", 32, it.AddAutomationEventHandler());
            Slot("IUIAutomation.RemoveAutomationEventHandler", 33, it.RemoveAutomationEventHandler());
            Slot("IUIAutomation.AddPropertyChangedEventHandlerNativeArray", 34, it.AddPropertyChangedEventHandlerNativeArray());
            Slot("IUIAutomation.AddPropertyChangedEventHandler", 35, it.AddPropertyChangedEventHandler());
            Slot("IUIAutomation.RemovePropertyChangedEventHandler", 36, it.RemovePropertyChangedEventHandler());
            Slot("IUIAutomation.AddStructureChangedEventHandler", 37, it.AddStructureChangedEventHandler());
            Slot("IUIAutomation.RemoveStructureChangedEventHandler", 38, it.RemoveStructureChangedEventHandler());
            Slot("IUIAutomation.AddFocusChangedEventHandler", 39, it.AddFocusChangedEventHandler());
            Slot("IUIAutomation.RemoveFocusChangedEventHandler", 40, it.RemoveFocusChangedEventHandler());
            Slot("IUIAutomation.RemoveAllEventHandlers", 41, it.RemoveAllEventHandlers());
            Slot("IUIAutomation.IntNativeArrayToSafeArray", 42, it.IntNativeArrayToSafeArray());
            Slot("IUIAutomation.IntSafeArrayToNativeArray", 43, it.IntSafeArrayToNativeArray());
            Slot("IUIAutomation.RectToVariant", 44, it.RectToVariant());
            Slot("IUIAutomation.VariantToRect", 45, it.VariantToRect());
            Slot("IUIAutomation.SafeArrayToRectNativeArray", 46, it.SafeArrayToRectNativeArray());
            Slot("IUIAutomation.CreateProxyFactoryEntry", 47, it.CreateProxyFactoryEntry());
            Slot("IUIAutomation.ProxyFactoryMapping", 48, it.ProxyFactoryMapping());
            Slot("IUIAutomation.GetPropertyProgrammaticName", 49, it.GetPropertyProgrammaticName());
            Slot("IUIAutomation.GetPatternProgrammaticName", 50, it.GetPatternProgrammaticName());
            Slot("IUIAutomation.PollForPotentialSupportedPatterns", 51, it.PollForPotentialSupportedPatterns());
            Slot("IUIAutomation.PollForPotentialSupportedProperties", 52, it.PollForPotentialSupportedProperties());
            Slot("IUIAutomation.CheckNotSupported", 53, it.CheckNotSupported());
            Slot("IUIAutomation.ReservedNotSupportedValue", 54, it.ReservedNotSupportedValue());
            Slot("IUIAutomation.ReservedMixedAttributeValue", 55, it.ReservedMixedAttributeValue());
            Slot("IUIAutomation.ElementFromIAccessible", 56, it.ElementFromIAccessible());
            Slot("IUIAutomation.ElementFromIAccessibleBuildCache", 57, it.ElementFromIAccessibleBuildCache());
        }
        {
            var it = Cast<IUIAutomation2>("34723AFF-0C9D-49D0-9896-7AB52DF8CD8A");
            Slot("IUIAutomation2.AutoSetFocus", 58, it.AutoSetFocus());
            Slot("IUIAutomation2.SetAutoSetFocus", 59, it.SetAutoSetFocus(default!));
            Slot("IUIAutomation2.ConnectionTimeout", 60, it.ConnectionTimeout());
            Slot("IUIAutomation2.SetConnectionTimeout", 61, it.SetConnectionTimeout(default!));
            Slot("IUIAutomation2.TransactionTimeout", 62, it.TransactionTimeout());
            Slot("IUIAutomation2.SetTransactionTimeout", 63, it.SetTransactionTimeout(default!));
        }
        {
            var it = Cast<IUIAutomationCacheRequest>("B32A92B5-BC25-4078-9C08-D7EE95C48E03");
            Slot("IUIAutomationCacheRequest.AddProperty", 3, it.AddProperty(default!));
            Slot("IUIAutomationCacheRequest.AddPattern", 4, it.AddPattern());
            Slot("IUIAutomationCacheRequest.Clone", 5, it.Clone());
            Slot("IUIAutomationCacheRequest.TreeScope", 6, it.TreeScope());
            Slot("IUIAutomationCacheRequest.SetTreeScope", 7, it.SetTreeScope(default!));
            Slot("IUIAutomationCacheRequest.TreeFilter", 8, it.TreeFilter());
            Slot("IUIAutomationCacheRequest.SetTreeFilter", 9, it.SetTreeFilter(default!));
            Slot("IUIAutomationCacheRequest.AutomationElementMode", 10, it.AutomationElementMode());
            Slot("IUIAutomationCacheRequest.SetAutomationElementMode", 11, it.SetAutomationElementMode(default!));
        }
        {
            var it = Cast<IUIAutomationElement>("D22108AA-8AC5-49A5-837B-37BBB3D7591E");
            Slot("IUIAutomationElement.SetFocus", 3, it.SetFocus());
            Slot("IUIAutomationElement.GetRuntimeId", 4, it.GetRuntimeId());
            Slot("IUIAutomationElement.FindFirst", 5, it.FindFirst());
            Slot("IUIAutomationElement.FindAll", 6, it.FindAll());
            Slot("IUIAutomationElement.FindFirstBuildCache", 7, it.FindFirstBuildCache());
            Slot("IUIAutomationElement.FindAllBuildCache", 8, it.FindAllBuildCache(default!, default!, default!, out _));
            Slot("IUIAutomationElement.BuildUpdatedCache", 9, it.BuildUpdatedCache());
            Slot("IUIAutomationElement.GetCurrentPropertyValue", 10, it.GetCurrentPropertyValue());
            Slot("IUIAutomationElement.GetCurrentPropertyValueEx", 11, it.GetCurrentPropertyValueEx(default!, default!, out _));
            Slot("IUIAutomationElement.GetCachedPropertyValue", 12, it.GetCachedPropertyValue());
            Slot("IUIAutomationElement.GetCachedPropertyValueEx", 13, it.GetCachedPropertyValueEx(default!, default!, out _));
            Slot("IUIAutomationElement.GetCurrentPatternAs", 14, it.GetCurrentPatternAs());
            Slot("IUIAutomationElement.GetCachedPatternAs", 15, it.GetCachedPatternAs());
            Slot("IUIAutomationElement.GetCurrentPattern", 16, it.GetCurrentPattern(default!, out _));
            Slot("IUIAutomationElement.GetCachedPattern", 17, it.GetCachedPattern());
            Slot("IUIAutomationElement.GetCachedParent", 18, it.GetCachedParent());
            Slot("IUIAutomationElement.GetCachedChildren", 19, it.GetCachedChildren(out _));
            Slot("IUIAutomationElement.CurrentProcessId", 20, it.CurrentProcessId(out _));
            Slot("IUIAutomationElement.CurrentControlType", 21, it.CurrentControlType());
            Slot("IUIAutomationElement.CurrentLocalizedControlType", 22, it.CurrentLocalizedControlType());
            Slot("IUIAutomationElement.CurrentName", 23, it.CurrentName());
            Slot("IUIAutomationElement.CurrentAcceleratorKey", 24, it.CurrentAcceleratorKey());
            Slot("IUIAutomationElement.CurrentAccessKey", 25, it.CurrentAccessKey());
            Slot("IUIAutomationElement.CurrentHasKeyboardFocus", 26, it.CurrentHasKeyboardFocus(out _));
            Slot("IUIAutomationElement.CurrentIsKeyboardFocusable", 27, it.CurrentIsKeyboardFocusable());
            Slot("IUIAutomationElement.CurrentIsEnabled", 28, it.CurrentIsEnabled());
            Slot("IUIAutomationElement.CurrentAutomationId", 29, it.CurrentAutomationId());
            Slot("IUIAutomationElement.CurrentClassName", 30, it.CurrentClassName());
            Slot("IUIAutomationElement.CurrentHelpText", 31, it.CurrentHelpText());
            Slot("IUIAutomationElement.CurrentCulture", 32, it.CurrentCulture());
            Slot("IUIAutomationElement.CurrentIsControlElement", 33, it.CurrentIsControlElement());
            Slot("IUIAutomationElement.CurrentIsContentElement", 34, it.CurrentIsContentElement());
            Slot("IUIAutomationElement.CurrentIsPassword", 35, it.CurrentIsPassword(out _));
            Slot("IUIAutomationElement.CurrentNativeWindowHandle", 36, it.CurrentNativeWindowHandle());
            Slot("IUIAutomationElement.CurrentItemType", 37, it.CurrentItemType());
            Slot("IUIAutomationElement.CurrentIsOffscreen", 38, it.CurrentIsOffscreen(out _));
            Slot("IUIAutomationElement.CurrentOrientation", 39, it.CurrentOrientation());
            Slot("IUIAutomationElement.CurrentFrameworkId", 40, it.CurrentFrameworkId());
            Slot("IUIAutomationElement.CurrentIsRequiredForForm", 41, it.CurrentIsRequiredForForm());
            Slot("IUIAutomationElement.CurrentItemStatus", 42, it.CurrentItemStatus());
            Slot("IUIAutomationElement.CurrentBoundingRectangle", 43, it.CurrentBoundingRectangle(out _));
            Slot("IUIAutomationElement.CurrentLabeledBy", 44, it.CurrentLabeledBy());
            Slot("IUIAutomationElement.CurrentAriaRole", 45, it.CurrentAriaRole());
            Slot("IUIAutomationElement.CurrentAriaProperties", 46, it.CurrentAriaProperties(out _));
            Slot("IUIAutomationElement.CurrentIsDataValidForForm", 47, it.CurrentIsDataValidForForm());
            Slot("IUIAutomationElement.CurrentControllerFor", 48, it.CurrentControllerFor());
            Slot("IUIAutomationElement.CurrentDescribedBy", 49, it.CurrentDescribedBy());
            Slot("IUIAutomationElement.CurrentFlowsTo", 50, it.CurrentFlowsTo());
            Slot("IUIAutomationElement.CurrentProviderDescription", 51, it.CurrentProviderDescription());
            Slot("IUIAutomationElement.CachedProcessId", 52, it.CachedProcessId());
            Slot("IUIAutomationElement.CachedControlType", 53, it.CachedControlType(out _));
            Slot("IUIAutomationElement.CachedLocalizedControlType", 54, it.CachedLocalizedControlType());
            Slot("IUIAutomationElement.CachedName", 55, it.CachedName(out _));
            Slot("IUIAutomationElement.CachedAcceleratorKey", 56, it.CachedAcceleratorKey());
            Slot("IUIAutomationElement.CachedAccessKey", 57, it.CachedAccessKey());
            Slot("IUIAutomationElement.CachedHasKeyboardFocus", 58, it.CachedHasKeyboardFocus());
            Slot("IUIAutomationElement.CachedIsKeyboardFocusable", 59, it.CachedIsKeyboardFocusable(out _));
            Slot("IUIAutomationElement.CachedIsEnabled", 60, it.CachedIsEnabled(out _));
            Slot("IUIAutomationElement.CachedAutomationId", 61, it.CachedAutomationId());
            Slot("IUIAutomationElement.CachedClassName", 62, it.CachedClassName());
            Slot("IUIAutomationElement.CachedHelpText", 63, it.CachedHelpText(out _));
            Slot("IUIAutomationElement.CachedCulture", 64, it.CachedCulture());
            Slot("IUIAutomationElement.CachedIsControlElement", 65, it.CachedIsControlElement());
            Slot("IUIAutomationElement.CachedIsContentElement", 66, it.CachedIsContentElement());
            Slot("IUIAutomationElement.CachedIsPassword", 67, it.CachedIsPassword(out _));
            Slot("IUIAutomationElement.CachedNativeWindowHandle", 68, it.CachedNativeWindowHandle());
            Slot("IUIAutomationElement.CachedItemType", 69, it.CachedItemType());
            Slot("IUIAutomationElement.CachedIsOffscreen", 70, it.CachedIsOffscreen(out _));
            Slot("IUIAutomationElement.CachedOrientation", 71, it.CachedOrientation());
            Slot("IUIAutomationElement.CachedFrameworkId", 72, it.CachedFrameworkId(out _));
            Slot("IUIAutomationElement.CachedIsRequiredForForm", 73, it.CachedIsRequiredForForm());
            Slot("IUIAutomationElement.CachedItemStatus", 74, it.CachedItemStatus());
            Slot("IUIAutomationElement.CachedBoundingRectangle", 75, it.CachedBoundingRectangle(out _));
            Slot("IUIAutomationElement.CachedLabeledBy", 76, it.CachedLabeledBy());
            Slot("IUIAutomationElement.CachedAriaRole", 77, it.CachedAriaRole());
            Slot("IUIAutomationElement.CachedAriaProperties", 78, it.CachedAriaProperties());
            Slot("IUIAutomationElement.CachedIsDataValidForForm", 79, it.CachedIsDataValidForForm());
            Slot("IUIAutomationElement.CachedControllerFor", 80, it.CachedControllerFor());
            Slot("IUIAutomationElement.CachedDescribedBy", 81, it.CachedDescribedBy());
            Slot("IUIAutomationElement.CachedFlowsTo", 82, it.CachedFlowsTo());
            Slot("IUIAutomationElement.CachedProviderDescription", 83, it.CachedProviderDescription());
            Slot("IUIAutomationElement.GetClickablePoint", 84, it.GetClickablePoint());
        }
        {
            var it = Cast<IUIAutomationElementArray>("14314595-B4BC-4055-95F2-58F2E42C9855");
            Slot("IUIAutomationElementArray.Length", 3, it.Length(out _));
            Slot("IUIAutomationElementArray.GetElement", 4, it.GetElement(default!, out _));
        }
        {
            var it = Cast<IUIAutomationCondition>("352FFBA8-0973-437C-A61F-F64CAFD81DF9");
        }
        {
            var it = Cast<IUIAutomationTreeWalker>("4042C624-389C-4AFC-A630-9DF854A541FC");
            Slot("IUIAutomationTreeWalker.GetParentElement", 3, it.GetParentElement(default!, out _));
            Slot("IUIAutomationTreeWalker.GetFirstChildElement", 4, it.GetFirstChildElement());
            Slot("IUIAutomationTreeWalker.GetLastChildElement", 5, it.GetLastChildElement());
            Slot("IUIAutomationTreeWalker.GetNextSiblingElement", 6, it.GetNextSiblingElement());
            Slot("IUIAutomationTreeWalker.GetPreviousSiblingElement", 7, it.GetPreviousSiblingElement());
            Slot("IUIAutomationTreeWalker.NormalizeElement", 8, it.NormalizeElement());
            Slot("IUIAutomationTreeWalker.GetParentElementBuildCache", 9, it.GetParentElementBuildCache(default!, default!, out _));
            Slot("IUIAutomationTreeWalker.GetFirstChildElementBuildCache", 10, it.GetFirstChildElementBuildCache(default!, default!, out _));
            Slot("IUIAutomationTreeWalker.GetLastChildElementBuildCache", 11, it.GetLastChildElementBuildCache(default!, default!, out _));
        }
        {
            var it = Cast<IUIAutomationInvokePattern>("FB377FBE-8EA6-46D5-9C73-6499642D3059");
            Slot("IUIAutomationInvokePattern.Invoke", 3, it.Invoke());
        }
        {
            var it = Cast<IUIAutomationTogglePattern>("94CF8058-9B8D-4AB9-8BFD-4CD0A33C8C70");
            Slot("IUIAutomationTogglePattern.Toggle", 3, it.Toggle());
            Slot("IUIAutomationTogglePattern.CurrentToggleState", 4, it.CurrentToggleState());
            Slot("IUIAutomationTogglePattern.CachedToggleState", 5, it.CachedToggleState());
        }
        {
            var it = Cast<IUIAutomationSelectionItemPattern>("A8EFA66A-0FDA-421A-9194-38021F3578EA");
            Slot("IUIAutomationSelectionItemPattern.Select", 3, it.Select());
            Slot("IUIAutomationSelectionItemPattern.AddToSelection", 4, it.AddToSelection());
            Slot("IUIAutomationSelectionItemPattern.RemoveFromSelection", 5, it.RemoveFromSelection());
            Slot("IUIAutomationSelectionItemPattern.CurrentIsSelected", 6, it.CurrentIsSelected());
            Slot("IUIAutomationSelectionItemPattern.CurrentSelectionContainer", 7, it.CurrentSelectionContainer());
            Slot("IUIAutomationSelectionItemPattern.CachedIsSelected", 8, it.CachedIsSelected());
            Slot("IUIAutomationSelectionItemPattern.CachedSelectionContainer", 9, it.CachedSelectionContainer());
        }
        {
            var it = Cast<IUIAutomationExpandCollapsePattern>("619BE086-1F4E-4EE4-BAFA-210128738730");
            Slot("IUIAutomationExpandCollapsePattern.Expand", 3, it.Expand());
            Slot("IUIAutomationExpandCollapsePattern.Collapse", 4, it.Collapse());
            Slot("IUIAutomationExpandCollapsePattern.CurrentExpandCollapseState", 5, it.CurrentExpandCollapseState(out _));
            Slot("IUIAutomationExpandCollapsePattern.CachedExpandCollapseState", 6, it.CachedExpandCollapseState());
        }
        {
            var it = Cast<IUIAutomationValuePattern>("A94CD8B1-0844-4CD6-9D2D-640537AB39E9");
            Slot("IUIAutomationValuePattern.SetValue", 3, it.SetValue(default!));
            Slot("IUIAutomationValuePattern.CurrentValue", 4, it.CurrentValue(out _));
            Slot("IUIAutomationValuePattern.CurrentIsReadOnly", 5, it.CurrentIsReadOnly());
            Slot("IUIAutomationValuePattern.CachedValue", 6, it.CachedValue());
            Slot("IUIAutomationValuePattern.CachedIsReadOnly", 7, it.CachedIsReadOnly());
        }
        {
            var it = Cast<IUIAutomationRangeValuePattern>("59213F4F-7346-49E5-B120-80555987A148");
            Slot("IUIAutomationRangeValuePattern.SetValue", 3, it.SetValue());
            Slot("IUIAutomationRangeValuePattern.CurrentValue", 4, it.CurrentValue(out _));
        }
        {
            var it = Cast<IUIAutomationTextPattern>("32EBA289-3583-42C9-9C59-3B6D9A1E9B6A");
            Slot("IUIAutomationTextPattern.RangeFromPoint", 3, it.RangeFromPoint());
            Slot("IUIAutomationTextPattern.RangeFromChild", 4, it.RangeFromChild());
            Slot("IUIAutomationTextPattern.GetSelection", 5, it.GetSelection());
            Slot("IUIAutomationTextPattern.GetVisibleRanges", 6, it.GetVisibleRanges());
            Slot("IUIAutomationTextPattern.DocumentRange", 7, it.DocumentRange(out _));
        }
        {
            var it = Cast<IUIAutomationTextRange>("A543CC6A-F4AE-494B-8239-C814481187A8");
            Slot("IUIAutomationTextRange.Clone", 3, it.Clone());
            Slot("IUIAutomationTextRange.Compare", 4, it.Compare());
            Slot("IUIAutomationTextRange.CompareEndpoints", 5, it.CompareEndpoints());
            Slot("IUIAutomationTextRange.ExpandToEnclosingUnit", 6, it.ExpandToEnclosingUnit());
            Slot("IUIAutomationTextRange.FindAttribute", 7, it.FindAttribute());
            Slot("IUIAutomationTextRange.FindText", 8, it.FindText());
            Slot("IUIAutomationTextRange.GetAttributeValue", 9, it.GetAttributeValue());
            Slot("IUIAutomationTextRange.GetBoundingRectangles", 10, it.GetBoundingRectangles());
            Slot("IUIAutomationTextRange.GetEnclosingElement", 11, it.GetEnclosingElement());
            Slot("IUIAutomationTextRange.GetText", 12, it.GetText(default!, out _));
        }
        {
            var it = Cast<IShellItem>("43826D1E-E718-42EE-BC55-A1E261C37BFE");
            Slot("IShellItem.BindToHandler", 3, it.BindToHandler(default!, default!, default!, out _));
            Slot("IShellItem.GetParent", 4, it.GetParent());
            Slot("IShellItem.GetDisplayName", 5, it.GetDisplayName(default!, out _));
            Slot("IShellItem.GetAttributes", 6, it.GetAttributes());
            Slot("IShellItem.Compare", 7, it.Compare());
        }
        {
            var it = Cast<IShellItem2>("7E9FB0D3-919F-4307-AB2E-9B1860310C93");
            Slot("IShellItem2.GetPropertyStore", 8, it.GetPropertyStore());
            Slot("IShellItem2.GetPropertyStoreWithCreateObject", 9, it.GetPropertyStoreWithCreateObject());
            Slot("IShellItem2.GetPropertyStoreForKeys", 10, it.GetPropertyStoreForKeys());
            Slot("IShellItem2.GetPropertyDescriptionList", 11, it.GetPropertyDescriptionList());
            Slot("IShellItem2.Update", 12, it.Update());
            Slot("IShellItem2.GetProperty", 13, it.GetProperty());
            Slot("IShellItem2.GetCLSID", 14, it.GetCLSID());
            Slot("IShellItem2.GetFileTime", 15, it.GetFileTime());
            Slot("IShellItem2.GetInt32", 16, it.GetInt32());
            Slot("IShellItem2.GetString", 17, it.GetString(default!, out _));
        }
        {
            var it = Cast<IEnumShellItems>("70629033-E363-4A28-A567-0DB78006E6D7");
            Slot("IEnumShellItems.Next", 3, it.Next(default!, out _, out _));
        }
        {
            var it = Cast<IPropertyStore>("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99");
            Slot("IPropertyStore.GetCount", 3, it.GetCount());
            Slot("IPropertyStore.GetAt", 4, it.GetAt());
            Slot("IPropertyStore.GetValue", 5, it.GetValue(default!, out _));
        }
        {
            var it = Cast<IApplicationActivationManager>("2E941141-7F97-4756-BA1D-9DECDE894A3D");
            Slot("IApplicationActivationManager.ActivateApplication", 3, it.ActivateApplication(default!, default!, default!, out _));
        }
        {
            var it = Cast<IDXGIFactory1>("770AAE78-F26F-4DBA-A829-253C83D1B387");
            Slot("IDXGIFactory1.SetPrivateData", 3, it.SetPrivateData());
            Slot("IDXGIFactory1.SetPrivateDataInterface", 4, it.SetPrivateDataInterface());
            Slot("IDXGIFactory1.GetPrivateData", 5, it.GetPrivateData());
            Slot("IDXGIFactory1.GetParent", 6, it.GetParent());
            Slot("IDXGIFactory1.EnumAdapters", 7, it.EnumAdapters(default!, out _));
        }
        {
            var it = Cast<IDXGIAdapter>("2411E7E1-12AC-4CCF-BD14-9798E8534DC0");
            Slot("IDXGIAdapter.EnumOutputs", 7, it.EnumOutputs(default!, out _));
        }
        {
            var it = Cast<IDXGIOutput1>("00CDDEA8-939B-4B83-A340-A685226666CC");
            Slot("IDXGIOutput1.GetDesc", 7, it.GetDesc(out _));
            Slot("IDXGIOutput1.GetDisplayModeList", 8, it.GetDisplayModeList());
            Slot("IDXGIOutput1.FindClosestMatchingMode", 9, it.FindClosestMatchingMode());
            Slot("IDXGIOutput1.WaitForVBlank", 10, it.WaitForVBlank());
            Slot("IDXGIOutput1.TakeOwnership", 11, it.TakeOwnership());
            Slot("IDXGIOutput1.ReleaseOwnership", 12, it.ReleaseOwnership());
            Slot("IDXGIOutput1.GetGammaControlCapabilities", 13, it.GetGammaControlCapabilities());
            Slot("IDXGIOutput1.SetGammaControl", 14, it.SetGammaControl());
            Slot("IDXGIOutput1.GetGammaControl", 15, it.GetGammaControl());
            Slot("IDXGIOutput1.SetDisplaySurface", 16, it.SetDisplaySurface());
            Slot("IDXGIOutput1.GetDisplaySurfaceData", 17, it.GetDisplaySurfaceData());
            Slot("IDXGIOutput1.GetFrameStatistics", 18, it.GetFrameStatistics());
            Slot("IDXGIOutput1.GetDisplayModeList1", 19, it.GetDisplayModeList1());
            Slot("IDXGIOutput1.FindClosestMatchingMode1", 20, it.FindClosestMatchingMode1());
            Slot("IDXGIOutput1.GetDisplaySurfaceData1", 21, it.GetDisplaySurfaceData1());
            Slot("IDXGIOutput1.DuplicateOutput", 22, it.DuplicateOutput(default!, out _));
        }
        {
            var it = Cast<IDXGIOutputDuplication>("191CFAC3-A341-470D-B26E-A864F428319C");
            Slot("IDXGIOutputDuplication.GetDesc", 7, it.GetDesc());
            Slot("IDXGIOutputDuplication.AcquireNextFrame", 8, it.AcquireNextFrame(default!, out _, out _));
            Slot("IDXGIOutputDuplication.GetFrameDirtyRects", 9, it.GetFrameDirtyRects());
            Slot("IDXGIOutputDuplication.GetFrameMoveRects", 10, it.GetFrameMoveRects());
            Slot("IDXGIOutputDuplication.GetFramePointerShape", 11, it.GetFramePointerShape());
            Slot("IDXGIOutputDuplication.MapDesktopSurface", 12, it.MapDesktopSurface());
            Slot("IDXGIOutputDuplication.UnMapDesktopSurface", 13, it.UnMapDesktopSurface());
            Slot("IDXGIOutputDuplication.ReleaseFrame", 14, it.ReleaseFrame());
        }
        {
            var it = Cast<ID3D11Device>("DB6F6DDB-AC77-4E88-8253-819DF9BBF140");
            Slot("ID3D11Device.CreateBuffer", 3, it.CreateBuffer());
            Slot("ID3D11Device.CreateTexture1D", 4, it.CreateTexture1D());
            Slot("ID3D11Device.CreateTexture2D", 5, it.CreateTexture2D(default!, default!, out _));
        }
        {
            var it = Cast<ID3D11DeviceContext>("C0BFA96C-E089-44FB-8EAF-26F8796190DA");
            Slot("ID3D11DeviceContext.GetDevice", 3, it.GetDevice());
            Slot("ID3D11DeviceContext.GetPrivateData", 4, it.GetPrivateData());
            Slot("ID3D11DeviceContext.SetPrivateData", 5, it.SetPrivateData());
            Slot("ID3D11DeviceContext.SetPrivateDataInterface", 6, it.SetPrivateDataInterface());
            Slot("ID3D11DeviceContext.VSSetConstantBuffers", 7, it.VSSetConstantBuffers());
            Slot("ID3D11DeviceContext.PSSetShaderResources", 8, it.PSSetShaderResources());
            Slot("ID3D11DeviceContext.PSSetShader", 9, it.PSSetShader());
            Slot("ID3D11DeviceContext.PSSetSamplers", 10, it.PSSetSamplers());
            Slot("ID3D11DeviceContext.VSSetShader", 11, it.VSSetShader());
            Slot("ID3D11DeviceContext.DrawIndexed", 12, it.DrawIndexed());
            Slot("ID3D11DeviceContext.Draw", 13, it.Draw());
            Slot("ID3D11DeviceContext.Map", 14, it.Map(default!, default!, default!, default!, out _));
            Slot("ID3D11DeviceContext.Unmap", 15, () => it.Unmap(default!, default!));
            Slot("ID3D11DeviceContext.PSSetConstantBuffers", 16, it.PSSetConstantBuffers());
            Slot("ID3D11DeviceContext.IASetInputLayout", 17, it.IASetInputLayout());
            Slot("ID3D11DeviceContext.IASetVertexBuffers", 18, it.IASetVertexBuffers());
            Slot("ID3D11DeviceContext.IASetIndexBuffer", 19, it.IASetIndexBuffer());
            Slot("ID3D11DeviceContext.DrawIndexedInstanced", 20, it.DrawIndexedInstanced());
            Slot("ID3D11DeviceContext.DrawInstanced", 21, it.DrawInstanced());
            Slot("ID3D11DeviceContext.GSSetConstantBuffers", 22, it.GSSetConstantBuffers());
            Slot("ID3D11DeviceContext.GSSetShader", 23, it.GSSetShader());
            Slot("ID3D11DeviceContext.IASetPrimitiveTopology", 24, it.IASetPrimitiveTopology());
            Slot("ID3D11DeviceContext.VSSetShaderResources", 25, it.VSSetShaderResources());
            Slot("ID3D11DeviceContext.VSSetSamplers", 26, it.VSSetSamplers());
            Slot("ID3D11DeviceContext.Begin", 27, it.Begin());
            Slot("ID3D11DeviceContext.End", 28, it.End());
            Slot("ID3D11DeviceContext.GetData", 29, it.GetData());
            Slot("ID3D11DeviceContext.SetPredication", 30, it.SetPredication());
            Slot("ID3D11DeviceContext.GSSetShaderResources", 31, it.GSSetShaderResources());
            Slot("ID3D11DeviceContext.GSSetSamplers", 32, it.GSSetSamplers());
            Slot("ID3D11DeviceContext.OMSetRenderTargets", 33, it.OMSetRenderTargets());
            Slot("ID3D11DeviceContext.OMSetRenderTargetsAndUnorderedAccessViews", 34, it.OMSetRenderTargetsAndUnorderedAccessViews());
            Slot("ID3D11DeviceContext.OMSetBlendState", 35, it.OMSetBlendState());
            Slot("ID3D11DeviceContext.OMSetDepthStencilState", 36, it.OMSetDepthStencilState());
            Slot("ID3D11DeviceContext.SOSetTargets", 37, it.SOSetTargets());
            Slot("ID3D11DeviceContext.DrawAuto", 38, it.DrawAuto());
            Slot("ID3D11DeviceContext.DrawIndexedInstancedIndirect", 39, it.DrawIndexedInstancedIndirect());
            Slot("ID3D11DeviceContext.DrawInstancedIndirect", 40, it.DrawInstancedIndirect());
            Slot("ID3D11DeviceContext.Dispatch", 41, it.Dispatch());
            Slot("ID3D11DeviceContext.DispatchIndirect", 42, it.DispatchIndirect());
            Slot("ID3D11DeviceContext.RSSetState", 43, it.RSSetState());
            Slot("ID3D11DeviceContext.RSSetViewports", 44, it.RSSetViewports());
            Slot("ID3D11DeviceContext.RSSetScissorRects", 45, it.RSSetScissorRects());
            Slot("ID3D11DeviceContext.CopySubresourceRegion", 46, () => it.CopySubresourceRegion(default!, default!, default!, default!, default!, default!, default!, default!));
        }
    }
    private const int Total = 297;

    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S3(nint self) { called = 3; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S4(nint self) { called = 4; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S5(nint self) { called = 5; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S6(nint self) { called = 6; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S7(nint self) { called = 7; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S8(nint self) { called = 8; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S9(nint self) { called = 9; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S10(nint self) { called = 10; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S11(nint self) { called = 11; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S12(nint self) { called = 12; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S13(nint self) { called = 13; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S14(nint self) { called = 14; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S15(nint self) { called = 15; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S16(nint self) { called = 16; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S17(nint self) { called = 17; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S18(nint self) { called = 18; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S19(nint self) { called = 19; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S20(nint self) { called = 20; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S21(nint self) { called = 21; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S22(nint self) { called = 22; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S23(nint self) { called = 23; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S24(nint self) { called = 24; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S25(nint self) { called = 25; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S26(nint self) { called = 26; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S27(nint self) { called = 27; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S28(nint self) { called = 28; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S29(nint self) { called = 29; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S30(nint self) { called = 30; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S31(nint self) { called = 31; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S32(nint self) { called = 32; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S33(nint self) { called = 33; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S34(nint self) { called = 34; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S35(nint self) { called = 35; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S36(nint self) { called = 36; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S37(nint self) { called = 37; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S38(nint self) { called = 38; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S39(nint self) { called = 39; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S40(nint self) { called = 40; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S41(nint self) { called = 41; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S42(nint self) { called = 42; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S43(nint self) { called = 43; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S44(nint self) { called = 44; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S45(nint self) { called = 45; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S46(nint self) { called = 46; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S47(nint self) { called = 47; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S48(nint self) { called = 48; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S49(nint self) { called = 49; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S50(nint self) { called = 50; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S51(nint self) { called = 51; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S52(nint self) { called = 52; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S53(nint self) { called = 53; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S54(nint self) { called = 54; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S55(nint self) { called = 55; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S56(nint self) { called = 56; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S57(nint self) { called = 57; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S58(nint self) { called = 58; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S59(nint self) { called = 59; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S60(nint self) { called = 60; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S61(nint self) { called = 61; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S62(nint self) { called = 62; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S63(nint self) { called = 63; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S64(nint self) { called = 64; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S65(nint self) { called = 65; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S66(nint self) { called = 66; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S67(nint self) { called = 67; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S68(nint self) { called = 68; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S69(nint self) { called = 69; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S70(nint self) { called = 70; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S71(nint self) { called = 71; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S72(nint self) { called = 72; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S73(nint self) { called = 73; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S74(nint self) { called = 74; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S75(nint self) { called = 75; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S76(nint self) { called = 76; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S77(nint self) { called = 77; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S78(nint self) { called = 78; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S79(nint self) { called = 79; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S80(nint self) { called = 80; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S81(nint self) { called = 81; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S82(nint self) { called = 82; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S83(nint self) { called = 83; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S84(nint self) { called = 84; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S85(nint self) { called = 85; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S86(nint self) { called = 86; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S87(nint self) { called = 87; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S88(nint self) { called = 88; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S89(nint self) { called = 89; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S90(nint self) { called = 90; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S91(nint self) { called = 91; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S92(nint self) { called = 92; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S93(nint self) { called = 93; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S94(nint self) { called = 94; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S95(nint self) { called = 95; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S96(nint self) { called = 96; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S97(nint self) { called = 97; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S98(nint self) { called = 98; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S99(nint self) { called = 99; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S100(nint self) { called = 100; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S101(nint self) { called = 101; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S102(nint self) { called = 102; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S103(nint self) { called = 103; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S104(nint self) { called = 104; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S105(nint self) { called = 105; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S106(nint self) { called = 106; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S107(nint self) { called = 107; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S108(nint self) { called = 108; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S109(nint self) { called = 109; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S110(nint self) { called = 110; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S111(nint self) { called = 111; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S112(nint self) { called = 112; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S113(nint self) { called = 113; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S114(nint self) { called = 114; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S115(nint self) { called = 115; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S116(nint self) { called = 116; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S117(nint self) { called = 117; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S118(nint self) { called = 118; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S119(nint self) { called = 119; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S120(nint self) { called = 120; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S121(nint self) { called = 121; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S122(nint self) { called = 122; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S123(nint self) { called = 123; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S124(nint self) { called = 124; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S125(nint self) { called = 125; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S126(nint self) { called = 126; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S127(nint self) { called = 127; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S128(nint self) { called = 128; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S129(nint self) { called = 129; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S130(nint self) { called = 130; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S131(nint self) { called = 131; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S132(nint self) { called = 132; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S133(nint self) { called = 133; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S134(nint self) { called = 134; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S135(nint self) { called = 135; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S136(nint self) { called = 136; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S137(nint self) { called = 137; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S138(nint self) { called = 138; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S139(nint self) { called = 139; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S140(nint self) { called = 140; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S141(nint self) { called = 141; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S142(nint self) { called = 142; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S143(nint self) { called = 143; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S144(nint self) { called = 144; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S145(nint self) { called = 145; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S146(nint self) { called = 146; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S147(nint self) { called = 147; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S148(nint self) { called = 148; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S149(nint self) { called = 149; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S150(nint self) { called = 150; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S151(nint self) { called = 151; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S152(nint self) { called = 152; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S153(nint self) { called = 153; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S154(nint self) { called = 154; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S155(nint self) { called = 155; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S156(nint self) { called = 156; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S157(nint self) { called = 157; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S158(nint self) { called = 158; return Refused; }
    [System.Runtime.InteropServices.UnmanagedCallersOnly] private static int S159(nint self) { called = 159; return Refused; }
    private static unsafe void Fill(nint* table)
    {
        table[3] = (nint)(delegate* unmanaged<nint, int>)&S3;
        table[4] = (nint)(delegate* unmanaged<nint, int>)&S4;
        table[5] = (nint)(delegate* unmanaged<nint, int>)&S5;
        table[6] = (nint)(delegate* unmanaged<nint, int>)&S6;
        table[7] = (nint)(delegate* unmanaged<nint, int>)&S7;
        table[8] = (nint)(delegate* unmanaged<nint, int>)&S8;
        table[9] = (nint)(delegate* unmanaged<nint, int>)&S9;
        table[10] = (nint)(delegate* unmanaged<nint, int>)&S10;
        table[11] = (nint)(delegate* unmanaged<nint, int>)&S11;
        table[12] = (nint)(delegate* unmanaged<nint, int>)&S12;
        table[13] = (nint)(delegate* unmanaged<nint, int>)&S13;
        table[14] = (nint)(delegate* unmanaged<nint, int>)&S14;
        table[15] = (nint)(delegate* unmanaged<nint, int>)&S15;
        table[16] = (nint)(delegate* unmanaged<nint, int>)&S16;
        table[17] = (nint)(delegate* unmanaged<nint, int>)&S17;
        table[18] = (nint)(delegate* unmanaged<nint, int>)&S18;
        table[19] = (nint)(delegate* unmanaged<nint, int>)&S19;
        table[20] = (nint)(delegate* unmanaged<nint, int>)&S20;
        table[21] = (nint)(delegate* unmanaged<nint, int>)&S21;
        table[22] = (nint)(delegate* unmanaged<nint, int>)&S22;
        table[23] = (nint)(delegate* unmanaged<nint, int>)&S23;
        table[24] = (nint)(delegate* unmanaged<nint, int>)&S24;
        table[25] = (nint)(delegate* unmanaged<nint, int>)&S25;
        table[26] = (nint)(delegate* unmanaged<nint, int>)&S26;
        table[27] = (nint)(delegate* unmanaged<nint, int>)&S27;
        table[28] = (nint)(delegate* unmanaged<nint, int>)&S28;
        table[29] = (nint)(delegate* unmanaged<nint, int>)&S29;
        table[30] = (nint)(delegate* unmanaged<nint, int>)&S30;
        table[31] = (nint)(delegate* unmanaged<nint, int>)&S31;
        table[32] = (nint)(delegate* unmanaged<nint, int>)&S32;
        table[33] = (nint)(delegate* unmanaged<nint, int>)&S33;
        table[34] = (nint)(delegate* unmanaged<nint, int>)&S34;
        table[35] = (nint)(delegate* unmanaged<nint, int>)&S35;
        table[36] = (nint)(delegate* unmanaged<nint, int>)&S36;
        table[37] = (nint)(delegate* unmanaged<nint, int>)&S37;
        table[38] = (nint)(delegate* unmanaged<nint, int>)&S38;
        table[39] = (nint)(delegate* unmanaged<nint, int>)&S39;
        table[40] = (nint)(delegate* unmanaged<nint, int>)&S40;
        table[41] = (nint)(delegate* unmanaged<nint, int>)&S41;
        table[42] = (nint)(delegate* unmanaged<nint, int>)&S42;
        table[43] = (nint)(delegate* unmanaged<nint, int>)&S43;
        table[44] = (nint)(delegate* unmanaged<nint, int>)&S44;
        table[45] = (nint)(delegate* unmanaged<nint, int>)&S45;
        table[46] = (nint)(delegate* unmanaged<nint, int>)&S46;
        table[47] = (nint)(delegate* unmanaged<nint, int>)&S47;
        table[48] = (nint)(delegate* unmanaged<nint, int>)&S48;
        table[49] = (nint)(delegate* unmanaged<nint, int>)&S49;
        table[50] = (nint)(delegate* unmanaged<nint, int>)&S50;
        table[51] = (nint)(delegate* unmanaged<nint, int>)&S51;
        table[52] = (nint)(delegate* unmanaged<nint, int>)&S52;
        table[53] = (nint)(delegate* unmanaged<nint, int>)&S53;
        table[54] = (nint)(delegate* unmanaged<nint, int>)&S54;
        table[55] = (nint)(delegate* unmanaged<nint, int>)&S55;
        table[56] = (nint)(delegate* unmanaged<nint, int>)&S56;
        table[57] = (nint)(delegate* unmanaged<nint, int>)&S57;
        table[58] = (nint)(delegate* unmanaged<nint, int>)&S58;
        table[59] = (nint)(delegate* unmanaged<nint, int>)&S59;
        table[60] = (nint)(delegate* unmanaged<nint, int>)&S60;
        table[61] = (nint)(delegate* unmanaged<nint, int>)&S61;
        table[62] = (nint)(delegate* unmanaged<nint, int>)&S62;
        table[63] = (nint)(delegate* unmanaged<nint, int>)&S63;
        table[64] = (nint)(delegate* unmanaged<nint, int>)&S64;
        table[65] = (nint)(delegate* unmanaged<nint, int>)&S65;
        table[66] = (nint)(delegate* unmanaged<nint, int>)&S66;
        table[67] = (nint)(delegate* unmanaged<nint, int>)&S67;
        table[68] = (nint)(delegate* unmanaged<nint, int>)&S68;
        table[69] = (nint)(delegate* unmanaged<nint, int>)&S69;
        table[70] = (nint)(delegate* unmanaged<nint, int>)&S70;
        table[71] = (nint)(delegate* unmanaged<nint, int>)&S71;
        table[72] = (nint)(delegate* unmanaged<nint, int>)&S72;
        table[73] = (nint)(delegate* unmanaged<nint, int>)&S73;
        table[74] = (nint)(delegate* unmanaged<nint, int>)&S74;
        table[75] = (nint)(delegate* unmanaged<nint, int>)&S75;
        table[76] = (nint)(delegate* unmanaged<nint, int>)&S76;
        table[77] = (nint)(delegate* unmanaged<nint, int>)&S77;
        table[78] = (nint)(delegate* unmanaged<nint, int>)&S78;
        table[79] = (nint)(delegate* unmanaged<nint, int>)&S79;
        table[80] = (nint)(delegate* unmanaged<nint, int>)&S80;
        table[81] = (nint)(delegate* unmanaged<nint, int>)&S81;
        table[82] = (nint)(delegate* unmanaged<nint, int>)&S82;
        table[83] = (nint)(delegate* unmanaged<nint, int>)&S83;
        table[84] = (nint)(delegate* unmanaged<nint, int>)&S84;
        table[85] = (nint)(delegate* unmanaged<nint, int>)&S85;
        table[86] = (nint)(delegate* unmanaged<nint, int>)&S86;
        table[87] = (nint)(delegate* unmanaged<nint, int>)&S87;
        table[88] = (nint)(delegate* unmanaged<nint, int>)&S88;
        table[89] = (nint)(delegate* unmanaged<nint, int>)&S89;
        table[90] = (nint)(delegate* unmanaged<nint, int>)&S90;
        table[91] = (nint)(delegate* unmanaged<nint, int>)&S91;
        table[92] = (nint)(delegate* unmanaged<nint, int>)&S92;
        table[93] = (nint)(delegate* unmanaged<nint, int>)&S93;
        table[94] = (nint)(delegate* unmanaged<nint, int>)&S94;
        table[95] = (nint)(delegate* unmanaged<nint, int>)&S95;
        table[96] = (nint)(delegate* unmanaged<nint, int>)&S96;
        table[97] = (nint)(delegate* unmanaged<nint, int>)&S97;
        table[98] = (nint)(delegate* unmanaged<nint, int>)&S98;
        table[99] = (nint)(delegate* unmanaged<nint, int>)&S99;
        table[100] = (nint)(delegate* unmanaged<nint, int>)&S100;
        table[101] = (nint)(delegate* unmanaged<nint, int>)&S101;
        table[102] = (nint)(delegate* unmanaged<nint, int>)&S102;
        table[103] = (nint)(delegate* unmanaged<nint, int>)&S103;
        table[104] = (nint)(delegate* unmanaged<nint, int>)&S104;
        table[105] = (nint)(delegate* unmanaged<nint, int>)&S105;
        table[106] = (nint)(delegate* unmanaged<nint, int>)&S106;
        table[107] = (nint)(delegate* unmanaged<nint, int>)&S107;
        table[108] = (nint)(delegate* unmanaged<nint, int>)&S108;
        table[109] = (nint)(delegate* unmanaged<nint, int>)&S109;
        table[110] = (nint)(delegate* unmanaged<nint, int>)&S110;
        table[111] = (nint)(delegate* unmanaged<nint, int>)&S111;
        table[112] = (nint)(delegate* unmanaged<nint, int>)&S112;
        table[113] = (nint)(delegate* unmanaged<nint, int>)&S113;
        table[114] = (nint)(delegate* unmanaged<nint, int>)&S114;
        table[115] = (nint)(delegate* unmanaged<nint, int>)&S115;
        table[116] = (nint)(delegate* unmanaged<nint, int>)&S116;
        table[117] = (nint)(delegate* unmanaged<nint, int>)&S117;
        table[118] = (nint)(delegate* unmanaged<nint, int>)&S118;
        table[119] = (nint)(delegate* unmanaged<nint, int>)&S119;
        table[120] = (nint)(delegate* unmanaged<nint, int>)&S120;
        table[121] = (nint)(delegate* unmanaged<nint, int>)&S121;
        table[122] = (nint)(delegate* unmanaged<nint, int>)&S122;
        table[123] = (nint)(delegate* unmanaged<nint, int>)&S123;
        table[124] = (nint)(delegate* unmanaged<nint, int>)&S124;
        table[125] = (nint)(delegate* unmanaged<nint, int>)&S125;
        table[126] = (nint)(delegate* unmanaged<nint, int>)&S126;
        table[127] = (nint)(delegate* unmanaged<nint, int>)&S127;
        table[128] = (nint)(delegate* unmanaged<nint, int>)&S128;
        table[129] = (nint)(delegate* unmanaged<nint, int>)&S129;
        table[130] = (nint)(delegate* unmanaged<nint, int>)&S130;
        table[131] = (nint)(delegate* unmanaged<nint, int>)&S131;
        table[132] = (nint)(delegate* unmanaged<nint, int>)&S132;
        table[133] = (nint)(delegate* unmanaged<nint, int>)&S133;
        table[134] = (nint)(delegate* unmanaged<nint, int>)&S134;
        table[135] = (nint)(delegate* unmanaged<nint, int>)&S135;
        table[136] = (nint)(delegate* unmanaged<nint, int>)&S136;
        table[137] = (nint)(delegate* unmanaged<nint, int>)&S137;
        table[138] = (nint)(delegate* unmanaged<nint, int>)&S138;
        table[139] = (nint)(delegate* unmanaged<nint, int>)&S139;
        table[140] = (nint)(delegate* unmanaged<nint, int>)&S140;
        table[141] = (nint)(delegate* unmanaged<nint, int>)&S141;
        table[142] = (nint)(delegate* unmanaged<nint, int>)&S142;
        table[143] = (nint)(delegate* unmanaged<nint, int>)&S143;
        table[144] = (nint)(delegate* unmanaged<nint, int>)&S144;
        table[145] = (nint)(delegate* unmanaged<nint, int>)&S145;
        table[146] = (nint)(delegate* unmanaged<nint, int>)&S146;
        table[147] = (nint)(delegate* unmanaged<nint, int>)&S147;
        table[148] = (nint)(delegate* unmanaged<nint, int>)&S148;
        table[149] = (nint)(delegate* unmanaged<nint, int>)&S149;
        table[150] = (nint)(delegate* unmanaged<nint, int>)&S150;
        table[151] = (nint)(delegate* unmanaged<nint, int>)&S151;
        table[152] = (nint)(delegate* unmanaged<nint, int>)&S152;
        table[153] = (nint)(delegate* unmanaged<nint, int>)&S153;
        table[154] = (nint)(delegate* unmanaged<nint, int>)&S154;
        table[155] = (nint)(delegate* unmanaged<nint, int>)&S155;
        table[156] = (nint)(delegate* unmanaged<nint, int>)&S156;
        table[157] = (nint)(delegate* unmanaged<nint, int>)&S157;
        table[158] = (nint)(delegate* unmanaged<nint, int>)&S158;
        table[159] = (nint)(delegate* unmanaged<nint, int>)&S159;
    }
}
