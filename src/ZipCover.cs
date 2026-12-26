using System.Collections.Concurrent;
using System.IO.Compression;

namespace Jellyrrrom;

/// <summary>
/// Holt das Cover aus einer ZIP-Datei, in der es zusammen mit dem Spiel liegt.
/// Die ZIP wird nur gelesen, nie entpackt oder verändert.
/// </summary>
public static class ZipCover
{
    /// <summary>Größere Bilder werden nicht ausgeliefert (schützt auch vor präparierten Archiven).</summary>
    private const long MaxImageBytes = 10L * 1024 * 1024;

    private static readonly Dictionary<string, string> ContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".png"] = "image/png",
        [".webp"] = "image/webp"
    };

    /// <summary>Bilder mit diesen Wörtern im Namen gelten als Cover und gehen anderen Bildern vor.</summary>
    private static readonly string[] CoverWords = { "cover", "front", "box", "poster", "folder" };

    /// <summary>Je ZIP (Pfad, Änderungszeit, Größe) der Name des Cover-Eintrags; leer heißt: keins.</summary>
    private static readonly ConcurrentDictionary<string, string> Known = new();

    public static bool IsZip(string path) => path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);

    public static (byte[] Data, string ContentType)? Read(string zipPath)
    {
        try
        {
            var info = new FileInfo(zipPath);
            if (!info.Exists)
            {
                return null;
            }

            var key = zipPath + "|" + info.LastWriteTimeUtc.Ticks + "|" + info.Length;
            if (Known.TryGetValue(key, out var name) && name.Length == 0)
            {
                return null;
            }

            using var zip = ZipFile.OpenRead(zipPath);
            var entry = name is null ? Pick(zip) : zip.GetEntry(name);
            Known[key] = entry?.FullName ?? string.Empty;
            if (entry is null)
            {
                return null;
            }

            // Die Größe im Archiv ist nur eine Angabe; gelesen wird höchstens bis zur Grenze.
            using var source = entry.Open();
            using var buffer = new MemoryStream();
            var chunk = new byte[81920];
            int read;
            while ((read = source.Read(chunk, 0, chunk.Length)) > 0)
            {
                if (buffer.Length + read > MaxImageBytes)
                {
                    Known[key] = string.Empty;
                    return null;
                }

                buffer.Write(chunk, 0, read);
            }

            return (buffer.ToArray(), ContentTypes[Path.GetExtension(entry.Name)]);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or NotSupportedException)
        {
            // Beschädigte oder verschlüsselte ZIP: dann eben ohne Cover.
            return null;
        }
    }

    private static ZipArchiveEntry? Pick(ZipArchive zip)
    {
        ZipArchiveEntry? best = null;
        var bestIsNamed = false;
        foreach (var entry in zip.Entries)
        {
            if (entry.Length <= 0 || entry.Length > MaxImageBytes || entry.Name.StartsWith('.')
                || !ContentTypes.ContainsKey(Path.GetExtension(entry.Name)))
            {
                continue;
            }

            var lower = entry.FullName.ToLowerInvariant();
            var named = Array.Exists(CoverWords, lower.Contains);

            // Erst nach Namen, dann das größere Bild (Cover sind meist größer als Symbole).
            if (best is null || (named && !bestIsNamed) || (named == bestIsNamed && entry.Length > best.Length))
            {
                best = entry;
                bestIsNamed = named;
            }
        }

        return best;
    }
}
