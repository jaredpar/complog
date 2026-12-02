using Basic.CompilerLog.Util;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Basic.CompilerLog.UnitTests;

[TestClass]
public sealed class PathMappingUtilTests
{
    [TestMethod]
    public void CryptoKeyFile()
    {
        using var tempDir = new TempDir();
        using var state = new LogReaderState(tempDir.DirectoryPath);
        var pathMappingUtil = PathMappingUtil.CreateDefault(state);
        var path = Path.Combine(tempDir.DirectoryPath, "dir", "key.snk");
        var collisionPath = Path.Combine(tempDir.DirectoryPath, "other", "key.snk");
        var secondCollisionPath = Path.Combine(tempDir.DirectoryPath, "another", "key.snk");

        Assert.IsFalse(pathMappingUtil.IsEmpty);
        Assert.IsNull(pathMappingUtil.MapPath(null, RawContentKind.CryptoKeyFile));
        Assert.AreEqual(path, pathMappingUtil.MapPath(path, RawContentKind.SourceText));
        Assert.AreEqual(path, pathMappingUtil.MapPath(path, "out"));

        var identityPathMappingUtil = new IdentityPathMappingUtil();
        Assert.AreEqual(path, identityPathMappingUtil.MapPath(path, RawContentKind.CryptoKeyFile));
        Assert.AreEqual(path, identityPathMappingUtil.MapPath(path, "keyfile"));

        var mappedPath = pathMappingUtil.MapPath(path, RawContentKind.CryptoKeyFile);

        Assert.AreEqual(Path.Combine(state.CryptoKeyFileDirectory, "key.snk"), mappedPath);
        foreach (PathMapKind kind in Enum.GetValues(typeof(PathMapKind)))
        {
            Assert.AreEqual(path, pathMappingUtil.MapPath(path, kind));
        }

        Assert.AreEqual(mappedPath, pathMappingUtil.MapPath(path, "keyfile"));

        var collisionMappedPath = pathMappingUtil.MapPath(collisionPath, "keyfile");
        Assert.AreEqual(Path.Combine(state.CryptoKeyFileDirectory, "key.1.snk"), collisionMappedPath);
        Assert.AreEqual(
            collisionPath,
            pathMappingUtil.MapPath(collisionPath, PathMapKind.ProjectFile));
        Assert.AreEqual(
            collisionMappedPath,
            pathMappingUtil.MapPath(collisionPath, RawContentKind.CryptoKeyFile));

        var secondCollisionMappedPath = pathMappingUtil.MapPath(
            secondCollisionPath,
            RawContentKind.CryptoKeyFile);
        Assert.AreEqual(
            Path.Combine(state.CryptoKeyFileDirectory, "key.2.snk"),
            secondCollisionMappedPath);
    }
}
