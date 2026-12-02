#if NET

using System.Reflection;
using Basic.CompilerLog.App;
using Basic.CompilerLog.Util;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Basic.CompilerLog.UnitTests;

[TestClass]
public class ProgramTests
{
    [TestMethod]
    public void TestConsistentVersions()
    {
        AssertConsistentVersions(typeof(ProgramHolder).Assembly);
        AssertConsistentVersions(typeof(CompilerLogApp).Assembly);
        AssertConsistentVersions(typeof(CompilerLogReader).Assembly);
        static void AssertConsistentVersions(Assembly assembly)
        {
            var references = assembly
                .GetReferencedAssemblies()
                .Where(a => a.Name!.StartsWith("Microsoft.CodeAnalysis", StringComparison.OrdinalIgnoreCase))
                .ToList();

            Assert.IsNotEmpty(references);

            var version = references[0].Version;
            foreach (var r in references)
            {
                Assert.AreEqual(version, r.Version);
            }
        }
    }

    [TestMethod]
    public void TestApplicationHasHigherVersion()
    {
        var appVersion = GetRoslynVersion(typeof(ProgramHolder).Assembly);
        var libVersion = GetRoslynVersion(typeof(CompilerLogApp).Assembly);
        Assert.IsTrue(appVersion > libVersion);

        Version GetRoslynVersion(Assembly assembly) => assembly
            .GetReferencedAssemblies()
            .Single(x => x.Name == "Microsoft.CodeAnalysis")
            .Version!;
    }
}

#endif