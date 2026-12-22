using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Reflection;

namespace BimContour.Revit.Ui.Tables;

/// <summary>
///     The value path of one filtered column: dot-separated property names, each optionally followed
///     by list subscripts, for example <c>Cells[0].DisplayText</c>. A column whose set is known only
///     at run time (a dynamic parameter column built in code) addresses its value through such a
///     path. A path without dots is the plain property name of an ordinary column. A malformed path
///     (an empty step, an unclosed or non-numeric subscript) reads as <see langword="null" /> for
///     every row instead of addressing the wrong value.
/// </summary>
internal sealed class FilterPath
{
    private static readonly ConcurrentDictionary<(Type Type, string Name), PropertyDescriptor?> Descriptors = new();

    private static readonly ConcurrentDictionary<Type, PropertyInfo?> Indexers = new();

    private readonly IReadOnlyList<Segment> _segments;
    private readonly bool _isValid;

    private FilterPath(IReadOnlyList<Segment> segments, bool isValid)
    {
        _segments = segments;
        _isValid = isValid;
    }

    /// <summary>Splits the path into the property and subscript steps.</summary>
    /// <param name="path">The property path of the column filter.</param>
    public static FilterPath Parse(string path)
    {
        var segments = new List<Segment>();
        foreach (var part in path.Split('.'))
        {
            var bracket = part.IndexOf('[');
            var name = bracket < 0 ? part : part.Substring(0, bracket);
            if (name.Length == 0 || name.IndexOf(']') >= 0) return Invalid();

            if (bracket < 0)
            {
                segments.Add(new Segment(name, Array.Empty<int>()));
                continue;
            }

            if (!TryParseSubscripts(part, bracket, out var indexes)) return Invalid();

            segments.Add(new Segment(name, indexes));
        }

        return new FilterPath(segments, true);
    }

    /// <summary>Reads the column's value from one row; a missing property or an out-of-range subscript reads as <see langword="null" />.</summary>
    /// <param name="item">The row of the table.</param>
    public object? Read(object item)
    {
        if (!_isValid) return null;

        object? current = item;
        foreach (var segment in _segments)
        {
            if (current is null) return null;

            current = ReadProperty(current, segment.Name);
            foreach (var index in segment.Indexes)
            {
                if (current is null) return null;

                current = ReadElement(current, index);
            }
        }

        return current;
    }

    private static FilterPath Invalid() => new(Array.Empty<Segment>(), false);

    private static bool TryParseSubscripts(string text, int start, out int[] indexes)
    {
        var parsed = new List<int>();
        var position = start;

        while (position < text.Length && text[position] == '[')
        {
            var close = text.IndexOf(']', position + 1);
            if (close < 0)
            {
                indexes = Array.Empty<int>();
                return false;
            }

            var number = text.Substring(position + 1, close - position - 1);
            if (!int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out var index))
            {
                indexes = Array.Empty<int>();
                return false;
            }

            parsed.Add(index);
            position = close + 1;
        }

        // Something other than the subscripts follows the last one: the step has no meaning.
        if (position != text.Length)
        {
            indexes = Array.Empty<int>();
            return false;
        }

        indexes = parsed.ToArray();
        return true;
    }

    private static object? ReadProperty(object item, string name)
    {
        var type = item.GetType();
        var descriptor = Descriptors.GetOrAdd(
            (type, name),
            key => TypeDescriptor.GetProperties(key.Type)[key.Name]);

        return descriptor?.GetValue(item);
    }

    private static object? ReadElement(object collection, int index)
    {
        switch (collection)
        {
            case Array array:
                return ReadArrayElement(array, index);
            case IList list:
                return index >= 0 && index < list.Count ? list[index] : null;
        }

        var indexer = Indexers.GetOrAdd(
            collection.GetType(),
            type => type.GetProperty(
                "Item",
                BindingFlags.Public | BindingFlags.Instance,
                binder: null,
                returnType: null,
                types: new[] { typeof(int) },
                modifiers: null));

        if (indexer is null) return null;

        try
        {
            return indexer.GetValue(collection, new object[] { index });
        }
        catch (TargetInvocationException)
        {
            return null;
        }
        catch (ArgumentException)
        {
            return null;
        }
        catch (IndexOutOfRangeException)
        {
            return null;
        }
    }

    /// <summary>
    ///     Reads one element of a one-dimensional array over its own bounds; a multidimensional array
    ///     has no single-element address, so the subscripts of any rank above one read as absent.
    /// </summary>
    private static object? ReadArrayElement(Array array, int index)
    {
        if (array.Rank != 1) return null;

        return index >= array.GetLowerBound(0) && index <= array.GetUpperBound(0)
            ? array.GetValue(index)
            : null;
    }

    /// <summary>One property name and the subscripts that follow it, e.g. <c>Cells[0]</c>.</summary>
    private readonly struct Segment
    {
        public Segment(string name, int[] indexes)
        {
            Name = name;
            Indexes = indexes;
        }

        public string Name { get; }

        public int[] Indexes { get; }
    }
}
