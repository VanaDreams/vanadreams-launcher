using System.IO;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vanadreams.Services;

namespace Vanadreams.Tests
{
    [TestClass]
    public class CatchLogTests
    {
        private const string Prefix = "2026-12-19 12:13:14,catch,";

        [TestMethod]
        public void RawMessageKeepsCommasAndQuotesWithoutShiftingSkill()
        {
            var e = CatchLog.Parse(Prefix + "a, \"b\", c,small,keen,123");
            Assert.AreEqual("a, \"b\", c", e.What);
            Assert.AreEqual("small", e.Bite);
            Assert.AreEqual("keen", e.Feeling);
            Assert.AreEqual(123d, e.Tenths);
            Assert.AreEqual("", CatchLog.Parse(Prefix + ",,,0").What);
        }

        [TestMethod]
        public void Last500CompleteValidRowsOnlyNewestFirst()
        {
            var path = Path.GetTempFileName();
            try
            {
                var text = new StringBuilder();
                for (int i = 0; i < 510; i++) text.AppendLine(Prefix + "魚," + i + ",large,good,150");
                text.AppendLine("bad").AppendLine(new string('z', 80000)).Append(Prefix + "in progress,,,1");
                File.WriteAllText(path, text.ToString());
                var rows = CatchLog.Latest(path);
                Assert.AreEqual(500, rows.Count);
                Assert.AreEqual("魚,509", rows.First().What);
                Assert.AreEqual("魚,10", rows.Last().What);
            }
            finally { File.Delete(path); }
        }

        [TestMethod]
        public void HandlesBomUtf8SplitAcrossBlocksAndMixedNewlines()
        {
            var path = Path.GetTempFileName();
            try
            {
                string detail = new string('魚', 6500);
                File.WriteAllText(path, Prefix + detail + ",,,0\n" + Prefix + "fish,,,1\r\n", new UTF8Encoding(true));
                var rows = CatchLog.Latest(path);
                Assert.AreEqual(2, rows.Count);
                Assert.AreEqual(detail, rows.Last().What);
            }
            finally { File.Delete(path); }
        }
    }
}
