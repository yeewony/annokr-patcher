using System.Collections.Generic;
using System.Linq;
using System.Text;
using AnnoKR.Core.Games.Anno1404;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AnnoKR.Core.Tests
{
    [TestClass]
    public class TextTests
    {
        static byte[] Enc(string text, params byte[] prefix) =>
            (prefix.Length == 0 ? new byte[] { 0xFF, 0xFE } : prefix).Concat(Encoding.Unicode.GetBytes(text)).ToArray();

        static byte[] B(string latin1) => Encoding.GetEncoding(28591).GetBytes(latin1);

        [TestMethod]
        public void Loca_ReplaceValue()
        {
            var lf = Loca.Parse(Enc("# c\r\n100001=Guild master\r\n100002=Diplomat\r\n"));
            var outp = Loca.Render(lf, new Dictionary<string, string> { { "100001", "길드 마스터" } });
            CollectionAssert.AreEqual(Enc("# c\r\n100001=길드 마스터\r\n100002=Diplomat\r\n"), outp);
        }

        [TestMethod]
        public void Loca_ValueWithEquals_CommentAndSpacedKey()
        {
            Assert.AreEqual("a=b", Loca.Parse(Enc("5=a=b")).Entries()["5"]);
            Assert.AreEqual(0, Loca.Parse(Enc("# 100 = foo\r\n")).Entries().Count);
            var lf = Loca.Parse(Enc("  123 =x"));
            Assert.AreEqual("x", lf.Entries()["123"]);
            CollectionAssert.AreEqual(Enc("  123 =y"), Loca.Render(lf, new Dictionary<string, string> { { "123", "y" } }));
        }

        [TestMethod]
        public void Loca_Utf8Bom_NoTrailingNewline()
        {
            var b = new byte[] { 0xEF, 0xBB, 0xBF }.Concat(Encoding.UTF8.GetBytes("Title\r\n1=a\n2=b")).ToArray();
            var lf = Loca.Parse(b);
            CollectionAssert.AreEqual(new[] { "1", "2" }, lf.Entries().Keys.ToArray());
            CollectionAssert.AreEqual(b, Loca.Render(lf, new Dictionary<string, string>()));
            CollectionAssert.AreEqual(new byte[] { 0xEF, 0xBB, 0xBF }.Concat(Encoding.UTF8.GetBytes("Title\r\n1=가\n2=b")).ToArray(),
                Loca.Render(lf, new Dictionary<string, string> { { "1", "가" } }));
        }

        [TestMethod]
        public void Loca_RoundTrip_Utf16DoubleBom_ByteIdentical()
        {
            var b = Enc("1=a\r\n", 0xFF, 0xFE, 0xFF, 0xFE);
            var lf = Loca.Parse(b);
            Assert.AreEqual("a", lf.Entries()["1"]);
            CollectionAssert.AreEqual(b, Loca.Render(lf, new Dictionary<string, string>()));
        }

        const string Sample = "<Localisation>\r\n  <GameFont>\r\n    <FontFilename>fonts/GEORGIA.ttf</FontFilename>\r\n"
            + "  </GameFont>\r\n  <Font>\r\n    <Name>A</Name>\r\n    <FontName>Times New Roman</FontName>\r\n"
            + "  </Font>\r\n  <Font>\r\n    <FontName>Arial</FontName>\r\n  </Font>\r\n</Localisation>";

        [TestMethod]
        public void LocaXml_NoWeight_WhenZero()
        {
            var outp = Encoding.GetEncoding(28591).GetString(LocaXml.Patch(B(Sample), "K.ttf", "K Font", 0));
            Assert.AreEqual(Sample.Replace("fonts/GEORGIA.ttf", "fonts/K.ttf").Replace("Times New Roman", "K Font").Replace("Arial", "K Font"), outp);
        }

        [TestMethod]
        public void LocaXml_WeightRaisedAndInserted()
        {
            var src = "<Font>\r\n    <Weight>500</Weight>\r\n    <FontName>A</FontName>\r\n  </Font>"
                    + "<Font>\r\n    <Weight>1000</Weight>\r\n    <FontName>A</FontName>\r\n  </Font>"
                    + "<Font>\r\n    <FontName>A</FontName>\r\n  </Font>";
            var outp = Encoding.GetEncoding(28591).GetString(LocaXml.Patch(B(src), "K.ttf", "K", 700));
            Assert.AreEqual("<Font>\r\n    <Weight>700</Weight>\r\n    <FontName>K</FontName>\r\n  </Font>"
                          + "<Font>\r\n    <Weight>1000</Weight>\r\n    <FontName>K</FontName>\r\n  </Font>"
                          + "<Font>\r\n    <Weight>700</Weight>\r\n    <FontName>K</FontName>\r\n  </Font>", outp);
        }

        [TestMethod]
        public void HeTexts_OnlyLanguage1()
        {
            var xml = "<texts><line lineID=\"5\"><translation languageID=\"1\">Warning</translation>"
                    + "<translation languageID=\"2\">Achtung</translation></line>"
                    + "<line lineID=\"6\"><translation languageID=\"1\">Keep</translation></line></texts>";
            var outp = HeTexts.Patch(xml, new Dictionary<string, string> { { "5", "경고 $1" } }, out int n);
            Assert.AreEqual(1, n);
            Assert.AreEqual(xml.Replace(">Warning<", ">경고 $1<"), outp);
        }

        [TestMethod]
        public void Tsv_RoundTrip_SpecialChars()
        {
            var rows = new[] { new KeyValuePair<string, string>("1", "a\tb\\n\nc\r"), new KeyValuePair<string, string>("2", "가") };
            var text = Tsv.Write(rows);
            Assert.IsFalse(text.TrimEnd('\n').Contains("\r"));
            var back = Tsv.Parse(text);
            Assert.AreEqual("a\tb\\n\nc\r", back["1"]);
            Assert.AreEqual("가", back["2"]);
            Assert.AreEqual(2, Tsv.Parse("# comment\n\n" + text).Count);
        }
    }
}
