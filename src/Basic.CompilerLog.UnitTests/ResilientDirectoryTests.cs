using Basic.CompilerLog.Util;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Basic.CompilerLog.UnitTests;

[TestClass]
public sealed class ResilientDirectoryTests
{
    public static string RootPath = RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
        ? @"c:\"
        : "/";

    [TestMethod]
    public void GetNewFilePathFlatten1()
    {
        using var tempDir = new TempDir();
        var dir = new ResilientDirectory(tempDir.DirectoryPath, flatten: true);
        var path1 = dir.GetNewFilePath(Path.Combine(RootPath, "temp1", "resource.txt"));
        var path2 = dir.GetNewFilePath(Path.Combine(RootPath, "temp2", "resource.txt"));
        Assert.AreNotEqual(path1, path2);
        Assert.AreEqual(Path.Combine(tempDir.DirectoryPath, "resource.txt"), path1);
        Assert.AreEqual("resource.txt", Path.GetFileName(path2));
    }

    [TestMethod]
    public void GetNewFilePathFlatten2()
    {
        using var tempDir = new TempDir();
        var dir = new ResilientDirectory(tempDir.DirectoryPath, flatten: true);
        Assert.IsTrue(dir.Flatten);
        var originalPath = Path.Combine(RootPath, "temp", "resource.txt");
        var path1 = dir.GetNewFilePath(originalPath);
        var path2 = dir.GetNewFilePath(originalPath);
        Assert.AreEqual(path1, path2);
        Assert.AreEqual(Path.Combine(tempDir.DirectoryPath, "resource.txt"), path1);
    }

    [TestMethod]
    public void GetNewFilePath1()
    {
        using var tempDir = new TempDir();
        var dir = new ResilientDirectory(tempDir.DirectoryPath, flatten: false);
        var path1 = dir.GetNewFilePath(Path.Combine(RootPath, "temp1", "resource.txt"));
        var path2 = dir.GetNewFilePath(Path.Combine(RootPath, "temp2", "resource.txt"));
        Assert.AreNotEqual(path1, path2);
        Assert.AreNotEqual(Path.Combine(tempDir.DirectoryPath, "resource.txt"), path1);
        Assert.AreNotEqual(Path.Combine(tempDir.DirectoryPath, "resource.txt"), path2);
        Assert.AreEqual("resource.txt", Path.GetFileName(path1));
        Assert.AreEqual("resource.txt", Path.GetFileName(path2));
    }

    [TestMethod]
    public void GetNewFilePath2()
    {
        using var tempDir = new TempDir();
        var dir = new ResilientDirectory(tempDir.DirectoryPath, flatten: false);
        var originalPath = Path.Combine(RootPath, "temp", "resource.txt");
        var path1 = dir.GetNewFilePath(originalPath);
        var path2 = dir.GetNewFilePath(originalPath);
        Assert.AreEqual(path1, path2);
        Assert.AreNotEqual(Path.Combine(tempDir.DirectoryPath, "resource.txt"), path1);
        Assert.AreEqual("resource.txt", Path.GetFileName(path1));
    }
}
