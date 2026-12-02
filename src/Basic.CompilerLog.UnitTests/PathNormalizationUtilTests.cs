
using System.Runtime.InteropServices;
using Basic.CompilerLog.Util;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Basic.CompilerLog.UnitTests;

[TestClass]
public sealed class PathNormalizationUtilTests
{
    [TestMethod]
    [DataRow(@"c:\", "/code/")]
    [DataRow(@"c:\\", "/code/")]
    [DataRow(@"c:\\\", "/code/")]
    [DataRow(@"c:\src\blah.cs", "/code/src/blah.cs")]
    [DataRow(@"c:\src\..\blah.cs", "/code/src/../blah.cs")]
    [DataRow(null, null)]
    public void WindowsToUnixNormalize(string? path, string? expected)
    {
        var actual = PathNormalizationUtil.WindowsToUnix.NormalizePath(path);
        Assert.AreEqual(expected, actual);
    }

    [TestMethod]
    [DataRow("/", @"c:\code\")]
    [DataRow("/example", @"c:\code\example")]
    [DataRow("/example/", @"c:\code\example\")]
    [DataRow("/example/blah.cs", @"c:\code\example\blah.cs")]
    [DataRow("/example/../blah.cs", @"c:\code\example\..\blah.cs")]
    [DataRow(null, null)]
    public void UnixToWindowsNormalize(string? path, string? expected)
    {
        var actual = PathNormalizationUtil.UnixToWindows.NormalizePath(path);
        Assert.AreEqual(expected, actual);
    }

    [TestMethod]
    [DataRow(@"c:\", true)]
    [DataRow(@"c:", true)]
    [DataRow(@"c:\\\", true)]
    [DataRow(@"c:\..\", true)]
    [DataRow(@"\..\", false)]
    [DataRow(@"example\blah.cs", false)]
    [DataRow(null, false)]
    public void WindowsIsRooted(string? path, bool expected)
    {
        Assert.AreEqual(expected, PathNormalizationUtil.WindowsToUnix.IsPathRooted(path));
    }

    [TestMethod]
    [DataRow(@"/", true)]
    [DataRow(@"/blah", true)]
    [DataRow(@"/code/blah.cs", true)]
    [DataRow(@"../", false)]
    [DataRow(@"example/blah.cs", false)]
    [DataRow(null, false)]
    public void UnixIsRooted(string? path, bool expected)
    {
        Assert.AreEqual(expected, PathNormalizationUtil.UnixToWindows.IsPathRooted(path));
    }

    [TestMethod]
    public void EmptyIsRooted()
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            Assert.IsTrue(PathNormalizationUtil.Empty.IsPathRooted(@"c:\"));
            Assert.IsTrue(PathNormalizationUtil.Empty.IsPathRooted(@"/"));
        }
        else
        {
            Assert.IsFalse(PathNormalizationUtil.Empty.IsPathRooted(@"c:\"));
            Assert.IsTrue(PathNormalizationUtil.Empty.IsPathRooted(@"/"));
        }
    }
}
