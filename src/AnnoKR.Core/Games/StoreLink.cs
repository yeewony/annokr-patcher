namespace AnnoKR.Core.Games
{
    /// <summary>A store page that sells a game (the "게임 없음" screen shows one tile per link).</summary>
    public sealed class StoreLink
    {
        public const string Steam = "steam", Ubisoft = "ubisoft", Epic = "epic";

        public StoreLink(string store, string url)
        {
            Store = store;
            Url = url;
        }

        /// <summary><see cref="Steam"/>, <see cref="Ubisoft"/> or <see cref="Epic"/>.</summary>
        public string Store { get; }
        public string Url { get; }
    }
}
