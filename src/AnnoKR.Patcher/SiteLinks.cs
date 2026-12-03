namespace AnnoKR.Patcher
{
    /// <summary>Addresses the window opens in the browser. Home is a placeholder until the site address is decided (README).</summary>
    public static class SiteLinks
    {
        public const string Home = "https://annokr.vercel.app";

        /// <summary>Translation error report form for one game.</summary>
        public static string Report(string gameId) => Home + "/report?game=" + gameId;
    }
}
