namespace AnnoKR.Patcher
{
    /// <summary>Addresses the window opens in the browser. Home is a placeholder until the site address is decided (README).</summary>
    public static class SiteLinks
    {
        public const string Home = "https://annokr.vercel.app";

        /// <summary>Public translation data (CC BY 4.0).</summary>
        public const string Db = "https://github.com/yeewony/annokr-db";

        /// <summary>Translation error report form, for one game when <paramref name="gameId"/> is given (home: no game).</summary>
        public static string Report(string gameId) => Home + "/report" + (gameId == null ? "" : "?game=" + gameId);
    }
}
