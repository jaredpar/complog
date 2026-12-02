using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Basic.CompilerLog.UnitTests;

[TestClass]
public sealed class UnitTestsTests
{
    [TestMethod]
    public void CreateUniqueSubDirectory()
    {
        var root = new TempDir();
        var path1 = TestUtil.CreateUniqueSubDirectory(root.DirectoryPath);
        Assert.IsTrue(Directory.Exists(path1));
        var path2 = TestUtil.CreateUniqueSubDirectory(root.DirectoryPath);
        Assert.IsTrue(Directory.Exists(path2));
        Assert.AreNotEqual(path1, path2);
    }
}
