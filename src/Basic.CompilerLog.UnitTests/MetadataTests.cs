using Basic.CompilerLog.Util;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Basic.CompilerLog.UnitTests;

[TestClass]
public sealed class MetadataTests
{
    private static Metadata Parse(string content)
    {
        using var reader = new StringReader(content);
        return Metadata.Read(reader);
    }

    [TestMethod]
    public void ParseVersion0()
    {
        var content = """
            count:50
            """;
        var metadata = Parse(content);
        Assert.AreEqual(0, metadata.MetadataVersion);
        Assert.AreEqual(50, metadata.Count);
        Assert.IsTrue(metadata.IsWindows);
    }

    [TestMethod]
    public void ParseVersion1()
    {
        var content = """
            version:1
            count:50
            windows:true
            """;
        var metadata = Parse(content);
        Assert.AreEqual(1, metadata.MetadataVersion);
        Assert.AreEqual(50, metadata.Count);
        Assert.IsTrue(metadata.IsWindows);
    }

    [TestMethod]
    public void ParseBadVersion()
    {
        var content = """
            version:true
            count:50
            windows:true
            """;
        Assert.ThrowsExactly<InvalidOperationException>(() => Parse(content));
    }

    [TestMethod]
    public void ParseBadCount()
    {
        var content = """
            version:1
            count:true
            windows:true
            """;
        Assert.ThrowsExactly<InvalidOperationException>(() => Parse(content));
    }

    [TestMethod]
    public void ParseBadFormat()
    {
        var content = """
            version
            """;
        Assert.ThrowsExactly<InvalidOperationException>(() => Parse(content));
    }
}
