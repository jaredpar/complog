using Basic.CompilerLog.Util;
using Basic.CompilerLog.Util.Impl;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Basic.CompilerLog.UnitTests;

[TestClass]
public sealed class SolutionReaderTests : TestBase
{
    public List<SolutionReader> ReaderList { get; } = new();
    public CompilerLogFixture Fixture => AssemblyFixtures.CompilerLogFixture;

    public SolutionReaderTests()
        : base(nameof(SolutionReader))
    {
    }

    public override void Dispose()
    {
        foreach (var reader in ReaderList)
        {
            reader.Dispose();
        }
        ReaderList.Clear();

        base.Dispose();
    }

    private Solution GetSolution(string compilerLogFilePath, BasicAnalyzerKind basicAnalyzerKind)
    {
        var reader = SolutionReader.Create(compilerLogFilePath, basicAnalyzerKind);
        ReaderList.Add(reader);
        var workspace = new AdhocWorkspace();
        var solution = workspace.AddSolution(reader.ReadSolutionInfo());
        return solution;
    }

    [TestMethod]
    [DynamicData(nameof(GetSimpleBasicAnalyzerKinds), typeof(TestBase))]
    public async Task DocumentsGeneratedDefaultHost(BasicAnalyzerKind basicAnalyzerKind)
    {
        await Run(Fixture.Console.Value.BinaryLogPath!);
        await Run(Fixture.Console.Value.CompilerLogPath);

        async Task Run(string filePath)
        {
            var solution = GetSolution(filePath, basicAnalyzerKind);
            var project = solution.Projects.Single();
            Assert.IsNotEmpty(project.AnalyzerReferences);
            var docs = project.Documents.ToList();
            var generatedDocs = (await project.GetSourceGeneratedDocumentsAsync(CancellationToken)).ToList();
            Assert.IsNull(docs.FirstOrDefault(x => x.Name == "RegexGenerator.g.cs"));
            Assert.ContainsSingle(generatedDocs);
            Assert.IsNotNull(generatedDocs.First(x => x.Name == "RegexGenerator.g.cs"));
        }
    }

    [TestMethod]
    public void CreateRespectLeaveOpen()
    {
        using var stream = new FileStream(Fixture.ConsoleComplex.Value.CompilerLogPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        var reader = SolutionReader.Create(stream, leaveOpen: true);
        reader.Dispose();

        // Throws if the underlying stream is disposed
        stream.Seek(0, SeekOrigin.Begin);
    }

    [TestMethod]
    public async Task ProjectReference_Simple()
    {
        await Run(Fixture.ConsoleWithReference.Value.BinaryLogPath!);
        await Run(Fixture.ConsoleWithReference.Value.CompilerLogPath);

        async Task Run(string filePath)
        {
            var solution = GetSolution(filePath, BasicAnalyzerKind.None);
            var consoleProject = solution.Projects
                .Where(x => x.Name == "console-with-reference.csproj")
                .Single();
            var projectReference = consoleProject.ProjectReferences.Single();
            var utilProject = solution.GetProject(projectReference.ProjectId);
            Assert.IsNotNull(utilProject);
            Assert.AreEqual("util.csproj", utilProject.Name);
            var compilation = await consoleProject.GetCompilationAsync(CancellationToken);
            Assert.IsNotNull(compilation);
            var result = compilation.EmitToMemory(cancellationToken: CancellationToken);
            Assert.IsTrue(result.Success);
        }
    }

    [TestMethod]
    public async Task CryptoKeyFile()
    {
        var keyBytes = ResourceLoader.GetResourceBlob("Key.snk");
        var reader = SolutionReader.Create(Fixture.ConsoleSigned.Value.CompilerLogPath, BasicAnalyzerKind.None);
        ReaderList.Add(reader);

        var workspace = new AdhocWorkspace();
        var project = workspace.AddSolution(reader.ReadSolutionInfo()).Projects.Single();
        project = project.WithCompilationOptions(
            ((CSharpCompilationOptions)project.CompilationOptions!).WithPublicSign(true));
        var cryptoKeyFile = project.CompilationOptions!.CryptoKeyFile;

        Assert.IsNotNull(cryptoKeyFile);
        Assert.AreEqual(
            reader.Reader.LogReaderState.CryptoKeyFileDirectory,
            Path.GetDirectoryName(cryptoKeyFile));
        Assert.IsTrue(File.Exists(cryptoKeyFile));
        AssertEx.SequenceEqual(keyBytes, File.ReadAllBytes(cryptoKeyFile));

        var compilation = await project.GetCompilationAsync(CancellationToken);
        Assert.IsNotNull(compilation);
        var diagnostics = compilation.GetDiagnostics(CancellationToken);
        Assert.IsEmpty(diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
    }
}
