#if NET
using Basic.CompilerLog.App;
using Basic.CompilerLog.Util;
using Basic.CompilerLog.Util.Serialize;
using MessagePack;
using Microsoft.Build.Logging.StructuredLogger;
using Microsoft.CodeAnalysis;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Basic.CompilerLog.UnitTests;

[TestClass]
public sealed class CompilerLogAppTests : TestBase
{
    public sealed class CompilerLogAppTestsFixture : FixtureBase, IDisposable
    {
        private TempDir Storage { get; } = new TempDir();

        public string StorageDirectory => Storage.DirectoryPath;
        public string BinlogDirectory { get; }
        public Lazy<(string ProjectFilePath, string BinaryLogPath)> RemovedConsoleProject { get; }
        public Lazy<(string ProjectFilePath, string BinaryLogPath)> ConsoleWithDiagnostics { get; }

        public CompilerLogAppTestsFixture(ITestOutputHelper testOutputHelper)
            : base(testOutputHelper)
        {
            BinlogDirectory = Storage.NewDirectory("binlogs");
            RemovedConsoleProject = new Lazy<(string, string)>(() => CreateRemovedProject());
            ConsoleWithDiagnostics = new Lazy<(string ProjectFilePath, string BinaryLogPath)>(() => CreateConsoleWithDiagnosticsProject());

            (string, string) CreateRemovedProject()
            {
                var dir = Path.Combine(StorageDirectory, "removed");
                Directory.CreateDirectory(dir);
                RunDotnetCommand("new console --name removed-console -o .", dir);
                var projectPath = Path.Combine(dir, "removed-console.csproj");
                var binlogFilePath = Path.Combine(BinlogDirectory, "removed-console.binlog");

                RunDotnetCommand($"build -bl:{binlogFilePath} -nr:false", dir);
                Directory.Delete(dir, recursive: true);
                return (projectPath, binlogFilePath);
            }

            (string, string) CreateConsoleWithDiagnosticsProject()
            {
                var dir = Path.Combine(StorageDirectory, "diagnostics");
                Directory.CreateDirectory(dir);
                RunDotnetCommand("new console --name console-with-diagnostics -o .", dir);
                File.WriteAllText(Path.Combine(dir, "Diagnostic.cs"), """
                    using System;
                    class C
                    {
                        void Method1()
                        {
                            // Warning CS0219
                            int i = 42;
                        }

                        void Method2()
                        {
                            // Error CS0029
                            string s = 13;
                            Console.WriteLine(s);
                        }
                    }
                    """, TestBase.DefaultEncoding);
                var projectPath = Path.Combine(dir, "console-with-diagnostics.csproj");
                var binlogFilePath = Path.Combine(BinlogDirectory, "console-with-diagnostics.binlog");
                var result = DotnetUtil.Command($"dotnet build -bl:{binlogFilePath} -nr:false", dir);
                Assert.IsFalse(result.Succeeded);
                return (projectPath, binlogFilePath);
            };
        }

        public void Dispose()
        {
            Storage.Dispose();
        }
    }

    private Action<ICompilerCallReader>? _assertCompilerCallReader;

    private static CompilerLogAppTestsFixture s_fixture = null!;

    public CompilerLogAppTestsFixture ClassFixture => s_fixture;
    public CompilerLogFixture Fixture => AssemblyFixtures.CompilerLogFixture;

    public CompilerLogAppTests()
        : base(nameof(CompilerLogAppTests))
    {
    }

    [ClassInitialize]
    public static void ClassInitialize(TestContext context)
    {
        s_fixture = new CompilerLogAppTestsFixture(new TestContextOutputHelper(context));
    }

    [ClassCleanup]
    public static void ClassCleanup()
    {
        s_fixture.Dispose();
    }

    public override void Dispose()
    {
        base.Dispose();
        Assert.IsNull(_assertCompilerCallReader);
    }

    public int RunCompLog(string args, string? currentDirectory = null)
    {
        var (exitCode, _) = RunCompLogEx(args, currentDirectory);
        return exitCode;
    }

    private void OnCompilerCallReader(ICompilerCallReader reader)
    {
        if (_assertCompilerCallReader is { })
        {
            try
            {
                _assertCompilerCallReader(reader);
            }
            finally
            {
                _assertCompilerCallReader = null;
            }
        }
    }

    private void AssertCompilerCallReader(Action<ICompilerCallReader> action)
    {
        _assertCompilerCallReader = action;
    }

    private void AssertCorrectReader(ICompilerCallReader reader, string logFilePath)
    {
        var isBinlog = Path.GetExtension(logFilePath) == ".binlog";
        if (isBinlog)
        {
            Assert.IsInstanceOfType<BinaryLogReader>(reader);
        }
        else
        {
            Assert.IsInstanceOfType<CompilerLogReader>(reader);
        }
    }

    public (int ExitCode, string Output) RunCompLogEx(string args, string? currentDirectory = null)
    {
        currentDirectory ??= RootDirectory;
        var appDataDirectory = Path.Combine(currentDirectory, "localappdata");
        var writer = new System.IO.StringWriter();
        var app = new CompilerLogApp(
            currentDirectory,
            appDataDirectory,
            writer,
            OnCompilerCallReader);
        var ret = app.Run(TestUtil.ParseCommandLine(args).ToArray());
        if (Directory.Exists(appDataDirectory))
        {
            Assert.IsEmpty(Directory.EnumerateFileSystemEntries(appDataDirectory));
        }

        var output = writer.ToString();
        TestOutputHelper.WriteLine(output);
        return (ret, output);
    }

    private void RunWithBoth(LogData logData, Action<string> action)
    {
        Assert.IsNotNull(logData.BinaryLogPath);
        action(logData.BinaryLogPath);
        action(logData.CompilerLogPath);
    }

    [TestMethod]
    public void AnalyzersBoth()
    {
        RunWithBoth(Fixture.Console.Value, void (string logPath) =>
        {
            AssertCompilerCallReader(void (ICompilerCallReader reader) => AssertCorrectReader(reader, logPath));
            var (exitCode, output) = RunCompLogEx($@"analyzers ""{logPath}""");
            Assert.AreEqual(Constants.ExitSuccess, exitCode);
            StringAssert.Contains(output, "Microsoft.CodeAnalysis.NetAnalyzers.dll");
        });
    }

    [TestMethod]
    public void AnalyzersHelp()
    {
        var (exitCode, output) = RunCompLogEx($"analyzers -h");
        Assert.AreEqual(Constants.ExitSuccess, exitCode);
        StringAssert.StartsWith(output, "complog analyzers [OPTIONS]");
    }

    /// <summary>
    /// The <c>--strip</c> option is defined in both <c>analyzers</c> and <c>replay</c> commands
    /// independently. Verify the help text stays in sync.
    /// </summary>
    [TestMethod]
    public void AnalyzersStripHelpMatchesReplay()
    {
        var (_, analyzersHelp) = RunCompLogEx("analyzers -h");
        var (_, replayHelp) = RunCompLogEx("replay -h");

        var stripLine = (string output) => output
            .Split('\n')
            .Select(l => l.Trim())
            .First(l => l.StartsWith("--strip"));

        Assert.AreEqual(stripLine(analyzersHelp), stripLine(replayHelp));
    }

    /// <summary>
    /// The analyzers can still be listed if the project file is deleted as long as the
    /// analyzers are still on disk
    /// </summary>
    [TestMethod]
    public void AnalyzersProjectFilesDeleted()
    {
        var (exitCode, output) = RunCompLogEx($"analyzers {ClassFixture.RemovedConsoleProject.Value.BinaryLogPath}");
        Assert.AreEqual(Constants.ExitSuccess, exitCode);
        StringAssert.Contains(output, "CSharp.NetAnalyzers.dll");
    }

    [TestMethod]
    public void AnalyzersBadOption()
    {
        var (exitCode, output) = RunCompLogEx($"analyzers {ClassFixture.RemovedConsoleProject.Value.BinaryLogPath} --not-an-option");
        Assert.AreNotEqual(Constants.ExitSuccess, exitCode);
        StringAssert.StartsWith(output, "Extra arguments");
    }

    [TestMethod]
    public void AnalyzersSimple()
    {
        var (exitCode, output) = RunCompLogEx($@"analyzers ""{Fixture.Console.Value.BinaryLogPath}""");
        Assert.AreEqual(Constants.ExitSuccess, exitCode);
        Assert.IsFalse(output.Contains("Analyzers:"));
        Assert.IsFalse(output.Contains("Generators:"));

        (exitCode, output) = RunCompLogEx($@"analyzers ""{Fixture.Console.Value.BinaryLogPath}"" -t");
        Assert.AreEqual(Constants.ExitSuccess, exitCode);
        StringAssert.Contains(output, "Analyzers:");
        StringAssert.Contains(output, "Generators:");
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AnalyzersPath(bool includePath)
    {
        var projectFilePath = Fixture.GetWritableCopy(Fixture.Console.Value, Root);
        var arg = includePath ? "--path" : "";
        var (exitCode, output) = RunCompLogEx($@"analyzers ""{projectFilePath}"" {arg}");
        Assert.AreEqual(Constants.ExitSuccess, exitCode);
        StringAssert.Contains(output, "Microsoft.CodeAnalysis.NetAnalyzers.dll");
        if (includePath)
        {
            StringAssert.Contains(output, $"{Path.DirectorySeparatorChar}Microsoft.CodeAnalysis.NetAnalyzers.dll");
        }
        else
        {
            Assert.IsFalse(output.Contains($"{Path.DirectorySeparatorChar}Microsoft.CodeAnalysis.NetAnalyzers.dll"));
        }
    }

    /// <summary>
    /// Verify that <c>complog analyzers --strip=always</c> and <c>--strip=never</c> are
    /// accepted and produce successful output.
    /// </summary>
    [TestMethod]
    [DataRow("always")]
    [DataRow("never")]
    [DataRow("auto")]
    public void AnalyzersStripOption(string stripValue)
    {
        var (exitCode, output) = RunCompLogEx($@"analyzers --strip={stripValue} ""{Fixture.Console.Value.BinaryLogPath}""");
        Assert.AreEqual(Constants.ExitSuccess, exitCode);
        StringAssert.Contains(output, "Microsoft.CodeAnalysis.NetAnalyzers.dll");
    }

    /// <summary>
    /// Verify that <c>complog analyzers --strip=bad</c> produces a failure.
    /// </summary>
    [TestMethod]
    public void AnalyzersStripBadValue()
    {
        var (exitCode, output) = RunCompLogEx($@"analyzers --strip=bad ""{Fixture.Console.Value.BinaryLogPath}""");
        Assert.AreEqual(Constants.ExitFailure, exitCode);
        StringAssert.Contains(output, "Unknown strip value");
    }

    [TestMethod]
    public void BadCommand()
    {
        var (exitCode, output) = RunCompLogEx("invalid");
        Assert.AreNotEqual(Constants.ExitSuccess, exitCode);
        StringAssert.Contains(output, @"""invalid"" is not a valid command");
    }

    [TestMethod]
    [DataRow("", "msbuild.complog")]
    [DataRow("--out custom.complog", "custom.complog")]
    [DataRow("-o custom.complog", "custom.complog")]
    public void Create(string extra, string fileName)
    {
        var logData = Fixture.ClassLibMulti.Value;
        Assert.AreEqual(Constants.ExitSuccess, RunCompLog($@"create {extra} -f {TestUtil.TestTargetFramework} -p {Path.GetFileName(logData.ProjectFilePath)} ""{logData.BinaryLogPath}"""));
        var complogPath = Path.Combine(RootDirectory, fileName);
        Assert.IsTrue(File.Exists(complogPath));
    }

    [TestMethod]
    public void CreateProjectFile()
    {
        RunDotNet("new console --name console -o .");
        Assert.AreEqual(Constants.ExitSuccess, RunCompLog($"create console.csproj -o msbuild.complog"));
        var complogPath = Path.Combine(RootDirectory, "msbuild.complog");
        using var reader = CompilerLogReader.Create(complogPath, BasicAnalyzerKind.None);
        Assert.ContainsSingle(reader.ReadAllCompilerCalls());
    }

    /// <summary>
    /// Explicit build target overrides the implicit -t:Rebuild
    /// </summary>
    [TestMethod]
    public void CreateNoopBuild()
    {
        RunDotNet("new console --name console -o .");
        RunDotNet("build");
        Assert.AreEqual(Constants.ExitFailure, RunCompLog($"create console.csproj -o msbuild.complog -- -t:Build"));
        var complogPath = Path.Combine(RootDirectory, "msbuild.complog");
        using var reader = CompilerLogReader.Create(complogPath, BasicAnalyzerKind.None);
        Assert.IsEmpty(reader.ReadAllCompilerCalls());
    }

    /// <summary>
    /// Verify that create will work given a project file and do an implicit build to get the
    /// compiler log information.
    /// </summary>
    [TestMethod]
    public void CreateWithBuild()
    {
        RunCore(Fixture.Console.Value);
        RunCore(Fixture.ClassLib.Value);
        void RunCore(LogData logData)
        {
            var projectFilePath = Fixture.GetWritableCopy(logData, Root);
            var directory = Path.GetDirectoryName(projectFilePath)!;
            var complogPath = Path.Combine(RootDirectory, "msbuild.complog");
            Assert.AreEqual(Constants.ExitSuccess, RunCompLog($@"create ""{projectFilePath}"" -o ""{complogPath}"""));
            var reader = CompilerLogReader.Create(complogPath, BasicAnalyzerKind.None);
            Assert.IsNotEmpty(reader.ReadAllCompilerCalls());
            reader.Dispose();
            File.Delete(complogPath);
        }
    }

    [WindowsFact]
    public void CreateCapturesWpfTemporaryCompile()
    {
        Debug.Assert(Fixture.WpfApp is not null);
        var logData = Fixture.WpfApp.Value;

        // Create a compiler log from the solution binary log that contains the WPF project
        var complogPath = Path.Combine(RootDirectory, "wpf-test.complog");
        var (exitCode, output) = RunCompLogEx($@"create ""{logData.BinaryLogPath}"" -o {complogPath}");
        Assert.AreEqual(Constants.ExitSuccess, exitCode);
        Assert.IsTrue(File.Exists(complogPath));

        // Verify that the created compiler log contains WPF temporary compile
        using var reader = CompilerLogReader.Create(complogPath);
        var compilerCalls = reader.ReadAllCompilerCalls();

        // Should have WPF-related compiler calls (WpfTemporaryCompile should be captured by default)
        var wpfTempCompile = compilerCalls.FirstOrDefault(c => c.Kind == CompilerCallKind.WpfTemporaryCompile);
        Assert.IsNotNull(wpfTempCompile);

        // Should also have the regular compile for the WPF project
        var regularCompile = compilerCalls.FirstOrDefault(c => c.Kind == CompilerCallKind.Regular && c.ProjectFilePath == logData.ProjectFilePath);
        Assert.IsNotNull(regularCompile);
    }

    /// <summary>
    /// When the resulting compiler log is empty an error should be returned cause clearly
    /// there was a mistake somewhere on the command line.
    /// </summary>
    [DataRow(true)]
    [DataRow(false)]
    [TestMethod]
    public void CreateEmpty(bool complog)
    {
        var logData = Fixture.Console.Value;
        var logFilePath = complog ? logData.CompilerLogPath : logData.BinaryLogPath;
        Assert.IsNotNull(logFilePath);
        var result = RunCompLog($"create -p does-not-exist.csproj {logFilePath}");
        Assert.AreNotEqual(Constants.ExitSuccess, result);
    }

    [TestMethod]
    public void CreateFullPath()
    {
        RunDotNet($"new console --name example --output .");
        RunDotNet("build -bl -nr:false");
        Assert.AreEqual(Constants.ExitSuccess, RunCompLog($"create {GetBinaryLogFullPath()}", RootDirectory));
    }

    [TestMethod]
    public void CreateOverRemovedProject()
    {
        var (exitCode, output) = RunCompLogEx($"create {ClassFixture.RemovedConsoleProject.Value.BinaryLogPath}");
        Assert.AreEqual(Constants.ExitSuccess, exitCode);
        StringAssert.Contains(output, RoslynUtil.GetDiagnosticMissingFile(""));
    }

    [TestMethod]
    [DataRow("-h")]
    [DataRow("-help")]
    public void CreateHelp(string arg)
    {
        Assert.AreEqual(Constants.ExitFailure, RunCompLog($"create {arg}"));
    }

    [TestMethod]
    public void CreateExistingComplog()
    {
        var complogPath = Path.Combine(RootDirectory, "file.complog");
        File.WriteAllText(complogPath, "");
        Assert.AreEqual(Constants.ExitFailure, RunCompLog($"create {complogPath}"));
    }

    [TestMethod]
    public void CreateExtraArguments()
    {
        Assert.AreEqual(Constants.ExitFailure, RunCompLog($"create {Fixture.Console.Value.BinaryLogPath} extra"));
    }

    [TestMethod]
    public void CreateFilePathOutput()
    {
        var projectFilePath = Fixture.GetWritableCopy(Fixture.ClassLib.Value, Root);
        var complogFilePath = Path.Combine(Root.DirectoryPath, "file.complog");
        var (exitCode, output) = RunCompLogEx($@"create ""{projectFilePath}"" -o {complogFilePath}");
        Assert.AreEqual(Constants.ExitSuccess, exitCode);
        StringAssert.Contains(output, $"Wrote {complogFilePath}");
    }

    [TestMethod]
    public void CreateMultipleFiles()
    {
        File.Copy(ClassFixture.ConsoleWithDiagnostics.Value.BinaryLogPath, Path.Combine(RootDirectory, "console1.binlog"));
        File.Copy(ClassFixture.ConsoleWithDiagnostics.Value.BinaryLogPath, Path.Combine(RootDirectory, "console2.binlog"));
        var (exitCode, output) = RunCompLogEx($"create");
        Assert.AreEqual(Constants.ExitSuccess, exitCode);
        StringAssert.Contains(output, $"Found multiple log files in {RootDirectory}");
    }

    [TestMethod]
    public void HashBadCommand()
    {
        var (exitCode, output) = RunCompLogEx($"hash move {Fixture.Console.Value.BinaryLogPath}");
        Assert.AreNotEqual(Constants.ExitSuccess, exitCode);
        StringAssert.Contains(output, "move is not a valid command");
    }

    [TestMethod]
    public void HashNoCommand()
    {
        var (exitCode, output) = RunCompLogEx("hash");
        Assert.AreNotEqual(Constants.ExitSuccess, exitCode);
        StringAssert.Contains(output, "Need a subcommand");
    }

    [TestMethod]
    public void HashHelp()
    {
        var (exitCode, output) = RunCompLogEx("hash help");
        Assert.AreEqual(Constants.ExitSuccess, exitCode);
        StringAssert.Contains(output, "complog hash [command] [args]");
    }

    [TestMethod]
    public void HashPrintSimple()
    {
        var logData = Fixture.Console.Value;
        Assert.IsNotNull(logData.BinaryLogPath);
        AddContentHashToTestArtifacts();

        var (exitCode, output) = RunCompLogEx($@"hash print ""{logData.BinaryLogPath}""");
        Assert.AreEqual(Constants.ExitSuccess, exitCode);
        StringAssert.Matches(output, new Regex($"console [0-9A-F]+"));

        // Save the full content to test artifacts so we can compare it to what is
        // seen locally.
        void AddContentHashToTestArtifacts()
        {
            var reader = CompilerLogReader.Create(logData.BinaryLogPath, BasicAnalyzerKind.None);
            var compilerCall = reader.ReadAllCompilerCalls().Single();
            var compilationData = reader.ReadCompilationData(compilerCall);
            var contentHash = compilationData.GetContentHash();
            AddContentToTestArtifacts("console-hash.txt", contentHash);
        }
    }

    [TestMethod]
    public void HashPrintAll()
    {
        var logData = Fixture.ClassLibMulti.Value;
        Assert.IsNotNull(logData.BinaryLogPath);

        AddContentHashToTestArtifacts();
        var (exitCode, output) = RunCompLogEx($@"hash print ""{logData.BinaryLogPath}""");
        Assert.AreEqual(Constants.ExitSuccess, exitCode);
        StringAssert.Matches(output, new Regex($"classlibmulti-{TestUtil.TestTargetFramework} [0-9A-F]+"));

        // Save the full content to test artifacts so we can compare it to what is
        // seen locally.
        void AddContentHashToTestArtifacts()
        {
            var reader = CompilerLogReader.Create(logData.BinaryLogPath, BasicAnalyzerKind.None);
            foreach (var compilerCall in reader.ReadAllCompilerCalls())
            {
                var compilationData = reader.ReadCompilationData(compilerCall);
                var contentHash = compilationData.GetContentHash();
                AddContentToTestArtifacts($"{compilerCall.GetDiagnosticName()}.txt", contentHash);
            }
        }
    }

    [TestMethod]
    public void HashPrintHelp()
    {
        var (exitCode, output) = RunCompLogEx("hash print -h");
        Assert.AreEqual(Constants.ExitSuccess, exitCode);
        StringAssert.StartsWith(output, "complog hash print [OPTIONS]");
    }

    [TestMethod]
    public void HashPrintBadOption()
    {
        var (exitCode, output) = RunCompLogEx("hash print --does-not-exist");
        Assert.AreNotEqual(Constants.ExitSuccess, exitCode);
        StringAssert.Contains(output, "complog hash print [OPTIONS]");
    }

    [TestMethod]
    public void HashExportInline()
    {
        var dir = Root.NewDirectory();
        RunDotNet($"new console --name example --output .", dir);
        var (exitCode, output) = RunCompLogEx($"hash export -i", dir);
        Assert.AreEqual(Constants.ExitSuccess, exitCode);
        StringAssert.Contains(output, "Generating hash files inline");

        var identityFilePath = Path.Combine(dir, "build-identity-hash.txt");
        var contentFilePath = Path.Combine(dir, "build-content-hash.txt");
        AddFileToTestArtifacts(contentFilePath);

        Assert.IsTrue(File.Exists(identityFilePath));
        Assert.IsTrue(File.Exists(contentFilePath));
        var actualContentHash = File.ReadAllText(contentFilePath);
        StringAssert.Contains(actualContentHash, @"""outputKind"": ""ConsoleApplication""");
        StringAssert.Contains(actualContentHash, @"""moduleName"": ""example.dll""");
    }

    [TestMethod]
    public void HashExportFull()
    {
        var dir = Root.NewDirectory();
        RunDotNet($"new console --name example --output .", dir);

        var outDir = Root.NewDirectory();
        var (exitCode, output) = RunCompLogEx($"hash export -o {outDir} ", dir);
        Assert.AreEqual(Constants.ExitSuccess, exitCode);

        var identityFilePath = Path.Combine(outDir, "example", "build-identity-hash.txt");
        Assert.IsTrue(File.Exists(identityFilePath));
        var contentFilePath = Path.Combine(outDir, "example", "build-content-hash.txt");
        Assert.IsTrue(File.Exists(identityFilePath));
        StringAssert.Contains(File.ReadAllText(contentFilePath).Replace("\r\n", "\n"), """
                    "outputKind": "ConsoleApplication",
                    "moduleName": "example.dll",
              """.Replace("\r\n", "\n"));
    }

    [TestMethod]
    public void HashExportBadOption()
    {
        var (exitCode, output) = RunCompLogEx("hash export --does-not-exist");
        Assert.AreNotEqual(Constants.ExitSuccess, exitCode);
        StringAssert.Contains(output, "complog hash export [OPTIONS]");
    }

    [TestMethod]
    public void HashExportInlineAndOutput()
    {
        var (exitCode, output) = RunCompLogEx("hash export --inline --out example");
        Assert.AreNotEqual(Constants.ExitSuccess, exitCode);
        StringAssert.Contains(output, "complog hash export [OPTIONS]");
    }

    [TestMethod]
    public void HashExportHelp()
    {
        var (exitCode, output) = RunCompLogEx("hash export -h");
        Assert.AreEqual(Constants.ExitSuccess, exitCode);
        StringAssert.Contains(output, "complog hash export [OPTIONS]");
    }

    [TestMethod]
    public void HashInlineAndOutput()
    {
        var dir = Root.NewDirectory();
        var (exitCode, output) = RunCompLogEx($"id -i -o blah");
        Assert.AreNotEqual(Constants.ExitSuccess, exitCode);
    }

    [TestMethod]
    public void HashBadOption()
    {
        var (exitCode, output) = RunCompLogEx($"id -blah");
        Assert.AreNotEqual(Constants.ExitSuccess, exitCode);
    }

    [TestMethod]
    public void References()
    {
        RunWithBoth(Fixture.Console.Value, logPath =>
        {
            AssertCompilerCallReader(reader => AssertCorrectReader(reader, logPath));
            Assert.AreEqual(Constants.ExitSuccess, RunCompLog($@"ref -o {RootDirectory} ""{logPath}"""));
            Assert.IsNotEmpty(Directory.EnumerateFiles(Path.Combine(RootDirectory, "console", "refs"), "*.dll"));
            Assert.IsNotEmpty(Directory.EnumerateFiles(Path.Combine(RootDirectory, "console", "analyzers"), "*.dll", SearchOption.AllDirectories));
        });
    }

    [TestMethod]
    public void ReferencesHelp()
    {
        var (exitCode, output) = RunCompLogEx($"ref -h");
        Assert.AreEqual(Constants.ExitSuccess, exitCode);
        StringAssert.StartsWith(output, "complog ref [OPTIONS]");
    }

    [TestMethod]
    public void ReferencesBadOption()
    {
        var (exitCode, output) = RunCompLogEx($"ref --not-an-option");
        Assert.AreEqual(Constants.ExitFailure, exitCode);
        StringAssert.Contains(output, "complog ref [OPTIONS]");
    }

    /// <summary>
    /// Logs created from a Roslyn workspace lack emit-time inputs, so the rsp / replay / export
    /// commands warn about the fidelity limits. Build-derived logs must not warn.
    /// </summary>
    [TestMethod]
    public void ResponseWorkspaceLogWarns()
    {
        var complogPath = Path.Combine(RootDirectory, "workspace.complog");
        using (var solutionReader = SolutionReader.Create(Fixture.Console.Value.CompilerLogPath, BasicAnalyzerKind.None))
        using (var workspace = new AdhocWorkspace())
        {
            workspace.AddSolution(solutionReader.ReadSolutionInfo());
            var result = CompilerLogUtil.TryCreateFromWorkspace(workspace, complogPath, cancellationToken: CancellationToken);
            Assert.IsTrue(result.Succeeded);
        }

        var (exitCode, output) = RunCompLogEx($@"rsp ""{complogPath}""");
        Assert.AreEqual(Constants.ExitSuccess, exitCode);
        StringAssert.Contains(output, "created from a Roslyn workspace");

        (exitCode, output) = RunCompLogEx($@"rsp ""{Fixture.Console.Value.CompilerLogPath}""");
        Assert.AreEqual(Constants.ExitSuccess, exitCode);
        Assert.IsFalse(output.Contains("created from a Roslyn workspace"));
    }

    [TestMethod]
    public void ResponseSingleLine()
    {
        var exitCode = RunCompLog($@"rsp ""{Fixture.Console.Value.BinaryLogPath}"" -s");
        Assert.AreEqual(Constants.ExitSuccess, exitCode);
        var rsp = Path.Combine(RootDirectory, @".complog", "rsp", "console", "build.rsp");
        Assert.IsTrue(File.Exists(rsp));

        var lines = File.ReadAllLines(rsp);
        Assert.ContainsSingle(lines);
        StringAssert.Contains(lines[0], "Program.cs");
    }

    [TestMethod]
    public void ResponseOutputPath()
    {
        var dir = Root.NewDirectory("output");
        var exitCode = RunCompLog($@"rsp ""{Fixture.Console.Value.BinaryLogPath}"" -o {dir}");
        Assert.AreEqual(Constants.ExitSuccess, exitCode);
        var rsp = Path.Combine(dir, "console", "build.rsp");
        Assert.IsTrue(File.Exists(rsp));
        Assert.IsTrue(File.ReadAllLines(rsp).Contains("Program.cs"));
    }

    [TestMethod]
    public void ResponseProjectFilter()
    {
        var exitCode = RunCompLog($@"rsp ""{Fixture.Console.Value.BinaryLogPath}""");
        Assert.AreEqual(Constants.ExitSuccess, exitCode);
        var rspBaseDir = Path.Combine(RootDirectory, ".complog", "rsp");
        var rsp = Path.Combine(rspBaseDir, "console", "build.rsp");
        Assert.IsTrue(File.Exists(rsp));
        Assert.IsTrue(File.ReadAllLines(rsp).Contains("Program.cs"));
        Assert.ContainsSingle(Directory.EnumerateDirectories(rspBaseDir));
    }

    [TestMethod]
    public void ResponseOnCompilerLog()
    {
        var logData = Fixture.ClassLibMulti.Value;
        Assert.IsNotNull(logData.BinaryLogPath);

        var complogPath = Path.Combine(RootDirectory, "msbuild.complog");
        Assert.IsEmpty(CompilerLogUtil.ConvertBinaryLog(logData.BinaryLogPath, complogPath));
        Assert.AreEqual(Constants.ExitSuccess, RunCompLog($"rsp {complogPath}"));
    }

    [TestMethod]
    public void ResponseOnInvalidFileType()
    {
        var (exitCode, output) = RunCompLogEx($"rsp data.txt -p console.csproj");
        Assert.AreEqual(Constants.ExitFailure, exitCode);
        StringAssert.Contains(output, "Not a valid log");
    }

    [TestMethod]
    public void ResponseAll()
    {
        var exitCode = RunCompLog($@"rsp ""{Fixture.Console.Value.BinaryLogPath}""");
        Assert.AreEqual(Constants.ExitSuccess, exitCode);
        var rsp = Path.Combine(RootDirectory, @".complog", "rsp", "console", "build.rsp");
        Assert.IsTrue(File.Exists(rsp));
        Assert.IsTrue(File.ReadAllLines(rsp).Contains("Program.cs"));
    }

    [TestMethod]
    public void ResponseMultiTarget()
    {
        var exitCode = RunCompLog($@"rsp ""{Fixture.ClassLibMulti.Value.BinaryLogPath}""");
        Assert.AreEqual(Constants.ExitSuccess, exitCode);
        Assert.IsTrue(File.Exists(Path.Combine(RootDirectory, ".complog", "rsp", "classlibmulti-net6.0", "build.rsp")));
        Assert.IsTrue(File.Exists(Path.Combine(RootDirectory, ".complog", "rsp", $"classlibmulti-{TestUtil.TestTargetFramework}", "build.rsp")));
    }

    [TestMethod]
    public void ResponseNoLogArgument()
    {
        var consoleDir = Path.GetDirectoryName(Fixture.Console.Value.ProjectFilePath)!;
        var (exitCode, output) = RunCompLogEx($"rsp -o {RootDirectory}", consoleDir);
        TestOutputHelper.WriteLine(output);
        Assert.AreEqual(Constants.ExitSuccess, exitCode);
        Assert.IsTrue(File.Exists(Path.Combine(RootDirectory, "console", "build.rsp")));
    }

    [TestMethod]
    public void ResponseNoLogAvailable()
    {
        var dir = Root.NewDirectory("empty");
        var exitCode = RunCompLog($"rsp", dir);
        Assert.AreEqual(Constants.ExitFailure, exitCode);
    }

    [TestMethod]
    public void ResponseHelp()
    {
        var (exitCode, output) = RunCompLogEx($"rsp -h");
        Assert.AreEqual(Constants.ExitSuccess, exitCode);
        StringAssert.StartsWith(output, "complog rsp [OPTIONS]");
    }

    [TestMethod]
    public void ResponseBadOption()
    {
        var (exitCode, output) = RunCompLogEx($"rsp --not-an-option");
        Assert.AreEqual(Constants.ExitFailure, exitCode);
        StringAssert.Contains(output, "complog rsp [OPTIONS]");
    }

    [TestMethod]
    public void ResponseInline()
    {
        var dir = Root.NewDirectory();
        RunDotNet($"new console --name example --output .", dir);
        var (exitCode, output) = RunCompLogEx($"rsp -i", dir);
        Assert.AreEqual(Constants.ExitSuccess, exitCode);
        StringAssert.Contains(output, "Generating response files inline");
        Assert.IsTrue(File.Exists(Path.Combine(dir, "build.rsp")));
    }

    [TestMethod]
    public void ResponseInlineMultiTarget()
    {
        var logData = Fixture.ClassLibMulti.Value;
        var dir = Root.CopyDirectory(Path.GetDirectoryName(logData.ProjectFilePath)!);
        var fileName = Path.GetFileName(logData.ProjectFilePath);
        var (exitCode, output) = RunCompLogEx($"rsp -i {fileName}", dir);
        Assert.AreEqual(Constants.ExitSuccess, exitCode);
        StringAssert.Contains(output, "Generating response files inline");
        Assert.IsTrue(File.Exists(Path.Combine(dir, "build-net6.0.rsp")));
        Assert.IsTrue(File.Exists(Path.Combine(dir, $"build-{TestUtil.TestTargetFramework}.rsp")));
    }

    [TestMethod]
    public void ResponseInlineWithOutput()
    {
        var (exitCode, _) = RunCompLogEx($"rsp -i -o {RootDirectory}");
        Assert.AreEqual(Constants.ExitFailure, exitCode);
    }

    [TestMethod]
    public void ResponseLinuxComplog()
    {
        var path = Path.Combine(RootDirectory, "console.complog");
        File.WriteAllBytes(path, ResourceLoader.GetResourceBlob("linux-console.complog"));
        var (exitCode, output) = RunCompLogEx($"rsp {path}");
        Assert.AreEqual(Constants.ExitSuccess, exitCode);
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            StringAssert.Contains(output, "generated on different operating system");
        }
    }

    [TestMethod]
    [DataRow("", false)]
    [DataRow("-n", true)]
    [DataRow("--no-analyzers", true)]
    public void ExportCompilerLog(string arg, bool excludeAnalyzers)
    {
        RunWithBoth(Fixture.Console.Value, logPath =>
        {
            using var exportDir = new TempDir();

            AssertCompilerCallReader(reader => Assert.AreEqual(BasicAnalyzerKind.None, reader.BasicAnalyzerKind));
            Assert.AreEqual(Constants.ExitSuccess, RunCompLog($@"export -o {exportDir.DirectoryPath} {arg} ""{logPath}"" ", RootDirectory));

            // Now run the generated build.cmd and see if it succeeds;
            var exportPath = Path.Combine(exportDir.DirectoryPath, "console");
            var buildResult = TestUtil.RunBuildCmd(exportPath);
            Assert.IsTrue(buildResult.Succeeded);

            // Check that the RSP file matches the analyzer intent
            var rspPath = Path.Combine(exportPath, "build.rsp");
            var anyAnalyzers = File.ReadAllLines(rspPath)
                .Any(x => x.StartsWith("/analyzer:", StringComparison.Ordinal));
            Assert.AreEqual(!excludeAnalyzers, anyAnalyzers);
        });
    }

    [TestMethod]
    public void ExportCompilerLogNoConfig()
    {
        RunWithBoth(Fixture.ConsoleComplex.Value, logPath =>
        {
            using var exportDir = new TempDir();
            Assert.AreEqual(Constants.ExitSuccess, RunCompLog($@"export --no-config -o {exportDir.DirectoryPath} ""{logPath}"" ", RootDirectory));

            var exportPath = Path.Combine(exportDir.DirectoryPath, "console-complex");
            var rspLines = File.ReadAllLines(Path.Combine(exportPath, "build.rsp"));
            ExportUtilTests.AssertNoConfigOptionsInRsp(rspLines);
            ExportUtilTests.AssertNoConfigFilesOnDisk(exportPath);
        });
    }

    [TestMethod]
    public void ExportCompilerLogSimple()
    {
        RunWithBoth(Fixture.ConsoleComplex.Value, logPath =>
        {
            using var exportDir = new TempDir();
            Assert.AreEqual(Constants.ExitSuccess, RunCompLog($@"export --simple -o {exportDir.DirectoryPath} ""{logPath}"" ", RootDirectory));

            var exportPath = Path.Combine(exportDir.DirectoryPath, "console-complex");
            var rspLines = File.ReadAllLines(Path.Combine(exportPath, "build.rsp"));
            Assert.IsFalse(rspLines.Any(l => l.StartsWith("/analyzer:", StringComparison.Ordinal)));
            ExportUtilTests.AssertNoConfigOptionsInRsp(rspLines);
        });
    }

    [WindowsFact]
    public void ExportCompilerLogVs()
    {
        List<VisualStudioInstallation> compilers;
        try
        {
            compilers = VisualStudioUtil.GetInstallations();
        }
        catch (COMException e) when (e.HResult == unchecked((int)0x80040154))
        {
            Assert.Inconclusive("Visual Studio Setup Configuration is not registered.");
            return;
        }

        RunWithBoth(Fixture.Console.Value, logPath =>
        {
            using var exportDir = new TempDir();
            var (exitCode, output) = RunCompLogEx($@"export --vs -o {exportDir.DirectoryPath} ""{logPath}""");

            if (compilers.Count == 0)
            {
                Assert.AreEqual(Constants.ExitFailure, exitCode);
                StringAssert.Contains(output, "No Visual Studio installations with csc.exe were found.");
                return;
            }

            Assert.AreEqual(Constants.ExitSuccess, exitCode);

            var exportPath = Path.Combine(exportDir.DirectoryPath, "console");
            var buildScripts = Directory.EnumerateFiles(exportPath, "build*.cmd").ToList();
            Assert.IsNotEmpty(buildScripts);

            var buildResult = TestUtil.RunBuildCmd(exportPath);
            TestOutputHelper.WriteLine(buildResult.StandardOut);
            TestOutputHelper.WriteLine(buildResult.StandardError);
            Assert.IsTrue(buildResult.Succeeded);
        });
    }

    [UnixFact]
    public void ExportCompilerLogVsUnsupported()
    {
        var logPath = Fixture.Console.Value.CompilerLogPath;
        var (exitCode, output) = RunCompLogEx($@"export --vs ""{logPath}""");
        Assert.AreEqual(Constants.ExitFailure, exitCode);
        StringAssert.Contains(output, "The --vs option is only supported on Windows.");
    }

    /// <summary>
    /// The --all option should force all the compilations, including satellite ones, to be exported.
    /// </summary>
    [TestMethod]
    public void ExportSatellite()
    {
        using var exportDir = new TempDir();
        Assert.AreEqual(Constants.ExitSuccess, RunCompLog($@"export -o {exportDir.DirectoryPath} --all ""{Fixture.ClassLibWithResourceLibs.Value.BinaryLogPath}""", RootDirectory));
        Assert.AreEqual(3, Directory.EnumerateDirectories(exportDir.DirectoryPath).Count());
    }

    /// <summary>
    /// Lacking the --all option only the core assemblies should be generated
    /// </summary>
    [TestMethod]
    public void ExportSatelliteDefault()
    {
        using var exportDir = new TempDir();
        Assert.AreEqual(Constants.ExitSuccess, RunCompLog($@"export -o {exportDir.DirectoryPath} ""{Fixture.ClassLibWithResourceLibs.Value.BinaryLogPath}""", RootDirectory));
        Assert.ContainsSingle(Directory.EnumerateDirectories(exportDir.DirectoryPath));
    }

    [TestMethod]
    public void ExportSolution()
    {
        RunWithBoth(Fixture.Console.Value, logPath =>
        {
            using var exportDir = new TempDir();
            Assert.AreEqual(Constants.ExitSuccess, RunCompLog($@"export --solution -o {exportDir.DirectoryPath} ""{logPath}""", RootDirectory));

            var solutionFile = Path.Combine(exportDir.DirectoryPath, "export.slnx");
            Assert.IsTrue(File.Exists(solutionFile));

            var result = ProcessUtil.Run("dotnet", $"build \"{solutionFile}\"");
            TestOutputHelper.WriteLine(result.StandardOut);
            TestOutputHelper.WriteLine(result.StandardError);
            Assert.IsTrue(result.Succeeded, $"Build failed: {result.StandardOut}");
        });
    }

    [TestMethod]
    public void ExportHelp()
    {
        var (exitCode, output) = RunCompLogEx($"export -h");
        Assert.AreEqual(Constants.ExitSuccess, exitCode);
        StringAssert.StartsWith(output, "complog export [OPTIONS]");
    }

    [TestMethod]
    public void ExportBadOption()
    {
        var (exitCode, output) = RunCompLogEx($"export --not-an-option");
        Assert.AreEqual(Constants.ExitFailure, exitCode);
        StringAssert.Contains(output, "complog export [OPTIONS]");
    }

    [TestMethod]
    public void ExportBadProjectFilter()
    {
        var tuple = ClassFixture.ConsoleWithDiagnostics.Value;
        var (exitCode, output) = RunCompLogEx($"export -p does-not-exist.csproj {tuple.BinaryLogPath}");
        Assert.AreEqual(Constants.ExitSuccess, exitCode);
        StringAssert.Contains(output, "No compilations found");
    }

    [TestMethod]
    public void ExportEmptyLog()
    {
        var logFilePath = CreateEmptyLog(RootDirectory);
        var (exitCode, output) = RunCompLogEx($"export {logFilePath}");
        Assert.AreEqual(Constants.ExitSuccess, exitCode);
        StringAssert.Contains(output, "No compilations found in the log");

        static string CreateEmptyLog(string dir)
        {
            var logFilePath = Path.Combine(dir, "empty.complog");
            using var fileStream = new FileStream(logFilePath, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
            var builder = new CompilerLogBuilder(fileStream, []);
            builder.Close();
            return logFilePath;
        }
    }

    [TestMethod]
    [DataRow("help")]
    [DataRow("")]
    public void Help(string arg)
    {
        var (exitCode, output) = RunCompLogEx(arg);
        Assert.AreEqual(Constants.ExitSuccess, exitCode);
        StringAssert.StartsWith(output, "complog [command] [args]");
    }

    [TestMethod]
    public void HelpVerbose()
    {
        var (exitCode, output) = RunCompLogEx($"help -v");
        Assert.AreEqual(Constants.ExitSuccess, exitCode);
        StringAssert.StartsWith(output, "complog [command] [args]");
        StringAssert.Contains(output, "Commands can be passed a .complog, ");
    }

    [TestMethod]
    [DataRow("replay", "", null)]
    [DataRow("replay", "--none", BasicAnalyzerKind.None)]
    [DataRow("replay", "--analyzers inmemory", BasicAnalyzerKind.InMemory)]
    [DataRow("replay", "--analyzers ondisk", BasicAnalyzerKind.OnDisk)]
    [DataRow("replay", "--analyzers none", BasicAnalyzerKind.None)]
    [DataRow("replay", "--severity Error", null)]
    [DataRow("emit", "--none", BasicAnalyzerKind.None)]
    [DataRow("diagnostics", "--none", BasicAnalyzerKind.None)]
    public void ReplayWithArgs(string command, string arg, BasicAnalyzerKind? kind)
    {
        kind ??= BasicAnalyzerHost.DefaultKind;
        using var emitDir = new TempDir();
        AssertCompilerCallReader(reader =>
        {
            Assert.AreEqual(kind.Value, reader.BasicAnalyzerKind);
        });
        Assert.AreEqual(Constants.ExitSuccess, RunCompLog($"{command} {arg} {Fixture.Console.Value.CompilerLogPath}"));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("--none")]
    public void ReplayConsoleWithEmit(string arg)
    {
        using var emitDir = new TempDir();
        Assert.AreEqual(Constants.ExitSuccess, RunCompLog($@"replay {arg} -o {emitDir.DirectoryPath} ""{Fixture.Console.Value.BinaryLogPath}"""));

        AssertOutput(@"console\console.dll");
        AssertOutput(@"console\console.pdb");
        AssertOutput(@"console\ref\console.dll");

        void AssertOutput(string relativePath)
        {
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                relativePath = relativePath.Replace('\\', '/');
            }

            var filePath = Path.Combine(emitDir.DirectoryPath, relativePath);
            Assert.IsTrue(File.Exists(filePath));
        }
    }

    [TestMethod]
    public void ReplayMissingOutput()
    {
        using var emitDir = new TempDir();
        var (extiCode, output) = RunCompLogEx($"replay --out");
        Assert.AreEqual(Constants.ExitFailure, extiCode);
        StringAssert.Contains(output, "Missing required value");
    }

    [TestMethod]
    public void ReplayWithBadProjectFilter()
    {
        using var emitDir = new TempDir();
        var (extiCode, output) = RunCompLogEx($@"replay -p does-not-exist.csproj --severity Info ""{ClassFixture.ConsoleWithDiagnostics.Value.BinaryLogPath}""");
        Assert.AreEqual(Constants.ExitSuccess, extiCode);
        StringAssert.Contains(output, "No compilations found");
    }

    [TestMethod]
    public void ReplayWithDiagnostics()
    {
        using var emitDir = new TempDir();
        var (exitCode, output) = RunCompLogEx($@"replay --severity Info ""{ClassFixture.ConsoleWithDiagnostics.Value.BinaryLogPath}""");
        Assert.AreEqual(Constants.ExitFailure, exitCode);
        StringAssert.Contains(output, "CS0219");
    }

    [TestMethod]
    public void ReplayHelp()
    {
        var (exitCode, output) = RunCompLogEx($"replay -h");
        Assert.AreEqual(Constants.ExitSuccess, exitCode);
        StringAssert.StartsWith(output, "complog replay [OPTIONS]");
    }

    [TestMethod]
    public void ReplayNewCompiler()
    {
        string logFilePath = CreateBadLog();
        var (exitCode, output) = RunCompLogEx($"replay {logFilePath}");
        Assert.AreEqual(Constants.ExitSuccess, exitCode);
        StringAssert.Contains(output, "Compiler in log is newer than complog: 99.99.99.99 >");

        string CreateBadLog()
        {
            var logFilePath = Path.Combine(RootDirectory, "mutated.complog");
            CompilerLogUtil.ConvertBinaryLog(
                Fixture.Console.Value.BinaryLogPath!,
                logFilePath);
            MutateArchive(logFilePath, CancellationToken);
            return logFilePath;
        }

        static void MutateArchive(string complogFilePath, CancellationToken cancellationToken)
        {
            using var fileStream = new FileStream(complogFilePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            using var zipArchive = new ZipArchive(fileStream, ZipArchiveMode.Update, leaveOpen: true);
            using var entryStream = zipArchive.OpenEntryOrThrow(CommonUtil.GetCompilerEntryName(0));
            var infoPack = MessagePackSerializer.Deserialize<CompilationInfoPack>(entryStream, CommonUtil.SerializerOptions, cancellationToken);
            infoPack.CompilerAssemblyName = Regex.Replace(
                infoPack.CompilerAssemblyName!,
                @"\d+\.\d+\.\d+\.\d+",
                "99.99.99.99");
            entryStream.Position = 0;
            MessagePackSerializer.Serialize(entryStream, infoPack, CommonUtil.SerializerOptions, cancellationToken);
        }
    }

    [TestMethod]
    public void ReplayBadOption()
    {
        var (exitCode, output) = RunCompLogEx($"replay --not-an-option");
        Assert.AreEqual(Constants.ExitFailure, exitCode);
        StringAssert.Contains(output, "complog replay [OPTIONS]");
    }

    [TestMethod]
    public void ReplayWithBothLogs()
    {
        RunWithBoth(Fixture.Console.Value, void (string logFilePath) =>
        {
            AssertCompilerCallReader(void (ICompilerCallReader reader) => AssertCorrectReader(reader, logFilePath));
            RunCompLog($"replay {logFilePath}");
        });
    }

    /// <summary>
    /// When replaying with a project file, the binary log reader should be used
    /// </summary>
    [TestMethod]
    public void ReplayWithProject()
    {
        AssertCompilerCallReader(void (ICompilerCallReader reader) => Assert.IsInstanceOfType<BinaryLogReader>(reader));
        Assert.AreEqual(Constants.ExitSuccess, RunCompLog($@"replay ""{Fixture.Console.Value.ProjectFilePath}"""));
    }

    [TestMethod]
    [DynamicData(nameof(GetCustomCompilerArgument))]
    public void ReplayConsoleCustomCompiler(string customCompilerArgument, bool isOlderCompiler)
    {
        var exitCode = RunCompLog($@"replay {customCompilerArgument} ""{Fixture.Console.Value.BinaryLogPath}""");
        if (exitCode != Constants.ExitSuccess)
        {
            Assert.IsTrue(isOlderCompiler);
        }
    }

    [TestMethod]
    public void ReplayWithCustomCompilerInvalid()
    {
        var exitCode = RunCompLog($"replay --compiler \"{Root.DirectoryPath}\" {Fixture.Console.Value.BinaryLogPath}");
        Assert.AreNotEqual(Constants.ExitSuccess, exitCode);
    }

    [TestMethod]
    [DynamicData(nameof(GetBasicAnalyzerKinds))]
    public void GeneratedBoth(BasicAnalyzerKind basicAnalyzerKind)
    {
        RunWithBoth(Fixture.Console.Value, logPath =>
        {
            AssertCompilerCallReader(void (ICompilerCallReader reader) => AssertCorrectReader(reader, logPath));
            var dir = Root.NewDirectory("generated");
            var (exitCode, output) = RunCompLogEx($@"generated ""{logPath}"" -a {basicAnalyzerKind} -o {dir}");
            Assert.AreEqual(Constants.ExitSuccess, exitCode);
            Assert.ContainsSingle(Directory.EnumerateFiles(dir, "RegexGenerator.g.cs", SearchOption.AllDirectories));
            Directory.Delete(dir, recursive: true);
        });
    }

    [TestMethod]
    [DynamicData(nameof(GetCustomCompilerArgument))]
    public void GeneratedCustomCompilers(string customCompilerArgument, bool isOlderCompiler)
    {
        RunWithBoth(Fixture.Console.Value, logPath =>
        {
            var dir = Root.NewDirectory("generated");
            var (exitCode, output) = RunCompLogEx($@"generated ""{logPath}"" -o {dir} {customCompilerArgument}");
            if (exitCode != Constants.ExitSuccess)
            {
                Assert.IsTrue(isOlderCompiler);
            }
            else
            {
                Assert.ContainsSingle(Directory.EnumerateFiles(dir, "RegexGenerator.g.cs", SearchOption.AllDirectories));
            }
            Directory.Delete(dir, recursive: true);
        });
    }

    /// <summary>
    /// Verify the behavior when an invalid project filter is specified
    /// </summary>
    [TestMethod]
    public void GeneratedBadFilter()
    {
        RunWithBoth(Fixture.Console.Value, logPath =>
        {
            AssertCompilerCallReader(void (ICompilerCallReader reader) => AssertCorrectReader(reader, logPath));
            var (exitCode, output) = RunCompLogEx($@"generated ""{logPath}"" -p console-does-not-exist.csproj");
            Assert.AreEqual(Constants.ExitSuccess, exitCode);
            StringAssert.Contains(output, "No compilations found");
        });
    }

    [TestMethod]
    public void GeneratePdbMissing()
    {
        var dir = Root.NewDirectory();
        RunDotNet($"new console --name example --output .", dir);
        RunDotNet("build -bl -nr:false", dir);

        // Delete the PDB
        Directory.EnumerateFiles(dir, "*.pdb", SearchOption.AllDirectories).ForEach(File.Delete);

        var (exitCode, output) = RunCompLogEx($"generated {dir} -a None");
        Assert.AreNotEqual(Constants.ExitSuccess, exitCode);
        StringAssert.Contains(output, RoslynUtil.ErrorReadingGeneratedFilesDiagnosticDescriptor.Id);
    }

    [TestMethod]
    public void GeneratedHelp()
    {
        var (exitCode, output) = RunCompLogEx($"generated -h");
        Assert.AreEqual(Constants.ExitSuccess, exitCode);
        StringAssert.StartsWith(output, "complog generated [OPTIONS]");
    }

    [TestMethod]
    public void GeneratedBadArg()
    {
        var (exitCode, _) = RunCompLogEx($"generated -o");
        Assert.AreEqual(Constants.ExitFailure, exitCode);
    }

    [TestMethod]
    public void PrintAll()
    {
        var (exitCode, output) = RunCompLogEx($@"print ""{Fixture.ClassLibMulti.Value.BinaryLogPath}""");
        Assert.AreEqual(Constants.ExitSuccess, exitCode);
        StringAssert.Contains(output, $"classlibmulti.csproj ({TestUtil.TestTargetFramework})");
        StringAssert.Contains(output, $"classlibmulti.csproj ({TestUtil.TestTargetFramework})");
    }

    [TestMethod]
    public void PrintOne()
    {
        var logData = Fixture.ClassLibMulti.Value;
        var projectFileName = Path.GetFileName(logData.ProjectFilePath);
        var (exitCode, output) = RunCompLogEx($@"print ""{logData.BinaryLogPath}"" -f {TestUtil.TestTargetFramework}");
        Assert.AreEqual(Constants.ExitSuccess, exitCode);
        Assert.IsFalse(output.Contains($"{projectFileName} (net6.0)"));
        StringAssert.Contains(output, $"{projectFileName} ({TestUtil.TestTargetFramework})");
    }

    [TestMethod]
    public void PrintCompilers()
    {
        var (exitCode, output) = RunCompLogEx($@"print ""{Fixture.Console.Value.BinaryLogPath}"" -c");
        Assert.AreEqual(Constants.ExitSuccess, exitCode);

        using var reader = CompilerLogReader.Create(Fixture.Console.Value.BinaryLogPath!, BasicAnalyzerKind.None);
        var tuple = reader.ReadAllCompilerAssemblies().Single();
        StringAssert.Contains(output.Replace("\r\n", "\n"), $"""
            Compilers
            {'\t'}File Path: {tuple.FilePath}
            {'\t'}Assembly Name: {tuple.AssemblyName}
            {'\t'}Commit Hash: {tuple.CommitHash}
            """.Replace("\r\n", "\n"));
    }

    [TestMethod]
    public void PrintMSBuild()
    {
        var (exitCode, output) = RunCompLogEx($@"print ""{Fixture.Console.Value.BinaryLogPath}"" -m");
        Assert.AreEqual(Constants.ExitSuccess, exitCode);
        StringAssert.Contains(output, "MSBuild");
        StringAssert.Contains(output, "Command Line:");
    }

    [TestMethod]
    public void PrintMSBuildFromComplog()
    {
        var (exitCode, output) = RunCompLogEx($@"print ""{Fixture.Console.Value.CompilerLogPath}"" -m");
        Assert.AreEqual(Constants.ExitSuccess, exitCode);
        StringAssert.Contains(output, "MSBuild");
        StringAssert.Contains(output, "Command Line:");
    }

    [TestMethod]
    public void PrintMSBuildNoData()
    {
        // LinuxConsoleFromLog is an old-format complog that has no MSBuildData stored.
        var (exitCode, output) = RunCompLogEx($@"print ""{Fixture.LinuxConsoleFromLog.Value.CompilerLogPath}"" -m");
        Assert.AreEqual(Constants.ExitSuccess, exitCode);
        StringAssert.Contains(output, "MSBuild");
        StringAssert.Contains(output, "No MSBuild invocation info available");
    }

    /// <summary>
    /// Ensure that print can run without the code being present
    /// </summary>
    [TestMethod]
    public void PrintWithoutProject()
    {
        var (exitCode, output) = RunCompLogEx($"print {ClassFixture.RemovedConsoleProject.Value.BinaryLogPath} -c");
        Assert.AreEqual(Constants.ExitSuccess, exitCode);
        StringAssert.StartsWith(output, "Projects");
    }

    /// <summary>
    /// Engage the code to find files in the specified directory
    /// </summary>
    [TestMethod]
    public void PrintDirectory()
    {
        var filePath = Root.CopyFile(Fixture.Console.Value.BinaryLogPath!);
        Assert.AreEqual(Constants.ExitSuccess, RunCompLog($"print {filePath}"));
    }

    /// <summary>
    /// Engage the code to find files in the specified directory.Make sure that it works
    /// on builds that fail.
    /// </summary>
    [TestMethod]
    public void PrintDirectoryBadProject()
    {
        var dir = Path.GetDirectoryName(ClassFixture.ConsoleWithDiagnostics.Value.BinaryLogPath);
        Assert.AreEqual(Constants.ExitSuccess, RunCompLog($"print {dir}"));
    }

    [TestMethod]
    public void PrintHelp()
    {
        var (exitCode, output) = RunCompLogEx($"print -h");
        Assert.AreEqual(Constants.ExitSuccess, exitCode);
        StringAssert.StartsWith(output, "complog print [OPTIONS]");
    }

    [TestMethod]
    public void PrintError()
    {
        var (exitCode, output) = RunCompLogEx($"print --not-an-option");
        Assert.AreEqual(Constants.ExitFailure, exitCode);
        StringAssert.Contains(output, "complog print [OPTIONS]");
    }

    [WindowsFact]
    public void PrintKinds()
    {
        Debug.Assert(Fixture.WpfApp is not null);
        var logData = Fixture.WpfApp.Value;

        var (exitCode, output) = RunCompLogEx($@"print --all ""{logData.BinaryLogPath}""");
        Assert.AreEqual(Constants.ExitSuccess, exitCode);
        StringAssert.Contains(output, "WpfTemporaryCompile");

        (exitCode, output) = RunCompLogEx($@"print ""{logData.BinaryLogPath}""");
        Assert.AreEqual(Constants.ExitSuccess, exitCode);
        Assert.IsFalse(output.Contains("WpfTemporaryCompile"));
    }

    [TestMethod]
    public void PrintFrameworks()
    {
        var (exitCode, output) = RunCompLogEx($@"print --all ""{Fixture.ClassLibMulti.Value.BinaryLogPath}"" --framework {TestUtil.TestTargetFramework}");
        Assert.AreEqual(Constants.ExitSuccess, exitCode);
        StringAssert.Contains(output, $"({TestUtil.TestTargetFramework})");
    }

    [TestMethod]
    public void PrintBadFile()
    {
        var dir = Root.NewDirectory(Guid.NewGuid().ToString("N"));
        var file = Path.Combine(dir, "example.proj");
        var (exitCode, _) = RunCompLogEx($"print {file}");
        Assert.AreEqual(Constants.ExitFailure, exitCode);
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(100)]
    public void PrintDiffMetadata(int metadataVersion)
    {
        var dir = Root.NewDirectory("metadata");
        var filePath = Path.Combine(dir, "old.complog");
        Create();

        var (exitCode, output) = RunCompLogEx($"print {filePath}");
        Assert.AreEqual(Constants.ExitFailure, exitCode);
        StringAssert.Contains(output, "supported");

        void Create()
        {
            using var binlogStream = new FileStream(ClassFixture.ConsoleWithDiagnostics.Value.BinaryLogPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            using var complogStream = new FileStream(filePath, FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
            var result = CompilerLogUtil.TryConvertBinaryLog(binlogStream, complogStream, predicate: null, metadataVersion: metadataVersion);
            Assert.IsTrue(result.Succeeded);
        }
    }

    [TestMethod]
    public void PrintEmptyDirectory()
    {
        var dir = Root.NewDirectory("empty");
        var (exitCode, output) = RunCompLogEx($"print {dir}");
        Assert.AreEqual(Constants.ExitFailure, exitCode);
    }

    [TestMethod]
    public void PrintZipWithComplog()
    {
        var dir = Root.NewDirectory("empty");
        var zipFilePath = Path.Combine(dir, "example.zip");
        var exitCode = RunCompLog($@"create ""{Fixture.Console.Value.BinaryLogPath}"" -o build.complog", RootDirectory);
        Assert.AreEqual(Constants.ExitSuccess, exitCode);
        CreateZip();
        exitCode = RunCompLog($"print {zipFilePath}", dir);
        Assert.AreEqual(Constants.ExitSuccess, exitCode);

        void CreateZip()
        {
            using var zipArchive = ZipFile.Open(zipFilePath, ZipArchiveMode.Create);
            zipArchive.CreateEntryFromFile(Path.Combine(RootDirectory, "build.complog"), "build.complog");
        }
    }

    [TestMethod]
    public void PrintZipWithBinlog()
    {
        var dir = Root.NewDirectory("empty");
        var zipFilePath = Path.Combine(dir, "example.zip");
        CreateZip();
        var exitCode = RunCompLog($"print {zipFilePath}", dir);
        Assert.AreEqual(Constants.ExitSuccess, exitCode);

        void CreateZip()
        {
            using var zipArchive = ZipFile.Open(zipFilePath, ZipArchiveMode.Create);
            zipArchive.CreateEntryFromFile(Fixture.Console.Value.BinaryLogPath!, "build.binlog");
        }
    }

    /// <summary>
    /// Validates that stale temp directories from a previous on-disk analyzer run are cleaned up
    /// by a subsequent invocation.
    /// </summary>
    [UnixFact]
    public void ReplayOnDiskCleansStaleTempDirectories()
    {
        var parentDir = CommonUtil.GetCompilerLogTempDirectory();

        // Snapshot existing directories before the first run
        var dirsBefore = Directory.Exists(parentDir)
            ? Directory.GetDirectories(parentDir).ToHashSet()
            : new HashSet<string>();

        // First run: replay with on-disk analyzers which creates a temp directory
        Assert.AreEqual(Constants.ExitSuccess, RunCompLog($@"replay --analyzers ondisk ""{Fixture.Console.Value.CompilerLogPath}"""));

        // After the first run the LogReaderState is disposed (lock released, .lock file deleted)
        // but the analyzer subdirectories may still exist because the ALC hasn't been collected.
        var dirsAfterFirst = Directory.Exists(parentDir)
            ? Directory.GetDirectories(parentDir).ToHashSet()
            : new HashSet<string>();
        var newDirs = dirsAfterFirst.Except(dirsBefore).ToList();

        // There should be at most one new directory from the first run (it may have been fully
        // cleaned if the ALC was collected quickly, so we only assert cleanup if it remains).
        if (newDirs.Count == 0)
        {
            // Nothing to clean up — the directory was already removed. Test passes trivially.
            return;
        }

        var staleDir = newDirs[0];
        Assert.IsTrue(Directory.Exists(staleDir));

        // The .lock file should NOT exist (it's deleted on dispose)
        Assert.IsFalse(File.Exists(Path.Combine(staleDir, ".lock")));

        // Second run: any command that creates a LogReaderState will trigger cleanup of siblings.
        // Use "print" which internally creates a LogReaderState.
        Assert.AreEqual(Constants.ExitSuccess, RunCompLog($@"print ""{Fixture.Console.Value.CompilerLogPath}"""));

        // The stale directory from the first run should now be cleaned up
        Assert.IsFalse(Directory.Exists(staleDir));
    }
}

#endif
