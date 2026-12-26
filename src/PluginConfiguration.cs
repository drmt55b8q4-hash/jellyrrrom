using MediaBrowser.Model.Plugins;

namespace Jellyrrrom;

/// <summary>Einstellungen des Plugins (Dashboard → Plugins → Jellyrrrom).</summary>
public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>Ordner mit den ROMs, aus Sicht des Jellyfin-Containers.</summary>
    public string RomPath { get; set; } = "/nas/Spiele";

    /// <summary>
    /// Adresse des EmulatorJS-Ordners "data". Fest auf eine Version gesetzt,
    /// damit sich der geladene Code nicht unbemerkt ändert.
    /// </summary>
    public string EmulatorDataUrl { get; set; } = "https://cdn.emulatorjs.org/4.2.3/data/";

    /// <summary>Obergrenze für einen hochgeladenen Spielstand in MB.</summary>
    public int MaxSaveSizeMb { get; set; } = 64;
}
