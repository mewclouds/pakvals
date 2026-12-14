namespace UAssetTool.IoStore;

// Inspection reads indexes only; it does not decompress bundle contents.
internal static class OodleCompression
{
    public static bool IsAvailable => false;
    public static byte[]? Decompress(byte[] data, int size) => throw new NotSupportedException("Content decompression is not supported.");
}
