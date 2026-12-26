//-:cnd:noEmit
#nullable disable
using System;
using System.Collections.Generic;
using Autodesk.Revit.DB;

namespace BimContour.Revit.Mcp.Utils
{
    /// <summary>
    /// Helpers for reading arbitrary element parameters — including shared/project parameters that
    /// <see cref="Element.LookupParameter"/> does not reach on an instance (it only searches the
    /// instance's own parameters). Used by `get_current_view_elements` and `ai_element_filter`,
    /// which used to expose only a handful of built-in properties.
    /// </summary>
    public static class ParameterReader
    {
        /// <summary>
        /// Resolves a parameter by name on the instance, then on its element type, then by a
        /// case-insensitive scan of all parameters of both.
        /// </summary>
        public static Parameter Find(Element element, string name)
        {
            if (element == null || string.IsNullOrWhiteSpace(name))
                return null;

            Parameter parameter = element.LookupParameter(name);
            if (parameter != null)
                return parameter;

            parameter = FindInCollection(element.GetOrderedParameters(), name);
            if (parameter != null)
                return parameter;

            ElementId typeId = element.GetTypeId();
            if (typeId == null || typeId == ElementId.InvalidElementId)
                return null;

            Element typeElement = element.Document.GetElement(typeId);
            if (typeElement == null)
                return null;

            parameter = typeElement.LookupParameter(name);
            if (parameter != null)
                return parameter;

            return FindInCollection(typeElement.GetOrderedParameters(), name);
        }

        /// <summary>
        /// Formats a parameter value the way a human reads it in Revit (`AsValueString` preferred,
        /// so units and enum captions are preserved).
        /// </summary>
        public static string Format(Parameter parameter)
        {
            if (parameter == null)
                return null;

            switch (parameter.StorageType)
            {
                case StorageType.String:
                    return parameter.AsString() ?? parameter.AsValueString() ?? "";
                case StorageType.Double:
                    return parameter.AsValueString() ?? parameter.AsDouble().ToString("F2");
                case StorageType.Integer:
                    return parameter.AsValueString() ?? parameter.AsInteger().ToString();
                case StorageType.ElementId:
#if REVIT2024_OR_GREATER
                    return parameter.AsElementId().Value.ToString();
#else
                    return parameter.AsElementId().IntegerValue.ToString();
#endif
                default:
                    return parameter.AsValueString() ?? "";
            }
        }

        /// <summary>
        /// Appends every instance and type parameter of the element to the bag. Keys are the
        /// parameter names; a type parameter with the same name as an instance one is skipped.
        /// </summary>
        public static void AppendAll(Element element, IDictionary<string, string> bag)
        {
            if (element == null || bag == null)
                return;

            AppendFromCollection(element.GetOrderedParameters(), bag);

            ElementId typeId = element.GetTypeId();
            if (typeId == null || typeId == ElementId.InvalidElementId)
                return;

            Element typeElement = element.Document.GetElement(typeId);
            if (typeElement != null)
                AppendFromCollection(typeElement.GetOrderedParameters(), bag);
        }

        private static void AppendFromCollection(IEnumerable<Parameter> parameters, IDictionary<string, string> bag)
        {
            foreach (Parameter parameter in parameters)
            {
                string name = parameter?.Definition?.Name;
                if (string.IsNullOrEmpty(name) || bag.ContainsKey(name))
                    continue;

                bag[name] = Format(parameter);
            }
        }

        private static Parameter FindInCollection(IEnumerable<Parameter> parameters, string name)
        {
            foreach (Parameter parameter in parameters)
            {
                if (string.Equals(parameter?.Definition?.Name, name, StringComparison.OrdinalIgnoreCase))
                    return parameter;
            }

            return null;
        }
    }
}
