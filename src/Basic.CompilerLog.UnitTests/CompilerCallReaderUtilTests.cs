using System.IO.Compression;
using Basic.CompilerLog.Util;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Basic.CompilerLog.UnitTests;

[TestClass]
public sealed class CompilerCallReaderUtilTests : TestBase
{
    public CompilerLogFixture Fixture => AssemblyFixtures.CompilerLogFixture;

    public CompilerCallReaderUtilTests()
        : base(nameof(CompilerLogReaderTests))
    {
    }

    [TestMethod]
    public void CreateBadExtension()
    {
        Assert.ThrowsExactly<ArgumentException>(() => CompilerCallReaderUtil.Create("file.bad"));
    }

    [TestMethod]
    public void CreateFromZip()
    {
        Go(Fixture.Console.Value.CompilerLogPath, "build.complog");
        Go(Fixture.Console.Value.BinaryLogPath!, "build.binlog");

        void Go(string filePath, string entryName)
        {
            var d = Root.NewDirectory();
            var zipFilePath = Path.Combine(d, "file.zip");
            CreateZip(zipFilePath, filePath, entryName);

            using var reader = CompilerCallReaderUtil.Create(zipFilePath);
            var compilerCalls = reader.ReadAllCompilerCalls();
            Assert.IsNotEmpty(compilerCalls);
        }

        void CreateZip(string zipFilePath, string logFilePath, string entryName)
        {
            using var fileStream = new FileStream(zipFilePath, FileMode.Create, FileAccess.Write, FileShare.None);
            using var zip = new ZipArchive(fileStream, ZipArchiveMode.Create);
            zip.CreateEntryFromFile(logFilePath, entryName);
        }
    }


    [TestMethod]
    public void CreateFromZipRenamedComplog()
    {
        // Test for issue #307: support .complog files renamed to .zip extension
        var d = Root.NewDirectory();
        var zipFilePath = Path.Combine(d, "build.zip");

        // Copy the .complog file to a .zip extension (simulating a rename)
        File.Copy(Fixture.Console.Value.CompilerLogPath, zipFilePath);

        // Should be able to open it directly
        using var reader = CompilerCallReaderUtil.Create(zipFilePath);
        var compilerCalls = reader.ReadAllCompilerCalls();
        Assert.IsNotEmpty(compilerCalls);
    }

    [TestMethod]
    [DynamicData(nameof(GetBasicAnalyzerKinds), typeof(TestBase))]
    public void GetAllAnalyzerKinds(BasicAnalyzerKind basicAnalyzerKind)
    {
        using var reader = CompilerCallReaderUtil.Create(Fixture.Console.Value.CompilerLogPath!, basicAnalyzerKind);
        Assert.AreEqual(basicAnalyzerKind, reader.BasicAnalyzerKind);
    }
}