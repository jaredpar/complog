namespace Basic.CompilerLog.UnitTests;

using System.Runtime.InteropServices;
#if NET
using System.Runtime.Loader;
#endif
using Basic.CompilerLog.Util;
using Basic.CompilerLog.Util.Impl;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.VisualStudio.TestTools.UnitTesting;

[TestClass]
public sealed class InMemoryLoaderTests : TestBase
{
    public CompilerLogFixture Fixture => AssemblyFixtures.CompilerLogFixture;

    public InMemoryLoaderTests()
        : base(nameof(CompilerLogReaderTests))
    {
    }

#if NET

    [TestMethod]
    [DataRow("AbstractTypesShouldNotHaveConstructorsAnalyzer", LanguageNames.CSharp, 1)]
    [DataRow("AbstractTypesShouldNotHaveConstructorsAnalyzer", null, 2)]
    [DataRow("NotARealName", null, 0)]
    public void AnalyzersForNetAnalyzers(string analyzerTypeName, string? language, int expectedCount)
    {
        using var reader = CompilerLogReader.Create(Fixture.Console.Value.CompilerLogPath, BasicAnalyzerKind.InMemory);
        var compilerCall = reader.ReadCompilerCall(0);
        var compilerData = reader.ReadCompilationData(compilerCall);
        var analyzerReference = compilerData.AnalyzerReferences.Single(x => x.Display == "Microsoft.CodeAnalysis.NetAnalyzers");
        var analyzers = language is null
            ? analyzerReference.GetAnalyzersForAllLanguages()
            : analyzerReference.GetAnalyzers(language);
        var specific = analyzers.Where(x => x.GetType().Name == analyzerTypeName);
        Assert.AreEqual(expectedCount, specific.Count());
    }

    [TestMethod]
    [DataRow("ComClassGenerator", LanguageNames.CSharp, 1)]
    [DataRow("ComClassGenerator", null, 1)]
    [DataRow("NotARealName", null, 0)]
    public void GeneratorsForCom(string analyzerTypeName, string? language, int expectedCount)
    {
        using var reader = CompilerLogReader.Create(Fixture.Console.Value.CompilerLogPath, BasicAnalyzerKind.InMemory);
        var compilerCall = reader.ReadCompilerCall(0);
        var compilerData = reader.ReadCompilationData(compilerCall);
        var analyzerReference = compilerData.AnalyzerReferences.Single(x => x.Display == "Microsoft.Interop.ComInterfaceGenerator");
        var generators = language is null
            ? analyzerReference.GetGeneratorsForAllLanguages()
            : analyzerReference.GetGenerators(language);
        var specific = generators.Where(x => TestUtil.GetGeneratorType(x).Name == analyzerTypeName);
        Assert.AreEqual(expectedCount, specific.Count());
    }

    [TestMethod]
    public void AnalyzersBadDefinition()
    {
        using var host = new BasicAnalyzerHostInMemory(LibraryUtil.GetAnalyzersWithBadMetadata());
        Assert.ContainsSingle(host.AnalyzerReferences);
        var analyzerReference = host.AnalyzerReferences.Single();
        var analyzer = analyzerReference.GetAnalyzersForAllLanguages().Single();
        Assert.AreEqual("GoodAnalyzer", analyzer.GetType().Name);
        var generator = analyzerReference.GetGeneratorsForAllLanguages().Single();
        Assert.AreEqual("GoodGenerator", TestUtil.GetGeneratorType(generator).Name);
    }

#endif
}
