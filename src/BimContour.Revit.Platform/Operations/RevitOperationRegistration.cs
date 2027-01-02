using System;
using System.Collections.Generic;
using BimContour.Revit.Operations.Core;

namespace BimContour.Revit.Operations;

/// <summary>Adapts a typed Revit operation to the stable type-erased registration used by the shared policy.</summary>
public static class RevitOperationRegistration
{
    /// <summary>Creates the shared registration. MCP exposure is private unless explicitly requested.</summary>
    public static OperationRegistration Create<TInput, TResult>(
        IRevitOperation<TInput, TResult> operation,
        OperationRegistrationOptions? options = null)
    {
        if (operation is null) throw new ArgumentNullException(nameof(operation));
        return OperationRegistration.Create(new Adapter<TInput, TResult>(operation), options);
    }

    private sealed class Adapter<TInput, TResult> :
        IOperation<TInput, TResult>,
        IVerifiableOperation<TInput, TResult>,
        IOperationPreview<TInput, TResult>,
        IPreflightOperation<TInput>,
        IExcludableOperation<TInput>,
        IOperationCapabilities
    {
        private readonly IRevitOperation<TInput, TResult> _operation;

        public Adapter(IRevitOperation<TInput, TResult> operation) => _operation = operation;

        public OperationMetadata Metadata => _operation.Metadata;

        private bool HasPreview => _operation is IRevitPreviewOperation<TInput, TResult>;
        private bool HasPreflight => _operation is IRevitPreflightOperation<TInput>;
        private bool HasExclusions => _operation is IRevitExcludableOperation<TInput>;

        public bool SupportsPreview => HasPreview;
        public bool SupportsPreflight => HasPreflight;
        public bool SupportsExclusions => HasExclusions;

        public OperationValidationResult Validate(TInput input, OperationValidationContext context)
            => _operation.Validate(input, context);

        public TResult Execute(TInput input, OperationCallContext context)
        {
            if (context.NativeContext is not RevitOperationContext revit)
                throw new InvalidOperationException("This operation requires the Revit runtime adapter.");
            return _operation.Execute(input, revit);
        }

        public OperationVerification Verify(TInput input, TResult result, OperationCallContext context)
        {
            if (_operation is not IVerifiableRevitOperation<TInput, TResult> verifiable)
                return OperationVerification.NotSupported();
            if (context.NativeContext is not RevitOperationContext revit)
                return OperationVerification.Skip("The Revit context is not available for read-back.");
            return verifiable.Verify(input, result, revit);
        }

        public object? CaptureBaseline(TInput input, OperationCallContext context)
        {
            if (_operation is not IRevitPreviewOperation<TInput, TResult> preview)
                throw new InvalidOperationException("The operation does not support preview baselines.");
            return preview.CaptureBaseline(input, RequireRevit(context));
        }

        public OperationChangeSet DescribeChanges(TInput input, object? baseline, TResult result, OperationCallContext context)
        {
            if (_operation is not IRevitPreviewOperation<TInput, TResult> preview)
                throw new InvalidOperationException("The operation does not support preview descriptions.");
            return preview.DescribeChanges(input, baseline, result, RequireRevit(context));
        }

        public OperationFreshness CheckFreshness(TInput input, object? baseline, OperationCallContext context)
        {
            if (_operation is not IRevitPreviewOperation<TInput, TResult> preview) return OperationFreshness.Fresh;
            return preview.CheckFreshness(input, baseline, RequireRevit(context));
        }

        public OperationPreflightReport Inspect(TInput input, OperationCallContext context)
        {
            if (_operation is not IRevitPreflightOperation<TInput> preflight)
                throw new InvalidOperationException("The operation does not support preflight.");
            return preflight.Inspect(input, RequireRevit(context));
        }

        public TInput WithExcludedTargets(TInput input, IReadOnlyCollection<string> stableTargetIds)
        {
            if (_operation is not IRevitExcludableOperation<TInput> excludable)
                throw new InvalidOperationException("The operation does not support exclusions.");
            return excludable.WithExcludedTargets(input, stableTargetIds);
        }

        private static RevitOperationContext RequireRevit(OperationCallContext context)
            => context.NativeContext as RevitOperationContext
               ?? throw new InvalidOperationException("This operation requires the Revit runtime adapter.");
    }
}
