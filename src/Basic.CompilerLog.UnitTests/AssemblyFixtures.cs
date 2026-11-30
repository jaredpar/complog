namespace Basic.CompilerLog.UnitTests;

using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;

/// <summary>
/// Owns the expensive shared fixtures that are built once for the whole assembly. xUnit provided
/// assembly fixtures with constructor injection; MSTest has no equivalent, so the fixtures are
/// created in <see cref="AssemblyInitialize"/>, exposed as static properties, and disposed in
/// <see cref="AssemblyCleanup"/>. Test classes read the fixtures from the static accessors here.
/// See docs/overview.md for details on the test fixture design.
/// </summary>
[TestClass]
public static class AssemblyFixtures
{
    private static CompilerLogFixture? s_compilerLogFixture;
    private static SolutionFixture? s_solutionFixture;

    public static CompilerLogFixture CompilerLogFixture =>
        s_compilerLogFixture ?? throw new InvalidOperationException("Assembly fixtures have not been initialized");

    public static SolutionFixture SolutionFixture =>
        s_solutionFixture ?? throw new InvalidOperationException("Assembly fixtures have not been initialized");

    [AssemblyInitialize]
    public static void AssemblyInitialize(TestContext testContext)
    {
        var outputHelper = new TestContextOutputHelper(testContext);
        s_compilerLogFixture = new CompilerLogFixture(outputHelper);
        s_solutionFixture = new SolutionFixture(outputHelper);
    }

    [AssemblyCleanup]
    public static void AssemblyCleanup()
    {
        s_compilerLogFixture?.Dispose();
        s_solutionFixture?.Dispose();
    }
}
