namespace AnnoKR.Core.Games
{
    /// <summary>A file the patch adds to the game folder (not a backed-up game file).</summary>
    public sealed class AddedFile
    {
        /// <summary>Relative to the game root.</summary>
        public string RelPath;
        public byte[] Bytes;
    }
}
