using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Basic.CompilerLog.UnitTests;

[TestClass]
public sealed class ReadOnlyDirectoryScopeTests : IDisposable
{
    internal TempDir Root { get; } = new();

    public void Dispose()
    {
        Root.Dispose();
    }

    [TestMethod]
    public void CannotAddFiles()
    {
        var dir = Root.NewDirectory();
        using var scope = new ReadOnlyDirectoryScope(dir, setReadOnly: true);
        Assert.ThrowsExactly<UnauthorizedAccessException>(() => File.WriteAllText(Path.Combine(dir, "test.txt"), "hello world"));
    }

    [TestMethod]
    public void CannotModifyFiles()
    {
        var dir = Root.NewDirectory();
        var filePath = Path.Combine(dir, "test.txt");
        File.WriteAllText(filePath, "hello world");
        using var scope = new ReadOnlyDirectoryScope(dir, setReadOnly: true);
        Assert.ThrowsExactly<UnauthorizedAccessException>(() =>
        {
            using var stream = File.OpenWrite(filePath);
            stream.Write([0x48], 0, 1);
        });
    }

    [TestMethod]
    public void CannotDeleteFiles()
    {
        var dir = Root.NewDirectory();
        var filePath = Path.Combine(dir, "test.txt");
        File.WriteAllText(filePath, "hello world");
        using var scope = new ReadOnlyDirectoryScope(dir, setReadOnly: true);
        Assert.ThrowsExactly<UnauthorizedAccessException>(() => File.Delete(filePath));
    }

    [TestMethod]
    public void CanReadFiles()
    {
        var dir = Root.NewDirectory();
        var filePath = Path.Combine(dir, "test.txt");
        var text = "hello world";
        File.WriteAllText(filePath, text);
        using var scope = new ReadOnlyDirectoryScope(dir, setReadOnly: true);
        Assert.AreEqual(text, File.ReadAllText(filePath));
    }
}
