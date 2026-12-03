using System.Collections.Generic;
using System.Runtime.Serialization;

namespace AnnoKR.Core.Games
{
    /// <summary>SHA256 of the target files of one known original edition (data/known_hashes.json).</summary>
    [DataContract]
    public class KnownEdition
    {
        [DataMember(Name = "name")] public string Name;
        [DataMember(Name = "files")] public Dictionary<string, string> Files;
    }
}
