using UAssetTool.IoStore;

var id = new FIoChunkId { Id = 123, Index = 4, Padding = 5, ChunkType = (EIoChunkType)6 };
var keys = new Dictionary<FIoChunkId, int> { [id] = 1 };
var same = FIoChunkId.FromBytes(id.ToBytes());
if (!keys.TryGetValue(same, out var value) || value != 1) throw new Exception("Matching chunk IDs differ.");
keys[same] = 2;
if (keys.Count != 1 || keys[id] != 2) throw new Exception("Duplicate chunk IDs did not replace the earlier entry.");
foreach (var distinct in new[] {
    new FIoChunkId { Id = 124, Index = 4, Padding = 5, ChunkType = (EIoChunkType)6 },
    new FIoChunkId { Id = 123, Index = 3, Padding = 5, ChunkType = (EIoChunkType)6 },
    new FIoChunkId { Id = 123, Index = 4, Padding = 0, ChunkType = (EIoChunkType)6 },
    new FIoChunkId { Id = 123, Index = 4, Padding = 5, ChunkType = (EIoChunkType)7 }
})
    if (keys.ContainsKey(distinct)) throw new Exception("Distinct chunk IDs matched.");

using (var reader = new BinaryReader(new MemoryStream([1, 2, 3, 4, 5, 6, 7, 8, 9, 10])))
{
    var entry = FIoOffsetAndLengthReadable.Read(reader);
    if (entry.Offset != 0x0102030405 || entry.Length != 0x060708090A) throw new Exception("Offset/length byte order changed.");
}
using (var reader = new BinaryReader(new MemoryStream([1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12])))
{
    var entry = FIoStoreTocCompressedBlockEntryReadable.Read(reader);
    if (entry.Offset != 0x0504030201 || entry.CompressedSize != 0x080706 || entry.UncompressedSize != 0x0B0A09 || entry.CompressionMethodIndex != 12)
        throw new Exception("Compression block byte order changed.");
}
foreach (var size in new[] { 9, 11 })
{
    using var reader = new BinaryReader(new MemoryStream(new byte[size]));
    try
    {
        if (size == 9) FIoOffsetAndLengthReadable.Read(reader);
        else FIoStoreTocCompressedBlockEntryReadable.Read(reader);
        throw new Exception("Truncated entry was accepted.");
    }
    catch (EndOfStreamException) { }
}
void CheckCategory(string want, params string[] paths)
{
    var got = CategoryClassifier.Classify(paths);
    if (got != want) throw new Exception($"Classify({string.Join(", ", paths)}) = {got}, want {want}.");
}
CheckCategory("Mesh", "Characters/1032/Meshes/SK_Hero.uasset");
CheckCategory("Unknown");
CheckCategory("Audio", "WwiseAudio/Media/Sound.bnk");
CheckCategory("Audio", "WwiseAudio/Media/Sound.bnk", "Textures/T_Skin.uasset");
CheckCategory("Mesh", "WwiseAudio/Media/Sound.bnk", "Characters/SK_Hero.uasset");
CheckCategory("Blueprint", "Characters/Hero_C");
Console.WriteLine("Reader checks passed.");
