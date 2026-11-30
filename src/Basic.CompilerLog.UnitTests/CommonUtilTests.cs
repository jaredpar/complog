
using Basic.CompilerLog.Util;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.VisualStudio.TestTools.UnitTesting;
#if NET
using System.Runtime.Loader;
#endif

namespace Basic.CompilerLog.UnitTests;

[TestClass]
public sealed class CommonUtilTests
{
#if NET
    [TestMethod]
    public void GetAssemblyLoadContext()
    {
        var alc = new AssemblyLoadContext("Custom", isCollectible: true);
        Assert.AreSame(alc, CommonUtil.GetAssemblyLoadContext(alc));
        alc.Unload();
    }
#endif

    [TestMethod]
    public void Defines()
    {
#if NET
        Assert.IsTrue(TestBase.IsNetCore);
        Assert.IsFalse(TestBase.IsNetFramework);
#else
        Assert.IsFalse(TestBase.IsNetCore);
        Assert.IsTrue(TestBase.IsNetFramework);
#endif
    }

    [TestMethod]
    public void GetCompilerLogTempDirectoryDefault()
    {
        var dir = CommonUtil.GetCompilerLogTempDirectory();
        Assert.AreEqual(Path.Combine(Path.GetTempPath(), "Basic.CompilerLog"), dir);
    }

    [TestMethod]
    public void CleanupDeletesStaleDirectories()
    {
        var parentDir = Path.Combine(Path.GetTempPath(), "Basic.CompilerLog.Test.Cleanup", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(parentDir);
        var dirName = Guid.NewGuid().ToString("N");
        var staleDir = Path.Combine(parentDir, dirName);
        Directory.CreateDirectory(staleDir);

        // Create an unlocked lock file in the locks directory (simulates a dead process)
        var locksDir = Path.Combine(parentDir, "locks");
        Directory.CreateDirectory(locksDir);
        File.WriteAllText(Path.Combine(locksDir, dirName + ".lock"), "");
        // Also create a file that would normally exist in a working directory
        File.WriteAllText(Path.Combine(staleDir, "analyzer.dll"), "fake");

        CommonUtil.CleanupStaleTempDirectories(parentDir);

        Assert.IsFalse(Directory.Exists(staleDir));
    }

    [TestMethod]
    public void CleanupDeletesDirectoryWithNoLockFile()
    {
        var parentDir = Path.Combine(Path.GetTempPath(), "Basic.CompilerLog.Test.Cleanup", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(parentDir);
        var staleDir = Path.Combine(parentDir, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staleDir);
        File.WriteAllText(Path.Combine(staleDir, "analyzer.dll"), "fake");

        CommonUtil.CleanupStaleTempDirectories(parentDir);

        Assert.IsFalse(Directory.Exists(staleDir));
    }

    [TestMethod]
    public void CleanupSkipsLockedDirectory()
    {
        var parentDir = Path.Combine(Path.GetTempPath(), "Basic.CompilerLog.Test.Cleanup", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(parentDir);
        var dirName = Guid.NewGuid().ToString("N");
        var activeDir = Path.Combine(parentDir, dirName);
        Directory.CreateDirectory(activeDir);

        // Hold the lock file open in the locks directory to simulate an active process
        var locksDir = Path.Combine(parentDir, "locks");
        Directory.CreateDirectory(locksDir);
        using var lockStream = new FileStream(
            Path.Combine(locksDir, dirName + ".lock"),
            FileMode.Create,
            FileAccess.Write,
            FileShare.None);

        CommonUtil.CleanupStaleTempDirectories(parentDir);

        Assert.IsTrue(Directory.Exists(activeDir));

        // Cleanup
        lockStream.Dispose();
        Directory.Delete(parentDir, recursive: true);
    }

    [TestMethod]
    public void CleanupDeletesLegacyLockedDirectory()
    {
        // Tests backward compat: a directory with an in-directory .lock file (old format)
        // that is not held should be cleaned up
        var parentDir = Path.Combine(Path.GetTempPath(), "Basic.CompilerLog.Test.Cleanup", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(parentDir);
        var staleDir = Path.Combine(parentDir, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staleDir);
        File.WriteAllText(Path.Combine(staleDir, ".lock"), "");

        CommonUtil.CleanupStaleTempDirectories(parentDir);

        Assert.IsFalse(Directory.Exists(staleDir));
    }

    [TestMethod]
    public void CleanupSkipsLegacyLockedDirectory()
    {
        // Tests backward compat: a directory with a held in-directory .lock file (old format)
        // should be skipped
        var parentDir = Path.Combine(Path.GetTempPath(), "Basic.CompilerLog.Test.Cleanup", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(parentDir);
        var activeDir = Path.Combine(parentDir, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(activeDir);

        using var lockStream = new FileStream(
            Path.Combine(activeDir, ".lock"),
            FileMode.Create,
            FileAccess.Write,
            FileShare.None);

        CommonUtil.CleanupStaleTempDirectories(parentDir);

        Assert.IsTrue(Directory.Exists(activeDir));

        lockStream.Dispose();
        Directory.Delete(parentDir, recursive: true);
    }

    [TestMethod]
    public void CleanupNoOpWhenDirectoryDoesNotExist()
    {
        var nonExistent = Path.Combine(Path.GetTempPath(), "Basic.CompilerLog.Test.Cleanup", Guid.NewGuid().ToString("N"));
        // Should not throw
        CommonUtil.CleanupStaleTempDirectories(nonExistent);
    }
}