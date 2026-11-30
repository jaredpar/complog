using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Basic.CompilerLog.Util;

namespace Basic.CompilerLog.UnitTests;

[TestClass]
public class PolyfillTests
{
    [TestMethod]
    public void ReadExactlyTooMany()
    {
        using var stream = new MemoryStream();
        stream.Write([1, 2, 3], 0, 3);

        byte[] buffer = new byte[10];
        Assert.ThrowsExactly<EndOfStreamException>(() => stream.ReadExactly(buffer.AsSpan()));
    }

    [TestMethod]
    public void WriteSimple()
    {
        var writer = new StringWriter();
        ReadOnlySpan<char> span = "hello".AsSpan();
        writer.Write(span);
        Assert.AreEqual("hello", writer.ToString());
    }

    [TestMethod]
    public void WriteLineSimple()
    {
        var writer = new StringWriter();
        ReadOnlySpan<char> span = "hello".AsSpan();
        writer.WriteLine(span);
        Assert.AreEqual("hello" + Environment.NewLine, writer.ToString());
    }

    [TestMethod]
    public void ContainsCharSimple()
    {
        var span = "test".AsSpan();
        Assert.IsTrue(span.Contains('e'));
        Assert.IsFalse(span.Contains('f'));
    }

    [TestMethod]
    public void GetByteCountEmpty()
    {
        Assert.AreEqual(0, TestBase.DefaultEncoding.GetByteCount(ReadOnlySpan<char>.Empty));
        Assert.AreEqual(0, TestBase.DefaultEncoding.GetByteCount((ReadOnlySpan<char>)default));
    }

    [TestMethod]
    public void GetBytesCountEmpty()
    {
        var buffer = new byte[10];
        Assert.AreEqual(0, TestBase.DefaultEncoding.GetBytes(ReadOnlySpan<char>.Empty, buffer.AsSpan()));
        Assert.ThrowsExactly<ArgumentException>(() => TestBase.DefaultEncoding.GetBytes("hello".AsSpan(), buffer.AsSpan(0, 0)));
    }

    [TestMethod]
    public void ConcatTwoSpans()
    {
        ReadOnlySpan<char> span1 = "hello".AsSpan();
        ReadOnlySpan<char> span2 = " world".AsSpan();
        var result = string.Concat(span1, span2);
        Assert.AreEqual("hello world", result);
    }

    [TestMethod]
    public void ConcatTwoSpansEmpty()
    {
        ReadOnlySpan<char> span1 = ReadOnlySpan<char>.Empty;
        ReadOnlySpan<char> span2 = ReadOnlySpan<char>.Empty;
        var result = string.Concat(span1, span2);
        Assert.AreEqual("", result);
    }

    [TestMethod]
    public void ConcatThreeSpans()
    {
        ReadOnlySpan<char> span1 = "hello".AsSpan();
        ReadOnlySpan<char> span2 = " ".AsSpan();
        ReadOnlySpan<char> span3 = "world".AsSpan();
        var result = string.Concat(span1, span2, span3);
        Assert.AreEqual("hello world", result);
    }

    [TestMethod]
    public void ConcatThreeSpansWithEmpty()
    {
        ReadOnlySpan<char> span1 = "foo".AsSpan();
        ReadOnlySpan<char> span2 = ReadOnlySpan<char>.Empty;
        ReadOnlySpan<char> span3 = "bar".AsSpan();
        var result = string.Concat(span1, span2, span3);
        Assert.AreEqual("foobar", result);
    }

    [TestMethod]
    public void ConcatThreeSpansAllEmpty()
    {
        ReadOnlySpan<char> span1 = ReadOnlySpan<char>.Empty;
        ReadOnlySpan<char> span2 = ReadOnlySpan<char>.Empty;
        ReadOnlySpan<char> span3 = ReadOnlySpan<char>.Empty;
        var result = string.Concat(span1, span2, span3);
        Assert.AreEqual("", result);
    }
}
