using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;

namespace Jellyrrrom;

/// <summary>
/// Jellyrrrom: zeigt einen ROM-Ordner als Spieleliste und startet die Spiele
/// im Browser. Bewusst klein gehalten: keine Eingriffe in die Jellyfin-Oberfläche,
/// keine Metadaten-Dienste, keine Konten bei Dritten.
/// </summary>
public class Plugin : BasePlugin<PluginConfiguration>, IHasWebPages
{
    public Plugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer)
        : base(applicationPaths, xmlSerializer)
    {
        Instance = this;
        SaveRoot = Path.Combine(applicationPaths.DataPath, "jellyrrrom", "saves");
        Library = new GameLibrary(() => Configuration.RomPath);
    }

    public static Plugin? Instance { get; private set; }

    /// <summary>Ablage der Spielstände: ein Unterordner je Benutzer und Spiel.</summary>
    public string SaveRoot { get; }

    public GameLibrary Library { get; }

    public override string Name => "Jellyrrrom";

    public override Guid Id => Guid.Parse("e0bda135-812b-41e3-8955-e7fe8f864dc3");

    public override string Description => "Zeigt einen ROM-Ordner als Spieleliste und startet die Spiele im Browser.";

    public IEnumerable<PluginPageInfo> GetPages()
    {
        yield return new PluginPageInfo
        {
            Name = "Jellyrrrom",
            EmbeddedResourcePath = "Jellyrrrom.Web.config.html"
        };
    }
}
