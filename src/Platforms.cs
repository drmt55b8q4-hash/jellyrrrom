namespace Jellyrrrom;

/// <summary>Eine Konsole: Anzeigename, EmulatorJS-Kern, Ordnernamen und Dateiendungen.</summary>
public sealed record Platform(string Key, string Name, string Core, string[] Folders, string[] Extensions);

public static class Platforms
{
    /// <summary>Archive entpackt EmulatorJS selbst; sie sind bei jeder Konsole erlaubt.</summary>
    private static readonly string[] Archives = { ".zip", ".7z" };

    public static readonly IReadOnlyList<Platform> All = new[]
    {
        new Platform("nes", "NES", "nes",
            new[] { "nes", "famicom", "nintendo entertainment system" },
            new[] { ".nes", ".fds", ".unf", ".unif" }),
        new Platform("snes", "Super Nintendo", "snes",
            new[] { "snes", "super nintendo", "super famicom", "sfc", "super nintendo entertainment system" },
            new[] { ".sfc", ".smc", ".fig", ".swc" }),
        new Platform("gb", "Game Boy", "gb",
            new[] { "gb", "game boy", "gameboy" },
            new[] { ".gb", ".gbc" }),
        new Platform("gbc", "Game Boy Color", "gb",
            new[] { "gbc", "game boy color", "gameboy color" },
            new[] { ".gbc", ".gb" }),
        new Platform("gba", "Game Boy Advance", "gba",
            new[] { "gba", "game boy advance", "gameboy advance" },
            new[] { ".gba" }),
        new Platform("n64", "Nintendo 64", "n64",
            new[] { "n64", "nintendo 64" },
            new[] { ".n64", ".z64", ".v64" }),
        new Platform("nds", "Nintendo DS", "nds",
            new[] { "nds", "nintendo ds", "ds" },
            new[] { ".nds" }),
        new Platform("vb", "Virtual Boy", "vb",
            new[] { "vb", "virtual boy" },
            new[] { ".vb" }),
        new Platform("md", "Mega Drive", "segaMD",
            new[] { "md", "mega drive", "megadrive", "genesis", "sega genesis", "sega mega drive" },
            new[] { ".md", ".gen", ".smd", ".bin" }),
        new Platform("sms", "Master System", "segaMS",
            new[] { "sms", "master system", "sega master system" },
            new[] { ".sms" }),
        new Platform("gg", "Game Gear", "segaGG",
            new[] { "gg", "game gear", "gamegear", "sega game gear" },
            new[] { ".gg" }),
        new Platform("32x", "Sega 32X", "sega32x",
            new[] { "32x", "sega 32x" },
            new[] { ".32x" }),
        new Platform("psx", "PlayStation", "psx",
            new[] { "psx", "ps1", "playstation", "playstation 1", "ps one" },
            // Nur Formate aus einer einzigen Datei; .cue/.bin-Paare kann der Browser-Emulator so nicht laden.
            new[] { ".chd", ".pbp" }),
        new Platform("pce", "PC Engine", "pce",
            new[] { "pce", "pc engine", "turbografx", "turbografx 16" },
            new[] { ".pce" }),
        new Platform("ngp", "Neo Geo Pocket", "ngp",
            new[] { "ngp", "ngpc", "neo geo pocket", "neogeo pocket" },
            new[] { ".ngp", ".ngc" }),
        new Platform("ws", "WonderSwan", "ws",
            new[] { "ws", "wonderswan", "wonder swan" },
            new[] { ".ws", ".wsc" }),
        new Platform("lynx", "Atari Lynx", "lynx",
            new[] { "lynx", "atari lynx" },
            new[] { ".lnx" }),
        new Platform("a2600", "Atari 2600", "atari2600",
            new[] { "atari 2600", "atari2600", "2600" },
            new[] { ".a26", ".bin" }),
        new Platform("coleco", "ColecoVision", "coleco",
            new[] { "coleco", "colecovision" },
            new[] { ".col" }),
    };

    private static readonly Dictionary<string, Platform> ByFolder = BuildFolderIndex();

    private static Dictionary<string, Platform> BuildFolderIndex()
    {
        var map = new Dictionary<string, Platform>(StringComparer.Ordinal);
        foreach (var p in All)
        {
            foreach (var f in p.Folders)
            {
                map[Normalize(f)] = p;
            }
        }

        return map;
    }

    /// <summary>"Super-Nintendo", "super nintendo" und "SUPERNINTENDO" sind derselbe Ordner.</summary>
    public static string Normalize(string name)
    {
        Span<char> buf = stackalloc char[Math.Min(name.Length, 64)];
        var n = 0;
        foreach (var c in name)
        {
            if (n == buf.Length)
            {
                break;
            }

            if (char.IsLetterOrDigit(c))
            {
                buf[n++] = char.ToLowerInvariant(c);
            }
        }

        return new string(buf[..n]);
    }

    public static Platform? FromFolder(string folderName)
        => ByFolder.TryGetValue(Normalize(folderName), out var p) ? p : null;

    public static bool Accepts(Platform platform, string extension)
    {
        foreach (var e in platform.Extensions)
        {
            if (string.Equals(e, extension, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        foreach (var e in Archives)
        {
            if (string.Equals(e, extension, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
