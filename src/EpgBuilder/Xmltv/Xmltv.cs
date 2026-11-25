using System.Globalization;
using System.IO.Compression;
using System.Xml;

namespace EpgBuilder.Xmltv;

public static class Xmltv
{
    /// <summary>Opens a file that may or may not be gzip-compressed (detected by magic bytes).</summary>
    public static Stream OpenMaybeGzip(string path)
    {
        var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16);
        var b1 = fs.ReadByte();
        var b2 = fs.ReadByte();
        fs.Position = 0;
        return b1 == 0x1f && b2 == 0x8b
            ? new BufferedStream(new GZipStream(fs, CompressionMode.Decompress), 1 << 16)
            : fs;
    }

    public static XmlReader CreateReader(Stream s) => XmlReader.Create(s, new XmlReaderSettings
    {
        DtdProcessing = DtdProcessing.Ignore,
        XmlResolver = null,
        IgnoreComments = true,
        IgnoreWhitespace = true,
        IgnoreProcessingInstructions = true,
        CheckCharacters = false,
    });

    /// <summary>Parses "20261125060000 +0100" (seconds and offset optional) to unix seconds.</summary>
    public static bool TryParseTime(string? s, out long unix)
    {
        unix = 0;
        if (string.IsNullOrWhiteSpace(s)) return false;
        s = s.Trim();
        var i = 0;
        while (i < s.Length && char.IsAsciiDigit(s[i])) i++;
        if (i < 12) return false;
        try
        {
            var y = int.Parse(s.AsSpan(0, 4), CultureInfo.InvariantCulture);
            var mo = int.Parse(s.AsSpan(4, 2), CultureInfo.InvariantCulture);
            var d = int.Parse(s.AsSpan(6, 2), CultureInfo.InvariantCulture);
            var h = int.Parse(s.AsSpan(8, 2), CultureInfo.InvariantCulture);
            var mi = int.Parse(s.AsSpan(10, 2), CultureInfo.InvariantCulture);
            var se = i >= 14 ? int.Parse(s.AsSpan(12, 2), CultureInfo.InvariantCulture) : 0;
            var offset = TimeSpan.Zero;
            var rest = s[i..].Trim();
            if (rest.Length >= 5 && (rest[0] == '+' || rest[0] == '-') && rest[1..5].All(char.IsAsciiDigit))
            {
                offset = new TimeSpan(int.Parse(rest.AsSpan(1, 2)), int.Parse(rest.AsSpan(3, 2)), 0);
                if (rest[0] == '-') offset = -offset;
            }
            unix = new DateTimeOffset(y, mo, d, h, mi, se, offset).ToUnixTimeSeconds();
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    public static string FormatTime(long unix) =>
        DateTimeOffset.FromUnixTimeSeconds(unix).UtcDateTime.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture) + " +0000";
}
