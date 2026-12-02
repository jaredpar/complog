using Basic.CompilerLog.Util;
using Basic.Reference.Assemblies;
using Microsoft.CodeAnalysis;
using System;
using System.Collections.Generic;
using System.Diagnostics.Contracts;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Basic.CompilerLog.UnitTests;

[TestClass]
public sealed class ExportUtilTests : TestBase
{
    public CompilerLogFixture Fixture => AssemblyFixtures.CompilerLogFixture;

    public ExportUtilTests()
        : base(nameof(ExportUtilTests))
    {
    }

    private static void AssertEqualIgnoringLineEndings(string expected, string actual) =>
        Assert.AreEqual(expected.Replace("\r\n", "\n"), actual.Replace("\r\n", "\n"));

    private void TestExportRsp(
        int expectedCount,
        Action<string>? verifyExportCallback = null,
        bool runBuild = true,
        Action<ProcessResult>? verifyBuildResult = null)
    {
        using var scratchDir = new TempDir("export test");
        var binlogFilePath = Path.Combine(RootDirectory, "msbuild.binlog");
        var compilerLogFilePath = Path.Combine(scratchDir.DirectoryPath, "build.complog");
        var diagnosticList = CompilerLogUtil.ConvertBinaryLog(binlogFilePath, compilerLogFilePath);
        Assert.IsEmpty(diagnosticList);

        // Now that we've converted to a compiler log delete all the original project code. This
        // ensures our builds below don't succeed because old files are being referenced
        Root.EmptyDirectory();

        TestExportRsp(
            compilerLogFilePath,
            expectedCount,
            verifyExportCallback: verifyExportCallback,
            runBuild: runBuild,
            verifyBuildResult: verifyBuildResult);
    }

    private void TestExportRsp(
        string compilerLogFilePath,
        int? expectedCount,
        ExportOptions exportOptions = ExportOptions.None,
        Action<string>? verifyExportCallback = null,
        bool runBuild = true,
        Action<ProcessResult>? verifyBuildResult = null) =>
        TestExportRsp(
            TestOutputHelper,
            compilerLogFilePath,
            expectedCount,
            exportOptions,
            verifyExportCallback,
            runBuild,
            verifyBuildResult);

    internal static void TestExportRsp(
        ITestOutputHelper testOutputHelper,
        string compilerLogFilePath,
        int? expectedCount,
        ExportOptions exportOptions = ExportOptions.None,
        Action<string>? verifyExportCallback = null,
        bool runBuild = true,
        Action<ProcessResult>? verifyBuildResult = null)
    {
        using var reader = CompilerLogReader.Create(compilerLogFilePath);
        TestExportRsp(
            testOutputHelper,
            reader: reader,
            expectedCount,
            exportOptions,
            verifyExportCallback,
            runBuild,
            verifyBuildResult);
    }

    internal static void TestExportRsp(
        ITestOutputHelper testOutputHelper,
        CompilerLogReader reader,
        int? expectedCount,
        ExportOptions exportOptions = ExportOptions.None,
        Action<string>? verifyExportCallback = null,
        bool runBuild = true,
        Action<ProcessResult>? verifyBuildResult = null)
    {
#if NET
        var compilerDirectories = SdkUtil.GetSdkCompilerDirectories();
#else
        var compilerDirectories = SdkUtil.GetSdkCompilerDirectories(@"c:\Program Files\dotnet");
#endif
        var exportUtil = new ExportUtil(reader, exportOptions);
        var count = 0;
        foreach (var compilerCall in reader.ReadAllCompilerCalls())
        {
            count++;
            testOutputHelper.WriteLine($"Testing export for {compilerCall.ProjectFileName} - {compilerCall.TargetFramework}");
            using var tempDir = new TempDir();
            exportUtil.Export(compilerCall, tempDir.DirectoryPath, compilerDirectories);

            if (runBuild)
            {
                var buildScript = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "build.cmd" : "build.sh";
                testOutputHelper.WriteLine("Build script");
                testOutputHelper.WriteLine(File.ReadAllText(Path.Combine(tempDir.DirectoryPath, buildScript)));

                // Now run the generated build.cmd and see if it succeeds;
                var buildResult = TestUtil.RunBuildCmd(tempDir.DirectoryPath);
                testOutputHelper.WriteLine(buildResult.StandardOut);
                testOutputHelper.WriteLine(buildResult.StandardError);
                verifyBuildResult?.Invoke(buildResult);
                Assert.IsTrue(buildResult.Succeeded, $"Cannot build {compilerCall.ProjectFileName}: {buildResult.StandardOut}");
            }

            // Ensure that full paths aren't getting written out to the RSP file. That makes the
            // build non-xcopyable.
            foreach (var line in File.ReadAllLines(Path.Combine(tempDir.DirectoryPath, "build.rsp")))
            {
                Assert.IsFalse(line.Contains(tempDir.DirectoryPath, StringComparison.OrdinalIgnoreCase), $"Has full path: {line}");
            }

            verifyExportCallback?.Invoke(tempDir.DirectoryPath);
        }

        if (expectedCount is { } ec)
        {
            Assert.AreEqual(ec, count);
        }
        else
        {
            Assert.IsTrue(count > 0);
        }
    }

    internal static void TestExportSolution(
        ITestOutputHelper testOutputHelper,
        CompilerLogReader reader,
        ExportOptions exportOptions = ExportOptions.None,
        Action<ProcessResult>? verifyBuildResult = null)
    {

        var exportUtil = new ExportUtil(reader, exportOptions);
        using var tempDir = new TempDir();
        exportUtil.ExportSolution(tempDir.DirectoryPath);

        var solutionFile = Path.Combine(tempDir.DirectoryPath, "export.slnx");
        Assert.IsTrue(File.Exists(solutionFile));

        var result = ProcessUtil.Run("dotnet", $"build \"{solutionFile}\"");
        verifyBuildResult?.Invoke(result);
        testOutputHelper.WriteLine(result.StandardOut);
        testOutputHelper.WriteLine(result.StandardError);
        Assert.IsTrue(result.Succeeded, $"Build failed: {result.StandardOut}");
    }

    internal static void AssertNoConfigFilesOnDisk(string directory)
    {
        var allFiles = Directory.GetFiles(directory, "*", SearchOption.AllDirectories);
        Assert.IsFalse(allFiles.Any(f => f.EndsWith(".ruleset", PathUtil.Comparison)));
        Assert.IsFalse(allFiles.Any(f => f.EndsWith(".editorconfig", PathUtil.Comparison)));
        Assert.IsFalse(allFiles.Any(f => Path.GetFileName(f) == "additional.txt"));
    }

    internal static void AssertNoConfigOptionsInRsp(string[] rspLines)
    {
        Assert.IsFalse(rspLines.Any(l => l.StartsWith("/ruleset:", StringComparison.Ordinal)));
        Assert.IsFalse(rspLines.Any(l => l.StartsWith("/additionalfile:", StringComparison.Ordinal)));
        Assert.IsFalse(rspLines.Any(l => l.StartsWith("/analyzerconfig:", StringComparison.Ordinal)));
    }

    /// <summary>
    /// Make sure that generated files are put into the generated directory
    /// </summary>
    [TestMethod]
    public void GeneratedText()
    {
        TestExportRsp(Fixture.Console.Value.CompilerLogPath, 1, verifyExportCallback: tempPath =>
        {
            var generatedPath = Path.Combine(tempPath, "generated");
            var files = Directory.GetFiles(generatedPath, "*.cs", SearchOption.AllDirectories);
            Assert.IsNotEmpty(files);
        }, runBuild: false);
    }

    /// <summary>
    /// Make sure the rsp file has the expected structure when we exclude analyzers from the
    /// export.
    /// </summary>
    [TestMethod]
    public void GeneratedTextExcludeAnalyzers()
    {
        TestExportRsp(Fixture.Console.Value.CompilerLogPath, 1, ExportOptions.ExcludeAnalyzers, verifyExportCallback: tempPath =>
        {
            var rspPath = Path.Combine(tempPath, "build.rsp");
            var foundPath = false;
            foreach (var line in File.ReadAllLines(rspPath))
            {
                Assert.IsFalse(line.Contains("/analyzer:"));
                if (line.Contains("RegexGenerator.g.cs") && !line.StartsWith("/"))
                {
                    foundPath = true;
                }
            }

            Assert.IsTrue(foundPath);

            var analyzers = Directory.GetFiles(Path.Combine(tempPath, "analyzers"), "*.dll", SearchOption.AllDirectories).ToList();
            Assert.IsEmpty(analyzers);
        }, runBuild: false);
    }

    /// <summary>
    /// Make sure that global configs get their full paths mapped to the new location on disk
    /// </summary>
    [TestMethod]
    public void ExportedAnalyzersAreNotR2R()
    {
        using var reader = CompilerLogReader.Create(
            Fixture.Console.Value.CompilerLogPath,
            BasicAnalyzerKind.None,
            new LogReaderState(stripReadyToRun: true));
        var exportUtil = new ExportUtil(reader);
        var compilerDirectories = SdkUtil.GetSdkCompilerDirectories();
        foreach (var compilerCall in reader.ReadAllCompilerCalls())
        {
            using var tempDir = new TempDir();
            exportUtil.Export(compilerCall, tempDir.DirectoryPath, compilerDirectories);

            var analyzerDir = Path.Combine(tempDir.DirectoryPath, "analyzers");
            if (!Directory.Exists(analyzerDir))
            {
                continue;
            }

            var dlls = Directory.GetFiles(analyzerDir, "*.dll", SearchOption.AllDirectories);
            Assert.IsNotEmpty(dlls);

            foreach (var dll in dlls)
            {
                var bytes = File.ReadAllBytes(dll);
                Assert.IsFalse(
                    R2RUtil.IsReadyToRun(bytes),
                    $"Exported analyzer {Path.GetFileName(dll)} should not contain R2R native code");
            }
        }
    }

    /// <summary>
    /// Make sure that global configs get their full paths mapped to the new location on disk
    /// </summary>
    [TestMethod]
    public void GlobalConfigMapsPaths()
    {
        TestExportRsp(Fixture.ConsoleComplex.Value.CompilerLogPath, expectedCount: 1, verifyExportCallback: void (string path) =>
        {
            var configFilePath = Directory
                .EnumerateFiles(path, "console-complex.GeneratedMSBuildEditorConfig.editorconfig", SearchOption.AllDirectories)
                .Single();

            var found = false;
            var pattern = $"[{RoslynUtil.EscapeEditorConfigSectionPath(path)}";
            foreach (var line in File.ReadAllLines(configFilePath))
            {
                if (line.StartsWith(pattern, StringComparison.Ordinal))
                {
                    found = true;
                    break;
                }
            }

            Assert.IsTrue(found);
        }, runBuild: true);
    }

    [TestMethod]
    public void ConsoleMultiTarget()
    {
        TestExportRsp(Fixture.ClassLibMulti.Value.CompilerLogPath, expectedCount: 2, runBuild: false);
    }

    [TestMethod]
    public void ConsoleWithRuleset()
    {
        TestExportRsp(Fixture.ConsoleComplex.Value.CompilerLogPath, expectedCount: 1, verifyExportCallback: void (string path) =>
        {
            var found = false;
            var expected = $"/ruleset:{Path.Combine("src", "example.ruleset")}";
            foreach (var line in File.ReadAllLines(Path.Combine(path, "build.rsp")))
            {
                if (line == expected)
                {
                    found = true;
                    break;
                }
            }

            Assert.IsTrue(found);
        }, runBuild: false);
    }

    [TestMethod]
    public void ConsoleComplexExcludeConfigs()
    {
        TestExportRsp(Fixture.ConsoleComplex.Value.CompilerLogPath, expectedCount: 1, exportOptions: ExportOptions.ExcludeAll, verifyExportCallback: void (string path) =>
        {
            var rspLines = File.ReadAllLines(Path.Combine(path, "build.rsp"));
            AssertNoConfigOptionsInRsp(rspLines);
            AssertNoConfigFilesOnDisk(path);
        }, runBuild: false);
    }

    /// <summary>
    /// Make sure that we can round trip a /link argument. That is a reference that we are embedding
    /// interop types for.
    /// </summary>
    [TestMethod]
    public void ConsoleWithLink()
    {
        var piaInfo = LibraryUtil.GetSimplePia();
        var linkFilePath = Root.NewFile(piaInfo.FileName, piaInfo.Image);

        using var reader = CreateReader(builder =>
        {
            using var binlogReader = BinaryLogReader.Create(Fixture.Console.Value.BinaryLogPath!);
            var compilerCall = binlogReader.ReadAllCompilerCalls().Single();
            var arguments = binlogReader.ReadArguments(compilerCall);
            arguments = [.. arguments, $"/link:{linkFilePath}"];
            builder.AddFromDisk(compilerCall, arguments);

            var commandLineArgs = BinaryLogUtil.ReadCommandLineArgumentsUnsafe(compilerCall, arguments);
            Assert.IsTrue(commandLineArgs.MetadataReferences.Any(x => x.Properties.EmbedInteropTypes));
        });

        TestExportRsp(TestOutputHelper, reader, expectedCount: 1, verifyExportCallback: tempPath =>
        {
            var rspPath = Path.Combine(tempPath, "build.rsp");
            var foundPath = false;
            foreach (var line in File.ReadAllLines(rspPath))
            {
                if (line.StartsWith("/link:", StringComparison.Ordinal))
                {
                    foundPath = true;
                    Assert.AreEqual($@"/link:ref{Path.DirectorySeparatorChar}{piaInfo.FileName}", line);
                }
            }

            Assert.IsTrue(foundPath);
        }, runBuild: true);
    }

    [TestMethod]
    public void StrongNameKey()
    {
        var keyBytes = ResourceLoader.GetResourceBlob("Key.snk");
        TestExportRsp(
            Fixture.ConsoleSigned.Value.CompilerLogPath,
            expectedCount: 1,
            verifyExportCallback: tempPath =>
            {
                var keyFilePath = Directory.GetFiles(tempPath, "*.snk", SearchOption.AllDirectories).Single();
                StringAssert.StartsWith(keyFilePath, Path.Combine(tempPath, "src"));
                AssertEx.SequenceEqual(keyBytes, File.ReadAllBytes(keyFilePath));
            },
            runBuild: false);
    }

#if NET
    [TestMethod]
    public void ExportAll()
    {
        using var reader = CompilerLogReader.Create(Fixture.ClassLibMulti.Value.CompilerLogPath);
        var pathMappingUtil = new IdentityPathMappingUtil();
        reader.PathMappingUtil = pathMappingUtil;
        var exportUtil = new ExportUtil(reader, ExportOptions.ExcludeAnalyzers);
        exportUtil.ExportAll(RootDirectory, SdkUtil.GetSdkCompilerDirectories());
        Assert.IsTrue(Directory.Exists(Path.Combine(RootDirectory, "0")));
        Assert.IsTrue(Directory.Exists(Path.Combine(RootDirectory, "1")));
        Assert.AreSame(pathMappingUtil, reader.PathMappingUtil);
    }

    [TestMethod]
    public void ExportAllBadPath()
    {
        using var reader = CompilerLogReader.Create(Fixture.ClassLibMulti.Value.CompilerLogPath);
        var exportUtil = new ExportUtil(reader, ExportOptions.ExcludeAnalyzers);
        Assert.ThrowsExactly<ArgumentException>(() => exportUtil.ExportAll(@"relative/path", SdkUtil.GetSdkCompilerDirectories()));
    }
#endif

    [TestMethod]
    public void ExportWithUnsafeOption()
    {
        RunDotNet("new console --name example --output .");

        var projectFileContent = """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <OutputType>Exe</OutputType>
                <AllowUnsafeBlocks>true</AllowUnsafeBlocks>
                <TargetFramework>net8.0</TargetFramework>
                <ImplicitUsings>enable</ImplicitUsings>
                <Nullable>enable</Nullable>
              </PropertyGroup>
            </Project>
            """;
        File.WriteAllText(Path.Combine(RootDirectory, "example.csproj"), projectFileContent, DefaultEncoding);

        var codeContent = """
            unsafe class C { }
            """;
        File.WriteAllText(Path.Combine(RootDirectory, "Code.cs"), codeContent, DefaultEncoding);

        RunDotNet("build -bl -nr:false");

        var binlog = Path.Combine(RootDirectory, "msbuild.binlog");
        var complog = Path.Combine(RootDirectory, "msbuild.complog");
        var result = CompilerLogUtil.TryConvertBinaryLog(binlog, complog);
        Assert.IsTrue(result.Succeeded);

        TestExportRsp(
            compilerLogFilePath: complog,
            expectedCount: 1,
            exportOptions: ExportOptions.ExcludeAnalyzers,
            runBuild: true);
    }

    /// <summary>
    /// <c>/noconfig</c> should not be part of <c>.rsp</c> files
    /// (the compiler gives a warning if it is and ignores the option).
    /// </summary>
    [TestMethod]
    public void ExportNoconfig()
    {
        RunDotNet("new console --name example --output .");
        RunDotNet("build -bl -nr:false");

        var binlog = Path.Combine(RootDirectory, "msbuild.binlog");
        var complog = Path.Combine(RootDirectory, "msbuild.complog");
        var result = CompilerLogUtil.TryConvertBinaryLog(binlog, complog);
        Assert.IsTrue(result.Succeeded);

        TestExportRsp(
            compilerLogFilePath: complog,
            expectedCount: 1,
            exportOptions: ExportOptions.ExcludeAnalyzers,
            runBuild: true,
            verifyBuildResult: static result =>
            {
                // warning CS2023: Ignoring /noconfig option because it was specified in a response file
                Assert.IsFalse(result.StandardOut.Contains("CS2023"));
            });
    }

    [TestMethod]
    public void ExportWithErrorLog()
    {
        RunDotNet("new console --name example --output .");
        AddProjectProperty("<ErrorLog>my.example.sarif,version=1.0</ErrorLog>");
        RunDotNet("build -bl -nr:false");
        TestExportRsp(1);
    }

    [TestMethod]
    public void Export_Subdir()
    {
        var proj = Path.Combine(RootDirectory, "src", "project");
        Directory.CreateDirectory(proj);
        RunDotNet("new console --name example --output .", proj);

        var subdir = Path.Combine(proj, "subdir");
        Directory.CreateDirectory(subdir);
        File.Move(Path.Combine(proj, "Program.cs"), Path.Combine(subdir, "Program.cs"));

        // Make sure the compilation includes a file outside the project directory.
        File.WriteAllText(Path.Combine(RootDirectory, ".editorconfig"), "");

        RunDotNet("build src/project -bl -nr:false");
        TestExportRsp(1);
    }

    private void EmbedLineCore(string contentFilePath)
    {
        RunDotNet($"new console --name example --output .");
        AddProjectProperty("<EmbedAllSources>true</EmbedAllSources>");
        File.WriteAllText(Path.Combine(RootDirectory, "Util.cs"),
            $"""
        #line 42 "{contentFilePath}"
        """);
        RunDotNet("build -bl -nr:false");
        TestExportRsp(1);
    }

    [TestMethod]
    public void EmbedLineInsideProject()
    {
        // Relative
        _ = Root.NewFile("content.txt", "this is some content");
        EmbedLineCore("content.txt");
    }

    [TestMethod]
    public void ExportRsp1()
    {
        var args = new[]
        {
            "blah .cs",
            "/r:blah .cs", // only change non-options as options quotes handled specially by command line parser
            "a b.cs",
            "ab.cs",
        };

        using var writer = new StringWriter();
        ExportUtil.ExportRsp(args, writer);
        AssertEqualIgnoringLineEndings("""
            "blah .cs"
            /r:blah .cs
            "a b.cs"
            ab.cs

            """, writer.ToString());

        writer.GetStringBuilder().Length = 0;
        ExportUtil.ExportRsp(args, writer, singleLine: true);
        Assert.AreEqual(@"""blah .cs"" /r:blah .cs ""a b.cs"" ab.cs", writer.ToString());
    }

    [TestMethod]
    public void ExportRsp2()
    {
        var args = new[]
        {
            "blah.cs",
            @"/embed:""c:\blah\a,b=net472.cs""",
        };

        using var writer = new StringWriter();
        ExportUtil.ExportRsp(args, writer);
        AssertEqualIgnoringLineEndings("""
            blah.cs
            /embed:"c:\blah\a,b=net472.cs"

            """, writer.ToString());
    }

    [TestMethod]
    [DynamicData(nameof(GetMissingFileArguments), typeof(TestBase))]
    public void MissingFiles(string? option, string fileName, bool _)
    {
        var diagnostics = new List<string>();
        var filePath = Path.Combine(RootDirectory, fileName);
        var prefix = option is null ? "" : $"/{option}:";
        using var reader = ChangeCompilerCall(
            Fixture.Console.Value.BinaryLogPath!,
            x => x.ProjectFileName == "console.csproj",
            (c, a) => (c, [..a, $"{prefix}{filePath}"]),
            diagnostics: diagnostics);
        AssertEx.SequenceEqual([RoslynUtil.GetDiagnosticMissingFile(filePath)], diagnostics);

        using var writer = new StringWriter();
        var compilerCall = reader.ReadCompilerCall(0);
        ExportUtil.ExportRsp(reader.ReadArguments(compilerCall), writer);
        StringAssert.Contains(writer.ToString(), fileName);

#if NET
        using var scratchDir = new TempDir("export test");
        var exportUtil = new ExportUtil(reader, ExportOptions.None);
        exportUtil.ExportAll(scratchDir.DirectoryPath, SdkUtil.GetSdkCompilerDirectories());
#endif
    }

    [TestMethod]
    public void ContentBuilder_MapPath()
    {
        using var temp = new TempDir();
        var src = temp.NewDirectory("src");
        var destination = temp.NewDirectory("dest");
        var builder = new ExportUtil.ContentBuilder(
            destinationDirectory: destination,
            originalSourceDirectory: src,
            projectDirectory: src);

        Assert.IsNull(builder.MapPath(null, PathMapKind.ProjectFile));
        Assert.IsNull(builder.MapPath(null, RawContentKind.SourceText));

        var projectFilePath = Path.Combine(src, "project.csproj");
        Assert.AreEqual(
            Path.Combine(destination, "src", "project.csproj"),
            builder.MapPath(projectFilePath, PathMapKind.ProjectFile));

        var rootedOutputPath = Path.Combine(src, "bin", "app.dll");
        Assert.AreEqual(
            Path.Combine(destination, "output", "app.dll"),
            builder.MapPath(rootedOutputPath, "out"));

        var relativeOutputPath = Path.Combine("obj", "ref.dll");
        Assert.AreEqual(
            Path.Combine("output", "ref.dll"),
            builder.MapPath(relativeOutputPath, "refout"));
    }

    [TestMethod]
    public void ContentBuilder_CryptoKeyFile()
    {
        using var temp = new TempDir();
        using var state = new LogReaderState(temp.NewDirectory("state"));
        var src = temp.NewDirectory("src");
        var destination = temp.NewDirectory("dest");
        var keyFilePath = Path.Combine(src, "key.snk");
        var builder = new ExportUtil.ContentBuilder(
            destination,
            originalSourceDirectory: src,
            projectDirectory: src);

        var normalizedPath = builder.MapPath(keyFilePath, RawContentKind.CryptoKeyFile);

        Assert.AreEqual(Path.Combine(destination, "src", "key.snk"), normalizedPath);
        Assert.AreEqual(normalizedPath, builder.MapPath(keyFilePath, "keyfile"));
        Assert.IsFalse(normalizedPath.Contains(state.CryptoKeyFileDirectory));
    }

#if NET
    [TestMethod]
    public void ExportCrossPlatformLog()
    {
        var isWindows = OperatingSystem.IsWindows();
        var logData = isWindows ? Fixture.LinuxConsoleFromLog.Value : Fixture.WindowsConsoleFromLog.Value;
        TestExportRsp(logData.CompilerLogPath, expectedCount: 1, runBuild: true, verifyExportCallback: tempPath =>
        {
            var allCsPaths = Directory.GetFiles(Path.Join(tempPath, "src"), "*.cs", SearchOption.AllDirectories);
            Assert.IsNotEmpty(allCsPaths);
            foreach (var csPath in allCsPaths)
            {
                if (isWindows)
                {
                    Assert.IsFalse(csPath.Contains('/'));
                }
                else
                {
                    Assert.IsFalse(csPath.Contains('\\'));
                }
            }
        });
    }
#endif

    [TestMethod]
    public void ExportSolutionBasic()
    {
        using var reader = CompilerLogReader.Create(Fixture.Console.Value.CompilerLogPath);
        var exportUtil = new ExportUtil(reader, ExportOptions.ExcludeAnalyzers);

        using var tempDir = new TempDir();
        exportUtil.ExportSolution(tempDir.DirectoryPath);

        // Verify solution file exists
        var solutionFile = Path.Combine(tempDir.DirectoryPath, "export.slnx");
        Assert.IsTrue(File.Exists(solutionFile), "Solution file should exist");

        // Verify solution file format with complete content
        var solutionContent = File.ReadAllText(solutionFile);
        var expectedSolution = $$"""
            <Solution>
              <Project Path="console-{{TestUtil.TestTargetFramework}}/console-{{TestUtil.TestTargetFramework}}.csproj" />
            </Solution>
            """;
        AssertEqualIgnoringLineEndings(expectedSolution, solutionContent.Trim());

        // Verify references directory exists
        var referencesDir = Path.Combine(tempDir.DirectoryPath, "references");
        Assert.IsTrue(Directory.Exists(referencesDir), "References directory should exist");

        // Verify project directory and files exist
        var projectDirs = Directory.GetDirectories(tempDir.DirectoryPath)
            .Where(d => !Path.GetFileName(d).Equals("references", StringComparison.OrdinalIgnoreCase))
            .ToList();
        Assert.IsNotEmpty(projectDirs);

        var projectDir = projectDirs[0];
        var projectFiles = Directory.GetFiles(projectDir, "*.csproj");
        Assert.IsNotEmpty(projectFiles);

        var projectFile = projectFiles[0];
        var projectContent = File.ReadAllText(projectFile);

        // Verify complete project file content
        // The console project uses SDK default globbing for source files
        var expectedProject = $$"""
            <Project Sdk="Microsoft.NET.Sdk">

              <PropertyGroup>
                <TargetFramework>{{TestUtil.TestTargetFramework}}</TargetFramework>
                <AssemblyName>console</AssemblyName>
                <OutputType>Exe</OutputType>
                <GenerateAssemblyInfo>false</GenerateAssemblyInfo>
                <GenerateTargetFrameworkAttribute>false</GenerateTargetFrameworkAttribute>
              </PropertyGroup>

            </Project>
            """;
        AssertEqualIgnoringLineEndings(expectedProject, projectContent.Trim());

        // Verify source files were copied
        Assert.IsNotEmpty(Directory.GetFiles(projectDir, "*.cs"));
    }

    [TestMethod]
    public void ExportSolutionBasicReferences()
    {
        using var reader = CompilerLogReader.Create(Fixture.Console.Value.CompilerLogPath);
        var compilerCall = reader.ReadAllCompilerCalls().Single();
        var csharpReference = reader
            .ReadAllReferenceData(compilerCall)
            .Single(x => x.FileName == "Microsoft.CSharp.dll");
        TestOutputHelper.WriteLine($"Testing reference {csharpReference.FilePath} for target framework {compilerCall.TargetFramework}");
        Assert.IsTrue(ExportUtil.IsFrameworkReference(csharpReference.FilePath, compilerCall.TargetFramework));
    }

    [TestMethod]
    public void ExportSolutionWithMultiTarget()
    {
        TestOutputHelper.WriteLine($"Testing multi-target project export from {Fixture.ClassLibMulti.Value.CompilerLogPath}");

        using var reader = CompilerLogReader.Create(Fixture.ClassLibMulti.Value.CompilerLogPath);
        var exportUtil = new ExportUtil(reader, ExportOptions.ExcludeAnalyzers);

        using var tempDir = new TempDir();
        exportUtil.ExportSolution(tempDir.DirectoryPath);

        // Verify solution file exists
        var solutionFile = Path.Combine(tempDir.DirectoryPath, "export.slnx");
        Assert.IsTrue(File.Exists(solutionFile), "Solution file should exist");

        var solutionContent = File.ReadAllText(solutionFile);
        TestOutputHelper.WriteLine("Solution content:");
        TestOutputHelper.WriteLine(solutionContent);

        // Verify complete solution content with both target frameworks
        var expectedSolution = $"""
            <Solution>
              <Project Path="classlibmulti-net6.0/classlibmulti-net6.0.csproj" />
              <Project Path="classlibmulti-{TestUtil.TestTargetFramework}/classlibmulti-{TestUtil.TestTargetFramework}.csproj" />
            </Solution>
            """;
        AssertEqualIgnoringLineEndings(expectedSolution, solutionContent.Trim());
    }

    [TestMethod]
    public void ExportSolutionValidateFrameworkReferencesFiltered()
    {
        using var reader = CompilerLogReader.Create(Fixture.Console.Value.CompilerLogPath);
        var exportUtil = new ExportUtil(reader, ExportOptions.ExcludeAnalyzers);

        using var tempDir = new TempDir();
        exportUtil.ExportSolution(tempDir.DirectoryPath);

        // Find the project file
        var projectFiles = Directory.GetFiles(tempDir.DirectoryPath, "*.csproj", SearchOption.AllDirectories);
        Assert.IsNotEmpty(projectFiles);

        var projectContent = File.ReadAllText(projectFiles[0]);

        // Verify complete project file content - framework references should be filtered out
        var expectedProject = $$"""
            <Project Sdk="Microsoft.NET.Sdk">

              <PropertyGroup>
                <TargetFramework>{{TestUtil.TestTargetFramework}}</TargetFramework>
                <AssemblyName>console</AssemblyName>
                <OutputType>Exe</OutputType>
                <GenerateAssemblyInfo>false</GenerateAssemblyInfo>
                <GenerateTargetFrameworkAttribute>false</GenerateTargetFrameworkAttribute>
              </PropertyGroup>

            </Project>
            """;
        AssertEqualIgnoringLineEndings(expectedProject, projectContent.Trim());
    }

    [TestMethod]
    public void ExportSolutionExcludeConfigs()
    {
        using var reader = CompilerLogReader.Create(Fixture.ConsoleComplex.Value.CompilerLogPath);
        var exportUtil = new ExportUtil(reader, ExportOptions.ExcludeAnalyzers | ExportOptions.ExcludeConfigs);

        using var tempDir = new TempDir();
        exportUtil.ExportSolution(tempDir.DirectoryPath);

        // Verify project file has no config-related items
        var projectFiles = Directory.GetFiles(tempDir.DirectoryPath, "*.csproj", SearchOption.AllDirectories);
        Assert.ContainsSingle(projectFiles);

        var projectContent = File.ReadAllText(projectFiles[0]);
        var expectedProject = $$"""
            <Project Sdk="Microsoft.NET.Sdk">

              <PropertyGroup>
                <TargetFramework>{{TestUtil.TestTargetFramework}}</TargetFramework>
                <AssemblyName>console-complex</AssemblyName>
                <OutputType>Exe</OutputType>
                <GenerateAssemblyInfo>false</GenerateAssemblyInfo>
                <GenerateTargetFrameworkAttribute>false</GenerateTargetFrameworkAttribute>
              </PropertyGroup>

            </Project>
            """;
        AssertEqualIgnoringLineEndings(expectedProject, projectContent.Trim());

        AssertNoConfigFilesOnDisk(tempDir.DirectoryPath);
    }

    [TestMethod]
    public void ExportSolutionNonRootedPath()
    {
        using var reader = CompilerLogReader.Create(Fixture.Console.Value.CompilerLogPath);
        var exportUtil = new ExportUtil(reader, ExportOptions.ExcludeAnalyzers);

        Assert.ThrowsExactly<ArgumentException>(() => exportUtil.ExportSolution("relative-path"));
    }

    [TestMethod]
    public void ExportSolutionWithPredicate()
    {
        using var reader = CompilerLogReader.Create(Fixture.ClassLibMulti.Value.CompilerLogPath);
        var exportUtil = new ExportUtil(reader, ExportOptions.ExcludeAnalyzers);

        using var tempDir = new TempDir();
        exportUtil.ExportSolution(tempDir.DirectoryPath, cc => cc.TargetFramework == TestUtil.TestTargetFramework);

        var solutionContent = File.ReadAllText(Path.Combine(tempDir.DirectoryPath, "export.slnx"));
        var expectedSolution = $"""
            <Solution>
              <Project Path="classlibmulti-{TestUtil.TestTargetFramework}/classlibmulti-{TestUtil.TestTargetFramework}.csproj" />
            </Solution>
            """;
        AssertEqualIgnoringLineEndings(expectedSolution, solutionContent.Trim());

        var projectDirs = Directory.GetDirectories(tempDir.DirectoryPath)
            .Where(d => !Path.GetFileName(d).Equals("references", StringComparison.OrdinalIgnoreCase))
            .ToList();
        Assert.ContainsSingle(projectDirs);
    }

    [TestMethod]
    public void ExportSolutionWithAliasReference()
    {
        using var reader = CompilerLogReader.Create(Fixture.ConsoleWithAliasReference.Value.CompilerLogPath);
        var exportUtil = new ExportUtil(reader, ExportOptions.ExcludeAnalyzers);

        using var tempDir = new TempDir();
        exportUtil.ExportSolution(tempDir.DirectoryPath);

        var projectFiles = Directory.GetFiles(tempDir.DirectoryPath, "*.csproj", SearchOption.AllDirectories);
        var consoleProject = projectFiles.Single(p => Path.GetFileName(p).Contains("console-with-alias-reference"));
        var projectContent = File.ReadAllText(consoleProject);

        StringAssert.Contains(projectContent, "<Aliases>Util</Aliases>");
        StringAssert.Contains(projectContent, "<ProjectReference");
    }

    [TestMethod]
    [DataRow(ExportOptions.ExcludeAnalyzers)]
    [DataRow(ExportOptions.None)]
    public void ExportSolutionNullTargetFramework(ExportOptions exportOptions)
    {
        using var reader = ChangeCompilerCall(
            Fixture.Console.Value.BinaryLogPath!,
            x => x.ProjectFileName == "console.csproj",
            (compilerCall, args) =>
            {
                var newCall = new CompilerCall(
                    compilerCall.ProjectFilePath,
                    compilerCall.Kind,
                    targetFramework: null,
                    compilerCall.IsCSharp,
                    compilerCall.CompilerFilePath);
                return (newCall, args);
            });

        TestExportSolution(TestOutputHelper, reader, exportOptions);
    }

    [TestMethod]
    [DataRow(ExportOptions.ExcludeAnalyzers)]
    [DataRow(ExportOptions.None)]
    public void ExportSolutionWithAlias(ExportOptions exportOptions)
    {
        using var reader = ChangeCompilerCall(
            Fixture.Console.Value.BinaryLogPath!,
            x => x.ProjectFileName == "console.csproj",
            (compilerCall, args) =>
            {
                var newCall = new CompilerCall(
                    compilerCall.ProjectFilePath,
                    compilerCall.Kind,
                    targetFramework: null,
                    compilerCall.IsCSharp,
                    compilerCall.CompilerFilePath);

                foreach (var arg in args)
                {
                    if (arg.StartsWith("/reference:", StringComparison.OrdinalIgnoreCase))
                    {
                        var target = arg.Substring("/reference:".Length);
                        args = [.. args, $"/reference:MyAlias={target}"];
                        break;
                    }
                }

                return (newCall, args);
            });

        TestExportSolution(TestOutputHelper, reader, exportOptions);
    }

    [WindowsFact]
    public void ExportRsp_NetModule()
    {
        Assert.IsNotNull(Fixture.ConsoleWithNetModule);
        TestExportRsp(
            Fixture.ConsoleWithNetModule.Value.CompilerLogPath,
            expectedCount: 1,
            verifyExportCallback: tempPath =>
            {
                var refDir = Path.Combine(tempPath, "ref");
                var refFiles = Directory.GetFiles(refDir, "*.*");

                // The netmodule files should be on disk
                Assert.IsTrue(refFiles.Length > 0);

                // Read the RSP file and verify implicit refs are not in /reference: args
                var rspFile = Path.Combine(tempPath, "build.rsp");
                var rspContent = File.ReadAllText(rspFile);

                // The RSP should not contain references to netmodule files
                using var reader = CompilerLogReader.Create(Fixture.ConsoleWithNetModule!.Value.CompilerLogPath);
                var compilerCall = reader.ReadCompilerCall(0);
                var implicitRefs = reader.ReadAllReferenceData(compilerCall).Where(r => r.IsImplicit);
                foreach (var implicitRef in implicitRefs)
                {
                    var fileName = implicitRef.FileName;
                    // The implicit ref should not appear as a /reference: argument
                    Assert.IsFalse(rspContent.Contains($"/reference:{fileName}", StringComparison.OrdinalIgnoreCase));
                    // But the file should exist on disk
                    Assert.IsTrue(File.Exists(Path.Combine(refDir, fileName)));
                }
            },
            runBuild: false);
    }

    [WindowsFact]
    public void ExportRsp_ExplicitModule()
    {
        Assert.IsNotNull(Fixture.ConsoleWithExplicitModule);
        TestExportRsp(
            Fixture.ConsoleWithExplicitModule.Value.CompilerLogPath,
            expectedCount: 1,
            verifyExportCallback: tempPath =>
            {
                var rspFile = Path.Combine(tempPath, "build.rsp");
                var rspContent = File.ReadAllText(rspFile);

                // The RSP should contain /addmodule: for the explicit module
                Assert.IsTrue(rspContent.Contains("/addmodule:", StringComparison.OrdinalIgnoreCase));

                // The RSP should NOT contain /reference: for the module
                using var reader = CompilerLogReader.Create(Fixture.ConsoleWithExplicitModule!.Value.CompilerLogPath);
                var compilerCall = reader.ReadCompilerCall(0);
                var moduleRefs = reader.ReadAllReferenceData(compilerCall)
                    .Where(r => r.Kind == MetadataImageKind.Module && !r.IsImplicit);
                foreach (var moduleRef in moduleRefs)
                {
                    Assert.IsFalse(rspContent.Contains($"/reference:{moduleRef.FileName}", StringComparison.OrdinalIgnoreCase));
                }
            },
            runBuild: false);
    }

    [WindowsTheory]
    [DataRow(true, "net9.0", new[] { @"C:\Program Files\dotnet\packs\Microsoft.NETCore.App.Ref\9.0.0\ref\net9.0\System.Runtime.dll" })]
    [DataRow(true, "net8.0", new[] { @"C:\Program Files\dotnet\packs\Microsoft.NETCore.App.Ref\9.0.0\ref\net9.0\System.Runtime.dll" })]
    [DataRow(true, "net9.0", new[] { @"C:\Program Files\dotnet\shared\Microsoft.NETCore.App\9.0.0\System.Runtime.dll" })]
    [DataRow(true, "net8.0", new[] { @"C:\Program Files\dotnet\shared\Microsoft.NETCore.App\9.0.0\System.Runtime.dll" })]
    [DataRow(true, "net9.0", new[] { @"C:\Program Files\dotnet\packs\Microsoft.WindowsDesktop.App.Ref\9.0.0\ref\net9.0\WindowsBase.dll" })]
    [DataRow(false, "net9.0", new[] { @"C:\Users\user\.nuget\packages\newtonsoft.json\13.0.1\lib\net6.0\Newtonsoft.Json.dll" })]
    [DataRow(false, "net9.0", new[] { @"C:\src\MyProject\bin\Debug\net9.0\MyProject.dll" })]
    [DataRow(false, null, new[] { @"C:\Program Files\dotnet\packs\Microsoft.NETCore.App.Ref\9.0.0\ref\net9.0\System.Runtime.dll" })]
    [DataRow(false, "", new[] { @"C:\Program Files\dotnet\packs\Microsoft.NETCore.App.Ref\9.0.0\ref\net9.0\System.Runtime.dll" })]
    [DataRow(false, "net9.0", new[] { @"C:\src\packs-tool\bin\Debug\net9.0\packs-tool.dll" })]
    [DataRow(false, "net9.0", new[] { @"C:\src\shared-lib\bin\Debug\net9.0\shared-lib.dll" })]
    [DataRow(true, "net9.0", new[] { @"C:\Users\runner\.nuget\packages\microsoft.netcore.app.ref\9.0.12\ref\net9.0\Microsoft.CSharp.dll" })]
    [DataRow(true, "net8.0", new[] { @"C:\Users\runner\.nuget\packages\microsoft.netcore.app.ref\8.0.5\ref\net8.0\System.Runtime.dll" })]
    [DataRow(false, "net8.0", new[] { @"C:\Users\runner\.nuget\packages\microsoft.netcore.app.ref\9.0.12\ref\net9.0\Microsoft.CSharp.dll" })]
    [DataRow(false, "net9.0", new[] { @"C:\Users\runner\.nuget\packages\some.other.package\1.0.0\ref\net9.0\Something.dll" })]
    public void IsFrameworkReference(bool expected, string? targetFramework, string[] filePaths)
    {
        foreach (var filePath in filePaths)
        {
            Assert.AreEqual(expected, ExportUtil.IsFrameworkReference(filePath, targetFramework));
        }
    }
}
