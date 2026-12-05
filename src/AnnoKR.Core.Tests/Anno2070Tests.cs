using System.Collections.Generic;
using System.Text;
using AnnoKR.Core.Games.Anno2070;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AnnoKR.Core.Tests
{
    /// <summary>Anno 2070 text and font-list rules. Expected values were made with the Python reference
    /// (games/2070/tools: build_test.render, extras, fontlist) on the same inputs.</summary>
    [TestClass]
    public class Anno2070Tests
    {
        [TestMethod]
        public void Render_Utf16KeepsBomCrlfAndCountsKeyOnce()
        {
            var outp = Text2070.Render(new byte[] { 255, 254, 35, 0, 32, 0, 99, 0, 13, 0, 10, 0, 65, 0, 61, 0, 120, 0, 13, 0, 10, 0, 66, 0, 61, 0, 121, 0, 13, 0, 10, 0, 65, 0, 61, 0, 122, 0, 13, 0, 10, 0, 67, 0, 61, 0, 119, 0 }, new Dictionary<string, string> { { "A", "\uac00" }, { "C", "\ub2e4" }, { "Q", "\uc5c6\uc74c" } }, out int applied);
            CollectionAssert.AreEqual(new byte[] { 255, 254, 35, 0, 32, 0, 99, 0, 13, 0, 10, 0, 65, 0, 61, 0, 0, 172, 13, 0, 10, 0, 66, 0, 61, 0, 121, 0, 13, 0, 10, 0, 65, 0, 61, 0, 0, 172, 13, 0, 10, 0, 67, 0, 61, 0, 228, 178 }, outp);
            Assert.AreEqual(2, applied);
        }

        [TestMethod]
        public void Render_SplitsLikePythonSplitlines()
        {
            var outp = Text2070.Render(new byte[] { 68, 61, 97, 11, 98, 10, 69, 61, 101, 194, 133, 70, 61, 102, 226, 128, 168, 71, 61, 103, 13 }, new Dictionary<string, string> { { "D", "\ub77c" }, { "F", "\ubc14" }, { "G", "\uc0ac" } }, out int applied);
            CollectionAssert.AreEqual(new byte[] { 68, 61, 235, 157, 188, 98, 10, 69, 61, 101, 194, 133, 70, 61, 235, 176, 148, 71, 61, 236, 130, 172, 13 }, outp);
            Assert.AreEqual(3, applied);
        }

        [TestMethod]
        public void Render_Utf8BomFirstLine()
        {
            var outp = Text2070.Render(new byte[] { 239, 187, 191, 72, 61, 104, 10, 73, 46, 106, 95, 50, 61, 105, 10 }, new Dictionary<string, string> { { "H", "\ud558" }, { "I.j_2", "\uc774" } }, out int applied);
            CollectionAssert.AreEqual(new byte[] { 239, 187, 191, 72, 61, 237, 149, 152, 10, 73, 46, 106, 95, 50, 61, 236, 157, 180, 10 }, outp);
            Assert.AreEqual(2, applied);
        }

        [TestMethod]
        public void Credits_ReplacesLetterRunsInsideCreditDivs()
        {
            Assert.AreEqual("<p><div class=\"creditsblock\"> \uc548\ub155 <b>\uc138\uacc4</b> 2024 \u00e9t\u00e9 </div><div class=\"other\">X</div><div class=\"creditslegal\">\u000a  \ubc95\u000a</div></p>", Text2070.CreditsApply("<p><div class=\"creditsblock\"> Hello <b>World</b> 2024 \u00e9t\u00e9 </div><div class=\"other\">X</div><div class=\"creditslegal\">\u000a  Legal  text\u000a</div></p>", new Dictionary<string, string> { { "c0001", "\uc548\ub155" }, { "c0002", "\uc138\uacc4" }, { "c0004", "\ubc95" } }, out int n));
            Assert.AreEqual(3, n);
        }

        [TestMethod]
        public void Epilepsy_ReplacesTextValuesAndFont()
        {
            var t = Text2070.EpilepsyApply("{\"text\": \"a\\\"b\", \"fontFamily\":  \"Arial\", \"x\": {\"text\" : \"c\"}, \"y\": [{\"text\":\"d\"}]}", new Dictionary<string, string> { { "line01", "\uc904\u000a\"\ub458\"\u0009\u0001" }, { "line02", "\uc14b" } }, out int n);
            Assert.AreEqual("{\"text\": \"a\\\"b\", \"fontFamily\":  \"Arial\", \"x\": {\"text\" : \"\uc904\\n\\\"\ub458\\\"\\t\\u0001\"}, \"y\": [{\"text\":\"\uc14b\"}]}", t);
            Assert.AreEqual(2, n);
            CollectionAssert.AreEqual(new byte[] { 123, 34, 116, 101, 120, 116, 34, 58, 32, 34, 97, 92, 34, 98, 34, 44, 32, 34, 102, 111, 110, 116, 70, 97, 109, 105, 108, 121, 34, 58, 32, 34, 65, 110, 110, 111, 75, 82, 32, 84, 101, 120, 116, 34, 44, 32, 34, 120, 34, 58, 32, 123, 34, 116, 101, 120, 116, 34, 32, 58, 32, 34, 236, 164, 132, 92, 110, 92, 34, 235, 145, 152, 92, 34, 92, 116, 92, 117, 48, 48, 48, 49, 34, 125, 44, 32, 34, 121, 34, 58, 32, 91, 123, 34, 116, 101, 120, 116, 34, 58, 34, 236, 133, 139, 34, 125, 93, 125 }, FontList2070.PatchEpilepsyFont(Encoding.UTF8.GetBytes(t)));
        }

        [TestMethod]
        public void PatchCss_QuotesFamiliesFitsLineHeightsAndAddsBoxes()
        {
            Assert.AreEqual("tthead {\u000d\u000a\u0009font-family: 'AnnoKR Head';\u000d\u000a\u0009font-size: 20px;\u000d\u000a\u0009line-height: 20px;\u000d\u000a}\u000d\u000abody {\u000d\u000a\u0009font-family: 'AnnoKR Body', 'AnnoKR Body';\u000d\u000a\u0009font-size: 14px;\u000d\u000a\u0009line-height: 30px;\u000d\u000a}\u000d\u000asmall {\u000d\u000a\u0009font-family: 'AnnoKR Body';\u000d\u000a\u0009font-size: 12px;\u000d\u000a\u0009line-height: 16px;\u000d\u000a}\u000d\u000asenatesubhead {\u000d\u000a\u0009color: red;\u000d\u000a\u0009line-height: 26px;\u000d\u000a}\u000d\u000asenatesubheadfix {\u000d\u000a\u0009color: blue;\u000d\u000a\u0009display: inline-block;\u000d\u000a\u0009line-height: 26px;\u000d\u000a}\u000d\u000a", FontList2070.PatchCss("tthead {\u000d\u000a\u0009font-family: MagistralTT;\u000d\u000a\u0009font-size: 20px;\u000d\u000a\u0009line-height: 18px;\u000d\u000a}\u000d\u000abody {\u000d\u000a\u0009font-family: 'DejaVu Sans Condensed', Arial;\u000d\u000a\u0009font-size: 14px;\u000d\u000a\u0009line-height: 30px;\u000d\u000a}\u000d\u000asmall {\u000d\u000a\u0009font-family: DejaVu Sans Condensed;\u000d\u000a\u0009font-size: 12px;\u000d\u000a\u0009line-height: 10px;\u000d\u000a}\u000d\u000asenatesubhead {\u000d\u000a\u0009color: red;\u000d\u000a}\u000d\u000asenatesubheadfix {\u000d\u000a\u0009color: blue;\u000d\u000a}\u000d\u000a"));
        }

        [TestMethod]
        public void PatchFontList_SwapsFillsAndBumpsBody()
        {
            Assert.AreEqual("<Items>\u000d\u000a            <Item>\u000d\u000a              <FontName>Head</FontName>\u000d\u000a              <FontFamilyName>AnnoKR Head</FontFamilyName>\u000d\u000a              <FontFileName>fonts/annokr_head.ttf</FontFileName>\u000d\u000a              <FontSize>20</FontSize>\u000d\u000a            </Item>\u000d\u000a            <Item>\u000d\u000a              <FontName>Body</FontName>\u000d\u000a              <FontFamilyName>AnnoKR Body</FontFamilyName>\u000d\u000a              <FontFileName>fonts/annokr_body.ttf</FontFileName>\u000d\u000a              <FontSize>14</FontSize>\u000d\u000a            </Item>\u000d\u000a            <Item>\u000d\u000a              <FontName>Plain</FontName>\u000d\u000a              <FontFamilyName>AnnoKR Body</FontFamilyName>\u000d\u000a              <FontFileName>fonts/annokr_body.ttf</FontFileName>\u000d\u000a              <FontSize>12</FontSize>\u000d\u000a            </Item>\u000d\u000a            <Item>\u000d\u000a              <FontName>SuperFont</FontName>\u000d\u000a              <FontFamilyName>AnnoKR Text</FontFamilyName>\u000d\u000a              <FontFileName>fonts/annokr_text.ttf</FontFileName>\u000d\u000a              <FontSize>30</FontSize>\u000d\u000a            </Item>\u000d\u000a            <Item>\u000d\u000a              <FontName>ConsoleFont</FontName>\u000d\u000a              <FontSize>9</FontSize>\u000d\u000a            </Item>\u000d\u000a</Items>\u000d\u000a", FontList2070.PatchFontList("<Items>\u000d\u000a            <Item>\u000d\u000a              <FontName>Head</FontName>\u000d\u000a              <FontFamilyName>MagistralTT Bold</FontFamilyName>\u000d\u000a              <FontFileName>fonts/mgs65__u.ttf</FontFileName>\u000d\u000a              <FontSize>20</FontSize>\u000d\u000a            </Item>\u000d\u000a            <Item>\u000d\u000a              <FontName>Body</FontName>\u000d\u000a              <FontFamilyName>DejaVu Sans Condensed</FontFamilyName>\u000d\u000a              <FontFileName>fonts/DejaVuSansCondensed.ttf</FontFileName>\u000d\u000a              <FontSize>12</FontSize>\u000d\u000a            </Item>\u000d\u000a            <Item>\u000d\u000a              <FontName>Plain</FontName>\u000d\u000a              <FontSize>10</FontSize>\u000d\u000a            </Item>\u000d\u000a            <Item>\u000d\u000a              <FontName>SuperFont</FontName>\u000d\u000a              <FontSize>30</FontSize>\u000d\u000a            </Item>\u000d\u000a            <Item>\u000d\u000a              <FontName>ConsoleFont</FontName>\u000d\u000a              <FontSize>9</FontSize>\u000d\u000a            </Item>\u000d\u000a</Items>\u000d\u000a"));
        }

        [TestMethod]
        public void SplitLinesAndStrip_FollowPython()
        {
            CollectionAssert.AreEqual(new[] { "a\r\n", "b\u001c", "c" }, Text2070.SplitLinesKeepEnds("a\r\nb\u001cc"));
            Assert.AreEqual("x y", Text2070.PyStrip("\u3000\u0085x y\u00a0\t"));
            Assert.AreEqual("\"\\u0001\\n\"", Text2070.JsonDumps("\u0001\n"));
        }
    }
}
