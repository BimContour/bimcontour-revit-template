using System;

namespace BimContour.Revit.Ui.Services;

/// <summary>
///     Marks the column-width changes made by the shared platform itself — a restored width
///     (<see cref="ColumnWidthsPersistence" />) and the star-column freeze of the table template
///     (<see cref="Tables.LastColumnFill" />) — so <see cref="ColumnWidthsPersistence" /> persists
///     only the widths the user actually dragged.
/// </summary>
/// <remarks>
///     <see cref="System.Windows.Controls.DataGridColumn.Width" /> raises no public "the user resized
///     me" event, so the
///     persistence layer listens to the <c>Width</c> dependency property and needs a way to tell its
///     own writes apart from the user's drag. Platform code wraps its assignments in
///     <see cref="Suppress" />; everything outside a scope is treated as user intent.
/// </remarks>
internal static class ColumnWidthTracking
{
    private static int _suppressDepth;

    /// <summary>
    ///     Whether a platform write is in progress, so the width change must not be recorded as a
    ///     user-set width.
    /// </summary>
    internal static bool IsSuppressed => _suppressDepth > 0;

    /// <summary>
    ///     Suppresses width recording until the returned scope is disposed.
    /// </summary>
    internal static IDisposable Suppress() => new SuppressScope();

    private sealed class SuppressScope : IDisposable
    {
        private bool _disposed;

        public SuppressScope() => _suppressDepth++;

        public void Dispose()
        {
            if (_disposed) return;

            _disposed = true;
            _suppressDepth--;
        }
    }
}
