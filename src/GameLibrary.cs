using System.Security.Cryptography;
using System.Text;

namespace Jellyrrrom;

/// <summary>Ein gefundenes Spiel. <see cref="Path"/> und <see cref="CoverPath"/> verlassen den Server nie.</summary>
public sealed record Game(
    string Id,
    string Title,
    string Tags,
    string FileName,
    Platform Platform,
    long Size,
    string Path,
    string? CoverPath);

public sealed record ScanResult(
    IReadOnlyList<Game> Games,
    DateTime ScannedUtc,
    string Root,
    string? Error,
    IReadOnlyList<string> IgnoredFolders,
    int LooseFiles);

/// <summary>
/// Liest den ROM-Ordner ein. Erwartet je Konsole einen Unterordner
/// (z. B. "SNES", "Game Boy"); alles darunter wird bis zu vier Ebenen tief durchsucht.
/// Das Ergebnis bleibt zehn Minuten im Speicher.
/// </summary>
public sealed class GameLibrary
{
    private const int MaxGames = 20000;
    private static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan MinRefreshGap = TimeSpan.FromSeconds(10);
    private static readonly string[] ImageExtensions = { ".png", ".jpg", ".jpeg", ".webp" };

    private readonly Func<string> _root;
    private readonly object _lock = new();
    private Dictionary<string, Game> _byId = new(StringComparer.Ordinal);
    private ScanResult _last = new(Array.Empty<Game>(), DateTime.MinValue, string.Empty, null, Array.Empty<string>(), 0);

    public GameLibrary(Func<string> root)
    {
        _root = root;
    }

    public ScanResult Get(bool refresh = false)
    {
        lock (_lock)
        {
            var root = (_root() ?? string.Empty).Trim();
            var age = DateTime.UtcNow - _last.ScannedUtc;
            var stale = age > MaxAge || !string.Equals(root, _last.Root, StringComparison.Ordinal);
            if (stale || (refresh && age > MinRefreshGap))
            {
                Scan(root);
            }

            return _last;
        }
    }

    public Game? Find(string id)
    {
        Get();
        lock (_lock)
        {
            return _byId.TryGetValue(id, out var g) ? g : null;
        }
    }

    private void Scan(string root)
    {
        var games = new List<Game>();
        var ignored = new List<string>();
        var loose = 0;
        string? error = null;

        try
        {
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
            {
                error = "Der ROM-Ordner wurde nicht gefunden: " + root;
            }
            else
            {
                // Dateien direkt im ROM-Ordner gehören zu keiner Konsole; sie werden nur gezählt,
                // damit die Seite darauf hinweisen kann.
                foreach (var file in Directory.EnumerateFiles(root))
                {
                    var fileName = System.IO.Path.GetFileName(file);
                    if (!IsHidden(fileName) && !string.Equals(fileName, "Thumbs.db", StringComparison.OrdinalIgnoreCase))
                    {
                        loose++;
                    }
                }

                foreach (var dir in Directory.EnumerateDirectories(root))
                {
                    var name = System.IO.Path.GetFileName(dir);
                    if (IsHidden(name))
                    {
                        continue;
                    }

                    var platform = Platforms.FromFolder(name);
                    if (platform is null)
                    {
                        ignored.Add(name);
                        continue;
                    }

                    ScanPlatform(root, dir, platform, games);
                    if (games.Count >= MaxGames)
                    {
                        error = "Es wurden nur die ersten " + MaxGames + " Spiele eingelesen.";
                        break;
                    }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            error = "Der ROM-Ordner konnte nicht gelesen werden: " + ex.Message;
        }

        games.Sort((a, b) =>
        {
            var c = string.Compare(a.Platform.Name, b.Platform.Name, StringComparison.OrdinalIgnoreCase);
            return c != 0 ? c : string.Compare(a.Title, b.Title, StringComparison.OrdinalIgnoreCase);
        });

        var byId = new Dictionary<string, Game>(games.Count, StringComparer.Ordinal);
        foreach (var g in games)
        {
            byId[g.Id] = g;
        }

        _byId = byId;
        _last = new ScanResult(games, DateTime.UtcNow, root, error, ignored, loose);
    }

    private static void ScanPlatform(string root, string dir, Platform platform, List<Game> games)
    {
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            MaxRecursionDepth = 4,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.Hidden | FileAttributes.System
        };

        var roms = new List<FileInfo>();
        // Bilder nach "Ordner|name-ohne-endung", damit das Cover neben dem ROM gefunden wird.
        var images = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var file in new DirectoryInfo(dir).EnumerateFiles("*", options))
        {
            if (IsHidden(file.Name) || InSkippedFolder(file.FullName))
            {
                continue;
            }

            var ext = file.Extension;
            if (Array.Exists(ImageExtensions, e => string.Equals(e, ext, StringComparison.OrdinalIgnoreCase)))
            {
                images.TryAdd(file.DirectoryName + "|" + System.IO.Path.GetFileNameWithoutExtension(file.Name), file.FullName);
            }
            else if (Platforms.Accepts(platform, ext))
            {
                roms.Add(file);
            }
        }

        foreach (var file in roms)
        {
            if (games.Count >= MaxGames)
            {
                return;
            }

            var baseName = System.IO.Path.GetFileNameWithoutExtension(file.Name);
            var folder = file.DirectoryName ?? dir;
            if (!images.TryGetValue(folder + "|" + baseName, out var cover))
            {
                images.TryGetValue(System.IO.Path.Combine(folder, "covers") + "|" + baseName, out cover);
            }

            var relative = System.IO.Path.GetRelativePath(root, file.FullName);
            var (title, tags) = SplitTitle(baseName, platform);
            games.Add(new Game(MakeId(relative), title, tags, file.Name, platform, file.Length, file.FullName, cover));
        }
    }

    /// <summary>Kennung aus dem Pfad relativ zum ROM-Ordner: stabil, solange die Datei nicht verschoben wird.</summary>
    private static string MakeId(string relativePath)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(relativePath.Replace('\\', '/')));
        return Convert.ToHexString(hash, 0, 8).ToLowerInvariant();
    }

    /// <summary>"Super Mario World (Europe) (Rev 1)" → Titel und Zusatz getrennt.</summary>
    private static (string Title, string Tags) SplitTitle(string baseName, Platform platform)
    {
        var name = baseName.Replace('_', ' ').Trim();

        // Sammlungen für GBA und DS stellen eine laufende Nummer voran ("0389 - Animal Crossing").
        // Nur dort wird sie entfernt; anderswo gibt es Spiele, die wirklich so heißen ("1943 - …").
        if (platform.Key is "gba" or "nds" && name.Length > 7 && name.AsSpan(4).StartsWith(" - ")
            && char.IsDigit(name[0]) && char.IsDigit(name[1]) && char.IsDigit(name[2]) && char.IsDigit(name[3]))
        {
            name = name[7..].Trim();
        }
        var cut = name.IndexOfAny(new[] { '(', '[' });
        if (cut > 0)
        {
            return (name[..cut].Trim(), name[cut..].Trim());
        }

        return (name, string.Empty);
    }

    private static bool IsHidden(string name)
        => name.Length == 0 || name[0] == '.' || name[0] == '@' || name[0] == '#';

    private static bool InSkippedFolder(string fullPath)
        => fullPath.Contains("/@eaDir/", StringComparison.Ordinal) || fullPath.Contains("/#recycle/", StringComparison.Ordinal);
}
