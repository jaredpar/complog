
using Basic.CompilerLog.Util;
using Microsoft.VisualStudio.TestTools.UnitTesting;

#if NET
using System.Runtime.Loader;
#endif

namespace Basic.CompilerLog.UnitTests;

[TestClass]
public class LogReaderStateTests : TestBase
{
    public CompilerLogFixture Fixture => AssemblyFixtures.CompilerLogFixture;

    public LogReaderStateTests()
        : base(nameof(LogReaderState))
    {
    }

    [TestMethod]
    public void DisposeCleansUpDirectories()
    {
        var state = new Util.LogReaderState(baseDir: Root.NewDirectory());
        Directory.CreateDirectory(state.AnalyzerDirectory);
        state.Dispose();
        Assert.IsTrue(Directory.Exists(state.BaseDirectory));
    }

    /// <summary>
    /// Don't throw if state can't clean up the directories because they are locked.
    /// </summary>
    [TestMethod]
    public void DisposeDirectoryLocked()
    {
        var state = new Util.LogReaderState(baseDir: Root.NewDirectory());
        Directory.CreateDirectory(state.AnalyzerDirectory);
        var fileStream = new FileStream(Path.Combine(state.AnalyzerDirectory, "example.txt"), FileMode.Create, FileAccess.ReadWrite, FileShare.None);
        state.Dispose();
        fileStream.Dispose();
    }

    [TestMethod]
    public void CreateBasicAnalyzerHostBadKind()
    {
        using var reader = CompilerLogReader.Create(Fixture.Console.Value.CompilerLogPath, BasicAnalyzerKind.None);
        Assert.ThrowsExactly<InvalidOperationException>(() => BasicAnalyzerHost.Create(
            reader,
            (BasicAnalyzerKind)42,
            reader.ReadCompilerCall(0),
            []));
    }

    [TestMethod]
    public void DisposeGuards()
    {
        var state = new Util.LogReaderState(baseDir: Root.NewDirectory());
        state.Dispose();
        Assert.IsTrue(state.IsDisposed);
        Assert.ThrowsExactly<ObjectDisposedException>(() => state.GetOrCreateBasicAnalyzerHost(null!, BasicAnalyzerKind.InMemory, null!));
    }

    [TestMethod]
    public void CreatesLockFile()
    {
        // Lock files are only created when using the default temp directory (baseDir: null)
        using var state = new Util.LogReaderState();
        var dirName = Path.GetFileName(state.BaseDirectory);
        var lockPath = Path.Combine(CommonUtil.GetLocksDirectory(), dirName + ".lock");
        Assert.IsTrue(File.Exists(lockPath));

        // Lock should prevent external exclusive access
        Assert.ThrowsExactly<IOException>(() => new FileStream(lockPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None));
    }

    [TestMethod]
    public void CleanupDoesNotDeleteActiveState()
    {
        // Lock files and cleanup only apply to the default temp directory
        using var state1 = new Util.LogReaderState();
        Assert.IsTrue(Directory.Exists(state1.BaseDirectory));

        // A second state in the same default parent should not delete the first
        using var state2 = new Util.LogReaderState();
        Assert.IsTrue(Directory.Exists(state1.BaseDirectory));
        Assert.IsTrue(Directory.Exists(state2.BaseDirectory));
    }

    [TestMethod]
    public void NoLockFileWithCustomBaseDir()
    {
        var state = new Util.LogReaderState(baseDir: Root.NewDirectory());
        var dirName = Path.GetFileName(state.BaseDirectory);
        var lockPath = Path.Combine(CommonUtil.GetLocksDirectory(), dirName + ".lock");
        Assert.IsFalse(File.Exists(lockPath));
        state.Dispose();
    }

    [TestMethod]
    public void DisposeCleansUpLockFile()
    {
        var state = new Util.LogReaderState();
        var dirName = Path.GetFileName(state.BaseDirectory);
        var lockPath = Path.Combine(CommonUtil.GetLocksDirectory(), dirName + ".lock");
        Assert.IsTrue(File.Exists(lockPath));
        state.Dispose();
        Assert.IsFalse(File.Exists(lockPath));
    }

    [TestMethod]
    public void CleanupDeletesStaleSiblingOnConstruction()
    {
        // Create a stale directory that simulates a previous run (no lock held)
        var parentDir = CommonUtil.GetCompilerLogTempDirectory();
        Directory.CreateDirectory(parentDir);
        var staleDir = Path.Combine(parentDir, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staleDir);
        File.WriteAllText(Path.Combine(staleDir, "leftover.txt"), "stale");

        // Creating a new state should clean up the stale sibling
        using var state = new Util.LogReaderState();
        Assert.IsFalse(Directory.Exists(staleDir));
    }

    [TestMethod]
    public void CleanupDeletesStaleSiblingWithUnheldLockFile()
    {
        // A sibling directory with an unheld lock file simulates a crashed process that left its
        // lock file behind. The exclusive-open probe acquires the lock, proving the owner is gone,
        // so construction of a new state should clean up the stale sibling.
        var parentDir = CommonUtil.GetCompilerLogTempDirectory();
        Directory.CreateDirectory(parentDir);
        var dirName = Guid.NewGuid().ToString("N");
        var staleDir = Path.Combine(parentDir, dirName);
        Directory.CreateDirectory(staleDir);
        var locksDir = CommonUtil.GetLocksDirectory();
        Directory.CreateDirectory(locksDir);
        File.WriteAllText(Path.Combine(locksDir, dirName + ".lock"), "");

        // Creating a new state should clean up the stale sibling
        using var state = new Util.LogReaderState();
        Assert.IsFalse(Directory.Exists(staleDir));
    }

    [TestMethod]
    public void CleanupPreservesSiblingWithHeldLockFile()
    {
        // A sibling directory whose lock file is held open (FileShare.None) is owned by a live
        // instance. The exclusive-open probe fails, so construction must not delete it.
        var parentDir = CommonUtil.GetCompilerLogTempDirectory();
        Directory.CreateDirectory(parentDir);
        var dirName = Guid.NewGuid().ToString("N");
        var siblingDir = Path.Combine(parentDir, dirName);
        Directory.CreateDirectory(siblingDir);
        var locksDir = CommonUtil.GetLocksDirectory();
        Directory.CreateDirectory(locksDir);
        var lockPath = Path.Combine(locksDir, dirName + ".lock");
        using var lockStream = new FileStream(lockPath, FileMode.Create, FileAccess.Write, FileShare.None);

        using (var state = new Util.LogReaderState())
        {
            Assert.IsTrue(Directory.Exists(siblingDir));
        }

        // Manual cleanup of the simulated sibling
        lockStream.Dispose();
        File.Delete(lockPath);
        Directory.Delete(siblingDir, recursive: true);
    }

#if NET
    [TestMethod]
    public void CustomAssemblyLoadContext()
    {
        var alc = new AssemblyLoadContext("Custom", isCollectible: true);
        var options = new Util.LogReaderState(alc);
        Assert.AreSame(alc, options.CompilerLoadContext);
        alc.Unload();
    }
#endif
}
