namespace Basic.CompilerLog.UnitTests;

using Microsoft.VisualStudio.TestTools.UnitTesting;

/// <summary>
/// Minimal output abstraction used by the test infrastructure. This exists (rather than using
/// <see cref="TestContext"/> directly everywhere) because on .NET Framework the analyzer isolation
/// tests marshal the output sink across an <see cref="System.AppDomain"/> boundary, which requires a
/// <see cref="System.MarshalByRefObject"/>. <see cref="TestContext"/> cannot be marshalled, so the
/// tests write through this interface which is backed by <see cref="TestContext"/> in the primary
/// domain.
/// </summary>
public interface ITestOutputHelper
{
    void Write(string message);
    void Write(string format, params object?[] args);
    void WriteLine(string message);
    void WriteLine(string format, params object?[] args);
}

/// <summary>
/// An <see cref="ITestOutputHelper"/> backed by a <see cref="TestContext"/>. It derives from
/// <see cref="System.MarshalByRefObject"/> so it can be passed into a child
/// <see cref="System.AppDomain"/> and have its calls marshalled back to the primary domain.
/// </summary>
public sealed class TestContextOutputHelper(TestContext testContext) : System.MarshalByRefObject, ITestOutputHelper
{
    private readonly TestContext _testContext = testContext;

    public void Write(string message) => _testContext.Write(message);

    public void Write(string format, params object?[] args) => _testContext.Write(format, args);

    public void WriteLine(string message) => _testContext.WriteLine(message);

    public void WriteLine(string format, params object?[] args) => _testContext.WriteLine(format, args);
}
