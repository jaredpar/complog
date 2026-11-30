
using Basic.CompilerLog.Util;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Basic.CompilerLog.UnitTests;

[TestClass]
public class CompilerCallTests
{
    [TestMethod]
    public void GetDiagnosticNameNoTargetFramework()
    {
        var compilerCall = new CompilerCall("test.csproj", CompilerCallKind.Regular, targetFramework: null, isCSharp: true, compilerFilePath: null);
        Assert.IsNull(compilerCall.TargetFramework);
        Assert.AreEqual(compilerCall.ProjectFileName, compilerCall.GetDiagnosticName());
    }
}
