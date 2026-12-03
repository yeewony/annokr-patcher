using System.Linq;
using AnnoKR.Core.Ui;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AnnoKR.Core.Tests
{
    [TestClass]
    public class KeepAllTests
    {
        [TestMethod]
        public void Words_SplitsOnSpacesOnly_KeepsPunctuationAttached()
        {
            CollectionAssert.AreEqual(new[] { "원본은", "게임", "폴더의", "_annokr_backup에", "보관되고,", "제거하면", "그대로", "돌아옵니다." },
                KeepAll.Words("원본은 게임 폴더의 _annokr_backup에 보관되고, 제거하면 그대로 돌아옵니다.").ToArray());
        }

        [TestMethod]
        public void Words_CollapsesRunsOfWhitespace_AndHandlesEmpty()
        {
            CollectionAssert.AreEqual(new[] { @"(maindata\eng0.rda).", "다시" }, KeepAll.Words(@"  (maindata\eng0.rda)." + "\t  다시 ").ToArray());
            Assert.AreEqual(0, KeepAll.Words("").Count);
            Assert.AreEqual(0, KeepAll.Words(null).Count);
        }
    }
}
