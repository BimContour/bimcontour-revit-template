using System.Globalization;
using System.Text.Json.Nodes;
using Autodesk.Revit.DB;
using BimContour.Revit.Operations;
using BimContour.Revit.Operations.Core;
using BimContour.Revit.ParameterChecker.Core;

namespace BimContour.Revit.ParameterChecker;

/// <summary>
///     Reference write operation of the shared-operations milestones. It validates typed input,
///     inspects edit constraints, writes only writable String parameters, reports progress,
///     captures before/proposed values during a rollback preview, rejects stale previews before
///     commit and verifies committed values by reading them back. The dispatcher owns transaction,
///     rollback, approvals, history and audit for ribbon, tests and MCP alike.
/// </summary>
public sealed class SetTextParameterOperation :
    IRevitOperation<SetTextParameterInput, SetTextParameterResult>,
    IVerifiableRevitOperation<SetTextParameterInput, SetTextParameterResult>,
    IRevitPreviewOperation<SetTextParameterInput, SetTextParameterResult>,
    IRevitPreflightOperation<SetTextParameterInput>,
    IRevitExcludableOperation<SetTextParameterInput>
{
    /// <summary>Stable operation id; it never contains a localization or a dev build stamp.</summary>
    public static readonly OperationId StableId = OperationId.Parse("parameterchecker.set_text_parameter");

    private readonly bool _russian;
    private readonly OperationMetadata _metadata;

    public SetTextParameterOperation(bool russian)
    {
        _russian = russian;
        _metadata = new OperationMetadata(
            StableId,
            russian ? "Задать текстовый параметр" : "Set text parameter",
            russian
                ? "Изменяет строковый параметр выбранных элементов с проверкой ограничений редактирования, предпросмотром изменений и защитой от устаревшего подтверждения. Для MCP требуется предпросмотр и одноразовое подтверждение."
                : "Sets a text parameter on selected elements with edit-constraint preflight, a change preview and stale-preview protection. MCP calls require a rollback preview and single-use approval.",
            OperationKind.ModelWrite);
    }

    public OperationMetadata Metadata => _metadata;

    public OperationValidationResult Validate(SetTextParameterInput input, OperationValidationContext context)
        => TextParameterEditRules.Validate(input);

    public OperationPreflightReport Inspect(SetTextParameterInput input, RevitOperationContext context)
    {
        var document = context.RequireDocument();
        var excluded = Excluded(input);
        var targets = new List<OperationPreflightTarget>();
        var linkedDocument = SafeFlag(() => document.IsLinked);
        var workshared = SafeFlag(() => document.IsWorkshared);

        foreach (var rawId in input.ElementIds)
        {
            ElementId id;
            try
            {
                id = RevitIdCompat.FromInt64(rawId);
            }
            catch (ArgumentOutOfRangeException)
            {
                targets.Add(BlockedTarget("missing:" + rawId, rawId, "Element " + rawId, "invalid_element_id"));
                continue;
            }

            Element? element;
            try
            {
                element = document.GetElement(id);
            }
            catch
            {
                element = null;
            }

            var stableId = TargetStableId(element, rawId);
            if (excluded.Contains(stableId)) continue;
            var target = new OperationPreflightTarget
            {
                StableId = stableId,
                DisplayId = rawId.ToString(CultureInfo.InvariantCulture),
                Label = Label(element, rawId)
            };
            if (linkedDocument) target.Issues.Add(new OperationPreflightIssue("linked_document", Message(
                "Документ является связанной моделью; запись в него не выполняется.",
                "The document is a linked model; it is not edited.")));
            if (element is null)
            {
                target.Issues.Add(new OperationPreflightIssue(TextParameterReason.NotFound, Message(
                    "Элемент не найден в активном документе.",
                    "The element was not found in the active document.")));
                targets.Add(target);
                continue;
            }

            if (SafeFlag(() => element.Pinned))
                target.Issues.Add(new OperationPreflightIssue("element_pinned", Message(
                    "Элемент закреплён. Операция не снимает закрепление автоматически.",
                    "The element is pinned. The operation never unpins it automatically.")));

            ElementId? groupId = null;
            try { groupId = element.GroupId; } catch { }
            if (groupId is not null && groupId != ElementId.InvalidElementId)
                target.Issues.Add(new OperationPreflightIssue("element_in_group", Message(
                    "Элемент входит в группу. Операция не разгруппировывает элементы автоматически.",
                    "The element belongs to a group. The operation never ungroups it automatically.")));

            DesignOption? designOption = null;
            try { designOption = element.DesignOption; } catch { }
            if (designOption is not null)
                target.Issues.Add(new OperationPreflightIssue("design_option", Message(
                    "Элемент принадлежит варианту проектирования; требуется явная проверка.",
                    "The element belongs to a design option and requires explicit review.")));

            if (workshared)
            {
                try
                {
                    var status = WorksharingUtils.GetCheckoutStatus(document, id);
                    if (status != CheckoutStatus.OwnedByCurrentUser)
                        target.Issues.Add(new OperationPreflightIssue("not_owned", Message(
                            "Элемент не находится в монопольном владении текущего пользователя (" + status + "). Операция не выполняет выкуп прав.",
                            "The element is not checked out by the current user (" + status + "). The operation never borrows ownership.")));
                }
                catch
                {
                    target.Issues.Add(new OperationPreflightIssue("ownership_unknown", Message(
                        "Не удалось определить владение элементом в общем документе.",
                        "Ownership of the element in the workshared document could not be determined.")));
                }
            }

            var parameter = FindParameter(element, input.ParameterName.Trim());
            if (parameter is null)
                target.Issues.Add(new OperationPreflightIssue("parameter_not_found", Message(
                    "Параметр не найден у элемента.",
                    "The parameter was not found on the element.")));
            else if (parameter.IsReadOnly)
                target.Issues.Add(new OperationPreflightIssue("parameter_read_only", Message(
                    "Параметр доступен только для чтения.",
                    "The parameter is read-only.")));
            else if (parameter.StorageType != StorageType.String)
                target.Issues.Add(new OperationPreflightIssue("parameter_not_text", Message(
                    "Параметр не является строковым.",
                    "The parameter is not a text parameter.")));
            else if (SafeFlag(() => !parameter.UserModifiable))
                target.Issues.Add(new OperationPreflightIssue("parameter_not_user_modifiable", Message(
                    "Параметр недоступен для изменения пользователем.",
                    "The parameter is not user-modifiable.")));

            targets.Add(target);
        }

        return new OperationPreflightReport
        {
            Policy = OperationPreflightPolicies.Normalize(input.ConflictPolicy),
            Targets = targets
        };
    }

    public object? CaptureBaseline(SetTextParameterInput input, RevitOperationContext context)
    {
        var document = context.RequireDocument();
        var excluded = Excluded(input);
        var baseline = new ParameterBaseline();
        foreach (var rawId in input.ElementIds)
        {
            ElementId id;
            try { id = RevitIdCompat.FromInt64(rawId); }
            catch (ArgumentOutOfRangeException) { continue; }
            Element? element = null;
            try { element = document.GetElement(id); } catch { }
            var stableId = TargetStableId(element, rawId);
            if (excluded.Contains(stableId)) continue;
            if (context.Call.PreflightReport is { } preflight && preflight.IsBlocked(stableId)) continue;

            var item = new ParameterBaselineTarget
            {
                RawId = rawId,
                StableId = stableId,
                UniqueId = element?.UniqueId
            };
            if (element is not null)
            {
                item.Existed = true;
                var parameter = FindParameter(element, input.ParameterName.Trim());
                if (parameter is not null)
                {
                    item.ParameterExisted = true;
                    item.StorageType = parameter.StorageType.ToString();
                    item.IsReadOnly = parameter.IsReadOnly;
                    item.UserModifiable = SafeFlag(() => parameter.UserModifiable);
                    if (parameter.StorageType == StorageType.String)
                        item.BeforeValue = parameter.AsString() ?? string.Empty;
                }
            }
            baseline.Targets.Add(item);
        }
        return baseline;
    }

    public OperationChangeSet DescribeChanges(
        SetTextParameterInput input,
        object? baseline,
        SetTextParameterResult result,
        RevitOperationContext context)
    {
        var changeSet = new OperationChangeSet();
        foreach (var change in result.Changes)
        {
            OperationChangeKind kind;
            if (change.Outcome == TextParameterOutcome.Changed) kind = OperationChangeKind.Changed;
            else if (change.Outcome == TextParameterOutcome.Skipped) kind = OperationChangeKind.Skipped;
            else continue; // unchanged values are not proposed model edits

            changeSet.Changes.Add(new OperationChange
            {
                Kind = kind,
                StableId = string.IsNullOrEmpty(change.UniqueId) ? "missing:" + change.ElementId : change.UniqueId,
                DisplayId = change.ElementId.ToString(CultureInfo.InvariantCulture),
                TargetType = "text_parameter",
                TargetName = change.ParameterName,
                Before = change.OldValue,
                Proposed = change.NewValue,
                Reason = change.Reason
            });
        }
        changeSet.Coverage = OperationChangeCoverage.Partial;
        changeSet.Limitations.Add(Message(
            "Перечислены только прямые изменения текстовых параметров; геометрия и зависимые элементы не оцениваются.",
            "Only direct text-parameter edits are listed; geometry and dependent elements are not evaluated."));
        return changeSet;
    }

    public OperationFreshness CheckFreshness(SetTextParameterInput input, object? baseline, RevitOperationContext context)
    {
        if (baseline is not ParameterBaseline saved) return OperationFreshness.Fresh;
        var document = context.RequireDocument();
        var mismatches = new List<OperationStaleTarget>();
        foreach (var item in saved.Targets)
        {
            ElementId id;
            try { id = RevitIdCompat.FromInt64(item.RawId); }
            catch (ArgumentOutOfRangeException)
            {
                mismatches.Add(new OperationStaleTarget(item.StableId, "invalid_element_id"));
                continue;
            }
            Element? element = null;
            try { element = document.GetElement(id); } catch { }

            if (!item.Existed)
            {
                if (element is not null) mismatches.Add(new OperationStaleTarget(item.StableId, "target_set_changed"));
                continue;
            }
            if (element is null)
            {
                mismatches.Add(new OperationStaleTarget(item.StableId, "element_deleted"));
                continue;
            }
            if (!string.Equals(element.UniqueId, item.UniqueId, StringComparison.Ordinal))
            {
                mismatches.Add(new OperationStaleTarget(item.StableId, "target_set_changed"));
                continue;
            }

            var parameter = FindParameter(element, input.ParameterName.Trim());
            if (item.ParameterExisted)
            {
                if (parameter is null)
                {
                    mismatches.Add(new OperationStaleTarget(item.StableId, "parameter_removed"));
                    continue;
                }
                if (parameter.IsReadOnly != item.IsReadOnly || parameter.StorageType.ToString() != item.StorageType
                    || SafeFlag(() => parameter.UserModifiable) != item.UserModifiable)
                {
                    mismatches.Add(new OperationStaleTarget(item.StableId, "parameter_editability_changed"));
                    continue;
                }
                if (parameter.StorageType == StorageType.String
                    && !string.Equals(parameter.AsString() ?? string.Empty, item.BeforeValue ?? string.Empty, StringComparison.Ordinal))
                    mismatches.Add(new OperationStaleTarget(item.StableId, "value_changed"));
            }
            else if (parameter is not null)
            {
                mismatches.Add(new OperationStaleTarget(item.StableId, "parameter_added"));
            }
        }
        return mismatches.Count == 0 ? OperationFreshness.Fresh : OperationFreshness.Stale(mismatches);
    }

    public SetTextParameterInput WithExcludedTargets(
        SetTextParameterInput input,
        IReadOnlyCollection<string> stableTargetIds)
    {
        var excluded = new HashSet<string>(input.ExcludedUniqueIds ?? Array.Empty<string>(), StringComparer.Ordinal);
        foreach (var id in stableTargetIds)
            if (!string.IsNullOrWhiteSpace(id)) excluded.Add(id);
        return new SetTextParameterInput
        {
            ElementIds = (long[])input.ElementIds.Clone(),
            ParameterName = input.ParameterName,
            Value = input.Value,
            ConflictPolicy = input.ConflictPolicy,
            ExcludedUniqueIds = excluded.ToArray()
        };
    }

    public SetTextParameterResult Execute(SetTextParameterInput input, RevitOperationContext context)
    {
        var document = context.RequireDocument();
        var name = input.ParameterName.Trim();
        var value = input.Value;
        var excluded = Excluded(input);
        var blocked = new Dictionary<string, string>(StringComparer.Ordinal);
        if (context.Call.PreflightReport is { } preflight)
        {
            foreach (var target in preflight.Targets)
                if (target.IsBlocked) blocked[target.StableId] = target.Issues[0].Code;
        }

        var result = new SetTextParameterResult();
        var changes = new List<TextParameterChange>(input.ElementIds.Length);
        var processed = 0;
        var total = input.ElementIds.Length;

        foreach (var rawId in input.ElementIds)
        {
            context.ThrowIfCancellationRequested();
            ElementId id;
            try
            {
                id = RevitIdCompat.FromInt64(rawId);
            }
            catch (ArgumentOutOfRangeException)
            {
                throw new OperationException(
                    OperationErrorCodes.InvalidArguments,
                    Message("ID " + rawId.ToString(CultureInfo.InvariantCulture) + " не поддерживается этой версией Revit.",
                        "Element id " + rawId.ToString(CultureInfo.InvariantCulture) + " is not supported by this Revit version."));
            }

            Element? element;
            try
            {
                element = document.GetElement(id);
            }
            catch
            {
                element = null;
            }

            var stableId = TargetStableId(element, rawId);
            processed++;
            if (excluded.Contains(stableId))
            {
                context.Report(Message(
                    string.Format(CultureInfo.InvariantCulture, "Пропущено исключённых: {0} из {1}", processed, total),
                    string.Format(CultureInfo.InvariantCulture, "Processed {0} of {1} (exclusions skipped)", processed, total)), processed, total);
                continue;
            }

            var change = new TextParameterChange
            {
                ElementId = rawId,
                UniqueId = element?.UniqueId ?? string.Empty,
                ElementLabel = Label(element, rawId),
                ParameterName = name
            };

            if (element is null)
            {
                change.Reason = blocked.TryGetValue(stableId, out var blockedMissing) ? blockedMissing : TextParameterReason.NotFound;
            }
            else if (blocked.TryGetValue(stableId, out var blockedReason))
            {
                change.Reason = blockedReason;
            }
            else
            {
                var parameter = FindParameter(element, name);
                if (parameter is null)
                {
                    change.Reason = TextParameterReason.ParameterNotFound;
                }
                else if (parameter.IsReadOnly)
                {
                    change.Reason = TextParameterReason.ReadOnly;
                }
                else if (parameter.StorageType != StorageType.String)
                {
                    change.Reason = TextParameterReason.NotText;
                }
                else
                {
                    var oldValue = parameter.AsString() ?? string.Empty;
                    change.OldValue = oldValue;
                    if (string.Equals(oldValue, value, StringComparison.Ordinal))
                    {
                        change.Outcome = TextParameterOutcome.Unchanged;
                        change.NewValue = value;
                    }
                    else
                    {
                        try
                        {
                            if (parameter.Set(value))
                            {
                                change.Outcome = TextParameterOutcome.Changed;
                                change.NewValue = value;
                            }
                            else
                            {
                                change.Reason = TextParameterReason.SetRejected;
                            }
                        }
                        catch
                        {
                            change.Reason = TextParameterReason.SetFailed;
                        }
                    }
                }
            }

            changes.Add(change);
            context.Report(Message(
                string.Format(CultureInfo.InvariantCulture, "Обработано {0} из {1}", processed, total),
                string.Format(CultureInfo.InvariantCulture, "Processed {0} of {1}", processed, total)), processed, total);
        }

        result.Requested = changes.Count;
        result.Changes = changes;
        result.Changed = changes.Count(item => item.Outcome == TextParameterOutcome.Changed);
        result.Unchanged = changes.Count(item => item.Outcome == TextParameterOutcome.Unchanged);
        result.Skipped = changes.Count(item => item.Outcome == TextParameterOutcome.Skipped);
        return result;
    }

    public OperationVerification Verify(
        SetTextParameterInput input,
        SetTextParameterResult result,
        RevitOperationContext context)
    {
        var document = context.RequireDocument();
        var expected = result.Changes.Where(item => item.Outcome == TextParameterOutcome.Changed).ToList();
        if (expected.Count == 0)
        {
            return OperationVerification.Pass(
                Message("Изменений не требовалось.", "No changes were required."),
                new JsonObject { ["expectedChanges"] = 0, ["verified"] = 0, ["mismatches"] = 0 });
        }

        var mismatches = new List<string>();
        var verified = 0;
        foreach (var change in expected)
        {
            context.ThrowIfCancellationRequested();
            Element? element = null;
            try
            {
                element = document.GetElement(RevitIdCompat.FromInt64(change.ElementId));
            }
            catch
            {
            }

            var parameter = element is null ? null : FindParameter(element, input.ParameterName.Trim());
            var actual = parameter?.StorageType == StorageType.String ? parameter.AsString() ?? string.Empty : null;
            if (string.Equals(actual, input.Value, StringComparison.Ordinal))
            {
                verified++;
            }
            else
            {
                mismatches.Add(change.ElementId.ToString(CultureInfo.InvariantCulture));
            }
        }

        var observed = new JsonObject
        {
            ["expectedChanges"] = expected.Count,
            ["verified"] = verified,
            ["mismatches"] = mismatches.Count
        };
        if (mismatches.Count > 0)
        {
            return OperationVerification.Fail(
                Message("Не совпали значения после фиксации: элементы " + string.Join(", ", mismatches.Take(10)) + ".",
                    "Values after commit did not match for element(s): " + string.Join(", ", mismatches.Take(10)) + "."),
                observed);
        }

        return OperationVerification.Pass(
            Message("Значения подтверждены чтением после фиксации.", "Values were verified by reading them back after commit."),
            observed);
    }

    private static OperationPreflightTarget BlockedTarget(string stableId, long rawId, string label, string code)
        => new()
        {
            StableId = stableId,
            DisplayId = rawId.ToString(CultureInfo.InvariantCulture),
            Label = label,
            Issues = { new OperationPreflightIssue(code) }
        };

    private static HashSet<string> Excluded(SetTextParameterInput input)
        => new(input.ExcludedUniqueIds ?? Array.Empty<string>(), StringComparer.Ordinal);

    private static string TargetStableId(Element? element, long rawId)
        => element is null || string.IsNullOrEmpty(element.UniqueId)
            ? "missing:" + rawId.ToString(CultureInfo.InvariantCulture)
            : element.UniqueId;

    private static string Label(Element? element, long id)
    {
        if (element is not null)
        {
            try
            {
                var name = element.Name;
                if (!string.IsNullOrWhiteSpace(name)) return name;
            }
            catch
            {
            }
        }
        return "Element " + id.ToString(CultureInfo.InvariantCulture);
    }

    private static Parameter? FindParameter(Element element, string name)
    {
        if (string.Equals(name, "Mark", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                var mark = element.get_Parameter(BuiltInParameter.ALL_MODEL_MARK);
                if (mark is not null) return mark;
            }
            catch
            {
            }
        }

        foreach (Parameter parameter in element.Parameters)
        {
            try
            {
                if (string.Equals(parameter.Definition?.Name, name, StringComparison.OrdinalIgnoreCase))
                    return parameter;
            }
            catch
            {
                // One unreadable definition must not hide another matching parameter.
            }
        }
        return null;
    }

    private static bool SafeFlag(Func<bool> read)
    {
        try { return read(); } catch { return false; }
    }

    private string Message(string russian, string english) => _russian ? russian : english;

    private sealed class ParameterBaseline
    {
        public List<ParameterBaselineTarget> Targets { get; } = new();
    }

    private sealed class ParameterBaselineTarget
    {
        public long RawId { get; set; }
        public string StableId { get; set; } = string.Empty;
        public string? UniqueId { get; set; }
        public bool Existed { get; set; }
        public bool ParameterExisted { get; set; }
        public string? BeforeValue { get; set; }
        public string? StorageType { get; set; }
        public bool IsReadOnly { get; set; }
        public bool UserModifiable { get; set; }
    }
}
