using Basic.CompilerLog.Util;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Basic.CompilerLog.UnitTests;

[TestClass]
public sealed class CompilerLogUtilTests : TestBase
{
    public CompilerLogFixture Fixture => AssemblyFixtures.CompilerLogFixture;

    public CompilerLogUtilTests()
        : base(nameof(CompilerLogReaderTests))
    {
    }

    [TestMethod]
    public void CreateBadExtension()
    {
        Assert.ThrowsExactly<ArgumentException>(() => CompilerCallReaderUtil.Create("file.bad"));
    }
}