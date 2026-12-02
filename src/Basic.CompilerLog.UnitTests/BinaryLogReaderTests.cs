using Basic.CompilerLog.Util;
using Basic.CompilerLog.Util.Impl;
using Microsoft.Build.Logging.StructuredLogger;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System;
using System.Collections.Generic;
using System.ComponentModel.Design.Serialization;
using System.Diagnostics;
using System.IO.Pipelines;
using System.Linq;
using System.Runtime.InteropServices;
#if NET
using System.Runtime.Loader;
#endif
using System.Text;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Basic.CompilerLog.UnitTests;

[TestClass]
public sealed class BinaryLogReaderTests : TestBase
{
    public CompilerLogFixture Fixture => AssemblyFixtures.CompilerLogFixture;

    public BinaryLogReaderTests()
        : base(nameof(BinaryLogReaderTests))
    {
    }

    [TestMethod]
    public void ReadCommandLineArgumentsOwnership()
    {
        using var reader = BinaryLogReader.Create(Fixture.Console.Value.BinaryLogPath!);
        var compilerCall = reader.ReadAllCompilerCalls().First();
        Assert.IsNotNull(reader.ReadCommandLineArguments(compilerCall));

        compilerCall = compilerCall.WithOwner(null);
        Assert.ThrowsExactly<ArgumentException>(() => reader.ReadCommandLineArguments(compilerCall));
    }

    /// <summary>
    /// Creating a <see cref="CommandLineArguments"/> instance requires a non-trivial amount of
    /// work as it's parsed from a raw string. Several parts of the code base expect to be able
    /// to get them cheaply with an amortized cost of a single parse. Verify that happens here.
    /// </summary>
    [TestMethod]
    public void ReadCommandLineArgumentsIdentity()
    {
        using var reader = BinaryLogReader.Create(Fixture.Console.Value.BinaryLogPath!);
        var compilerCall = reader.ReadAllCompilerCalls().First();
        var arg1 = reader.ReadCommandLineArguments(compilerCall);
        var arg2 = reader.ReadCommandLineArguments(compilerCall);
        Assert.AreSame(arg1, arg2);
    }

    [TestMethod]
    public void DisposeDouble()
    {
        using var reader = BinaryLogReader.Create(Fixture.Console.Value.BinaryLogPath!);
        reader.Dispose();
        reader.Dispose();
    }

    [TestMethod]
    [DataRow(BasicAnalyzerKind.InMemory)]
    [DataRow(BasicAnalyzerKind.OnDisk)]
    public void CreateFilePath(BasicAnalyzerKind basicAnalyzerKind)
    {
        var reader = BinaryLogReader.Create(Fixture.Console.Value.BinaryLogPath!, basicAnalyzerKind);
        Assert.AreEqual(basicAnalyzerKind, reader.BasicAnalyzerKind);
        Assert.IsTrue(reader.OwnsLogReaderState);
        Assert.IsFalse(reader.LogReaderState.IsDisposed);
        reader.Dispose();
        Assert.IsTrue(reader.LogReaderState.IsDisposed);
        Assert.IsTrue(reader.IsDisposed);
    }

    [TestMethod]
    public void CreateFilePathLogReaderState()
    {
        var state = new LogReaderState();
        var reader = BinaryLogReader.Create(Fixture.Console.Value.BinaryLogPath!, BasicAnalyzerKind.OnDisk, state);
        Assert.IsFalse(reader.OwnsLogReaderState);
        Assert.IsFalse(reader.LogReaderState.IsDisposed);
        reader.Dispose();
        Assert.IsFalse(reader.LogReaderState.IsDisposed);
        Assert.IsTrue(reader.IsDisposed);
        state.Dispose();
    }

    /// <summary>
    /// Make sure the underlying stream is managed properly so we can read the compiler calls twice.
    /// </summary>
    [TestMethod]
    public void ReadAllCompilerCallsTwice()
    {
        using var state = new LogReaderState();
        using var reader = BinaryLogReader.Create(Fixture.Console.Value.BinaryLogPath!, BasicAnalyzerKind.OnDisk, state);
        Assert.ContainsSingle(reader.ReadAllCompilerCalls());
        Assert.ContainsSingle(reader.ReadAllCompilerCalls());
        state.Dispose();
    }

    [TestMethod]
    [DataRow(BasicAnalyzerKind.InMemory, true)]
    [DataRow(BasicAnalyzerKind.OnDisk, true)]
    [DataRow(BasicAnalyzerKind.InMemory, false)]
    public void CreateStream1(BasicAnalyzerKind basicAnalyzerKind, bool leaveOpen)
    {
        var stream = new FileStream(Fixture.Console.Value.BinaryLogPath!, FileMode.Open, FileAccess.Read, FileShare.Read);
        var reader = BinaryLogReader.Create(stream, basicAnalyzerKind, leaveOpen);
        Assert.AreEqual(basicAnalyzerKind, reader.BasicAnalyzerKind);
        reader.Dispose();
        // CanRead is the best approximation we have for checking if the stream is disposed
        Assert.AreEqual(leaveOpen, stream.CanRead);
        stream.Dispose();
    }

    [TestMethod]
    [DataRow(BasicAnalyzerKind.InMemory, true)]
    [DataRow(BasicAnalyzerKind.OnDisk, true)]
    [DataRow(BasicAnalyzerKind.InMemory, false)]
    public void CreateStream2(BasicAnalyzerKind basicAnalyzerKind, bool leaveOpen)
    {
        var state = new LogReaderState();
        var stream = new FileStream(Fixture.Console.Value.BinaryLogPath!, FileMode.Open, FileAccess.Read, FileShare.Read);
        var reader = BinaryLogReader.Create(stream, basicAnalyzerKind, leaveOpen);
        Assert.AreEqual(basicAnalyzerKind, reader.BasicAnalyzerKind);
        reader.Dispose();
        // CanRead is the best approximation we have for checking if the stream is disposed
        Assert.AreEqual(leaveOpen, stream.CanRead);
        stream.Dispose();
        Assert.IsFalse(state.IsDisposed);
        state.Dispose();
    }

    [TestMethod]
    [DynamicData(nameof(GetSupportedBasicAnalyzerKinds), typeof(TestBase))]
    public void VerifyBasicAnalyzerKind(BasicAnalyzerKind basicAnalyzerKind)
    {
        using var reader = BinaryLogReader.Create(Fixture.Console.Value.BinaryLogPath!, basicAnalyzerKind);
        var compilerCall = reader.ReadAllCompilerCalls().First();
        var compilationData = reader.ReadCompilationData(compilerCall);
        Assert.AreEqual(basicAnalyzerKind, compilationData.BasicAnalyzerHost.Kind);
    }

    [TestMethod]
    [DynamicData(nameof(GetSupportedBasicAnalyzerKinds), typeof(TestBase))]
    public void GetCompilationSimple(BasicAnalyzerKind basicAnalyzerKind)
    {
        RunInContext((FilePath: Fixture.Console.Value.BinaryLogPath!, Kind: basicAnalyzerKind), static (testOutptuHelper, state, cancellationToken) =>
        {
            using var reader = BinaryLogReader.Create(state.FilePath, state.Kind);
            var compilerCall = reader.ReadAllCompilerCalls().First();
            var compilationData = reader.ReadCompilationData(compilerCall);
            Assert.IsNotNull(compilationData);
            var emitResult = compilationData.EmitToMemory(cancellationToken: cancellationToken);
            Assert.IsTrue(emitResult.Success);
        });
    }

    [TestMethod]
    public void ReadAllGeneratedSourceTextsDeletedPdb()
    {
        var dir = Root.NewDirectory();
        RunDotNet($"new console --name example --output .", dir);
        RunDotNet("build -bl -nr:false", dir);

        // Delete the PDB
        Directory.EnumerateFiles(dir, "*.pdb", SearchOption.AllDirectories).ForEach(File.Delete);

        using var reader = BinaryLogReader.Create(Path.Combine(dir, "msbuild.binlog"), BasicAnalyzerKind.None);
        var data = reader.ReadAllCompilationData().Single();
        var diagnostics = data.GetDiagnostics(CancellationToken).Where(x => x.Severity == DiagnosticSeverity.Error);
        Assert.ContainsSingle(diagnostics);
        var diagnostic = diagnostics.Single();
        StringAssert.Contains(diagnostic.GetMessage(), "Can't find portable pdb file for");
        Assert.ThrowsExactly<InvalidOperationException>(() => reader.ReadAllGeneratedSourceTexts(data.CompilerCall));
    }

    [TestMethod]
    public void ReadAllGeneratedSourceTextsSimple()
    {
        using var reader = BinaryLogReader.Create(Fixture.Console.Value.BinaryLogPath!, BasicAnalyzerKind.None);
        var compilerCall = reader.ReadAllCompilerCalls().Single();
        var generatedFiles = reader.ReadAllGeneratedSourceTexts(compilerCall);
        Assert.ContainsSingle(generatedFiles);
        var tuple = generatedFiles.Single();
        Assert.IsTrue(tuple.SourceText.Length > 0);
    }

    [WindowsFact]
    public void ReadAllGeneratedSourceTextsNativePdb()
    {
        Assert.IsNotNull(Fixture.ConsoleWithNativePdb);
        using var reader = BinaryLogReader.Create(Fixture.ConsoleWithNativePdb.Value.BinaryLogPath!, BasicAnalyzerKind.None);
        var compilerCall = reader.ReadAllCompilerCalls().Single();
        Assert.ThrowsExactly<InvalidOperationException>(() => _ = reader.ReadAllGeneratedSourceTexts(compilerCall));
    }

    [TestMethod]
    public void ReadAllGeneratedSourceTextsNoAnalyzers()
    {
        using var reader = BinaryLogReader.Create(Fixture.ClassLibWithResourceLibs.Value.BinaryLogPath!, BasicAnalyzerKind.None);
        var compilerCall = reader.ReadAllCompilerCalls(x => x.Kind == CompilerCallKind.Satellite).First();
        var list = reader.ReadAllGeneratedSourceTexts(compilerCall);
        Assert.IsEmpty(list);
    }

    [TestMethod]
    [DynamicData(nameof(GetMissingFileArguments), typeof(TestBase))]
    public void MissingFiles(string? option, string fileName, bool hasDiagnostics)
    {
        using var reader = BinaryLogReader.Create(Fixture.Console.Value.BinaryLogPath!, BasicAnalyzerKind.None);
        var compilerCall = reader.ReadAllCompilerCalls().Single();

        var filePath = Path.Combine(RootDirectory, fileName);
        var prefix = option is null ? "" : $"/{option}:";
        reader.SetArguments(
            compilerCall,
            [.. reader.ReadArguments(compilerCall), $"{prefix}{filePath}"]);
        var compilationData = reader.ReadCompilationData(compilerCall);
        if (hasDiagnostics)
        {
            AssertEx.SequenceEqual([RoslynUtil.CannotReadFileDiagnosticDescriptor], compilationData.CreationDiagnostics.Select(x => x.Descriptor));
        }
        else
        {
            Assert.IsEmpty(compilationData.CreationDiagnostics);
        }
    }

    [TestMethod]
    public void ReadMSBuildData()
    {
        using var reader = BinaryLogReader.Create(Fixture.Console.Value.BinaryLogPath!);
        var data = reader.ReadMSBuildData();
        Assert.IsNotNull(data);
        Assert.IsNotNull(data.ProcessPath);
        Assert.IsNotNull(data.MSBuildPath);
        Assert.IsNotNull(data.CommandLine);
        Assert.IsNotNull(data.MSBuildVersion);
    }

    [TestMethod]
    public void ReadMSBuildDataCached()
    {
        using var reader = BinaryLogReader.Create(Fixture.Console.Value.BinaryLogPath!);
        var data1 = reader.ReadMSBuildData();
        var data2 = reader.ReadMSBuildData();
        Assert.AreSame(data1, data2);
    }
}
