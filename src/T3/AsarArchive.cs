using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace LinguaBridge;

/// <summary>The files below one folder of an Electron archive. Each one is checked against the hash the archive records for it.</summary>
internal sealed class AsarArchive : IDisposable
{
    const int MaxHeader = 32_000_000, MaxFile = 100_000_000;

    sealed record Entry(int Size, long Offset, bool IsUnpacked, string Hash);

    readonly Dictionary<string, Entry> entries = new(StringComparer.OrdinalIgnoreCase);
    readonly FileStream stream;
    readonly long contentStart;
    readonly string unpackedFolder;

    internal AsarArchive(string path, params string[] folder)
    {
        stream = File.OpenRead(path);
        unpackedFolder = Path.Combine([path + ".unpacked", .. folder]);
        try
        {
            using var reader = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
            if (reader.ReadInt32() != 4) throw new BridgeError("未知的 T3 客户端包");
            contentStart = 8L + reader.ReadUInt32();
            reader.ReadUInt32();
            var headerSize = reader.ReadInt32();
            if (headerSize is < 16 or > MaxHeader || contentStart < headerSize + 16 || contentStart >= stream.Length)
                throw new BridgeError("T3 客户端包头无效");
            using var header = JsonDocument.Parse(reader.ReadBytes(headerSize));
            Index(folder.Aggregate(header.RootElement, (parent, name) => parent.GetProperty("files").GetProperty(name)), "");
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    internal IReadOnlyCollection<string> Names => entries.Keys;

    void Index(JsonElement folder, string prefix)
    {
        foreach (var item in folder.GetProperty("files").EnumerateObject())
        {
            // The names become paths on disk.
            if (item.Name is "" or "." or ".." || item.Name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
                || item.Name != item.Name.TrimEnd(' ', '.') || item.Value.TryGetProperty("link", out _))
                throw new BridgeError("T3 前端包含不支持的路径");
            if (item.Value.TryGetProperty("files", out _)) Index(item.Value, prefix + item.Name + "/");
            else entries.Add(prefix + item.Name, Read(item.Value));
        }
    }

    Entry Read(JsonElement file)
    {
        var size = file.GetProperty("size").GetInt32();
        if (size is < 0 or > MaxFile) throw new BridgeError("客户端资源大小无效");
        var hash = file.GetProperty("integrity").GetProperty("hash").GetString() ?? "";
        if (file.TryGetProperty("unpacked", out var unpacked) && unpacked.GetBoolean()) return new(size, 0, true, hash);
        if (!file.TryGetProperty("offset", out var text) || !long.TryParse(text.GetString(), out var offset)
            || offset < 0 || offset > stream.Length - contentStart - size) throw new BridgeError("T3 客户端资源位置无效");
        return new(size, offset, false, hash);
    }

    internal byte[] Read(string name)
    {
        if (!entries.TryGetValue(name, out var entry)) throw new BridgeError("T3 客户端文件与支持版本不符");
        byte[] content;
        if (entry.IsUnpacked) content = File.ReadAllBytes(Path.Combine(unpackedFolder, name));
        else
        {
            content = new byte[entry.Size];
            stream.Position = contentStart + entry.Offset;
            stream.ReadExactly(content);
        }
        return LocalPath.Same(Convert.ToHexString(SHA256.HashData(content)), entry.Hash)
            ? content
            : throw new BridgeError("T3 客户端资源校验未通过，未采用不匹配的内容");
    }

    public void Dispose() => stream.Dispose();
}
