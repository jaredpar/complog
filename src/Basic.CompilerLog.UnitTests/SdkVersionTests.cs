using Basic.CompilerLog.Util;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Basic.CompilerLog.UnitTests;

[TestClass]
public sealed class SdkVersionTests
{
    [TestMethod]
    public void Constructor_ValidVersions_Succeeds()
    {
        var v1 = new SdkVersion(1, 2, 3);
        Assert.AreEqual(1, v1.Major);
        Assert.AreEqual(2, v1.Minor);
        Assert.AreEqual(3, v1.Patch);
        Assert.IsNull(v1.Prerelease);

        var v2 = new SdkVersion(5, 0, 100, "rc.2");
        Assert.AreEqual(5, v2.Major);
        Assert.AreEqual(0, v2.Minor);
        Assert.AreEqual(100, v2.Patch);
        Assert.AreEqual("rc.2", v2.Prerelease);
    }

    [TestMethod]
    public void Constructor_NegativeMajor_Throws()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SdkVersion(-1, 0, 0));
    }

    [TestMethod]
    public void Constructor_NegativeMinor_Throws()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SdkVersion(0, -1, 0));
    }

    [TestMethod]
    public void Constructor_NegativePatch_Throws()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SdkVersion(0, 0, -1));
    }

    [TestMethod]
    public void Constructor_EmptyPrereleaseString_TreatsAsNull()
    {
        var v1 = new SdkVersion(1, 0, 0, "");
        Assert.IsNull(v1.Prerelease);

        var v2 = new SdkVersion(1, 0, 0, "   ");
        Assert.IsNull(v2.Prerelease);
    }

    [TestMethod]
    [DataRow("1.0.0", 1, 0, 0, null)]
    [DataRow("1.0", 1, 0, 0, null)]             // Missing patch defaults to 0
    [DataRow("1", 1, 0, 0, null)]               // Missing minor and patch default to 0
    [DataRow("9.0.100", 9, 0, 100, null)]
    [DataRow("10.0.100", 10, 0, 100, null)]
    [DataRow("1.2.3-alpha", 1, 2, 3, "alpha")]
    [DataRow("1.2.3-beta.1", 1, 2, 3, "beta.1")]
    [DataRow("10.0.100-rc.2.25502.107", 10, 0, 100, "rc.2.25502.107")]
    [DataRow("2.0.0-preview.1.2.3", 2, 0, 0, "preview.1.2.3")]
    [DataRow("1.0.0-alpha.beta.gamma", 1, 0, 0, "alpha.beta.gamma")]
    [DataRow("5.4.3-RC", 5, 4, 3, "RC")]
    [DataRow("0.0.0", 0, 0, 0, null)]
    [DataRow("0", 0, 0, 0, null)]               // Zero version with defaults
    [DataRow("5.2", 5, 2, 0, null)]             // Two components
    [DataRow("3-alpha", 3, 0, 0, "alpha")]      // One component with prerelease
    [DataRow("2.1-beta", 2, 1, 0, "beta")]      // Two components with prerelease
    public void TryParse_ValidVersionStrings_ReturnsTrue(string input, int major, int minor, int patch, string? prerelease)
    {
        Assert.IsTrue(SdkVersion.TryParse(input, out var version));
        Assert.AreEqual(major, version.Major);
        Assert.AreEqual(minor, version.Minor);
        Assert.AreEqual(patch, version.Patch);
        Assert.AreEqual(prerelease, version.Prerelease);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("   ")]
    [DataRow("a.b.c")]                  // Non-numeric components
    [DataRow("1.2.c")]                  // Non-numeric patch
    [DataRow("1.b.3")]                  // Non-numeric minor
    [DataRow("1.b")]                    // Non-numeric minor (two components)
    [DataRow("a.2.3")]                  // Non-numeric major
    [DataRow("a")]                      // Non-numeric major (one component)
    [DataRow("-1.0.0")]                 // Negative major
    [DataRow("1.-1.0")]                 // Negative minor
    [DataRow("1.0.-1")]                 // Negative patch
    [DataRow("not.a.version")]          // Invalid format
    [DataRow("1.2.3.4")]                // Too many version components
    [DataRow("1.2.3.4.5")]              // Too many version components
    public void TryParse_InvalidVersionStrings_ReturnsFalse(string? input)
    {
        Assert.IsFalse(SdkVersion.TryParse(input, out var version));
    }

    [TestMethod]
    public void TryParse_VersionWithTrailingDashButNoPrerelease_ReturnsTrueWithNullPrerelease()
    {
        // This is a bit ambiguous, but based on the implementation, "1.0.0-" should parse
        // with an empty prerelease which becomes null
        Assert.IsTrue(SdkVersion.TryParse("1.0.0-", out var version));
        Assert.IsNull(version.Prerelease);
    }

    [TestMethod]
    public void TryParse_FlexibleVersionFormats_ParsesCorrectly()
    {
        // Test that missing components default to 0
        Assert.IsTrue(SdkVersion.TryParse("7", out var v1));
        Assert.AreEqual(new SdkVersion(7, 0, 0), v1);

        Assert.IsTrue(SdkVersion.TryParse("7.5", out var v2));
        Assert.AreEqual(new SdkVersion(7, 5, 0), v2);

        Assert.IsTrue(SdkVersion.TryParse("7.5.3", out var v3));
        Assert.AreEqual(new SdkVersion(7, 5, 3), v3);
    }

    [TestMethod]
    public void CompareTo_SameVersions_ReturnsZero()
    {
        var v1 = new SdkVersion(1, 2, 3);
        var v2 = new SdkVersion(1, 2, 3);
        Assert.AreEqual(0, v1.CompareTo(v2));
    }

    [TestMethod]
    public void CompareTo_DifferentMajor_ComparesCorrectly()
    {
        var v1 = new SdkVersion(1, 0, 0);
        var v2 = new SdkVersion(2, 0, 0);
        Assert.IsTrue(v1.CompareTo(v2) < 0);
        Assert.IsTrue(v2.CompareTo(v1) > 0);
    }

    [TestMethod]
    public void CompareTo_DifferentMinor_ComparesCorrectly()
    {
        var v1 = new SdkVersion(1, 0, 0);
        var v2 = new SdkVersion(1, 1, 0);
        Assert.IsTrue(v1.CompareTo(v2) < 0);
        Assert.IsTrue(v2.CompareTo(v1) > 0);
    }

    [TestMethod]
    public void CompareTo_DifferentPatch_ComparesCorrectly()
    {
        var v1 = new SdkVersion(1, 0, 0);
        var v2 = new SdkVersion(1, 0, 1);
        Assert.IsTrue(v1.CompareTo(v2) < 0);
        Assert.IsTrue(v2.CompareTo(v1) > 0);
    }

    [TestMethod]
    public void CompareTo_StableVsPrerelease_StableIsGreater()
    {
        var stable = new SdkVersion(1, 0, 0);
        var prerelease = new SdkVersion(1, 0, 0, "alpha");
        Assert.IsTrue(stable.CompareTo(prerelease) > 0);
        Assert.IsTrue(prerelease.CompareTo(stable) < 0);
    }

    [TestMethod]
    public void CompareTo_PrereleaseVersions_ComparesCorrectly()
    {
        var v1 = new SdkVersion(1, 0, 0, "alpha");
        var v2 = new SdkVersion(1, 0, 0, "beta");
        Assert.IsTrue(v1.CompareTo(v2) < 0);

        var v3 = new SdkVersion(1, 0, 0, "rc.1");
        var v4 = new SdkVersion(1, 0, 0, "rc.2");
        Assert.IsTrue(v3.CompareTo(v4) < 0);
    }

    [TestMethod]
    public void CompareTo_MixedNumericAndAlphaPrerelease_NumericIsLess()
    {
        var numeric = new SdkVersion(1, 0, 0, "1");
        var alpha = new SdkVersion(1, 0, 0, "alpha");
        // Numeric components are less than alphanumeric
        Assert.IsTrue(numeric.CompareTo(alpha) < 0);
    }

    [TestMethod]
    public void CompareTo_DifferentPrereleaseLengths_ShorterIsLess()
    {
        var v1 = new SdkVersion(1, 0, 0, "rc");
        var v2 = new SdkVersion(1, 0, 0, "rc.1");
        // When all compared parts are equal, shorter is less
        Assert.IsTrue(v1.CompareTo(v2) < 0);
    }

    [TestMethod]
    public void CompareTo_RealWorldExample_CorrectOrdering()
    {
        // From the actual test case
        var v9 = new SdkVersion(9, 0, 100);
        var v10rc = new SdkVersion(10, 0, 100, "rc.2.25502.107");

        Assert.IsTrue(v9.CompareTo(v10rc) < 0);
        Assert.IsTrue(v10rc.CompareTo(v9) > 0);
    }

    [TestMethod]
    public void Equals_SameVersions_ReturnsTrue()
    {
        var v1 = new SdkVersion(1, 2, 3);
        var v2 = new SdkVersion(1, 2, 3);
        Assert.IsTrue(v1.Equals(v2));
        Assert.IsTrue(v1 == v2);
        Assert.IsFalse(v1 != v2);
    }

    [TestMethod]
    public void Equals_SameVersionsWithPrerelease_ReturnsTrue()
    {
        var v1 = new SdkVersion(1, 2, 3, "alpha");
        var v2 = new SdkVersion(1, 2, 3, "alpha");
        Assert.IsTrue(v1.Equals(v2));
        Assert.IsTrue(v1 == v2);
    }

    [TestMethod]
    public void Equals_DifferentVersions_ReturnsFalse()
    {
        var v1 = new SdkVersion(1, 2, 3);
        var v2 = new SdkVersion(1, 2, 4);
        Assert.IsFalse(v1.Equals(v2));
        Assert.IsTrue(v1 != v2);
    }

    [TestMethod]
    public void Equals_DifferentPrerelease_ReturnsFalse()
    {
        var v1 = new SdkVersion(1, 2, 3, "alpha");
        var v2 = new SdkVersion(1, 2, 3, "beta");
        Assert.IsFalse(v1.Equals(v2));
    }

    [TestMethod]
    public void Equals_StableVsPrerelease_ReturnsFalse()
    {
        var stable = new SdkVersion(1, 2, 3);
        var prerelease = new SdkVersion(1, 2, 3, "alpha");
        Assert.IsFalse(stable.Equals(prerelease));
    }

    [TestMethod]
    public void Equals_Null_ReturnsFalse()
    {
        var v = new SdkVersion(1, 0, 0);
        Assert.IsFalse(v.Equals(null));
    }

    [TestMethod]
    public void Equals_SameInstance_ReturnsTrue()
    {
        var v = new SdkVersion(1, 0, 0);
        Assert.IsTrue(v.Equals(v));
        #pragma warning disable CS1718 // Comparison made to same variable
        Assert.IsTrue(v == v);
        #pragma warning restore CS1718 // Comparison made to same variable
    }

    [TestMethod]
    public void Equals_CaseInsensitivePrerelease_ReturnsTrue()
    {
        var v1 = new SdkVersion(1, 0, 0, "RC");
        var v2 = new SdkVersion(1, 0, 0, "rc");
        Assert.IsTrue(v1.Equals(v2));
    }

    [TestMethod]
    public void GetHashCode_EqualVersions_ReturnsSameHashCode()
    {
        var v1 = new SdkVersion(1, 2, 3, "alpha");
        var v2 = new SdkVersion(1, 2, 3, "alpha");
        Assert.AreEqual(v1.GetHashCode(), v2.GetHashCode());
    }

    [TestMethod]
    public void GetHashCode_CaseInsensitivePrerelease_ReturnsSameHashCode()
    {
        var v1 = new SdkVersion(1, 0, 0, "RC");
        var v2 = new SdkVersion(1, 0, 0, "rc");
        Assert.AreEqual(v1.GetHashCode(), v2.GetHashCode());
    }

    [TestMethod]
    public void ToString_StableVersion_FormatsCorrectly()
    {
        var v = new SdkVersion(1, 2, 3);
        Assert.AreEqual("1.2.3", v.ToString());
    }

    [TestMethod]
    public void ToString_PrereleaseVersion_FormatsCorrectly()
    {
        var v = new SdkVersion(1, 2, 3, "alpha");
        Assert.AreEqual("1.2.3-alpha", v.ToString());
    }

    [TestMethod]
    public void ToString_ComplexPrereleaseVersion_FormatsCorrectly()
    {
        var v = new SdkVersion(10, 0, 100, "rc.2.25502.107");
        Assert.AreEqual("10.0.100-rc.2.25502.107", v.ToString());
    }

    [TestMethod]
    public void Sorting_MultipleVersions_OrdersCorrectly()
    {
        var versions = new List<SdkVersion>
        {
            new SdkVersion(2, 0, 0),
            new SdkVersion(1, 0, 0, "alpha"),
            new SdkVersion(1, 0, 0),
            new SdkVersion(1, 0, 0, "beta"),
            new SdkVersion(1, 1, 0),
            new SdkVersion(1, 0, 1),
        };

        var sorted = versions.OrderBy(v => v).ToList();

        Assert.AreEqual(new SdkVersion(1, 0, 0, "alpha"), sorted[0]);
        Assert.AreEqual(new SdkVersion(1, 0, 0, "beta"), sorted[1]);
        Assert.AreEqual(new SdkVersion(1, 0, 0), sorted[2]);
        Assert.AreEqual(new SdkVersion(1, 0, 1), sorted[3]);
        Assert.AreEqual(new SdkVersion(1, 1, 0), sorted[4]);
        Assert.AreEqual(new SdkVersion(2, 0, 0), sorted[5]);
    }

    [TestMethod]
    public void Sorting_RealWorldSdkVersions_OrdersCorrectly()
    {
        var versions = new List<SdkVersion>
        {
            new SdkVersion(10, 0, 100, "rc.2.25502.107"),
            new SdkVersion(9, 0, 100),
            new SdkVersion(8, 0, 303),
            new SdkVersion(10, 0, 100, "rc.1.25452.101"),
            new SdkVersion(10, 0, 100),
        };

        var sorted = versions.OrderBy(v => v).ToList();

        Assert.AreEqual("8.0.303", sorted[0].ToString());
        Assert.AreEqual("9.0.100", sorted[1].ToString());
        Assert.AreEqual("10.0.100-rc.1.25452.101", sorted[2].ToString());
        Assert.AreEqual("10.0.100-rc.2.25502.107", sorted[3].ToString());
        Assert.AreEqual("10.0.100", sorted[4].ToString());
    }

    [TestMethod]
    public void OrderByDescending_ReturnsLatestVersion()
    {
        var versions = new List<SdkVersion>
        {
            new SdkVersion(9, 0, 100),
            new SdkVersion(10, 0, 100, "rc.2.25502.107"),
            new SdkVersion(8, 0, 303),
        };

        var latest = versions.OrderByDescending(v => v).First();
        Assert.AreEqual(new SdkVersion(10, 0, 100, "rc.2.25502.107"), latest);
    }

    [TestMethod]
    public void EdgeCase_ZeroVersion_WorksCorrectly()
    {
        var v = new SdkVersion(0, 0, 0);
        Assert.AreEqual("0.0.0", v.ToString());
    }

    [TestMethod]
    public void EdgeCase_LargeVersionNumbers_WorksCorrectly()
    {
        var v = new SdkVersion(999, 999, 999);
        Assert.AreEqual("999.999.999", v.ToString());
        Assert.IsTrue(SdkVersion.TryParse("999.999.999", out _));
    }

    [TestMethod]
    public void EdgeCase_ComplexPrereleaseLabels_ParseCorrectly()
    {
        Assert.IsTrue(SdkVersion.TryParse("1.0.0-alpha.1.2.3.4.5", out var v));
        Assert.AreEqual("alpha.1.2.3.4.5", v!.Prerelease);
    }
}
