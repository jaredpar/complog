using System;
using System.Reflection;
using Basic.CompilerLog.Util;
using Microsoft.CodeAnalysis.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Basic.CompilerLog.UnitTests;

[TestClass]
public sealed class ExtensionsTests : TestBase
{
    public CompilerLogFixture Fixture => AssemblyFixtures.CompilerLogFixture;

    public ExtensionsTests()
        : base(nameof(CompilationDataTests))
    {
    }

    [TestMethod]
    public void CheckEmitFlags()
    {
        EmitFlags.Default.CheckEmitFlags();
        Assert.ThrowsExactly<ArgumentException>(void () => (EmitFlags.IncludePdbStream | EmitFlags.MetadataOnly).CheckEmitFlags());
    }

    [TestMethod]
    public void AddRange()
    {
        var list = new List<int>();
        Span<int> span = new int[] { 42, 13 };
        list.AddRange(span);
        CollectionAssert.AreEqual(new[] { 42, 13 }, list);
    }

#if NET

    [TestMethod]
    public void GetFailureString()
    {
        var ex = new Exception("Hello, world!", new Exception("Inner exception"));
        Assert.IsNotEmpty(Basic.CompilerLog.App.Extensions.GetFailureString(ex));
    }

#endif

    [TestMethod]
    public void ToMemoryStreamPosition()
    {
        var sourceText = SourceText.From("Hello, world!");
        using var stream = sourceText.ToMemoryStream();
        Assert.AreEqual(0, stream.Position);
        Assert.IsTrue(stream.Length > 0);
    }
}
