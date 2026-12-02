
using Basic.CompilerLog.Util;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Basic.CompilerLog.UnitTests;

internal static class AssertEx
{
    internal static void HasData(MemoryStream? stream)
    {
        Assert.IsNotNull(stream);
        Assert.IsTrue(stream.Length > 0);
    }

    internal static void Success<T>(ITestOutputHelper testOutputHelper, T emitResult)
        where T : struct, IEmitResult
    {
        if (!emitResult.Success)
        {
            foreach (var diagnostic in emitResult.Diagnostics)
            {
                testOutputHelper.WriteLine(diagnostic.ToString());
            }
        }

        Assert.IsTrue(emitResult.Success);
    }

    /// <summary>
    /// Use this over Assert.AreEqual for collections as the error messages are more actionable
    /// </summary>
    /// <param name="actual"></param>
    internal static void SequenceEqual<T>(IEnumerable<T> expected, IEnumerable<T> actual)
    {
        using var e1 = expected.GetEnumerator();
        using var e2 = actual.GetEnumerator();

        while (true)
        {
            if (!e1.MoveNext())
            {
                Assert.IsFalse(e2.MoveNext());
                break;
            }

            Assert.IsTrue(e2.MoveNext());
            Assert.AreEqual(e1.Current, e2.Current);
        }
    }
}
