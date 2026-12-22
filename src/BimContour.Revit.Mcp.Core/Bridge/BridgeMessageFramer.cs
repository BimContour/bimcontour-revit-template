using System;
using System.Text;

namespace BimContour.Revit.Mcp.Core.Bridge;

/// <summary>
///     Incremental framing of the bridge transport: bytes are appended as they arrive and complete
///     JSON values are dequeued without rescanning what was already scanned.
/// </summary>
/// <remarks>
///     <para>
///         A single read may contain several messages or only half of one, and a JSON object may contain
///         any UTF-8 text (code snippets, Russian or Chinese strings), so the scanner walks structural
///         ASCII bytes and decodes the message only after its closing brace. Splitting a UTF-8 character
///         across two reads therefore cannot corrupt the payload.
///     </para>
///     <para>
///         Unlike a rescan-everything approach, the depth/quote/escape state and the scan position
///         survive between <see cref="Append" /> calls: a multi-megabyte response is scanned once, not
///         once per 8 KB read.
///     </para>
/// </remarks>
public sealed class BridgeMessageFramer
{
    private readonly int _maxMessageBytes;
    private byte[] _buffer = new byte[8192];
    private int _length;
    private int _scan;
    private int _messageStart;
    private int _depth;
    private bool _inString;
    private bool _escaped;
    private bool _started;

    /// <summary>Creates the framer.</summary>
    /// <param name="maxMessageBytes">The hard cap for a single buffered message.</param>
    public BridgeMessageFramer(int maxMessageBytes = BridgeProtocol.MaxMessageBytes)
    {
        if (maxMessageBytes <= 0) throw new ArgumentOutOfRangeException(nameof(maxMessageBytes));
        _maxMessageBytes = maxMessageBytes;
    }

    /// <summary>How many bytes are buffered but not yet dequeued.</summary>
    public int BufferedBytes => _length;

    /// <summary>The hard cap for a single buffered message.</summary>
    public int MaxMessageBytes => _maxMessageBytes;

    /// <summary>Whether the buffer holds more than <see cref="MaxMessageBytes" />; the caller must reject the connection.</summary>
    public bool IsOverflowed => _length > _maxMessageBytes;

    /// <summary>Appends a freshly read chunk to the unprocessed bytes.</summary>
    /// <param name="chunk">The read buffer.</param>
    /// <param name="count">How many bytes of the buffer are valid.</param>
    public void Append(byte[] chunk, int count)
    {
        if (chunk is null) throw new ArgumentNullException(nameof(chunk));
        if (count < 0 || count > chunk.Length) throw new ArgumentOutOfRangeException(nameof(count));

        EnsureCapacity(_length + count);
        Buffer.BlockCopy(chunk, 0, _buffer, _length, count);
        _length += count;
    }

    /// <summary>
    ///     Extracts the first complete JSON value (object or array) from the buffer.
    /// </summary>
    /// <param name="message">The decoded message, or <see langword="null" /> when nothing was extracted.</param>
    /// <returns>
    ///     <see langword="false" /> when the buffer holds only whitespace or an incomplete value yet;
    ///     <see langword="true" /> when a message was extracted or the buffer has to be rejected.
    /// </returns>
    public bool TryDequeue(out string? message)
    {
        message = null;

        if (!_started)
        {
            while (_scan < _length && BridgeProtocol.IsJsonWhitespace(_buffer[_scan])) _scan++;

            if (_scan >= _length)
            {
                Reset();
                return false;
            }

            // Not an object/array: hand the whole buffer to the parser so it reports a parse error
            // instead of looping on an incomplete value forever.
            if (_buffer[_scan] != (byte)'{' && _buffer[_scan] != (byte)'[')
            {
                message = Encoding.UTF8.GetString(_buffer, 0, _length);
                Reset();
                return true;
            }

            _started = true;
            _messageStart = _scan;
            _depth = 0;
        }

        while (_scan < _length)
        {
            var current = _buffer[_scan];

            if (_inString)
            {
                if (_escaped) _escaped = false;
                else if (current == (byte)'\\') _escaped = true;
                else if (current == (byte)'"') _inString = false;
                _scan++;
                continue;
            }

            if (current == (byte)'"')
            {
                _inString = true;
                _scan++;
                continue;
            }

            if (current == (byte)'{' || current == (byte)'[')
            {
                _depth++;
                _scan++;
                continue;
            }

            if (current != (byte)'}' && current != (byte)']')
            {
                _scan++;
                continue;
            }

            _depth--;
            if (_depth == 0)
            {
                message = Encoding.UTF8.GetString(_buffer, _messageStart, _scan - _messageStart + 1);
                Consume(_scan + 1);
                return true;
            }

            if (_depth < 0)
            {
                // Unbalanced closer: the whole buffer is invalid input.
                message = Encoding.UTF8.GetString(_buffer, 0, _length);
                Reset();
                return true;
            }

            _scan++;
        }

        return false;
    }

    /// <summary>Drops everything buffered; used when a message exceeds the cap.</summary>
    public void Reset()
    {
        _length = 0;
        _scan = 0;
        _messageStart = 0;
        _depth = 0;
        _inString = false;
        _escaped = false;
        _started = false;
    }

    private void Consume(int count)
    {
        var remaining = _length - count;
        if (remaining > 0) Buffer.BlockCopy(_buffer, count, _buffer, 0, remaining);

        _length = remaining;
        _scan = 0;
        _messageStart = 0;
        _depth = 0;
        _inString = false;
        _escaped = false;
        _started = false;
    }

    private void EnsureCapacity(int required)
    {
        if (required <= _buffer.Length) return;

        var capacity = _buffer.Length;
        while (capacity < required) capacity *= 2;
        Array.Resize(ref _buffer, capacity);
    }
}
