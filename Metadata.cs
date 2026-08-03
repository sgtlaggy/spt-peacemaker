using System.Reflection;
using SPTarkov.Server.Core.Models.Spt.Mod;


namespace Peacemaker;

public record ModMetadata : IModMetadata
{
    public string ModGuid { get; init; } = "com.sgtlaggy.peacemaker";
    public string Name { get; init; } = "Peacemaker";
    public string Author { get; init; } = "sgtlaggy";
    public SemanticVersioning.Version Version { get; init; } = new(Assembly.GetExecutingAssembly().GetName().Version!.ToString(3));
    public string? Url { get; init; } = "https://github.com/sgtlaggy/spt-peacemaker";
    public string License { get; init; } = "CC-BY 3.0";
    public SemanticVersioning.Range SptVersion { get; init; } = new("~4.1.0");
    public List<string>? Contributors { get; init; } = ["Choccy Milk"];
    public List<string>? Incompatibilities { get; init; }
    public Dictionary<string, SemanticVersioning.Range>? ModDependencies { get; init; }
    public bool HasPrepatcher { get; init; }
}
