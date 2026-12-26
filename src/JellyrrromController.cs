using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyrrrom;

/// <summary>
/// Alle Adressen des Plugins liegen unter /Jellyrrrom.
/// Ohne Anmeldung gibt es nur die festen Seiten-Dateien unter /Jellyrrrom/ui;
/// Spieleliste, ROMs, Cover und Spielstände verlangen eine Jellyfin-Anmeldung.
/// </summary>
[ApiController]
[Route("Jellyrrrom")]
[Authorize]
public partial class JellyrrromController : ControllerBase
{
    private const long HardUploadLimit = 256L * 1024 * 1024;

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    /// <summary>Die einzigen Dateien, die ohne Anmeldung ausgeliefert werden.</summary>
    private static readonly Dictionary<string, string> StaticFiles = new(StringComparer.Ordinal)
    {
        ["start.html"] = "text/html; charset=utf-8",
        ["play.html"] = "text/html; charset=utf-8",
        ["emu.html"] = "text/html; charset=utf-8",
        ["style.css"] = "text/css; charset=utf-8",
        ["common.js"] = "text/javascript; charset=utf-8",
        ["app.js"] = "text/javascript; charset=utf-8",
        ["play.js"] = "text/javascript; charset=utf-8",
        ["emu.js"] = "text/javascript; charset=utf-8"
    };

    [GeneratedRegex("^[0-9a-f]{16}$")]
    private static partial Regex IdPattern();

    private static Plugin P => Plugin.Instance ?? throw new InvalidOperationException("Jellyrrrom ist nicht geladen.");

    // ---------------------------------------------------------------- Seiten

    [HttpGet("")]
    [AllowAnonymous]
    public IActionResult Root() => Redirect(Request.PathBase + "/Jellyrrrom/ui/start.html");

    // Die Startseite heißt absichtlich nicht "index.html": Andere Plugins hängen ihre
    // Skripte an jede Antwort dieses Namens, und hier soll nur eigener Code laufen.
    [HttpGet("ui/{name}")]
    [AllowAnonymous]
    public IActionResult Web(string name)
    {
        if (!StaticFiles.TryGetValue(name, out var contentType))
        {
            return NotFound();
        }

        var stream = typeof(Plugin).Assembly.GetManifestResourceStream("Jellyrrrom.Web." + name);
        if (stream is null)
        {
            return NotFound();
        }

        Response.Headers["X-Content-Type-Options"] = "nosniff";
        Response.Headers["Referrer-Policy"] = "no-referrer";
        Response.Headers["Cache-Control"] = "no-cache";

        if (name == "emu.html")
        {
            // Der Emulator ist fremder Code. Diese Seite bekommt deshalb vom Browser eine
            // eigene, leere Herkunft: kein Zugriff auf die Jellyfin-Anmeldung, auf Cookies
            // oder auf die Jellyfin-API. Das gilt auch, wenn jemand die Seite direkt aufruft.
            Response.Headers["Content-Security-Policy"] = "sandbox allow-scripts allow-pointer-lock";
        }
        else if (name.EndsWith(".html", StringComparison.Ordinal))
        {
            // Die eigenen Seiten laden ausschließlich Dateien dieses Servers.
            Response.Headers["Content-Security-Policy"] =
                "default-src 'self'; img-src 'self' blob: data:; style-src 'self'; frame-src 'self'; " +
                "object-src 'none'; base-uri 'none'; form-action 'none'";
        }

        return File(stream, contentType);
    }

    // ------------------------------------------------------------------ Daten

    [HttpGet("Info")]
    public IActionResult Info()
    {
        var cfg = P.Configuration;
        return JsonResult(new
        {
            Version = P.Version.ToString(),
            EmulatorDataUrl = NormalizeDataUrl(cfg.EmulatorDataUrl),
            MaxSaveSizeMb = cfg.MaxSaveSizeMb,
            HasUser = UserKey() != ApiKeyBucket
        });
    }

    [HttpGet("Games")]
    public IActionResult Games([FromQuery] bool refresh = false)
    {
        var scan = P.Library.Get(refresh);
        return JsonResult(new
        {
            scan.ScannedUtc,
            scan.Error,
            scan.IgnoredFolders,
            scan.LooseFiles,
            Games = scan.Games.Select(ToDto)
        });
    }

    [HttpGet("Games/{id}")]
    public IActionResult GameInfo(string id)
    {
        var game = FindGame(id);
        return game is null ? NotFound() : JsonResult(ToDto(game));
    }

    [HttpGet("Games/{id}/Rom")]
    public IActionResult Rom(string id)
    {
        var game = FindGame(id);
        if (game is null || !System.IO.File.Exists(game.Path))
        {
            return NotFound();
        }

        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return PhysicalFile(game.Path, "application/octet-stream", enableRangeProcessing: true);
    }

    [HttpGet("Games/{id}/Cover")]
    public IActionResult Cover(string id)
    {
        var game = FindGame(id);
        if (game is null)
        {
            return NotFound();
        }

        // Zuerst das Bild neben dem ROM, sonst das Bild aus der ZIP des Spiels.
        if (game.CoverPath is not null && System.IO.File.Exists(game.CoverPath))
        {
            var type = Path.GetExtension(game.CoverPath).ToLowerInvariant() switch
            {
                ".png" => "image/png",
                ".webp" => "image/webp",
                _ => "image/jpeg"
            };
            CoverHeaders();
            return PhysicalFile(game.CoverPath, type);
        }

        if (ZipCover.IsZip(game.Path) && ZipCover.Read(game.Path) is { } fromZip)
        {
            CoverHeaders();
            return File(fromZip.Data, fromZip.ContentType);
        }

        return NotFound();
    }

    private void CoverHeaders()
    {
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        Response.Headers["Cache-Control"] = "private, max-age=3600";
    }

    // ----------------------------------------------------------- Spielstände
    // kind = "state" (Schnellspeicher des Emulators) oder "save" (Speicher des Spielmoduls).

    [HttpGet("Games/{id}/Data/{kind}")]
    public IActionResult GetData(string id, string kind)
    {
        var path = DataPath(id, kind);
        if (path is null || !System.IO.File.Exists(path))
        {
            return NotFound();
        }

        Response.Headers["Cache-Control"] = "no-store";
        return PhysicalFile(path, "application/octet-stream");
    }

    [HttpPut("Games/{id}/Data/{kind}")]
    [RequestSizeLimit(HardUploadLimit)]
    public async Task<IActionResult> PutData(string id, string kind, CancellationToken cancellationToken)
    {
        var path = DataPath(id, kind);
        if (path is null)
        {
            return NotFound();
        }

        var limit = Math.Clamp(P.Configuration.MaxSaveSizeMb, 1, 256) * 1024L * 1024L;
        if (Request.ContentLength is long announced && announced > limit)
        {
            return StatusCode(StatusCodes.Status413PayloadTooLarge);
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            long total = 0;
            await using (var target = System.IO.File.Create(temp))
            {
                var buffer = new byte[81920];
                int read;
                while ((read = await Request.Body.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    total += read;
                    if (total > limit)
                    {
                        return StatusCode(StatusCodes.Status413PayloadTooLarge);
                    }

                    await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                }
            }

            if (total == 0)
            {
                return BadRequest();
            }

            // Erst vollständig schreiben, dann ersetzen: ein abgebrochener Upload zerstört keinen alten Stand.
            System.IO.File.Move(temp, path, overwrite: true);
            return NoContent();
        }
        finally
        {
            if (System.IO.File.Exists(temp))
            {
                System.IO.File.Delete(temp);
            }
        }
    }

    // ------------------------------------------------------------- Hilfen

    private const string ApiKeyBucket = "apikey";

    private static Game? FindGame(string id)
        => IdPattern().IsMatch(id) ? P.Library.Find(id) : null;

    /// <summary>Spielstände gehören dem angemeldeten Benutzer; Zugriffe per API-Schlüssel teilen sich einen Ordner.</summary>
    private string UserKey()
    {
        var value = User.FindFirst("Jellyfin-UserId")?.Value;
        return Guid.TryParse(value, out var id) && id != Guid.Empty ? id.ToString("N") : ApiKeyBucket;
    }

    private string? DataPath(string id, string kind)
    {
        if (kind != "state" && kind != "save")
        {
            return null;
        }

        // Nur für Spiele, die es gibt; Kennung und Art sind fest geprüft, der Pfad kann also nicht ausbrechen.
        return FindGame(id) is null ? null : Path.Combine(P.SaveRoot, UserKey(), id, kind + ".bin");
    }

    private static string NormalizeDataUrl(string? url)
    {
        url = (url ?? string.Empty).Trim();
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
        {
            return string.Empty;
        }

        return url.EndsWith('/') ? url : url + "/";
    }

    private static object ToDto(Game g) => new
    {
        g.Id,
        g.Title,
        g.Tags,
        g.FileName,
        Platform = g.Platform.Key,
        PlatformName = g.Platform.Name,
        g.Platform.Core,
        g.Size,
        // Bei einer ZIP zeigt erst der Abruf, ob ein Bild darin liegt.
        HasCover = g.CoverPath is not null || ZipCover.IsZip(g.Path)
    };

    private ContentResult JsonResult(object value)
    {
        Response.Headers["Cache-Control"] = "no-store";
        return Content(JsonSerializer.Serialize(value, Json), "application/json; charset=utf-8");
    }
}
