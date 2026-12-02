using Basic.CompilerLog.Util;
using Basic.CompilerLog.Util.Impl;
using Microsoft.Build.Framework;
using Microsoft.Build.Logging.StructuredLogger;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

#if NET
using System.Runtime.Loader;
#endif

namespace Basic.CompilerLog.UnitTests;

[TestClass]
public sealed class BinaryLogUtilTests : TestBase
{
    public CompilerLogFixture Fixture => AssemblyFixtures.CompilerLogFixture;

    public BinaryLogUtilTests()
        : base(nameof(BinaryLogUtilTests))
    {
    }

    [TestMethod]
    [DataRow("dotnet exec csc.dll a.cs", "csc.dll", "a.cs")]
    [DataRow("dotnet.exe exec csc.dll a.cs", "csc.dll", "a.cs")]
    [DataRow("dotnet-can-be-any-host-name exec csc.dll a.cs", "csc.dll", "a.cs")]
    [DataRow("csc.exe a.cs b.cs", "csc.exe", "a.cs b.cs")]
    [DataRow("csc a.cs b.cs", "csc", "a.cs b.cs")]
    [DataRow("/path/to/csc a.cs b.cs", "/path/to/csc", "a.cs b.cs")]
    public void ParseCompilerAndArgumentsCsc(string inputArgs, string? expectedCompilerFilePath, string expectedArgs)
    {
        var (actualCompilerFilePath, actualArgs) = BinaryLogUtil.ParseTaskForCompilerAndArguments(inputArgs, "csc");
        AssertEx.SequenceEqual(ToArray(expectedArgs), actualArgs);
        Assert.AreEqual(expectedCompilerFilePath, actualCompilerFilePath);
        static string[] ToArray(string arg) => arg.Split(new char[]{' '}, StringSplitOptions.RemoveEmptyEntries);
    }

    [WindowsTheory]
    [DataRow(@"  C:\Program Files\dotnet\dotnet.exe exec ""C:\Program Files\dotnet\sdk\8.0.301\Roslyn\bincore\csc.dll"" a.cs", @"C:\Program Files\dotnet\sdk\8.0.301\Roslyn\bincore\csc.dll", "a.cs")]
    [DataRow(@"C:\Program Files\dotnet\dotnet.exe exec ""C:\Program Files\dotnet\sdk\8.0.301\Roslyn\bincore\csc.dll"" a.cs", @"C:\Program Files\dotnet\sdk\8.0.301\Roslyn\bincore\csc.dll", "a.cs")]
    [DataRow(@"""C:\Program Files\dotnet\dotnet.exe"" exec ""C:\Program Files\dotnet\sdk\8.0.301\Roslyn\bincore\csc.dll"" a.cs", @"C:\Program Files\dotnet\sdk\8.0.301\Roslyn\bincore\csc.dll", "a.cs")]
    [DataRow(@"'C:\Program Files\dotnet\dotnet.exe' exec ""C:\Program Files\dotnet\sdk\8.0.301\Roslyn\bincore\csc.dll"" a.cs", @"C:\Program Files\dotnet\sdk\8.0.301\Roslyn\bincore\csc.dll", "a.cs")]
    [DataRow(@"C:\Program Files\Microsoft Visual Studio\2022\Enterprise\MSBuild\Current\Bin\Roslyn\csc.exe a.cs b.cs", @"C:\Program Files\Microsoft Visual Studio\2022\Enterprise\MSBuild\Current\Bin\Roslyn\csc.exe", "a.cs b.cs")]
    [DataRow(@"""C:\Program Files\Microsoft Visual Studio\2022\Enterprise\MSBuild\Current\Bin\Roslyn\csc.exe"" a.cs b.cs", @"C:\Program Files\Microsoft Visual Studio\2022\Enterprise\MSBuild\Current\Bin\Roslyn\csc.exe", "a.cs b.cs")]
    public void ParseCompilerAndArgumentsCscWindows(string inputArgs, string? expectedCompilerFilePath, string expectedArgs)
    {
        var (actualCompilerFilePath, actualArgs) = BinaryLogUtil.ParseTaskForCompilerAndArguments(inputArgs, "csc");
        AssertEx.SequenceEqual(ToArray(expectedArgs), actualArgs);
        Assert.AreEqual(expectedCompilerFilePath, actualCompilerFilePath);
        static string[] ToArray(string arg) => arg.Split(new char[]{' '}, StringSplitOptions.RemoveEmptyEntries);
    }

    [TestMethod]
    [DataRow(@"/dotnet/dotnet exec /dotnet/sdk/bincore/csc.dll a.cs", "/dotnet/sdk/bincore/csc.dll", "a.cs")]
    [DataRow(@"/dotnet/dotnet exec ""/dotnet/sdk/bincore/csc.dll"" a.cs", "/dotnet/sdk/bincore/csc.dll", "a.cs")]
    public void ParseCompilerAndArgumentsCscUnix(string inputArgs, string? expectedCompilerFilePath, string expectedArgs)
    {
        var (actualCompilerFilePath, actualArgs) = BinaryLogUtil.ParseTaskForCompilerAndArguments(inputArgs, "csc");
        AssertEx.SequenceEqual(ToArray(expectedArgs), actualArgs);
        Assert.AreEqual(expectedCompilerFilePath, actualCompilerFilePath);
        static string[] ToArray(string arg) => arg.Split(new char[]{' '}, StringSplitOptions.RemoveEmptyEntries);
    }

    [TestMethod]
    [DataRow("dotnet.exe exec vbc.dll a.cs", "vbc.dll", "a.cs")]
    [DataRow("dotnet-can-be-any-host-name exec vbc.dll a.vb", "vbc.dll", "a.vb")]
    [DataRow("vbc.exe a.cs b.cs", "vbc.exe", "a.cs b.cs")]
    [DataRow("vbc a.vb b.vb", "vbc", "a.vb b.vb")]
    [DataRow("/path/to/vbc a.vb b.vb", "/path/to/vbc", "a.vb b.vb")]
    public void ParseCompilerAndArgumentsVbc(string inputArgs, string? expectedCompilerFilePath, string expectedArgs)
    {
        var (actualCompilerFilePath, actualArgs) = BinaryLogUtil.ParseTaskForCompilerAndArguments(inputArgs, "vbc");
        AssertEx.SequenceEqual(ToArray(expectedArgs), actualArgs);
        Assert.AreEqual(expectedCompilerFilePath, actualCompilerFilePath);
        static string[] ToArray(string arg) => arg.Split(new char[]{' '}, StringSplitOptions.RemoveEmptyEntries);
    }

    [TestMethod]
    [DataRow("dotnet not what we expect a.cs")]
    [DataRow("dotnet csc2 what we expect a.cs")]
    [DataRow("dotnet exec vbc.dll what we expect a.cs")]
    [DataRow("empty")]
    [DataRow("   ")]
    public void ParseCompilerAndArgumentsBad(string inputArgs)
    {
        Assert.ThrowsExactly<InvalidOperationException>(() => BinaryLogUtil.ParseTaskForCompilerAndArguments(inputArgs, "csc"));
    }

    [TestMethod]
    public void ParseCompilerAndArgumentsNull()
    {
        var (actualCompilerFilePath, actualArgs) = BinaryLogUtil.ParseTaskForCompilerAndArguments(null, "csc");
        Assert.IsNull(actualCompilerFilePath);
        Assert.IsEmpty(actualArgs);
    }

    [TestMethod]
    public void ReadAllCompilerCallsSingle()
    {
        using var stream = File.OpenRead(Fixture.Console.Value.BinaryLogPath!);
        Assert.ContainsSingle(BinaryLogUtil.ReadAllCompilerCalls(stream));
    }

    [TestMethod]
    [DataRow(MessageImportance.Low, false)]
    [DataRow(MessageImportance.Normal, false)]
    [DataRow(MessageImportance.High, false)]
    [DataRow(MessageImportance.Low, true)]
    [DataRow(MessageImportance.Normal, true)]
    [DataRow(MessageImportance.High, true)]
    public void ReadMSBuildData(MessageImportance importance, bool quoted)
    {
        var quote = quoted ? "\"" : "";
        var data = ReadMSBuildDataFromEvents(
            Message("process = ignored"),
            Message(" Process = ignored"),
            Message("Unrelated message"),
            Message($"Process = {quote}dotnet host{quote}"),
            Message($"MSBuild executable path = {quote}MSBuild.dll{quote}"),
            Message($"Command line arguments = {quote}dotnet build \"project file.csproj\"{quote}"),
            Message($"MSBuild version = {quote}18.0.0{quote}"),
            Message("Process = replacement"),
            Message("MSBuild executable path = replacement"),
            Message("Command line arguments = replacement"),
            Message("MSBuild version = replacement"));

        Assert.IsNotNull(data);
        Assert.AreEqual("dotnet host", data.ProcessPath);
        Assert.AreEqual("MSBuild.dll", data.MSBuildPath);
        Assert.AreEqual("dotnet build \"project file.csproj\"", data.CommandLine);
        Assert.AreEqual("18.0.0", data.MSBuildVersion);

        BuildMessageEventArgs Message(string text) => new(text, null, "MSBuild", importance);
    }

    [TestMethod]
    public void ReadMSBuildDataStopsAtProject()
    {
        var data = ReadMSBuildDataFromEvents(
            new BuildMessageEventArgs("Process = dotnet", null, "MSBuild", MessageImportance.Low),
            new ProjectStartedEventArgs("", "", "example.csproj", "", Array.Empty<object>(), Array.Empty<object>())
            {
                BuildEventContext = new BuildEventContext(1, 1, 1, 1)
            },
            new BuildMessageEventArgs("Process = replacement", null, "MSBuild", MessageImportance.Low),
            new BuildMessageEventArgs("MSBuild executable path = late", null, "MSBuild", MessageImportance.Low),
            new BuildMessageEventArgs("Command line arguments = late", null, "MSBuild", MessageImportance.Low),
            new BuildMessageEventArgs("MSBuild version = late", null, "MSBuild", MessageImportance.Low));

        Assert.IsNotNull(data);
        Assert.AreEqual("dotnet", data.ProcessPath);
        Assert.IsNull(data.MSBuildPath);
        Assert.IsNull(data.CommandLine);
        Assert.IsNull(data.MSBuildVersion);
    }

    [TestMethod]
    public void ReadMSBuildDataMissing()
    {
        Assert.IsNull(ReadMSBuildDataFromEvents(
            new BuildMessageEventArgs(null, null, "MSBuild", MessageImportance.Low),
            new BuildMessageEventArgs("Unrelated message", null, "MSBuild", MessageImportance.High)));
    }

    /// <summary>
    /// Exercise the metadata parser through the binlog wire format, including omitted importance.
    /// </summary>
    private MSBuildData? ReadMSBuildDataFromEvents(params BuildEventArgs[] events)
    {
        var filePath = Path.Combine(RootDirectory, "metadata.binlog");
        var source = new EventArgsDispatcher();
        var logger = new BinaryLogger { Parameters = $"{filePath};ProjectImports=None" };
        logger.Initialize(source);
        try
        {
            foreach (var e in events)
            {
                source.Dispatch(e);
            }
        }
        finally
        {
            logger.Shutdown();
        }

        using var stream = File.OpenRead(filePath);
        return BinaryLogUtil.ReadAllData(stream).MSBuildData;
    }
}

[TestClass]
public sealed class MSBuildProjectDataTests
{
    [TestMethod]
    public void MSBuildProjectDataToString()
    {
        var evalData = new BinaryLogUtil.MSBuildProjectEvaluationData(@"example.csproj");
        var data = new BinaryLogUtil.MSBuildProjectContextData(@"example.csproj", 100, 1);
        Assert.IsNotEmpty(data.ToString());
    }
}

[TestClass]
public sealed class CompilationTaskDataTests
{
    internal BinaryLogUtil.MSBuildProjectEvaluationData EvaluationData { get; }
    internal BinaryLogUtil.MSBuildProjectContextData ContextData { get; }

    public CompilationTaskDataTests()
    {
        EvaluationData = new BinaryLogUtil.MSBuildProjectEvaluationData(@"example.csproj");
        ContextData = new(@"example.csproj", 100, 1);
    }

    [TestMethod]
    public void TryCreateCompilerCallBadArguments()
    {
        var data = new BinaryLogUtil.MSBuildCompilerTaskData(1, 1, true)
        {
            CommandLineArguments = "dotnet not a compiler call",
        };

        Assert.ThrowsExactly<InvalidOperationException>(() => data.TryCreateCompilerTaskData(ContextData.ProjectFile, null, CompilerCallKind.Unknown, ownerState: null));
    }

    [TestMethod]
    public void TryCreateCompilerNoArguments()
    {
        var data = new BinaryLogUtil.MSBuildCompilerTaskData(1, 1, true)
        {
            CommandLineArguments = null,
        };

        Assert.IsNull(data.TryCreateCompilerTaskData(ContextData.ProjectFile, null, CompilerCallKind.Unknown, null));
    }
}
