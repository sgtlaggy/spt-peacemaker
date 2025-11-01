using System.Reflection;
using SPTarkov.Server.Core.Models.Spt.Mod;


namespace Peacemaker;

public record ModMetadata : AbstractModMetadata
{
    public override string ModGuid { get; init; } = "com.sgtlaggy.peacemaker";
    public override string Name { get; init; } = "Peacemaker";
    public override string Author { get; init; } = "sgtlaggy";
    public override SemanticVersioning.Version Version { get; init; } = new(Assembly.GetExecutingAssembly().GetName().Version!.ToString(3));
    public override string? Url { get; init; } = "https://github.com/sgtlaggy/spt-peacemaker";
    public override string License { get; init; } = "CC-BY 3.0";
    public override SemanticVersioning.Range SptVersion { get; init; } = new("~4.0.0");
    public override List<string>? Contributors { get; init; } = ["Choccy Milk"];
    public override List<string>? Incompatibilities { get; init; }
    public override Dictionary<string, SemanticVersioning.Range>? ModDependencies { get; init; }
    public override bool? IsBundleMod { get; init; } = true;
}
