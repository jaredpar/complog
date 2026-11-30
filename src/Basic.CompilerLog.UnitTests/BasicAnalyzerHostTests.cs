using Basic.CompilerLog.Util;
using Basic.CompilerLog.Util.Impl;
using Microsoft.CodeAnalysis.Text;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis;
using Microsoft.VisualStudio.TestTools.UnitTesting;



#if NET
using System.Runtime.Loader;
#endif

namespace Basic.CompilerLog.UnitTests;

[TestClass]
public sealed class BasicAnalyzerHostTests : TestBase
{
    public CompilerLogFixture Fixture => AssemblyFixtures.CompilerLogFixture;

    public BasicAnalyzerHostTests()
        : base(nameof(CompilerLogReaderTests))
    {
    }

    [TestMethod]
    public void Supported()
    {
        Assert.IsTrue(BasicAnalyzerHost.IsSupported(BasicAnalyzerKind.OnDisk));
        Assert.IsTrue(BasicAnalyzerHost.IsSupported(BasicAnalyzerKind.None));
#if NET
        Assert.IsTrue(BasicAnalyzerHost.IsSupported(BasicAnalyzerKind.InMemory));
#else
        Assert.IsFalse(BasicAnalyzerHost.IsSupported(BasicAnalyzerKind.InMemory));
#endif

        // To make sure this test is updated every time a new value is added
        Assert.AreEqual(3, Enum.GetValues(typeof(BasicAnalyzerKind)).Length);
    }

    [TestMethod]
    public void NoneDispose()
    {
        var host = new BasicAnalyzerHostNone([]);
        host.Dispose();
        Assert.ThrowsExactly<ObjectDisposedException>(() => { _ = host.AnalyzerReferences; });
    }

    [TestMethod]
    public void NoneProps()
    {
        var host = new BasicAnalyzerHostNone([]);
        host.Dispose();
        Assert.AreEqual(BasicAnalyzerKind.None, host.Kind);
        Assert.IsEmpty(host.GeneratedSourceTexts);
    }

    /// <summary>
    /// What happens when two separate generators produce files with the same name?
    /// </summary>
    [TestMethod]
    public void NoneConflictingFileNames()
    {
        var root = RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
            ? @"c:\code"
            : "/code";
        var sourceText1 = SourceText.From("// file 1", CommonUtil.ContentEncoding);
        var sourceText2 = SourceText.From("// file 2", CommonUtil.ContentEncoding);
        List<(SourceText SourceText, string FilePath)> generatedTexts =
        [
            (sourceText1, Path.Combine(root, "file.cs")),
            (sourceText2, Path.Combine(root, "file.cs")),
        ];
        var generator = new BasicGeneratedFilesAnalyzerReference(generatedTexts);
        var compilation = CSharpCompilation.Create(
            "example",
            [],
            Basic.Reference.Assemblies.Net100.References.All);
        var driver = CSharpGeneratorDriver.Create([generator!]);
        driver.RunGeneratorsAndUpdateCompilation(compilation, out var compilation2, out var diagnostics, CancellationToken);
        Assert.IsEmpty(diagnostics);
        var syntaxTrees = compilation2.SyntaxTrees.ToList();
        Assert.AreEqual(2, syntaxTrees.Count);
        Assert.AreEqual("// file 1", syntaxTrees[0].ToString());
        StringAssert.EndsWith(syntaxTrees[0].FilePath, "file.cs");
        Assert.AreEqual("// file 2", syntaxTrees[1].ToString());
        StringAssert.EndsWith(syntaxTrees[1].FilePath, "file.cs");
        Assert.AreNotEqual(syntaxTrees[0].FilePath, syntaxTrees[1].FilePath);
    }

    [TestMethod]
    public void Error()
    {
        var diagnostic = Diagnostic.Create(RoslynUtil.ErrorReadingGeneratedFilesDiagnosticDescriptor, Location.None, "message");
        var host = new BasicAnalyzerHostNone(diagnostic);
        var analyzerReferences = host.AnalyzerReferences.Single();
        var list = new List<Diagnostic>();
        var bar = analyzerReferences.AsBasicAnalyzerReference();
        _ = bar.GetGenerators(LanguageNames.CSharp, list);
        AssertEx.SequenceEqual([diagnostic], list);
        list.Clear();
        _ = bar.GetAnalyzers(LanguageNames.CSharp, list);
        Assert.IsEmpty(list);
    }

#if NETFRAMEWORK
    [TestMethod]
    public void InMemory()
    {
        using var reader = CompilerLogReader.Create(Fixture.Console.Value.CompilerLogPath, BasicAnalyzerKind.InMemory);
        var data = reader.ReadCompilationData(0);
        var host = (BasicAnalyzerHostInMemory)data.BasicAnalyzerHost;
        Assert.IsNotEmpty(host.AnalyzerReferences);
        Assert.ThrowsExactly<PlatformNotSupportedException>(() => host.Loader.LoadFromAssemblyName(typeof(BasicAnalyzerHost).Assembly.GetName()));
    }
#endif
}
