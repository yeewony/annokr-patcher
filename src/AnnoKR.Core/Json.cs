using System.IO;
using System.Runtime.Serialization.Json;

namespace AnnoKR.Core
{
    /// <summary>DataContract JSON with plain {"key": value} dictionaries (payload data and the manifest).</summary>
    internal static class Json
    {
        internal static readonly DataContractJsonSerializerSettings Settings =
            new DataContractJsonSerializerSettings { UseSimpleDictionaryFormat = true };

        internal static T Read<T>(byte[] data)
        {
            using (var ms = new MemoryStream(data))
                return (T)new DataContractJsonSerializer(typeof(T), Settings).ReadObject(ms);
        }
    }
}
