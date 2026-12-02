using Basic.CompilerLog.Util;
using Basic.CompilerLog.Util.Impl;
using Microsoft.Build.Logging.StructuredLogger;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System;
using System.Collections.Generic;
using System.ComponentModel.Design.Serialization;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.IO.Compression;
using System.IO.Pipelines;
using System.Linq;
using System.Runtime.InteropServices;
#if NET
using System.Runtime.Loader;
#endif
using System.Text;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Task = System.Threading.Tasks.Task;

namespace Basic.CompilerLog.UnitTests;

[TestClass]
public sealed class CompilerLogReaderTests : TestBase
{
    private sealed class EmptyPathMappingUtil : PathMappingUtil
    {
        internal override bool IsEmpty => true;
    }

    private sealed class CryptoKeyPathMappingUtil(string cryptoKeyFilePath) : PathMappingUtil
    {
        internal override bool IsEmpty => true;

        internal override string? MapPath(string? path, RawContentKind kind) =>
            kind == RawContentKind.CryptoKeyFile
                ? cryptoKeyFilePath
                : path;

    }

    public CompilerLogFixture Fixture => AssemblyFixtures.CompilerLogFixture;

    public CompilerLogReaderTests()
        : base(nameof(CompilerLogReaderTests))
    {
    }

    /// <summary>
    /// Can we process an extra file in the major templates. The file name should not impact
    /// the content of the file.
    /// </summary>
    /// <param name="template"></param>
    [TestMethod]
    [DataRow("file1.cs")]
    [DataRow("file2.cs")]
    public void ContentExtraSourceFile(string fileName)
    {
        RunDotNet($"new console --name example --output .");
        var content = """
            // Example content
            """;
        File.WriteAllText(Path.Combine(RootDirectory, fileName), content, DefaultEncoding);
        RunDotNet("build -bl -nr:false");

        using var reader = CompilerLogReader.Create(Path.Combine(RootDirectory, "msbuild.binlog"));
        var extraData = reader.ReadAllRawContent(0).Single(x => Path.GetFileName(x.FilePath) == fileName);
        Assert.AreEqual("84C9FAFCF8C92F347B96D26B149295128B08B07A3C4385789FE4758A2B520FDE", extraData.ContentHash);
        var contentBytes = reader.GetContentBytes(extraData.Kind, extraData.ContentHash!);
        Assert.AreEqual(content, DefaultEncoding.GetString(contentBytes));
    }

    [TestMethod]
    [DataRow(BasicAnalyzerKind.InMemory, true)]
    [DataRow(BasicAnalyzerKind.OnDisk, true)]
    [DataRow(BasicAnalyzerKind.InMemory, false)]
    public void CreateStream1(BasicAnalyzerKind basicAnalyzerKind, bool leaveOpen)
    {
        var stream = new FileStream(Fixture.Console.Value.CompilerLogPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        var reader = CompilerLogReader.Create(stream, basicAnalyzerKind, leaveOpen);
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
        var stream = new FileStream(Fixture.Console.Value.CompilerLogPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        var reader = CompilerLogReader.Create(stream, basicAnalyzerKind, leaveOpen);
        Assert.AreEqual(basicAnalyzerKind, reader.BasicAnalyzerKind);
        reader.Dispose();
        // CanRead is the best approximation we have for checking if the stream is disposed
        Assert.AreEqual(leaveOpen, stream.CanRead);
        stream.Dispose();
        Assert.IsFalse(state.IsDisposed);
        state.Dispose();
    }

    [TestMethod]
    public void CreateFromZipEmpty()
    {
        var zipFilePath = Path.Combine(RootDirectory, "empty.zip");
        {
            using var fileStream = new FileStream(zipFilePath, FileMode.Create, FileAccess.Write, FileShare.None);
            using var zip = new ZipArchive(fileStream, ZipArchiveMode.Create);
        }
        Assert.ThrowsExactly<Exception>(() => CompilerLogReader.Create(zipFilePath));
    }

    [TestMethod]
    public void CreateFromZipInvalid()
    {
        using var stream = new MemoryStream();
        stream.Write([1, 2, 3, 4, 5], 0, 0);
        stream.Position = 0;
        Assert.ThrowsExactly<CompilerLogException>(() => CompilerLogReader.Create(stream, BasicAnalyzerKind.None, leaveOpen: true));
    }

    [TestMethod]
    public void CreateFromZipOfLogfile()
    {
        var logData = Fixture.Console.Value;
        Core(logData.BinaryLogPath!);
        Core(logData.CompilerLogPath);

        void Core(string logFilePath)
        {
            var zipFilePath = Path.Combine(RootDirectory, "file.zip");
            ZipFile(zipFilePath, logFilePath);
            var stream = CompilerLogUtil.GetOrCreateCompilerLogStream(zipFilePath);
            using var reader = CompilerLogReader.Create(stream, BasicAnalyzerKind.None, leaveOpen: false);
            Assert.IsNotEmpty(reader.ReadAllCompilerCalls());

            void ZipFile(string zipFilePath, string filePath)
            {
                using var zipArchive = new ZipArchive(File.Open(zipFilePath, FileMode.Create), ZipArchiveMode.Create);
                var entry = zipArchive.CreateEntry(Path.GetFileName(filePath));
                using var entryStream = entry.Open();
                using var fileStream = new FileStream(logFilePath, FileMode.Open, FileAccess.Read, FileShare.Read);
                fileStream.CopyTo(entryStream);
            }
        }
    }

    [TestMethod]
    public void CreateFromInvalidExtension()
    {
        var filePath = Root.NewFile("file.txt", "this is some content");
        Assert.ThrowsExactly<ArgumentException>(() => CompilerLogReader.Create(filePath));
    }

    [TestMethod]
    public void GetContentBytes()
    {
        using var reader = CompilerLogReader.Create(Fixture.ConsoleComplex.Value.CompilerLogPath);
        reader.PathMappingUtil = new IdentityPathMappingUtil();
        var compilerCall = reader.ReadCompilerCall(0);
        var any = false;
        foreach (var rawContent in reader.ReadAllRawContent(compilerCall, RawContentKind.AnalyzerConfig))
        {
            var bytes = reader.GetContentBytes(rawContent.Kind, rawContent.ContentHash!);
            Assert.IsNotEmpty(bytes);
            any = true;
        }
        Assert.IsTrue(any);
    }

    [TestMethod]
    public void GlobalConfigPathMap()
    {
        using var reader = CompilerLogReader.Create(Fixture.ConsoleComplex.Value.CompilerLogPath);
        var data = reader.ReadCompilationData(0);
        var provider = (BasicAnalyzerConfigOptionsProvider)data.AnalyzerConfigOptionsProvider;
        var additionalText = data.AdditionalTexts.Single(x => x.Path.Contains("additional.txt"));
        var options = provider.GetOptions(additionalText);
        Assert.IsTrue(options.TryGetValue("build_metadata.AdditionalFiles.FixtureKey", out var value));
        Assert.AreEqual("true", value);
    }

    [TestMethod]
    public void MetadataVersion()
    {
        using var reader = CompilerLogReader.Create(Fixture.Console.Value.CompilerLogPath);
        Assert.AreEqual(Util.Metadata.LatestMetadataVersion, reader.MetadataVersion);
    }

    [TestMethod]
    public void ReadMSBuildData()
    {
        using var reader = CompilerLogReader.Create(Fixture.Console.Value.CompilerLogPath);
        var data = reader.ReadMSBuildData();
        Assert.IsNotNull(data);
        Assert.IsNotNull(data.CommandLine);
        Assert.IsFalse(string.IsNullOrWhiteSpace(data.CommandLine));
    }

    [TestMethod]
    [DataRow("MetadataVersion2.console.complog")]
    public void ReadMSBuildDataLegacy(string resourceName)
    {
        using var stream = ResourceLoader.GetResourceStream(resourceName);
        using var reader = CompilerLogReader.Create(stream);
        // Older logs don't have MSBuild data
        Assert.IsNull(reader.ReadMSBuildData());
    }

    [TestMethod]
    public void ResourceSimpleEmbedded()
    {
        using var reader = CompilerLogReader.Create(Fixture.ConsoleComplex.Value.CompilerLogPath);
        var d = reader.ReadAllResourceData(0).Single();
        Assert.AreEqual("console-complex.resource.txt", reader.ReadResourceDescription(d).GetResourceName());
    }

    [TestMethod]
    public void ReadArgumentsEmptyMapping()
    {
        using var reader = CompilerLogReader.Create(Fixture.Console.Value.CompilerLogPath);
        Assert.IsTrue(reader.PathNormalizationUtil.IsEmpty);
        reader.PathMappingUtil = new EmptyPathMappingUtil();
        var compilerCall = reader.ReadCompilerCall(0);

        AssertEx.SequenceEqual(reader.ReadRawArguments(compilerCall), reader.ReadArguments(compilerCall));
    }

    [TestMethod]
    public void KeyFileDefault()
    {
        var keyBytes = ResourceLoader.GetResourceBlob("Key.snk");
        using var reader = CompilerLogReader.Create(Fixture.ConsoleSigned.Value.CompilerLogPath);
        var compilerCall = reader.ReadCompilerCall(0);
        var data = reader.ReadCompilationData(compilerCall);

        var cryptoKeyFile = data.CompilationOptions.CryptoKeyFile;
        Assert.IsNotNull(cryptoKeyFile);
        Assert.AreEqual(
            reader.LogReaderState.CryptoKeyFileDirectory,
            Path.GetDirectoryName(cryptoKeyFile));
        Assert.IsTrue(File.Exists(cryptoKeyFile));
        Assert.IsTrue(keyBytes.SequenceEqual(File.ReadAllBytes(cryptoKeyFile)));

        string? commandLineKeyFile = null;
        foreach (var argument in reader.ReadArguments(compilerCall))
        {
            if (CompilerCommandLineUtil.TryParseOption(argument, out var option) &&
                option.Name is "keyfile")
            {
                commandLineKeyFile = CompilerCommandLineUtil.MaybeRemoveQuotes(option.Value).ToString();
                break;
            }
        }

        Assert.AreEqual(data.CompilationOptions.CryptoKeyFile, commandLineKeyFile);
        reader.Dispose();
        Assert.IsFalse(File.Exists(cryptoKeyFile));
    }

    [TestMethod]
    public void KeyFileCustomState()
    {
        using var tempDir = new TempDir("keyfiledir");
        using var state = new Util.LogReaderState(tempDir.DirectoryPath);

        var keyBytes = ResourceLoader.GetResourceBlob("Key.snk");
        using var reader = CompilerLogReader.Create(Fixture.ConsoleComplex.Value.CompilerLogPath, state: state);
        var data = reader.ReadCompilationData(0);

        var cryptoKeyFile = data.CompilationOptions.CryptoKeyFile;
        Assert.IsNotNull(cryptoKeyFile);
        StringAssert.StartsWith(cryptoKeyFile, reader.LogReaderState.CryptoKeyFileDirectory);
        Assert.IsTrue(keyBytes.SequenceEqual(File.ReadAllBytes(cryptoKeyFile)));

        // Reader does not own the state now and it should not clean up resources
        reader.Dispose();
        Assert.IsTrue(File.Exists(cryptoKeyFile));

        // State does own and it should cleanup
        state.Dispose();
        Assert.IsFalse(File.Exists(cryptoKeyFile));
    }

    [TestMethod]
    public void KeyFileCustomPathMapping()
    {
        using var tempDir = new TempDir("keyfilepath");
        var cryptoKeyFilePath = Path.Combine(tempDir.DirectoryPath, "custom", "key.snk");
        var keyBytes = ResourceLoader.GetResourceBlob("Key.snk");
        using var reader = CompilerLogReader.Create(Fixture.ConsoleSigned.Value.CompilerLogPath);
        reader.PathMappingUtil = new CryptoKeyPathMappingUtil(cryptoKeyFilePath);

        var data = reader.ReadCompilationData(0);

        Assert.AreEqual(cryptoKeyFilePath, data.CompilationOptions.CryptoKeyFile);
        AssertEx.SequenceEqual(keyBytes, File.ReadAllBytes(cryptoKeyFilePath));
        Assert.IsFalse(Directory.Exists(reader.LogReaderState.CryptoKeyFileDirectory));
    }

    [TestMethod]
    public void KeyFileAssemblyName()
    {
        Go(Fixture.ConsoleComplex.Value.BinaryLogPath!);
        Go(Fixture.ConsoleComplex.Value.CompilerLogPath);

        void Go(string filePath)
        {
            using var reader = CompilerCallReaderUtil.Create(filePath, BasicAnalyzerKind.None);
            var compilerCall = reader.ReadCompilerCall(0);
            var data = reader.ReadCompilationData(compilerCall);
            var compilation = data.GetCompilationAfterGenerators(cancellationToken: CancellationToken);
            Assert.AreEqual("console-complex", compilation.AssemblyName);
        }
    }

    [TestMethod]
    public void AdditionalFiles()
    {
        using var reader = CompilerLogReader.Create(Fixture.ConsoleComplex.Value.CompilerLogPath);
        var data = reader.ReadCompilationData(0);
        Assert.ContainsSingle(data.AdditionalTexts);
        Assert.AreEqual("additional.txt", Path.GetFileName(data.AdditionalTexts[0].Path));

        var additionalText = data.AdditionalTexts[0]!;
        var text = additionalText.GetText(CancellationToken)!;
        StringAssert.Contains(text.ToString(), "This is an additional file");

        var options = data.AnalyzerConfigOptionsProvider.GetOptions(additionalText);
        Assert.IsNotNull(options);
    }

    [TestMethod]
    [DynamicData(nameof(GetSupportedBasicAnalyzerKinds), typeof(TestBase))]
    public void AnalyzerLoadOptions(BasicAnalyzerKind basicAnalyzerKind)
    {
        RunInContext((FilePath: Fixture.Console.Value.CompilerLogPath, Kind: basicAnalyzerKind), static (testOutputHelper, state, cancellationToken) =>
        {
            using var reader = CompilerLogReader.Create(state.FilePath, state.Kind);
            var data = reader.ReadCompilationData(0);
            var compilation = data.GetCompilationAfterGenerators(out var diagnostics, cancellationToken);
            Assert.IsEmpty(diagnostics);
            var found = false;
            foreach (var tree in compilation.SyntaxTrees)
            {
                if (tree.ToString().Contains("REGEX_DEFAULT_MATCH_TIMEOUT"))
                {
                    found = true;
                    break;
                }
            }
            Assert.IsTrue(found);
            data.BasicAnalyzerHost.Dispose();
        });
    }

    [TestMethod]
    [DataRow(BasicAnalyzerKind.InMemory)]
    [DataRow(BasicAnalyzerKind.OnDisk)]
    public void AnalyzerLoadCaching(BasicAnalyzerKind kind)
    {
        if (!BasicAnalyzerHost.IsSupported(kind))
        {
            return;
        }

        using var reader = CompilerLogReader.Create(Fixture.Console.Value.CompilerLogPath, kind);
        var compilerCall = reader.ReadCompilerCall(0);
        var host1 = reader.CreateBasicAnalyzerHost(compilerCall);
        var host2 = reader.CreateBasicAnalyzerHost(compilerCall);
        Assert.AreSame(host1, host2);
        host1.Dispose();
        Assert.IsTrue(host1.IsDisposed);
        Assert.IsTrue(host2.IsDisposed);
    }

    [TestMethod]
    [DataRow(BasicAnalyzerKind.InMemory)]
    [DataRow(BasicAnalyzerKind.OnDisk)]
    public void AnalyzerLoadDispose(BasicAnalyzerKind kind)
    {
        if (!BasicAnalyzerHost.IsSupported(kind))
        {
            return;
        }

        using var reader = CompilerLogReader.Create(Fixture.Console.Value.CompilerLogPath, kind);
        var data = reader.ReadCompilationData(0);
        Assert.IsFalse(data.BasicAnalyzerHost.IsDisposed);
        reader.Dispose();
        Assert.IsTrue(data.BasicAnalyzerHost.IsDisposed);
    }

#if NET

    /// <summary>
    /// Ensure that diagnostics are raised when the analyzer can't properly load all of the types
    /// </summary>
    [TestMethod]
    public void AnalyzerDiagnostics()
    {
        using var reader = CompilerLogReader.Create(Fixture.Console.Value.CompilerLogPath, BasicAnalyzerKind.InMemory);
        var data = reader.ReadAllAnalyzerData(0);
        var analyzers = data
            .Where(x => x.FileName != "Microsoft.CodeAnalysis.NetAnalyzers.dll")
            .ToList();
        var host = new BasicAnalyzerHostInMemory(reader, analyzers);
        var list = new List<Diagnostic>();
        foreach (var analyzer in host.AnalyzerReferences)
        {
            analyzer.AsBasicAnalyzerReference().GetAnalyzers(LanguageNames.CSharp, list);
        }
        Assert.IsNotEmpty(list);
    }

#endif

    [TestMethod]
    public void ProjectSingleTarget()
    {
        using var reader = CompilerLogReader.Create(Fixture.ClassLib.Value.CompilerLogPath);
        var list = reader.ReadAllCompilationData();
        Assert.ContainsSingle(list);
        Assert.IsNotNull(list.Single(x => x.CompilerCall.TargetFramework == TestUtil.TestTargetFramework));
    }

    [TestMethod]
    public void ProjectMultiTarget()
    {
        using var reader = CompilerLogReader.Create(Fixture.ClassLibMulti.Value.CompilerLogPath);
        var list = reader.ReadAllCompilationData();
        Assert.AreEqual(2, list.Count);
        Assert.IsNotNull(list.Single(x => x.CompilerCall.TargetFramework == "net6.0"));
        Assert.IsNotNull(list.Single(x => x.CompilerCall.TargetFramework == TestUtil.TestTargetFramework));
    }

    [TestMethod]
    public void NoneHostGeneratedFilesInRaw()
    {
        using var reader = CompilerLogReader.Create(Fixture.Console.Value.CompilerLogPath, BasicAnalyzerKind.None);
        Assert.ContainsSingle(reader.ReadAllRawContent(0, RawContentKind.GeneratedText));
    }

    [TestMethod]
    public void NoneHostGeneratedFilesShouldBeLast()
    {
        using var reader = CompilerLogReader.Create(Fixture.Console.Value.CompilerLogPath, BasicAnalyzerKind.None);
        var data = reader.ReadCompilationData(0);
        var tree = data.GetCompilationAfterGenerators(CancellationToken).SyntaxTrees.Last();
        var decls = tree.GetRoot(CancellationToken).DescendantNodes().OfType<ClassDeclarationSyntax>().ToList();
        Assert.IsTrue(decls.Count >= 2);
        Assert.AreEqual("Util", decls[0].Identifier.Text);
        Assert.AreEqual("GetRegex_0", decls[1].Identifier.Text);
    }

    [TestMethod]
    public void NoneHostHasSingelGenerator()
    {
        using var reader = CompilerLogReader.Create(Fixture.Console.Value.CompilerLogPath, BasicAnalyzerKind.None);
        var data = reader.ReadCompilationData(0);
        var compilation1 = data.Compilation;
        var compilation2 = data.GetCompilationAfterGenerators(CancellationToken);
        Assert.AreNotSame(compilation1, compilation2);
        Assert.ContainsSingle(data.AnalyzerReferences);
    }

    [TestMethod]
    public void NoneHostAddsNoGeneratorIfNoGeneratedSource()
    {
        using var reader = CompilerLogReader.Create(Fixture.ConsoleNoGenerator.Value.CompilerLogPath, BasicAnalyzerKind.None);
        var data = reader.ReadCompilationData(0);
        var compilation1 = data.Compilation;
        var compilation2 = data.GetCompilationAfterGenerators(CancellationToken);
        Assert.AreSame(compilation1, compilation2);
        Assert.ContainsSingle(data.AnalyzerReferences);
    }

    [WindowsFact]
    public void HasAllGeneratedFileContent()
    {
        Run(Fixture.Console.Value.CompilerLogPath, true);
        Run(Fixture.ConsoleWithNativePdb!.Value.CompilerLogPath, false);

        void Run(string complogFilePath, bool expected)
        {
            using var reader = CompilerLogReader.Create(complogFilePath, BasicAnalyzerKind.None);
            var compilerCall = reader.ReadCompilerCall(0);
            Assert.AreEqual(expected, reader.HasAllGeneratedFileContent(compilerCall));
        }
    }

    [TestMethod]
    public void NoneHostNativePdb()
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            return;
        }

        RunDotNet($"new console --name example --output .");
        var projectFileContent = """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <OutputType>Exe</OutputType>
                <DebugType>Full</DebugType>
                <TargetFramework>net8.0</TargetFramework>
                <ImplicitUsings>enable</ImplicitUsings>
                <Nullable>enable</Nullable>
              </PropertyGroup>
            </Project>
            """;
        File.WriteAllText(Path.Combine(RootDirectory, "example.csproj"), projectFileContent, DefaultEncoding);
        RunDotNet("build -bl -nr:false");

        using var reader = CompilerLogReader.Create(Path.Combine(RootDirectory, "msbuild.binlog"), BasicAnalyzerKind.None);
        var compilerCall = reader.ReadCompilerCall(0);
        Assert.IsFalse(reader.HasAllGeneratedFileContent(compilerCall));
        var data = reader.ReadCompilationData(0);
        var compilation = data.GetCompilationAfterGenerators(out var diagnostics, CancellationToken);
        Assert.ContainsSingle(diagnostics);
        Assert.AreEqual(RoslynUtil.ErrorReadingGeneratedFilesDiagnosticDescriptor.Id, diagnostics[0].Id);
    }

    [TestMethod]
    [DataRow(-1)]
    [DataRow(100)]
    public void ReadCompilerCallBadIndex(int index)
    {
        using var reader = CompilerLogReader.Create(Fixture.Console.Value.CompilerLogPath);
        Assert.ThrowsExactly<ArgumentException>(() => reader.ReadCompilerCall(index));
    }

    [TestMethod]
    public void ReadCompilerCallWrongOwner()
    {
        using var reader = CompilerLogReader.Create(Fixture.Console.Value.CompilerLogPath);
        var compilerCall = reader.ReadCompilerCall(0);
        compilerCall = compilerCall.WithOwner(null);
        Assert.ThrowsExactly<ArgumentException>(() => reader.ReadCompilationData(compilerCall));
    }

    [TestMethod]
    [DataRow(-1)]
    [DataRow(100)]
    public void ReadCompilationDataBadIndex(int index)
    {
        using var reader = CompilerLogReader.Create(Fixture.Console.Value.CompilerLogPath);
        Assert.ThrowsExactly<ArgumentException>(() => reader.ReadCompilationData(index));
    }

    [TestMethod]
    public async Task ReadCompilationDataMissingAdditionalFiles()
    {
        var dir = Root.NewDirectory("missing-additional-files");
        RunDotNet("new classlib --name example -o .", dir);
        SetProjectFileContent("""
            <Project Sdk="Microsoft.NET.Sdk">
                <PropertyGroup>
                    <TargetFramework>net8.0</TargetFramework>
                    <ImplicitUsings>enable</ImplicitUsings>
                    <Nullable>enable</Nullable>
                    <NoWarn>$(NoWarn);CS8933</NoWarn>
                </PropertyGroup>
                <ItemGroup>
                    <AdditionalFiles Include="additional.txt" />
                </ItemGroup>
            </Project>
            """, dir);
        RunDotNet("build -bl:build.binlog -nr:false", dir);

        var binlogFilePath = Path.Combine(dir, "build.binlog");
        using var binlogReader = BinaryLogReader.Create(binlogFilePath, BasicAnalyzerKind.None);
        await Core(binlogReader, CancellationToken);
        binlogReader.Dispose();

        var complogFilePath = Path.Combine(dir, "build.complog");
        CompilerLogUtil.ConvertBinaryLog(binlogFilePath, complogFilePath);
        using var complogReader = CompilerLogReader.Create(complogFilePath, BasicAnalyzerKind.None);
        await Core(complogReader, CancellationToken);

        static async Task Core(ICompilerCallReader reader, CancellationToken cancellationToken)
        {
            var compilerCall = reader.ReadAllCompilerCalls().Single();
            var compilationData = reader.ReadCompilationData(compilerCall);
            var diagnostics = compilationData.GetDiagnostics();

            // This may seem counter intuitive but the compiler does not issue an error on a missing
            // additional file. The error only happens if something tries to read the file
            Assert.IsEmpty(diagnostics);

            diagnostics = await compilationData.GetAllDiagnosticsAsync(cancellationToken);
            Assert.IsEmpty(diagnostics);

            var additionalText = (BasicAdditionalText)compilationData.AdditionalTexts.Single();
            Assert.IsNull(additionalText.GetText());
            Assert.ContainsSingle(additionalText.Diagnostics);
            Assert.AreEqual(RoslynUtil.CannotReadFileDiagnosticDescriptor, additionalText.Diagnostics[0].Descriptor);

            // Now that the text is observed to be empty the diagnostic should show up
            diagnostics = await compilationData.GetAllDiagnosticsAsync(cancellationToken);
            Assert.ContainsSingle(diagnostics);
            Assert.AreEqual(RoslynUtil.CannotReadFileDiagnosticDescriptor, additionalText.Diagnostics[0].Descriptor);
        }
    }

    [TestMethod]
    public void Satellite()
    {
        Go(Fixture.ClassLibWithResourceLibs.Value.BinaryLogPath!);
        Go(Fixture.ClassLibWithResourceLibs.Value.CompilerLogPath);

        void Go(string logFilePath)
        {
            using var reader = CompilerCallReaderUtil.Create(logFilePath, BasicAnalyzerKind.None);
            var compilerCalls = reader.ReadAllCompilerCalls();
            Assert.AreEqual(3, compilerCalls.Count);
            Assert.AreEqual(2, compilerCalls.Count(x => x.Kind == CompilerCallKind.Satellite));
        }
    }

    [TestMethod]
    public void SatellitePdb()
    {
        Go(Fixture.ClassLibWithResourceLibs.Value.BinaryLogPath!);
        Go(Fixture.ClassLibWithResourceLibs.Value.CompilerLogPath);

        void Go(string logFilePath)
        {
            using var reader = CompilerCallReaderUtil.Create(logFilePath, BasicAnalyzerKind.None);
            var compilerCall = reader
                .ReadAllCompilerCalls()
                .First(x => x.Kind == CompilerCallKind.Satellite);
            var data = reader.ReadCompilationData(compilerCall);
            Assert.IsFalse(data.EmitData.EmitPdb);
        }
    }

    [WindowsFact]
    public void KindWpf()
    {
        Assert.IsNotNull(Fixture.WpfApp);
        using var reader = CompilerLogReader.Create(Fixture.WpfApp.Value.CompilerLogPath);
        var list = reader.ReadAllCompilationData();
        Assert.AreEqual(2, list.Count);
        Assert.AreEqual(CompilerCallKind.WpfTemporaryCompile, list[0].Kind);
        StringAssert.Contains(list[0].CompilerCall.GetDiagnosticName(), nameof(CompilerCallKind.WpfTemporaryCompile));
        Assert.AreEqual(CompilerCallKind.Regular, list[1].Kind);
    }

    /// <summary>
    /// Ensure diagnostics are issued for the cases where a #line refers to
    /// a target that can't be exported to another computer correctly.
    /// </summary>
    [TestMethod]
    public void EmbedLineIssues()
    {
        // Outside project full path
        {
            using var temp = new TempDir();
            Core(temp.NewFile("content.txt", "this is some content"));
        }

        // Inside project full path
        {
            Core(Root.NewFile("content.txt", "this is some content"));
        }

        void Core(string contentFilePath)
        {
            RunDotNet($"new console --name example --output .");
            AddProjectProperty("<EmbedAllSources>true</EmbedAllSources>");
            File.WriteAllText(Path.Combine(RootDirectory, "Util.cs"),
                $"""
            #line 42 "{contentFilePath}"
            """);
            RunDotNet("build -bl -nr:false");
            var diagnostics = CompilerLogUtil.ConvertBinaryLog(
                Path.Combine(RootDirectory, "msbuild.binlog"),
                Path.Combine(RootDirectory, "msbuild.complog"));
            Assert.ContainsSingle(diagnostics);
            Root.EmptyDirectory();
        }
    }

    [TestMethod]
    [DataRow("MetadataVersion1.console.complog")]
    public void MetadataCompatV1(string resourceName)
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            using var stream = ResourceLoader.GetResourceStream(resourceName);
            Assert.ThrowsExactly<CompilerLogException>(() => CompilerLogReader.Create(stream, BasicAnalyzerKind.None, leaveOpen: true));
        }
    }

    [TestMethod]
    [DataRow("MetadataVersion2.console.complog")]
    public void MetadataCompatV2(string resourceName)
    {
        using var stream = ResourceLoader.GetResourceStream(resourceName);
        using var reader = CompilerLogReader.Create(stream);
        foreach (var compilerCall in reader.ReadAllCompilerCalls())
        {
            Assert.IsNotNull(compilerCall.ProjectFileName);
        }
    }

    [TestMethod]
    public void Disposed()
    {
        using var reader = CompilerLogReader.Create(Fixture.Console.Value.CompilerLogPath);
        reader.Dispose();
        Assert.ThrowsExactly<ObjectDisposedException>(() => reader.ReadCompilationData(0));
    }

    [TestMethod]
    public void VisualBasic()
    {
        using var reader = CompilerLogReader.Create(Fixture.ConsoleVisualBasic.Value.CompilerLogPath);
        var data = reader.ReadCompilationData(0);
        Assert.IsTrue(data.IsVisualBasic);
        Assert.IsTrue(data.CompilerCall.IsVisualBasic);
    }

    [TestMethod]
    public void ProjectReferences_Simple()
    {
        using var reader = CompilerLogReader.Create(Fixture.Console.Value.CompilerLogPath);
        var compilerCall = reader.ReadCompilerCall(0);
        var arguments = BinaryLogUtil.ReadCommandLineArgumentsUnsafe(compilerCall, reader.ReadArguments(compilerCall));
        var (assemblyFilePath, refAssemblyFilePath) = RoslynUtil.GetAssemblyOutputFilePaths(arguments);
        AssertProjectRef(assemblyFilePath);
        AssertProjectRef(refAssemblyFilePath);

        void AssertProjectRef(string? filePath)
        {
            Assert.IsNotNull(filePath);
            var mvid = RoslynUtil.ReadMvid(filePath);
            Assert.IsTrue(reader.TryGetCompilerCallIndex(mvid, out var callIndex));
            Assert.AreEqual(reader.GetIndex(compilerCall), callIndex);
        }
    }

    [TestMethod]
    public void ProjectReferences_ReadReference()
    {
        using var reader = CompilerLogReader.Create(Fixture.ConsoleWithReference.Value.CompilerLogPath);
        var classLibCompilerCall = reader
            .ReadAllCompilerCalls(cc => cc.ProjectFileName == "util.csproj")
            .Single();
        var consoleCompilerCall = reader
            .ReadAllCompilerCalls(cc => cc.ProjectFileName == "console-with-reference.csproj")
            .Single();
        var count = 0;
        foreach (var rawReferenceData in reader.ReadAllReferenceData(consoleCompilerCall))
        {
            if (reader.TryGetCompilerCallIndex(rawReferenceData.Mvid, out var callIndex))
            {
                Assert.AreEqual(reader.GetIndex(classLibCompilerCall), callIndex);
                count++;
            }
        }
        Assert.AreEqual(1, count);
    }

    [TestMethod]
    public void ProjectReferences_Alias()
    {
        using var reader = CompilerLogReader.Create(Fixture.ConsoleWithAliasReference.Value.CompilerLogPath);
        var consoleCompilerCall = reader
            .ReadAllCompilerCalls(cc => cc.ProjectFileName == "console-with-alias-reference.csproj")
            .Single();
        var referenceData = reader
            .ReadAllReferenceData(consoleCompilerCall)
            .Single(x => x.Aliases.Length == 1);
        Assert.AreEqual("Util", referenceData.Aliases.Single());
    }

    [TestMethod]
    public void References_FilePath()
    {
        using var reader = CompilerLogReader.Create(Fixture.Console.Value.CompilerLogPath);
        var compilerCall = reader.ReadCompilerCall(0);
        var referenceDataList = reader.ReadAllReferenceData(compilerCall);

        // Verify that all references have FilePath set
        foreach (var refData in referenceDataList)
        {
            var filePath = refData.FilePath;
            Assert.IsNotNull(filePath);
            Assert.IsNotEmpty(filePath);
            // FilePath should end with .dll
            Assert.IsTrue(filePath.EndsWith(".dll", StringComparison.OrdinalIgnoreCase));
        }

        // Verify at least some standard references exist
        Assert.IsNotEmpty(referenceDataList);
    }

    [WindowsFact]
    public void References_NetModule()
    {
        Assert.IsNotNull(Fixture.ConsoleWithNetModule);
        using var reader = CompilerLogReader.Create(Fixture.ConsoleWithNetModule.Value.CompilerLogPath);
        var compilerCall = reader.ReadCompilerCall(0);
        var referenceDataList = reader.ReadAllReferenceData(compilerCall);

        // There should be at least one reference with netmodules
        var refsWithNetModules = referenceDataList.Where(r => r.HasNetModules).ToList();
        Assert.ContainsSingle(refsWithNetModules);

        // The NetModules collection should contain the netmodule ReferenceData
        var parentRef = refsWithNetModules[0];
        Assert.IsNotEmpty(parentRef.NetModules);

        // There should be at least one implicit reference
        var implicitRefs = referenceDataList.Where(r => r.IsImplicit).ToList();
        Assert.IsNotEmpty(implicitRefs);

        // Implicit references should not have netmodules
        foreach (var r in implicitRefs)
        {
            Assert.IsFalse(r.HasNetModules);
        }

        // Verify the compilation can be reconstructed successfully
        var data = reader.ReadCompilationData(compilerCall);
        var compilation = data.GetCompilationAfterGenerators(CancellationToken);
        var diagnostics = compilation.GetDiagnostics();
        Assert.IsEmpty(diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error));
    }

    [WindowsFact]
    public void References_ExplicitModule()
    {
        Assert.IsNotNull(Fixture.ConsoleWithExplicitModule);
        using var reader = CompilerLogReader.Create(Fixture.ConsoleWithExplicitModule.Value.CompilerLogPath);
        var compilerCall = reader.ReadCompilerCall(0);
        var referenceDataList = reader.ReadAllReferenceData(compilerCall);

        // There should be an explicit module reference (Kind=Module, not implicit)
        var explicitModules = referenceDataList.Where(r => r.Kind == MetadataImageKind.Module && !r.IsImplicit).ToList();
        Assert.ContainsSingle(explicitModules);
        Assert.IsTrue(explicitModules[0].FileName.Contains("module", StringComparison.OrdinalIgnoreCase));

        // The explicit module should not be duplicated as an implicit reference
        var implicitWithSameMvid = referenceDataList.Where(r => r.IsImplicit && r.Mvid == explicitModules[0].Mvid).ToList();
        Assert.IsEmpty(implicitWithSameMvid);

        // Verify the compilation can be reconstructed successfully
        var data = reader.ReadCompilationData(compilerCall);
        var compilation = data.GetCompilationAfterGenerators(CancellationToken);
        var diagnostics = compilation.GetDiagnostics();
        Assert.IsEmpty(diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error));
    }

    [TestMethod]
    public void ProjectReferences_Corrupted()
    {
        RunDotNet($"new console --name example --output .", Root.DirectoryPath);
        RunDotNet("build -bl -nr:false", Root.DirectoryPath);
        var binlogFilePath = Path.Combine(Root.DirectoryPath, "msbuild.binlog");

        var mvidList = CorruptAssemblies();
        Assert.IsNotEmpty(mvidList);
        using var reader = CompilerLogReader.Create(binlogFilePath);
        foreach (var mvid in mvidList)
        {
            Assert.IsFalse(reader.TryGetCompilerCallIndex(mvid, out _));
        }

        List<Guid> CorruptAssemblies()
        {
            var list = new List<Guid>();
            using var binlogReader = BinaryLogReader.Create(binlogFilePath);
            foreach (var compilerCall in binlogReader.ReadAllCompilerCalls())
            {
                var arguments = binlogReader.ReadArguments(compilerCall);
                var commandLineArguments = BinaryLogUtil.ReadCommandLineArgumentsUnsafe(compilerCall, arguments);
                var (assemblyPath, refAssemblyPath) = RoslynUtil.GetAssemblyOutputFilePaths(commandLineArguments);
                Assert.IsNotNull(assemblyPath);
                Assert.IsNotNull(refAssemblyPath);
                list.Add(RoslynUtil.ReadMvid(assemblyPath));
                list.Add(RoslynUtil.ReadMvid(refAssemblyPath));

                File.WriteAllText(assemblyPath, "hello");
                File.WriteAllText(refAssemblyPath, "hello ref");

            }

            return list;
        }
    }

    /// <summary>
    /// Make sure the result of the ruleset is correctly encoded into the <see cref="CompilationOptions"/>. This
    /// is calculated on the machine where the compilation occurs but must be replicated through the log
    /// </summary>
    [TestMethod]
    public void RulesetPresentInOptions()
    {
        using var reader = CompilerLogReader.Create(Fixture.ConsoleComplex.Value.CompilerLogPath);
        var data = reader.ReadCompilationData(0);
        Assert.IsNotNull(data.CompilationOptions);
        Assert.AreEqual(ReportDiagnostic.Warn, data.CompilationOptions.SpecificDiagnosticOptions["CA1001"]);
        Assert.AreEqual(ReportDiagnostic.Error, data.CompilationOptions.SpecificDiagnosticOptions["CA1802"]);
    }
}
