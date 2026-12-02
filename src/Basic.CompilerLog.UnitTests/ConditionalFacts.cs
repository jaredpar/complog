namespace Basic.CompilerLog.UnitTests;

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

/// <summary>
/// A <see cref="TestMethodAttribute"/> that only runs on Windows. On other operating systems the
/// test is reported as skipped rather than executed.
/// </summary>
public sealed class WindowsFactAttribute : TestMethodAttribute
{
    public WindowsFactAttribute(
        [CallerFilePath] string callerFilePath = "",
        [CallerLineNumber] int callerLineNumber = -1)
        : base(callerFilePath, callerLineNumber)
    {
    }

    public static bool IsWindows => RuntimeInformation.IsOSPlatform(OSPlatform.Windows);

    public override Task<TestResult[]> ExecuteAsync(ITestMethod testMethod) =>
        IsWindows
            ? base.ExecuteAsync(testMethod)
            : Task.FromResult<TestResult[]>([new TestResult { Outcome = UnitTestOutcome.Ignored }]);
}

/// <summary>
/// A data-driven test that only runs on Windows. Combine with <see cref="DataRowAttribute"/> or
/// <see cref="DynamicDataAttribute"/>.
/// </summary>
public sealed class WindowsTheoryAttribute : TestMethodAttribute
{
    public WindowsTheoryAttribute(
        [CallerFilePath] string callerFilePath = "",
        [CallerLineNumber] int callerLineNumber = -1)
        : base(callerFilePath, callerLineNumber)
    {
    }

    public override Task<TestResult[]> ExecuteAsync(ITestMethod testMethod) =>
        WindowsFactAttribute.IsWindows
            ? base.ExecuteAsync(testMethod)
            : Task.FromResult<TestResult[]>([new TestResult { Outcome = UnitTestOutcome.Ignored }]);
}

/// <summary>
/// A <see cref="TestMethodAttribute"/> that only runs on Unix (non-Windows) platforms. On Windows
/// the test is reported as skipped rather than executed.
/// </summary>
public sealed class UnixFactAttribute : TestMethodAttribute
{
    public UnixFactAttribute(
        [CallerFilePath] string callerFilePath = "",
        [CallerLineNumber] int callerLineNumber = -1)
        : base(callerFilePath, callerLineNumber)
    {
    }

    public static bool IsUnix => !RuntimeInformation.IsOSPlatform(OSPlatform.Windows);

    public override Task<TestResult[]> ExecuteAsync(ITestMethod testMethod) =>
        IsUnix
            ? base.ExecuteAsync(testMethod)
            : Task.FromResult<TestResult[]>([new TestResult { Outcome = UnitTestOutcome.Ignored }]);
}

/// <summary>
/// A data-driven test that only runs on Unix (non-Windows) platforms. Combine with
/// <see cref="DataRowAttribute"/> or <see cref="DynamicDataAttribute"/>.
/// </summary>
public sealed class UnixTheoryAttribute : TestMethodAttribute
{
    public UnixTheoryAttribute(
        [CallerFilePath] string callerFilePath = "",
        [CallerLineNumber] int callerLineNumber = -1)
        : base(callerFilePath, callerLineNumber)
    {
    }

    public override Task<TestResult[]> ExecuteAsync(ITestMethod testMethod) =>
        UnixFactAttribute.IsUnix
            ? base.ExecuteAsync(testMethod)
            : Task.FromResult<TestResult[]>([new TestResult { Outcome = UnitTestOutcome.Ignored }]);
}

