using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows.Controls;
using Autodesk.Revit.DB;

namespace BimContour.Revit.Host.Documents;

/// <summary>
///     Maps a WPF document tab to its Revit <see cref="Document"/> pointer entirely through
///     reflection, because the chain runs through internal Revit frame classes
///     (MFCMDIChildFrameControl, MFCMDIFrameHost, from UIFramework) that must not be referenced
///     at compile time. The chain is the pyRevit tab-coloring chain adapted to the tabbed UI:
///     <c>tab.Content</c> (Xceed LayoutDocument) → property <c>Content</c>
///     (MFCMDIChildFrameControl) → field <c>m_host</c> (MFCMDIFrameHost) → property
///     <c>document</c> (the native document pointer). Revit 2024+ keeps the frame host in the
///     control's <c>m_host</c> field — the control's <c>Content</c> is the HWND wrapper
///     (ControlHost) there — so the legacy pyRevit hop through <c>Content</c> is kept only as a
///     fallback for older Revit versions. Every step has its own guard; the first failure of a
///     step dumps the field/property names of the involved type to the TabColorizer log once per
///     session, so a changed Revit internal can be diagnosed without a debugger. Unmappable tabs
///     (non-document tabs, e.g. dockable pane strips) simply stay uncolored.
/// </summary>
internal static class TabDocumentMapper
{
    private static readonly Dictionary<string, PropertyInfo?> PropertyCache = new();
    private static readonly Dictionary<string, FieldInfo?> FieldCache = new();

    private static MethodInfo? _getMfcDocMethod;
    private static MethodInfo? _getPointerValueMethod;

    // once-per-session diagnostic dump flags
    private static bool _dumpedTabContent;
    private static bool _dumpedChildFrameContent;
    private static bool _dumpedMHostField;
    private static bool _dumpedLegacyFrameHostContent;
    private static bool _dumpedDocumentMember;
    private static bool _dumpedPointerConversion;
    private static bool _dumpedGetMfcDoc;
    private static bool _dumpedGetPointerValue;

    /// <summary>Returns the native document pointer of the tab's document, or null when unmappable.</summary>
    public static long? GetTabDocumentPointer(TabItem tab)
    {
        var content = ReadTabContent(tab);
        if (content is null) return null;

        var childFrame = ReadContent(content, "content.Content (-> MFCMDIChildFrameControl)", ref _dumpedChildFrameContent);
        if (childFrame is null) return null;

        var frameHost = ReadField(childFrame, "m_host", ref _dumpedMHostField)
                        ?? ReadContent(childFrame, "content.Content (-> MFCMDIFrameHost, legacy Revit)", ref _dumpedLegacyFrameHostContent);
        if (frameHost is null) return null;

        var pointerValue = ReadDocumentMember(frameHost);
        if (pointerValue is null) return null;

        return ConvertPointer(pointerValue);
    }

    /// <summary>Returns the native pointer of an open <see cref="Document"/> via its MFC wrapper.</summary>
    public static long? GetDocumentPointer(Document document)
    {
        try
        {
            _getMfcDocMethod ??= typeof(Document).GetMethod("getMFCDoc", BindingFlags.NonPublic | BindingFlags.Instance);
            if (_getMfcDocMethod is null)
            {
                DumpOnce(typeof(Document), ref _dumpedGetMfcDoc, "Document.getMFCDoc", "method not found");
                return null;
            }

            var mfcDoc = _getMfcDocMethod.Invoke(document, null);
            if (mfcDoc is null) return null;

            _getPointerValueMethod ??= mfcDoc.GetType().GetMethod("GetPointerValue", BindingFlags.NonPublic | BindingFlags.Instance);
            if (_getPointerValueMethod is null)
            {
                DumpOnce(mfcDoc.GetType(), ref _dumpedGetPointerValue, "getMFCDoc().GetPointerValue", "method not found");
                return null;
            }

            var value = _getPointerValueMethod.Invoke(mfcDoc, null);
            return value is null ? null : ConvertPointer(value);
        }
        catch (Exception exception)
        {
            DumpOnce(typeof(Document), ref _dumpedGetMfcDoc, "Document.getMFCDoc chain", exception.Message);
            return null;
        }
    }

    /// <summary>Step 1: the tab's WPF content (Xceed LayoutDocument).</summary>
    private static object? ReadTabContent(TabItem tab)
    {
        try
        {
            return tab.Content;
        }
        catch (Exception exception)
        {
            DumpOnce(typeof(TabItem), ref _dumpedTabContent, "tab.Content", exception.Message);
            return null;
        }
    }

    /// <summary>One reflective hop over the public "Content" property (cached per type).</summary>
    private static object? ReadContent(object owner, string step, ref bool dumped)
    {
        try
        {
            var property = GetCachedProperty(owner.GetType(), "Content");
            if (property is null)
            {
                DumpOnce(owner.GetType(), ref dumped, step, "property \"Content\" not found");
                return null;
            }

            return property.GetValue(owner);
        }
        catch (Exception exception)
        {
            DumpOnce(owner.GetType(), ref dumped, step, exception.Message);
            return null;
        }
    }

    /// <summary>One reflective hop over a private field (cached per type).</summary>
    private static object? ReadField(object owner, string name, ref bool dumped)
    {
        try
        {
            var field = GetCachedField(owner.GetType(), name);
            if (field is null)
            {
                DumpOnce(owner.GetType(), ref dumped, $"MFCMDIChildFrameControl.{name}", "field not found");
                return null;
            }

            return field.GetValue(owner);
        }
        catch (Exception exception)
        {
            DumpOnce(owner.GetType(), ref dumped, $"MFCMDIChildFrameControl.{name}", exception.Message);
            return null;
        }
    }

    /// <summary>The frame host's native document pointer: public "document" property, then the backing fields.</summary>
    private static object? ReadDocumentMember(object frameHost)
    {
        var type = frameHost.GetType();

        try
        {
            var property = GetCachedProperty(type, "document");
            if (property is not null)
            {
                var value = property.GetValue(frameHost);
                if (value is not null) return value;
            }
        }
        catch (Exception exception)
        {
            DumpOnce(type, ref _dumpedDocumentMember, "MFCMDIFrameHost.document", exception.Message);
        }

        // The private backing fields of the property across Revit versions.
        foreach (var fieldName in new[] { "document", "m_pDocument" })
        {
            try
            {
                var field = GetCachedField(type, fieldName);
                if (field?.GetValue(frameHost) is { } value) return value;
            }
            catch (Exception exception)
            {
                DumpOnce(type, ref _dumpedDocumentMember, $"MFCMDIFrameHost.{fieldName}", exception.Message);
                return null;
            }
        }

        DumpOnce(type, ref _dumpedDocumentMember, "MFCMDIFrameHost.document", "property/field not found");
        return null;
    }

    /// <summary>Boxed native pointer value → Int64 (method "ToInt64" as fallback).</summary>
    private static long? ConvertPointer(object value)
    {
        if (value is IntPtr intPtr) return intPtr.ToInt64();

        try
        {
            return Convert.ToInt64(value);
        }
        catch (Exception)
        {
            // fall through to the reflected ToInt64 method
        }

        try
        {
            var method = value.GetType().GetMethod("ToInt64", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (method is null)
            {
                DumpOnce(value.GetType(), ref _dumpedPointerConversion, "pointer conversion", "no ToInt64 method");
                return null;
            }

            return Convert.ToInt64(method.Invoke(value, null));
        }
        catch (Exception exception)
        {
            DumpOnce(value.GetType(), ref _dumpedPointerConversion, "pointer conversion", exception.Message);
            return null;
        }
    }

    private static PropertyInfo? GetCachedProperty(Type type, string name)
    {
        var key = type.FullName + "." + name;
        if (PropertyCache.TryGetValue(key, out var cached)) return cached;

        var property = type.GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
        PropertyCache[key] = property;
        return property;
    }

    private static FieldInfo? GetCachedField(Type type, string name)
    {
        var key = type.FullName + "." + name;
        if (FieldCache.TryGetValue(key, out var cached)) return cached;

        var field = type.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        FieldCache[key] = field;
        return field;
    }

    /// <summary>
    ///     Logs a step failure and — once per session per step — the shape of the involved type
    ///     (field and property names) so a changed Revit internal is visible in the log.
    /// </summary>
    private static void DumpOnce(Type type, ref bool dumped, string step, string reason)
    {
        if (dumped) return;
        dumped = true;

        TabColorizer.Log($"mapping step \"{step}\" failed: {reason}");
        try
        {
            TabColorizer.Log($"  shape of {type.FullName}:");
            var fields = type.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                .Take(40).Select(field => $"{field.Name}:{field.FieldType.Name}");
            TabColorizer.Log($"    fields: {string.Join(", ", fields)}");
            var properties = type.GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                .Take(40).Select(property => $"{property.Name}:{property.PropertyType.Name}");
            TabColorizer.Log($"    properties: {string.Join(", ", properties)}");
        }
        catch (Exception dumpException)
        {
            TabColorizer.Log($"  shape dump failed: {dumpException.Message}");
        }
    }
}
