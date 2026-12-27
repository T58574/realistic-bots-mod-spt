using SPTarkov.Server.Core.Models.Spt.Mod;

namespace RealisticBots.Server;

public record ModMetadata : IModMetadata
{
    public string ModGuid { get; init; } = "com.t58574.realistic-bots";
    public string Name { get; init; } = "RealisticBots";
    public string Author { get; init; } = "T58574";
    public List<string>? Contributors { get; init; }
    public SemanticVersioning.Version Version { get; init; } = new("1.2.0");
    public SemanticVersioning.Range SptVersion { get; init; } = new("~4.1.0");
    public List<string>? Incompatibilities { get; init; }
    public Dictionary<string, SemanticVersioning.Range>? ModDependencies { get; init; }
    public string? Url { get; init; } = "https://github.com/T58574/realistic-bots-mod-spt";
    public string License { get; init; } = "MIT";
    public bool HasPrepatcher { get; init; } = false;
}
