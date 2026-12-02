
using Basic.CompilerLog.Util;
using Basic.CompilerLog.Util.Impl;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Emit;
using Microsoft.Testing.Platform.Extensions.Messages;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Basic.CompilerLog.UnitTests;

[TestClass]
public sealed class CompilationDataTests : TestBase
{
    public CompilerLogFixture Fixture => AssemblyFixtures.CompilerLogFixture;

    public CompilationDataTests()
        : base(nameof(CompilationDataTests))
    {
    }

    /// <summary>
    /// When the original build didn't pass /win32res the compiler synthesizes the version
    /// resource from the compilation. Replay needs to do the same or the emitted assembly
    /// has an empty resource table where the original had version information.
    /// </summary>
    [TestMethod]
    public void EmitToMemoryHasDefaultVersionResource()
    {
        RunInContext(Fixture.ClassLib.Value.CompilerLogPath, static (testOutputHelper, filePath, cancellationToken) =>
        {
            using var reader = CompilerLogReader.Create(filePath);
            var data = reader.ReadCompilationData(0);
            var emitResult = data.EmitToMemory(cancellationToken: cancellationToken);
            Assert.IsTrue(emitResult.Success);
            Assert.AreEqual(0L, emitResult.AssemblyStream.Position);
            using var peReader = new System.Reflection.PortableExecutable.PEReader(emitResult.AssemblyStream, System.Reflection.PortableExecutable.PEStreamOptions.LeaveOpen);
            Assert.IsTrue(peReader.PEHeaders.PEHeader!.ResourceTableDirectory.Size > 0);
        });
    }

    [TestMethod]
    public void EmitToMemoryCombinations()
    {
        RunInContext(Fixture.ClassLib.Value.CompilerLogPath, static (testOutputHelper, filePath, cancellationToken) =>
        {
            using var reader = CompilerLogReader.Create(filePath);
            var data = reader.ReadCompilationData(0);

            var emitResult = data.EmitToMemory(cancellationToken: cancellationToken);
            Assert.IsTrue(emitResult.Success);
            AssertEx.HasData(emitResult.AssemblyStream);
            AssertEx.HasData(emitResult.PdbStream);
            Assert.IsNull(emitResult.XmlStream);
            AssertEx.HasData(emitResult.MetadataStream);

            emitResult = data.EmitToMemory(EmitFlags.IncludePdbStream, cancellationToken: cancellationToken);
            Assert.IsTrue(emitResult.Success);
            AssertEx.HasData(emitResult.AssemblyStream);
            AssertEx.HasData(emitResult.PdbStream);
            Assert.IsNull(emitResult.XmlStream);
            Assert.IsNull(emitResult.MetadataStream);

            emitResult = data.EmitToMemory(EmitFlags.IncludePdbStream | EmitFlags.IncludeXmlStream, cancellationToken: cancellationToken);
            Assert.IsTrue(emitResult.Success);
            AssertEx.HasData(emitResult.AssemblyStream);
            AssertEx.HasData(emitResult.PdbStream);
            AssertEx.HasData(emitResult.XmlStream);
            Assert.IsNull(emitResult.MetadataStream);

            emitResult = data.EmitToMemory(EmitFlags.IncludePdbStream | EmitFlags.IncludeXmlStream | EmitFlags.IncludeMetadataStream, cancellationToken: cancellationToken);
            Assert.IsTrue(emitResult.Success);
            AssertEx.HasData(emitResult.AssemblyStream);
            AssertEx.HasData(emitResult.PdbStream);
            AssertEx.HasData(emitResult.XmlStream);
            AssertEx.HasData(emitResult.MetadataStream);

            emitResult = data.EmitToMemory(EmitFlags.MetadataOnly, cancellationToken: cancellationToken);
            Assert.IsTrue(emitResult.Success);
            AssertEx.HasData(emitResult.AssemblyStream);
            Assert.IsNull(emitResult.PdbStream);
            Assert.IsNull(emitResult.XmlStream);
            Assert.IsNull(emitResult.MetadataStream);
        });
    }

    /// <summary>
    /// Covers <see href="https://github.com/dotnet/roslyn/issues/78721"/> while the fix in
    /// <see href="https://github.com/dotnet/roslyn/pull/85028"/> is not yet available in our Roslyn package.
    /// </summary>
    [TestMethod]
    public void EmitToMemoryMetadataOnlyWithPdbPath()
    {
        RunInContext(Fixture.ClassLib.Value.CompilerLogPath, static (testOutputHelper, filePath, cancellationToken) =>
        {
            using var reader = CompilerLogReader.Create(filePath);
            var data = reader.ReadCompilationData(0);
            var emitOptions = data.EmitOptions
                .WithEmitMetadataOnly(true)
                .WithDebugInformationFormat(DebugInformationFormat.Embedded)
                .WithPdbFilePath("test.pdb");

            var exception = Assert.ThrowsExactly<ArgumentException>(
                () => data.EmitToMemory(EmitFlags.MetadataOnly, emitOptions, cancellationToken));
            Assert.AreEqual("metadataPEStream", exception.ParamName);
        });
    }

    [TestMethod]
    public void EmitToMemoryRefOnly()
    {
        RunInContext(Fixture.ClassLibRefOnly.Value.CompilerLogPath, static (testOutputHelper, filePath, cancellationToken) =>
        {
            using var reader = CompilerLogReader.Create(filePath);
            var data = reader.ReadCompilationData(0);
            var result = data.EmitToMemory(cancellationToken: cancellationToken);
            Assert.IsTrue(result.Success);
        });
    }

    [WindowsFact]
    public void EmitToMemoryGeneratorError()
    {
        // Can't use None with a native PDB which leads to generator error
        using var reader = CompilerLogReader.Create(Fixture.ConsoleWithNativePdb!.Value.CompilerLogPath, BasicAnalyzerKind.None);
        var data = reader.ReadCompilationData(0);
        var result = data.EmitToMemory();
        Assert.IsFalse(result.Success);
        Assert.IsNotEmpty(result.Diagnostics);
        Assert.IsTrue(result.Diagnostics.Any(x => x.Id == RoslynUtil.ErrorReadingGeneratedFilesDiagnosticDescriptor.Id));
    }

    [TestMethod]
    public void EmitToMemorySatellite()
    {
        using var reader = CompilerLogReader.Create(Fixture.ClassLibWithResourceLibs.Value.CompilerLogPath, BasicAnalyzerKind.None);
        var data = reader.ReadCompilationData(1);
        Assert.AreEqual(CompilerCallKind.Satellite, data.Kind);
        var result = data.EmitToMemory(cancellationToken: CancellationToken);
        Assert.IsTrue(result.Success);
    }

    [WindowsFact]
    public void EmitToDiskGeneratorError()
    {
        // Can't use None with a native PDB which leads to generator error
        using var reader = CompilerLogReader.Create(Fixture.ConsoleWithNativePdb!.Value.CompilerLogPath, BasicAnalyzerKind.None);
        var data = reader.ReadCompilationData(0);
        var result = data.EmitToDisk(Root.DirectoryPath);
        Assert.IsFalse(result.Success);
        Assert.IsNotEmpty(result.Diagnostics);
        Assert.IsTrue(result.Diagnostics.Any(x => x.Id == RoslynUtil.ErrorReadingGeneratedFilesDiagnosticDescriptor.Id));
    }

    [TestMethod]
    public void EmitToDiskMemorySatellite()
    {
        using var reader = CompilerLogReader.Create(Fixture.ClassLibWithResourceLibs.Value.CompilerLogPath, BasicAnalyzerKind.None);
        var data = reader.ReadCompilationData(1);
        Assert.AreEqual(CompilerCallKind.Satellite, data.Kind);
        var result = data.EmitToDisk(Root.DirectoryPath, cancellationToken: CancellationToken);
        Assert.IsTrue(result.Success);
    }

    [TestMethod]
    public void GetAnalyzersNormal()
    {
        RunInContext(Fixture.ClassLib.Value.CompilerLogPath, static (testOtputHelper, filePath, _) =>
        {
            using var reader = CompilerLogReader.Create(filePath);
            var data = reader.ReadCompilationData(0);
            Assert.IsNotEmpty(data.GetAnalyzers(out var diagnostics));
            Assert.IsEmpty(diagnostics);
        });
    }

    [TestMethod]
    public void GetAnalyzersNoHosting()
    {
        using var reader = CompilerLogReader.Create(Fixture.ClassLib.Value.CompilerLogPath, BasicAnalyzerKind.None);
        var data = reader.ReadCompilationData(0);
        Assert.IsEmpty(data.GetAnalyzers(out var diagnostics));
        Assert.IsEmpty(diagnostics);
    }

    [TestMethod]
    public void GetDiagnostics()
    {
        using var reader = CompilerLogReader.Create(Fixture.ClassLib.Value.CompilerLogPath, BasicAnalyzerKind.None);
        var data = reader.ReadCompilationData(0);
        Assert.IsNotEmpty(data.GetDiagnostics(CancellationToken));
    }

    [TestMethod]
    [DynamicData(nameof(GetSupportedBasicAnalyzerKinds), typeof(TestBase))]
    public void GetAllDiagnostics(BasicAnalyzerKind basicAnalyzerKind)
    {
        RunInContext((FilePath: Fixture.ClassLib.Value.CompilerLogPath, Kind: basicAnalyzerKind), static (testOutputHelper, state, cancellationToken) =>
        {
            using var reader = CompilerLogReader.Create(state.FilePath, state.Kind);
            var data = reader.ReadCompilationData(0);
            Assert.IsNotEmpty(data.GetAllDiagnosticsAsync(cancellationToken).Result);
        });
    }

    [TestMethod]
    public async Task GetAllDiagnosticsNoAnalyzers()
    {
        using var reader = CompilerLogReader.Create(Fixture.ClassLib.Value.CompilerLogPath, BasicAnalyzerKind.None);
        var data = (CSharpCompilationData)reader.ReadCompilationData(0);
        var host = new BasicAnalyzerHostOnDisk(reader, []);
        data = new CSharpCompilationData(
            data.CompilerCall,
            data.Compilation,
            data.ParseOptions,
            data.EmitOptions,
            data.EmitData,
            data.AdditionalTexts,
            host,
            data.AnalyzerConfigOptionsProvider,
            creationDiagnostics: []);
        Assert.IsNotEmpty(await data.GetAllDiagnosticsAsync(CancellationToken));
    }

    [TestMethod]
    public void GetCompilationAfterGeneratorsDiagnostics()
    {
        RunInContext(Fixture.Console.Value.CompilerLogPath, static (testOutputHelper, logFilePath, cancellationToken) =>
        {
            using var reader = CompilerLogReader.Create(
                logFilePath,
                BasicAnalyzerHost.DefaultKind);
            var rawData = reader.ReadAllAnalyzerData(0);
            var diagnostic = Diagnostic.Create(RoslynUtil.CannotReadGeneratedFilesDiagnosticDescriptor, Location.None, "util.dll");
            var host = new BasicAnalyzerHostNone(diagnostic);
            var data = (CSharpCompilationData)reader.ReadCompilationData(0);
            data = new CSharpCompilationData(
                data.CompilerCall,
                data.Compilation,
                data.ParseOptions,
                data.EmitOptions,
                data.EmitData,
                data.AdditionalTexts,
                host,
                data.AnalyzerConfigOptionsProvider,
                creationDiagnostics: []);
            _ = data.GetCompilationAfterGenerators(out var diagnostics, cancellationToken);
            AssertEx.SequenceEqual([diagnostic], diagnostics);
        });
    }

    [TestMethod]
    [DynamicData(nameof(GetSimpleBasicAnalyzerKinds), typeof(TestBase))]
    public void GetGeneratedSyntaxTrees(BasicAnalyzerKind basicAnalyzerKind)
    {
        using var reader = CompilerLogReader.Create(Fixture.Console.Value.CompilerLogPath, basicAnalyzerKind);
        var data = reader.ReadAllCompilationData().Single();
        var trees = data.GetGeneratedSyntaxTrees(CancellationToken);
        Assert.ContainsSingle(trees);

        trees = data.GetGeneratedSyntaxTrees(out var diagnostics, CancellationToken);
        Assert.ContainsSingle(trees);
        Assert.IsEmpty(diagnostics);
    }

#if NET

    [TestMethod]
    [DataRow(true)]
    // https://github.com/jaredpar/complog/issues/241
    // [DataRow(false)]
    public void GetContentHashBadAnalyzer(bool inMemory)
    {
        using var reader = CompilerLogReader.Create(Fixture.ClassLib.Value.CompilerLogPath, BasicAnalyzerKind.None);
        using BasicAnalyzerHost host = inMemory
            ? new BasicAnalyzerHostInMemory(LibraryUtil.GetUnloadableAnalyzers())
            : new BasicAnalyzerHostOnDisk(State, LibraryUtil.GetUnloadableAnalyzers());
        var compilationData = reader
            .ReadCompilationData(0)
            .WithBasicAnalyzerHost(host);
        var content = compilationData.GetContentHash();
        StringAssert.Contains(content, RoslynUtil.CannotLoadTypesDiagnosticDescriptor.Id);
    }

#endif
}
