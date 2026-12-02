#if NET

using System.Reflection;
using System.Runtime.Loader;
using Basic.CompilerLog.App;
using Microsoft.CodeAnalysis;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Basic.CompilerLog.UnitTests;

[TestClass]
public sealed class CustomCompilerLoadContextTests : TestBase
{
    public CustomCompilerLoadContextTests()
        : base(nameof(CustomCompilerLoadContextTests))
    {
    }

    [TestMethod]
    public void LoadOlderCompiler()
    {
        var context = new CustomCompilerLoadContext(
            Path.GetDirectoryName(typeof(Compilation).Assembly.Location)!,
            Root.NewDirectory());

        Assert.ThrowsExactly<FileLoadException>(() => context.LoadFromAssemblyName(new("Microsoft.CodeAnalysis, Version=25.0.0.0")));
    }

    [TestMethod]
    public void LoadCompilerNoVersion()
    {
        var context = new CustomCompilerLoadContext(
            Path.GetDirectoryName(typeof(Compilation).Assembly.Location)!,
            Root.NewDirectory());

        var assembly = context.LoadFromAssemblyName(new("Microsoft.CodeAnalysis"));
        Assert.IsNotNull(assembly);
        Assert.AreSame(context, AssemblyLoadContext.GetLoadContext(assembly));
    }
}

#endif
