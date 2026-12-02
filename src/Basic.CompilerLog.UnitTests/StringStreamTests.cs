using System.Text;
using Basic.CompilerLog.Util;
using DotUtils.StreamUtils;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Basic.CompilerLog.UnitTests;

[TestClass]
public class StringStreamTests
{
    private static readonly Encoding[] Encodings =
    [
        Encoding.UTF8,
        Encoding.UTF32
    ];

    private void RoundTripByteByByte(string input)
    {
        foreach (var encoding in Encodings)
        {
            using var inputStream = new StringStream(input, encoding);
            using var memoryStream = new MemoryStream();
            while (inputStream.ReadByte() is int b && b != -1)
            {
                memoryStream.WriteByte((byte)b);
            }

            memoryStream.Position = 0;
            var actual = encoding.GetString(memoryStream.ToArray());
            Assert.AreEqual(input, actual);
        }
    }

    private void RoundTripCopy(string input)
    {
        foreach (var encoding in Encodings)
        {
            using var inputStream = new StringStream(input, encoding);
            using var memoryStream = new MemoryStream();
            inputStream.CopyTo(memoryStream);

            memoryStream.Position = 0;
            var actual = encoding.GetString(memoryStream.ToArray());
            Assert.AreEqual(input, actual);
        }
    }

    private void RoundTripReset(string input)
    {
        foreach (var encoding in Encodings)
        {
            using var inputStream = new StringStream(input, encoding);
            using var memoryStream = new MemoryStream();
            inputStream.Position = 0;
            memoryStream.Position = 0;
            inputStream.CopyTo(memoryStream);

            memoryStream.Position = 0;
            var actual = encoding.GetString(memoryStream.ToArray());
            Assert.AreEqual(input, actual);
        }
    }

    private void RoundTripAll(string input)
    {
        RoundTripByteByByte(input);
        RoundTripCopy(input);
        RoundTripReset(input);
    }

    [TestMethod]
    public void Behaviors()
    {
        var stream = new StringStream("hello", Encoding.UTF8);
        Assert.IsTrue(stream.CanRead);
        Assert.IsFalse(stream.CanWrite);
        Assert.IsFalse(stream.CanSeek);
        Assert.ThrowsExactly<NotSupportedException>(() => stream.Seek(0, SeekOrigin.Begin));
        Assert.ThrowsExactly<NotSupportedException>(() => stream.Write(Array.Empty<byte>(), 0, 0));
        Assert.ThrowsExactly<NotSupportedException>(() => stream.SetLength(1));
        stream.Flush(); // no-op
    }

    [TestMethod]
    public void PositionReset()
    {
        var stream = new StringStream("hello", Encoding.UTF8);
        var bytes1 = stream.ReadToEnd();
        stream.Position = 0;
        var bytes2 = stream.ReadToEnd();
        AssertEx.SequenceEqual(bytes1, bytes2);
    }

    [TestMethod]
    public void PositionSetToMiddle()
    {
        var stream = new StringStream("hello", Encoding.UTF8);
        var bytes1 = stream.ReadToEnd();
        stream.Position = 0;
        Assert.ThrowsExactly<NotSupportedException>(() => stream.Position = 1);
    }

    [TestMethod]
    [DataRow("Hello, world!")]
    [DataRow("")]
    [DataRow("lets try this value")]
    public void RoundTrip(string input) => RoundTripAll(input);

    [TestMethod]
    public void RoundTripGenerated()
    {
        RoundTripAll(new string('a', 1000));
        RoundTripAll(new string('a', 10_000));
    }

    [TestMethod]
    public void ReadEmpty()
    {
        var stream = new StringStream("hello world", Encoding.UTF8);
        Assert.AreEqual(0, stream.Read(Array.Empty<byte>(), 0, 0));
#if NET
        Assert.AreEqual(0, stream.Read(Array.Empty<byte>().AsSpan()));
#endif
    }
}