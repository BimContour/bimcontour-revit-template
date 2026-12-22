using System.Text;
using BimContour.Revit.Mcp.Core.Bridge;

namespace BimContour.Revit.Mcp.Core.Tests;

/// <summary>
///     Framing tests: the bridge is fed by TCP reads of arbitrary size, so the scanner has to survive
///     split messages, several messages in one read and multi-byte UTF-8 split across reads — and it
///     must not rescan what it already saw (the state lives in the framer between appends).
/// </summary>
public sealed class BridgeProtocolTests
{
    [Test]
    public async Task SingleObject_IsExtractedCompletely()
    {
        var framer = new BridgeMessageFramer();
        framer.Append(Bytes("{\"jsonrpc\":\"2.0\",\"method\":\"ping\",\"id\":\"1\"}"), Bytes("{\"jsonrpc\":\"2.0\",\"method\":\"ping\",\"id\":\"1\"}").Length);

        await Assert.That(framer.TryDequeue(out var message)).IsTrue();
        await Assert.That(message).IsEqualTo("{\"jsonrpc\":\"2.0\",\"method\":\"ping\",\"id\":\"1\"}");
        await Assert.That(framer.BufferedBytes).IsEqualTo(0);
    }

    [Test]
    public async Task TwoMessagesInOneRead_AreExtractedOneByOne()
    {
        var framer = new BridgeMessageFramer();
        var chunk = Bytes("{\"id\":1}{\"id\":2}");
        framer.Append(chunk, chunk.Length);

        await Assert.That(framer.TryDequeue(out var first)).IsTrue();
        await Assert.That(first).IsEqualTo("{\"id\":1}");

        await Assert.That(framer.TryDequeue(out var second)).IsTrue();
        await Assert.That(second).IsEqualTo("{\"id\":2}");
        await Assert.That(framer.BufferedBytes).IsEqualTo(0);
    }

    [Test]
    public async Task WhitespaceBetweenMessages_IsIgnored()
    {
        var framer = new BridgeMessageFramer();
        var chunk = Bytes("  \r\n{\"id\":1}\n\t {\"id\":2}  ");
        framer.Append(chunk, chunk.Length);

        await Assert.That(framer.TryDequeue(out var first)).IsTrue();
        await Assert.That(first).IsEqualTo("{\"id\":1}");

        await Assert.That(framer.TryDequeue(out var second)).IsTrue();
        await Assert.That(second).IsEqualTo("{\"id\":2}");
    }

    [Test]
    public async Task IncompleteObject_IsBufferedUntilTheClosingBrace()
    {
        var full = Bytes("{\"id\":\"abc\",\"result\":42}");
        var split = 12;

        var framer = new BridgeMessageFramer();
        framer.Append(full, split);
        await Assert.That(framer.TryDequeue(out var nothing)).IsFalse();
        await Assert.That(nothing).IsNull();

        framer.Append(full[split..], full.Length - split);
        await Assert.That(framer.TryDequeue(out var message)).IsTrue();
        await Assert.That(message).IsEqualTo("{\"id\":\"abc\",\"result\":42}");
    }

    [Test]
    public async Task Utf8CharacterSplitAcrossReads_IsNotCorrupted()
    {
        // "Привет" — the Cyrillic code points are two-byte sequences; split the payload in the
        // middle of one of them, exactly as a TCP read may.
        var full = Bytes("{\"text\":\"Привет\"}");
        var split = 12;

        var framer = new BridgeMessageFramer();
        framer.Append(full, split);
        await Assert.That(framer.TryDequeue(out _)).IsFalse();

        framer.Append(full[split..], full.Length - split);
        await Assert.That(framer.TryDequeue(out var message)).IsTrue();
        await Assert.That(message).IsEqualTo("{\"text\":\"Привет\"}");
    }

    [Test]
    public async Task BracesAndQuotesInsideStrings_DoNotBreakTheScan()
    {
        var framer = new BridgeMessageFramer();
        var chunk = Bytes("{\"code\":\"if (x) { Console.Write(\\\"}\\\"); }\"}");
        framer.Append(chunk, chunk.Length);

        await Assert.That(framer.TryDequeue(out var message)).IsTrue();
        await Assert.That(message).IsEqualTo("{\"code\":\"if (x) { Console.Write(\\\"}\\\"); }\"}");
    }

    [Test]
    public async Task BatchArray_IsExtractedAsOneMessage()
    {
        var framer = new BridgeMessageFramer();
        var chunk = Bytes("[{\"id\":1},{\"id\":2}]");
        framer.Append(chunk, chunk.Length);

        await Assert.That(framer.TryDequeue(out var message)).IsTrue();
        await Assert.That(message).IsEqualTo("[{\"id\":1},{\"id\":2}]");
    }

    [Test]
    public async Task NonObjectPayload_IsReturnedWholeForAParseError()
    {
        var framer = new BridgeMessageFramer();
        var chunk = Bytes("not json");
        framer.Append(chunk, chunk.Length);

        await Assert.That(framer.TryDequeue(out var message)).IsTrue();
        await Assert.That(message).IsEqualTo("not json");
        await Assert.That(framer.BufferedBytes).IsEqualTo(0);
    }

    [Test]
    public async Task StrayCloserAfterACompleteObject_IsLeftForTheNextMessage()
    {
        var framer = new BridgeMessageFramer();
        var chunk = Bytes("{\"id\":1}}{");
        framer.Append(chunk, chunk.Length);

        await Assert.That(framer.TryDequeue(out var message)).IsTrue();
        await Assert.That(message).IsEqualTo("{\"id\":1}");

        // The stray closer starts the next value: hand it to the parser as-is for a parse error.
        await Assert.That(framer.TryDequeue(out var stray)).IsTrue();
        await Assert.That(stray).IsEqualTo("}{");
        await Assert.That(framer.BufferedBytes).IsEqualTo(0);
    }

    [Test]
    public async Task LargeMessageFedOneByteAtATime_IsAssembled()
    {
        var payload = new string('x', 512 * 1024);
        var full = Bytes("{\"data\":\"" + payload + "\"}");

        var framer = new BridgeMessageFramer();
        for (var index = 0; index < full.Length; index += 997)
        {
            var count = Math.Min(997, full.Length - index);
            framer.Append(full[index..(index + count)], count);

            // The last chunk closes the message; every earlier one must still be incomplete.
            if (index + count < full.Length)
                await Assert.That(framer.TryDequeue(out _)).IsFalse();
        }

        await Assert.That(framer.TryDequeue(out var message)).IsTrue();
        await Assert.That(message).IsEqualTo("{\"data\":\"" + payload + "\"}");
        await Assert.That(framer.BufferedBytes).IsEqualTo(0);
    }

    [Test]
    public async Task PartialSecondMessageStaysBuffered()
    {
        var first = Bytes("{\"id\":1}");
        var second = Bytes("{\"id\":2}");
        var framer = new BridgeMessageFramer();

        var chunk = new byte[first.Length + 5];
        Buffer.BlockCopy(first, 0, chunk, 0, first.Length);
        Buffer.BlockCopy(second, 0, chunk, first.Length, 5);
        framer.Append(chunk, chunk.Length);

        await Assert.That(framer.TryDequeue(out var message)).IsTrue();
        await Assert.That(message).IsEqualTo("{\"id\":1}");
        await Assert.That(framer.TryDequeue(out _)).IsFalse();

        framer.Append(second[5..], second.Length - 5);
        await Assert.That(framer.TryDequeue(out var rest)).IsTrue();
        await Assert.That(rest).IsEqualTo("{\"id\":2}");
    }

    [Test]
    public async Task OverflowIsReportedAndResetClearsTheBuffer()
    {
        var framer = new BridgeMessageFramer(maxMessageBytes: 8);
        var chunk = Bytes("{\"id\":12345}");
        framer.Append(chunk, chunk.Length);

        await Assert.That(framer.IsOverflowed).IsTrue();

        framer.Reset();
        await Assert.That(framer.IsOverflowed).IsFalse();
        await Assert.That(framer.BufferedBytes).IsEqualTo(0);
    }

    private static byte[] Bytes(string value) => Encoding.UTF8.GetBytes(value);
}
