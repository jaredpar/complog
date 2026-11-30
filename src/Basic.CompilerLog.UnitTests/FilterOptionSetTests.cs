#if NET
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Basic.CompilerLog.App;
using Mono.Options;

namespace Basic.CompilerLog.UnitTests;

[TestClass]
public sealed class FilterOptionSetTest
{
    [TestMethod]
    public void CheckForAnalyzers()
    {
        var options = new FilterOptionSet(analyzers: false);
        Assert.ThrowsExactly<InvalidOperationException>(() => options.IncludeAnalyzers);

        options = new FilterOptionSet(analyzers: true);
        Assert.IsTrue(options.IncludeAnalyzers);
    }

    [TestMethod]
    public void StripReadyToRunDefaultIsNull()
    {
        var options = new FilterOptionSet(analyzers: true);
        Assert.IsNull(options.StripReadyToRun);
    }

    [TestMethod]
    [DataRow("auto", null)]
    [DataRow("always", true)]
    [DataRow("never", false)]
    public void StripReadyToRunParsed(string value, bool? expected)
    {
        var options = new FilterOptionSet(analyzers: true);
        options.Parse([$"--strip={value}"]);
        Assert.AreEqual(expected, options.StripReadyToRun);
    }

    [TestMethod]
    public void StripReadyToRunInvalidValue()
    {
        var options = new FilterOptionSet(analyzers: true);
        Assert.ThrowsExactly<OptionException>(() => options.Parse(["--strip=bad"]));
    }

    [TestMethod]
    public void StripReadyToRunNotAvailableWithoutAnalyzers()
    {
        var options = new FilterOptionSet(analyzers: false);
        Assert.ThrowsExactly<InvalidOperationException>(() => options.StripReadyToRun);
    }
}
#endif
