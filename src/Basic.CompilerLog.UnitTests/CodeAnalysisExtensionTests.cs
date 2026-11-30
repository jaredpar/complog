
using Basic.CompilerLog.Util;
using Basic.CompilerLog.Util.Impl;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Basic.CompilerLog.UnitTests;

[TestClass]
public sealed class CodeAnalysisExtensionsTests : TestBase
{
    public CompilerLogFixture Fixture => AssemblyFixtures.CompilerLogFixture;

    public CodeAnalysisExtensionsTests()
        : base(nameof(CompilationDataTests))
    {
    }

    [TestMethod]
    public void EmitToMemory()
    {
        var data = GetCompilationData(Fixture.ClassLib.Value.CompilerLogPath, basicAnalyzerKind: BasicAnalyzerKind.None);
        var compilation = data.GetCompilationAfterGenerators(CancellationToken);
        var result = compilation.EmitToMemory(EmitFlags.Default, cancellationToken: CancellationToken);
        AssertEx.Success(TestOutputHelper, result);
        AssertEx.HasData(result.AssemblyStream);
        Assert.IsNull(result.PdbStream);
        Assert.IsNull(result.XmlStream);
        Assert.IsNull(result.MetadataStream);

        result = compilation.EmitToMemory(EmitFlags.IncludePdbStream, cancellationToken: CancellationToken);
        AssertEx.Success(TestOutputHelper, result);
        AssertEx.HasData(result.AssemblyStream);
        AssertEx.HasData(result.PdbStream);
        Assert.IsNull(result.XmlStream);
        Assert.IsNull(result.MetadataStream);
    }
}