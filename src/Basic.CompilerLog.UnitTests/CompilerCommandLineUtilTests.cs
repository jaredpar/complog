using Basic.CompilerLog.Util;
using Microsoft.CodeAnalysis.Options;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Basic.CompilerLog.UnitTests;

[TestClass]
public sealed class CompilerCommandLineUtilTests
{
    [TestMethod]
    [DataRow("/reference:test.dll", true)]
    [DataRow("/r:test.dll", true)]
    [DataRow("/out:output.exe", true)]
    [DataRow("/debug+", true)]
    [DataRow("/debug-", true)]
    [DataRow("/optimize", true)]
    [DataRow("-reference:test.dll", true)]
    [DataRow("-debug+", true)]
    [DataRow("/nullable+", true)]
    [DataRow("/nullable-", true)]
    [DataRow("/warnaserror+:CA2000", true)]
    [DataRow("/warnaserror-:CA2000", true)]
    [DataRow("/REFERENCE:test.dll", true)]
    [DataRow("/Reference:test.dll", true)]
    [DataRow("/target:library", true)]
    [DataRow("/t:exe", true)]
    [DataRow("source.cs", false)]
    [DataRow("path/to/file.cs", false)]
    [DataRow("", false)]
    [DataRow("reference:test.dll", false)]
    [DataRow("//reference:test.dll", false)]
    public void IsOption(string arg, bool expected)
    {
        Assert.AreEqual(expected, CompilerCommandLineUtil.IsOption(arg));
    }

    [TestMethod]
    [DataRow("reference", true)]
    [DataRow("r", true)]
    [DataRow("analyzer", true)]
    [DataRow("a", true)]
    [DataRow("additionalfile", true)]
    [DataRow("analyzerconfig", true)]
    [DataRow("resource", true)]
    [DataRow("res", true)]
    [DataRow("linkresource", true)]
    [DataRow("linkres", true)]
    [DataRow("sourcelink", true)]
    [DataRow("ruleset", true)]
    [DataRow("keyfile", true)]
    [DataRow("link", true)]
    [DataRow("l", true)]
    [DataRow("out", true)]
    [DataRow("refout", true)]
    [DataRow("doc", true)]
    [DataRow("generatedfilesout", true)]
    [DataRow("pdb", true)]
    [DataRow("errorlog", true)]
    [DataRow("win32manifest", true)]
    [DataRow("win32res", true)]
    [DataRow("win32icon", true)]
    [DataRow("addmodule", true)]
    [DataRow("appconfig", true)]
    [DataRow("lib", true)]
    [DataRow("debug", false)]
    [DataRow("optimize", false)]
    [DataRow("target", false)]
    [DataRow("nullable", false)]
    [DataRow("unsafe", false)]
    [DataRow("platform", false)]
    [DataRow("unknown", false)]
    [DataRow("", false)]
    public void IsPathOption(string optionName, bool expected)
    {
        var option = new CompilerCommandLineUtil.OptionParts('/', optionName, CompilerCommandLineUtil.OptionSuffix.Colon, "");
        Assert.AreEqual(expected, CompilerCommandLineUtil.IsPathOption(option));
    }

    [TestMethod]
    [DataRow("/embed", false)]
    [DataRow("-embed", false)]
    [DataRow("-embed:hello", true)]
    public void IsPathOption_Embed(string option, bool expected)
    {
        Assert.AreEqual(expected, CompilerCommandLineUtil.IsPathOption(option));
    }

    [TestMethod]
    [DataRow("/reference:test.dll", true, '/', true, "reference", "test.dll")]
    [DataRow("/r:test.dll", true, '/', true, "r", "test.dll")]
    [DataRow("/out:output.exe", true, '/', true, "out", "output.exe")]
    [DataRow("/debug+", true, '/', false, "debug", "")]
    [DataRow("/debug-", true, '/', false, "debug", "")]
    [DataRow("/optimize", true, '/', false, "optimize", "")]
    [DataRow("-reference:test.dll", true, '-', true, "reference", "test.dll")]
    [DataRow("-debug+", true, '-', false, "debug", "")]
    [DataRow("/REFERENCE:Test.dll", true, '/', true, "reference", "Test.dll")]
    [DataRow("/Reference:Test.dll", true, '/', true, "reference", "Test.dll")]
    [DataRow("/nullable:enable", true, '/', true, "nullable", "enable")]
    [DataRow("/target:library", true, '/', true, "target", "library")]
    [DataRow("source.cs", false, default(char), false, "", "")]
    public void TryParseOption(
        string arg,
        bool expectedResult,
        char expectedPrefix,
        bool expectedHasColon,
        string expectedName,
        string expectedValue)
    {
        var result = CompilerCommandLineUtil.TryParseOption(arg, out var optionParts);
        Assert.AreEqual(expectedResult, result);

        if (result)
        {
            Assert.AreEqual(expectedPrefix, optionParts.Prefix);
            Assert.AreEqual(expectedHasColon, optionParts.HasColon);
            Assert.AreEqual(expectedName, optionParts.Name.ToString());
            Assert.AreEqual(expectedValue, optionParts.Value.ToString());
        }
    }

    [TestMethod]
    public void TryParseOption_LowercasesOptionName()
    {
        Assert.IsTrue(CompilerCommandLineUtil.TryParseOption("/REFERENCE:Test.dll", out var option));
        Assert.AreEqual("reference", option.Name.ToString());

        Assert.IsTrue(CompilerCommandLineUtil.TryParseOption("/Reference:Test.dll", out option));
        Assert.AreEqual("reference", option.Name.ToString());

        Assert.IsTrue(CompilerCommandLineUtil.TryParseOption("/TARGET:library", out option));
        Assert.AreEqual("target", option.Name.ToString());
    }

    [TestMethod]
    [DataRow(@"/reference:a,b")]
    [DataRow(@"/reference:""a"",b")]
    public void TryParseOption_References(string str)
    {
        Assert.IsTrue(CompilerCommandLineUtil.TryParseOption(str, out var option));
        Assert.IsTrue(CompilerCommandLineUtil.IsPathOption(option));
        Assert.AreEqual("reference", option.Name.ToString());
    }

    [TestMethod]
    [DataRow("/errorlog:build.sarif", "build.sarif", "")]
    [DataRow("/errorlog:build.sarif,version=2", "build.sarif", "version=2")]
    [DataRow("/errorlog:build.sarif,version=2.1", "build.sarif", "version=2.1")]
    [DataRow("/errorlog:path/to/build.sarif", "path/to/build.sarif", "")]
    [DataRow("/errorlog:path/to/build.sarif,version=1", "path/to/build.sarif", "version=1")]
    public void ParseErrorLogArgument(string arg, string expectedPath, string expectedVersion)
    {
        Assert.IsTrue(CompilerCommandLineUtil.TryParseOption(arg, out var option));
        CompilerCommandLineUtil.ParseErrorLogArgument(option, out var path, out var version);
        Assert.AreEqual(expectedPath, path.ToString());
        Assert.AreEqual(expectedVersion, version.ToString());
    }

    [TestMethod]
    [DataRow("/errorlog:\"path with spaces/build.sarif\"", "path with spaces/build.sarif", "")]
    [DataRow("/errorlog:\"path with spaces/build.sarif,version=2\"", "path with spaces/build.sarif", "version=2")]
    public void ParseErrorLogArgument_QuotedPath(string arg, string expectedPath, string expectedVersion)
    {
        Assert.IsTrue(CompilerCommandLineUtil.TryParseOption(arg, out var option));
        CompilerCommandLineUtil.ParseErrorLogArgument(option, out var path, out var version);
        Assert.AreEqual(expectedPath, path.ToString());
        Assert.AreEqual(expectedVersion, version.ToString());
    }

    [TestMethod]
    [DataRow("/errorlog:build.sarif", "/errorlog:build.sarif")]
    [DataRow("/errorlog:build.sarif,version=2", @"/errorlog:""build.sarif,version=2""")]
    public void NormalizeArgument_ErrorLog_NoSpaces(string arg, string expected)
    {
        var util = PathNormalizationUtil.Empty;
        Assert.AreEqual(expected, CompilerCommandLineUtil.NormalizeArgument(arg, util.NormalizePath));
    }

    [TestMethod]
    [DataRow(@"/errorlog:c:\src\build.sarif", "/errorlog:/code/src/build.sarif")]
    [DataRow(@"/errorlog:c:\src\build.sarif,version=2", @"/errorlog:""/code/src/build.sarif,version=2""")]
    public void NormalizeArgument_ErrorLog_NormalizesPath(string arg, string expected)
    {
        var util = PathNormalizationUtil.WindowsToUnix;
        Assert.AreEqual(expected, CompilerCommandLineUtil.NormalizeArgument(arg, util.NormalizePath));
    }

    [TestMethod]
    [DataRow(@"/errorlog:""c:\path with spaces\build.sarif""", @"/errorlog:""/code/path with spaces/build.sarif""")]
    [DataRow(@"/errorlog:""c:\path with spaces\build.sarif,version=2""", @"/errorlog:""/code/path with spaces/build.sarif,version=2""")]
    public void NormalizeArgument_ErrorLog_QuotedPathWithSpaces(string arg, string expected)
    {
        var util = PathNormalizationUtil.WindowsToUnix;
        Assert.AreEqual(expected, CompilerCommandLineUtil.NormalizeArgument(arg, util.NormalizePath));
    }

    [TestMethod]
    [DataRow("simple.cs", "simple.cs")]
    [DataRow("path/to/file.cs", "path/to/file.cs")]
    [DataRow("path with spaces/file.cs", "\"path with spaces/file.cs\"")]
    [DataRow("my file.cs", "\"my file.cs\"")]
    [DataRow("nospaces", "nospaces")]
    public void MaybeQuotePath(string path, string expected)
    {
        Assert.AreEqual(expected, CompilerCommandLineUtil.MaybeQuotePath(path));
    }

    [TestMethod]
    [DataRow("\"quoted\"", true)]
    [DataRow("\"path with spaces\"", true)]
    [DataRow("\"\"", true)]
    [DataRow("unquoted", false)]
    [DataRow("\"only start", false)]
    [DataRow("only end\"", false)]
    [DataRow("\"", false)]
    [DataRow("", false)]
    public void IsQuoted(string value, bool expected)
    {
        Assert.AreEqual(expected, CompilerCommandLineUtil.IsQuoted(value));
    }

    [TestMethod]
    [DataRow("\"quoted\"", "quoted")]
    [DataRow("\"path with spaces\"", "path with spaces")]
    [DataRow("unquoted", "unquoted")]
    [DataRow("noquotes", "noquotes")]
    public void MaybeRemoveQuotes_String(string value, string expected)
    {
        Assert.AreEqual(expected, CompilerCommandLineUtil.MaybeRemoveQuotes(value));
    }

    [TestMethod]
    [DataRow("\"quoted\"", "quoted")]
    [DataRow("\"path with spaces\"", "path with spaces")]
    [DataRow("unquoted", "unquoted")]
    public void MaybeRemoveQuotes_Span(string value, string expected)
    {
        ReadOnlySpan<char> span = value;
        var result = CompilerCommandLineUtil.MaybeRemoveQuotes(span);
        Assert.AreEqual(expected, result.ToString());
    }

    [TestMethod]
    [DataRow("/debug+", "/debug+")]
    [DataRow("/optimize", "/optimize")]
    [DataRow("/target:library", "/target:library")]
    [DataRow("/nullable:enable", "/nullable:enable")]
    public void NormalizeArgument_NonPathOptions_ReturnsUnchanged(string arg, string expected)
    {
        var util = PathNormalizationUtil.Empty;
        Assert.AreEqual(expected, CompilerCommandLineUtil.NormalizeArgument(arg, util.NormalizePath));
    }

    [TestMethod]
    public void NormalizeArgument_SourceFile_NormalizesPath()
    {
        var util = PathNormalizationUtil.WindowsToUnix;
        var result = CompilerCommandLineUtil.NormalizeArgument(@"c:\src\file.cs", util.NormalizePath);
        Assert.AreEqual("/code/src/file.cs", result);
    }

    [TestMethod]
    public void NormalizeArgument_QuotedSourceFile_NormalizesPath()
    {
        var util = PathNormalizationUtil.WindowsToUnix;
        var result = CompilerCommandLineUtil.NormalizeArgument(@"""c:\src\my file.cs""", util.NormalizePath);
        Assert.AreEqual("\"/code/src/my file.cs\"", result);
    }

    [TestMethod]
    [DataRow(@"/reference:a,b", "a-b-")]
    [DataRow(@"/reference:a,""b c""", "a-b c-")]
    [DataRow(@"/reference:a,""b c"",d", "a-b c-d-")]
    [DataRow(@"/reference:""a,b""", "a,b-")]
    [DataRow(@"/reference:""a,b"",c", "a,b-c-")]
    [DataRow(@"/reference:a,""b,c"",d", "a-b,c-d-")]
    public void NormalizeArgument_PathList(string optionText, string expected)
    {
        var builder = new StringBuilder(expected.Length);
        Assert.IsTrue(CompilerCommandLineUtil.TryParseOption(optionText, out var option));
        Assert.AreEqual(optionText, CompilerCommandLineUtil.NormalizePathOption(option, (x, _) =>
        {
            builder.Append(x);
            builder.Append('-');
            return x;
        }));
        Assert.AreEqual(expected, builder.ToString());
    }
}
