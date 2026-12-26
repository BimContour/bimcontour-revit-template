//-:cnd:noEmit
using System;
using System.Globalization;
using Autodesk.Revit.DB;
using BimContour.Revit.Ui.Core.Conversion;

namespace BimContour.Revit.Ui.Services;

/// <summary>
///     Converts a parameter value into the target parameter's storage type and reports the write
///     instruction as a <see cref="ConversionResult" />. The conversion never writes — the caller
///     applies the result inside its own transaction.
/// </summary>
/// <remarks>
///     <para>
///         Values that cross the boundary between a measured parameter (length, area, volume …) and a
///         bare number parameter are rescaled: a measured value is written into the number in the
///         parameter's display unit — an area in square metres, not in Revit's internal square feet —
///         and a number written into a measured parameter is read in the target's display unit before
///         it is stored in the internal units. Two measured parameters of different quantities
///         (area → length) cannot be converted and fail with a reason instead of writing a meaningless
///         internal value.
///     </para>
///     <para>
///         The unit-aware parsing uses the raw API (<see cref="UnitFormatUtils.TryParse" /> and
///         <see cref="UnitUtils.ConvertToInternalUnits" />) on purpose: the shared toolkit cannot
///         reference Nice3point.Revit.Extensions, because the sealing step merges that dependency into
///         every module and removes it from the payload.
///     </para>
/// </remarks>
public sealed class ParameterValueConverter
{
    /// <summary>
    ///     Converts <paramref name="sourceText" /> — the source's formatted value, or the value of a
    ///     pseudo-source such as «ID» when <paramref name="source" /> is <see langword="null" /> —
    ///     into a value of the target parameter's storage type.
    /// </summary>
    public ConversionResult Convert(Parameter? source, Parameter target, string sourceText)
    {
        switch (source?.StorageType ?? StorageType.String)
        {
            case StorageType.String:
                return ConvertText(target, sourceText);
            case StorageType.Integer:
                return ConvertInteger(source!, target);
            case StorageType.Double:
                return ConvertDouble(source!, target);
            case StorageType.ElementId:
                return ConvertElementId(source!, target);
            default:
                return ConversionResult.Fail("Тип хранения источника не поддерживается.");
        }
    }

    /// <summary>
    ///     Converts a user-entered constant into a value of the target parameter's storage type.
    ///     Constants are typed by the target: text writes as text, «2100 мм» as internal units,
    ///     «1»/«0» (or localized «Да»/«Нет» through <c>SetValueString</c>) as an integer.
    ///     Reference parameters are not supported — a constant cannot name an element.
    /// </summary>
    public ConversionResult ConvertConstant(string valueText, Parameter target) =>
        Convert(null, target, valueText);

    private static ConversionResult ConvertText(Parameter target, string text)
    {
        switch (target.StorageType)
        {
            case StorageType.String:
                return new ConversionResult(WriteKind.TypedValue, text, null);

            case StorageType.Integer:
                if (NumericTextParser.TryParseInteger(text, out var integer))
                    return new ConversionResult(WriteKind.TypedValue, integer, null);
                return NormalizedText(text);

            case StorageType.Double:
                return ConvertTextToDouble(target, text);

            default:
                return ConversionResult.Fail("Текст нельзя записать в параметр этого типа.");
        }
    }

    /// <summary>
    ///     A normalized-text fallback: the caller writes it with <c>SetValueString</c> inside its own
    ///     try/catch, letting Revit parse the normalized separators.
    /// </summary>
    private static ConversionResult NormalizedText(string text)
    {
        var normalized = NumericTextParser.NormalizeDecimalSeparator(text);
        return string.IsNullOrEmpty(normalized)
            ? ConversionResult.Fail("Значение пусто.")
            : new ConversionResult(WriteKind.SetValueString, normalized, null);
    }

    /// <summary>
    ///     Converts text into a double parameter: a unit-aware parse first, then a bare number in the
    ///     parameter's display unit. A unit suffix the document's units cannot parse is a failure,
    ///     not a silent drop — «2100 см» must not land as 2100 millimetres.
    /// </summary>
    private static ConversionResult ConvertTextToDouble(Parameter target, string text)
    {
        if (TryParseAsInternalUnits(target, text, out var value))
            return new ConversionResult(WriteKind.TypedValue, value, null);

        // Only a measurable spec can judge a unit suffix. Number, percentage and other
        // non-measurable specs (and Revit 2022's frequent null spec) fall back to SetValueString:
        // Revit itself then parses the text or rejects the write.
        if (NumericTextParser.TryParseNumber(text, out _, out var unitSuffix) && unitSuffix.Length > 0
            && IsMeasurableSpec(target))
            return ConversionResult.Fail($"Не распознана единица «{unitSuffix}».");

        return NormalizedText(text);
    }

    private static bool IsMeasurableSpec(Parameter parameter)
    {
        try
        {
            var spec = parameter.Definition?.GetDataType();
            return spec is not null && !string.IsNullOrEmpty(spec.TypeId) && UnitUtils.IsMeasurableSpec(spec);
        }
        catch
        {
            // A spec that cannot be queried is treated as unknown: the text fallback is safe.
            return false;
        }
    }

    /// <summary>
    ///     Parses a text value as internal units: the document's units parse the display syntax first
    ///     («2100 мм»), then a bare number with unusual separators («1 234,5») is converted from the
    ///     parameter's display unit. A non-measurable spec is skipped — <c>TryParse</c> throws for it
    ///     instead of returning false. Revit 2022 returns a null spec for many parameters — the
    ///     caller then falls back to <c>SetValueString</c>.
    /// </summary>
    private static bool TryParseAsInternalUnits(Parameter target, string text, out double value)
    {
        value = 0.0;
        var definition = target.Definition;
        var document = target.Element?.Document;
        if (definition is null || document is null) return false;

        var spec = definition.GetDataType();
        if (spec is not null && !string.IsNullOrEmpty(spec.TypeId)
            && UnitUtils.IsMeasurableSpec(spec)
            && UnitFormatUtils.TryParse(document.GetUnits(), spec, text, out value))
            return true;

        // A bare number is read in the parameter's display unit; a unit suffix here means the
        // document's units did not recognize it. It must not be dropped: returning true would write
        // «2100 см» as 2100 millimetres. The caller turns the suffix into an explicit failure.
        if (!NumericTextParser.TryParseNumber(text, out var number, out var unitSuffix)) return false;
        if (unitSuffix.Length > 0) return false;

        var unitTypeId = target.GetUnitTypeId();
        if (unitTypeId is null || string.IsNullOrEmpty(unitTypeId.TypeId)) return false;

        value = UnitUtils.ConvertToInternalUnits(number, unitTypeId);
        return true;
    }

    /// <summary>
    ///     Copies an integer value. An integer parameter is always a bare count, so a measured target
    ///     reads it in its own display unit and stores the matching internal value.
    /// </summary>
    private static ConversionResult ConvertInteger(Parameter source, Parameter target)
    {
        if (!source.HasValue)
            return ConversionResult.Fail("Параметр-источник не имеет значения.");

        switch (target.StorageType)
        {
            case StorageType.Integer:
                return Typed(source.AsInteger());
            case StorageType.Double when IsMeasured(target):
                return ToInternalUnits(target, source.AsInteger());
            case StorageType.Double:
                return Typed((double)source.AsInteger());
            default:
                return ConversionResult.Fail("Целое число нельзя записать в параметр этого типа.");
        }
    }

    private static ConversionResult ConvertDouble(Parameter source, Parameter target)
    {
        if (!source.HasValue)
            return ConversionResult.Fail("Параметр-источник не имеет значения.");

        var value = source.AsDouble();
        switch (target.StorageType)
        {
            case StorageType.Double:
                return ConvertDoubleToDouble(source, target, value);
            case StorageType.Integer:
                // An integer target has no unit: a measured source value is written in its display
                // unit and truncated toward zero, the same way the raw value used to be truncated.
                return Typed(IsMeasured(source) ? (int)DisplayValue(source, value) : (int)value);
            case StorageType.String:
                string? text;
                try
                {
                    text = source.AsValueString();
                }
                catch
                {
                    text = source.AsString();
                }

                return text is null
                    ? ConversionResult.Fail("Параметр-источник не имеет значения.")
                    : Typed(text);
            default:
                return ConversionResult.Fail("Число нельзя записать в параметр этого типа.");
        }
    }

    /// <summary>
    ///     Copies a double value between two numeric parameters: the internal value is kept when both
    ///     sides store the same quantity (Revit converts length to length itself), is rescaled when the
    ///     transfer crosses the measured/bare-number boundary, and fails for two measured parameters of
    ///     different quantities.
    /// </summary>
    private static ConversionResult ConvertDoubleToDouble(Parameter source, Parameter target, double value)
    {
        switch (ResolveUnitTransfer(source, target))
        {
            case UnitTransfer.ToNumber:
                return ToNumber(source, value);
            case UnitTransfer.ToInternalUnits:
                return ToInternalUnits(target, value);
            case UnitTransfer.Incompatible:
                return ConversionResult.Fail(
                    "Параметры описывают разные величины (например, площадь и длину) — значение не " +
                    "переносится. Выберите параметры одной величины или безразмерный параметр «Number».");
            default:
                return Typed(value);
        }
    }

    /// <summary>Wraps a value for a plain typed <c>Set</c>.</summary>
    private static ConversionResult Typed(object? value) => new(WriteKind.TypedValue, value, null);

    /// <summary>
    ///     Wraps a value that was rescaled between a measured parameter and a bare number: the caller
    ///     reports such a row as converted, not as a plain copy.
    /// </summary>
    private static ConversionResult Rescaled(double value) =>
        new(WriteKind.TypedValue, value, null, rescaled: true);

    /// <summary>
    ///     The internal value in the source parameter's display unit — the number a user reads in
    ///     Revit: square metres for an area, millimetres for a length with millimetre project units.
    ///     A unit that cannot be converted (a custom unit) keeps the raw value, and the row is then
    ///     reported as a plain copy.
    /// </summary>
    private static ConversionResult ToNumber(Parameter source, double internalValue)
    {
        try
        {
            var unitType = UnitTypeOf(source);
            return unitType is null
                ? Typed(internalValue)
                : Rescaled(UnitUtils.ConvertFromInternalUnits(internalValue, unitType));
        }
        catch (Exception)
        {
            return Typed(internalValue);
        }
    }

    /// <summary>
    ///     The display value of a measured parameter, for callers that cast it themselves (an integer
    ///     target truncates it toward zero).
    /// </summary>
    private static double DisplayValue(Parameter source, double internalValue)
    {
        try
        {
            var unitType = UnitTypeOf(source);
            return unitType is null ? internalValue : UnitUtils.ConvertFromInternalUnits(internalValue, unitType);
        }
        catch (Exception)
        {
            return internalValue;
        }
    }

    /// <summary>
    ///     The internal value of a bare number read in the target parameter's display unit: a number
    ///     «21» written into an area parameter is 21 m² and has to be stored in internal units. A unit
    ///     that cannot be converted keeps the raw number, and the row is then reported as a plain copy.
    /// </summary>
    private static ConversionResult ToInternalUnits(Parameter target, double number)
    {
        try
        {
            var unitType = UnitTypeOf(target);
            return unitType is null
                ? Typed(number)
                : Rescaled(UnitUtils.ConvertToInternalUnits(number, unitType));
        }
        catch (Exception)
        {
            return Typed(number);
        }
    }

    /// <summary>
    ///     Classifies the transfer between two numeric parameters. Both sides measured with the same
    ///     unit need no work (Revit stores internal units), a bare number on either side crosses the
    ///     unit boundary, and two measured parameters of different quantities cannot be converted.
    /// </summary>
    private static UnitTransfer ResolveUnitTransfer(Parameter source, Parameter target)
    {
        var sourceUnit = UnitTypeOf(source);
        var targetUnit = UnitTypeOf(target);
        if (sourceUnit is null || targetUnit is null) return UnitTransfer.None;

        var sourceIsNumber = IsBareNumberUnit(sourceUnit);
        var targetIsNumber = IsBareNumberUnit(targetUnit);
        if (sourceIsNumber && targetIsNumber) return UnitTransfer.None;
        if (sourceIsNumber) return UnitTransfer.ToInternalUnits;
        if (targetIsNumber) return UnitTransfer.ToNumber;

        return HasSameName(sourceUnit, targetUnit) ? UnitTransfer.None : UnitTransfer.Incompatible;
    }

    /// <summary>Whether the parameter stores a measured value (length, area, volume …).</summary>
    private static bool IsMeasured(Parameter parameter)
    {
        var unitType = UnitTypeOf(parameter);
        return unitType is not null && !IsBareNumberUnit(unitType);
    }

    /// <summary>The unit quantifying the parameter value, or <see langword="null" /> for a non-value parameter.</summary>
    private static ForgeTypeId? UnitTypeOf(Parameter parameter)
    {
        try
        {
            var unitType = parameter.GetUnitTypeId();
            return unitType is null || string.IsNullOrEmpty(unitType.TypeId) ? null : unitType;
        }
        catch (Exception)
        {
            // A parameter that is not of a value type has no unit: the transfer stays raw.
            return null;
        }
    }

    /// <summary>
    ///     A bare number parameter (Revit's «Number» spec) carries no measuring unit: Revit reports the
    ///     «general» unit for it, or «fixed» for the fixed variant of the same spec.
    /// </summary>
    private static bool IsBareNumberUnit(ForgeTypeId unitType) =>
        HasSameName(unitType, UnitTypeId.General) || HasSameName(unitType, UnitTypeId.Fixed);

    /// <summary>
    ///     Compares ForgeTypeId by name. Revit's <see cref="ForgeTypeId.Equals(object)" /> and the
    ///     <c>==</c> operator already use <see cref="ForgeTypeId.NameEquals(ForgeTypeId)" />, which
    ///     ignores the version suffix («…:squareMeters-1.0.1» differs between Revit releases); the
    ///     explicit call keeps that comparison visible instead of relying on it.
    /// </summary>
    private static bool HasSameName(ForgeTypeId? left, ForgeTypeId? right) =>
        left is not null && right is not null && left.NameEquals(right);

    /// <summary>How a numeric transfer has to be rescaled between the source and the target parameter.</summary>
    private enum UnitTransfer
    {
        /// <summary>The internal value is written as is — the parameters carry the same quantity.</summary>
        None,

        /// <summary>A measured value goes into a bare number parameter, in the source display unit.</summary>
        ToNumber,

        /// <summary>A bare number goes into a measured parameter, read in the target display unit.</summary>
        ToInternalUnits,

        /// <summary>Both parameters are measured, but they describe different quantities.</summary>
        Incompatible
    }

    private static ConversionResult ConvertElementId(Parameter source, Parameter target)
    {
        if (!source.HasValue)
            return ConversionResult.Fail("Параметр-источник не имеет значения.");

        var id = source.AsElementId();
        if (id is null)
            return ConversionResult.Fail("Параметр-источник не имеет значения.");

        switch (target.StorageType)
        {
            case StorageType.ElementId:
                return new ConversionResult(WriteKind.TypedValue, id, null);
            case StorageType.String:
                return new ConversionResult(WriteKind.TypedValue, IdText(id), null);
            case StorageType.Integer:
                return new ConversionResult(WriteKind.TypedValue, (int)IdValue(id), null);
            case StorageType.Double:
                return new ConversionResult(WriteKind.TypedValue, (double)IdValue(id), null);
            default:
                return ConversionResult.Fail("Ссылку на элемент нельзя записать в параметр этого типа.");
        }
    }

    private static long IdValue(ElementId id)
    {
#if REVIT2024_OR_GREATER
        return id.Value;
#else
        return id.IntegerValue;
#endif
    }

    private static string IdText(ElementId id) =>
        IdValue(id).ToString(CultureInfo.InvariantCulture);
}
