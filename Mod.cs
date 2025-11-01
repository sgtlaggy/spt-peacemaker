using System.Reflection;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Spt.Mod;
using SPTarkov.Server.Core.Services;
using SPTarkov.Server.Core.Services.Mod;
using SPTarkov.Server.Core.Utils;


namespace Peacemaker;

[Injectable(TypePriority = OnLoadOrder.PostDBModLoader + 1)]
public class Mod(
    DatabaseService _db,
    CustomItemService _itemService,
    JsonUtil _json
) : IOnLoad
{
    protected static string _modDir = System.IO.Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location)!;
    protected static string _dbDir = System.IO.Path.Join(_modDir, "db");

    public Task OnLoad()
    {
        var assort = _json.DeserializeFromFile<TraderAssort>(System.IO.Path.Join(_dbDir, "assort.json"))!;
        var loot = _json.DeserializeFromFile<Dictionary<string, Spawnpoint[]>>(System.IO.Path.Join(_dbDir, "loot.json"))!;
        var mastery = _json.DeserializeFromFile<Mastering>(System.IO.Path.Join(_dbDir, "mastery.json"))!;
        var preset = _json.DeserializeFromFile<Preset>(System.IO.Path.Join(_dbDir, "preset.json"))!;
        var templates = _json.DeserializeFromFile<Dictionary<string, NewItemFromCloneDetails>>(System.IO.Path.Join(_dbDir, "templates.json"))!;

        // add items to db, handbook, locales
        foreach (var template in templates.Values)
        {
            _itemService.CreateItemFromClone(template);
        }

        var globals = _db.GetGlobals();

        // add mastery
        var mastering = globals.Configuration.Mastering;
        Array.Resize(ref mastering, mastering.Length + 1);
        mastering[mastering.Length - 1] = mastery;

        // add global default preset
        globals.ItemPresets.Add(preset.Id, preset);

        // add trader items
        var skier = _db.GetTrader(Traders.SKIER)!.Assort;
        skier.Items.AddRange(assort.Items);
        foreach (var (itemId, barter) in assort.BarterScheme)
        {
            skier.BarterScheme.Add(itemId, barter);
        }
        foreach (var (itemId, loyaltyLevel) in assort.LoyalLevelItems)
        {
            skier.LoyalLevelItems.Add(itemId, loyaltyLevel);
        }

        // add to loot pools
        var locations = _db.GetLocations();
        locations.RezervBase.LooseLoot!.AddTransformer(LooseLootTransformer(loot["reserve"]));
        locations.Woods.LooseLoot!.AddTransformer(LooseLootTransformer(loot["woods"]));
        locations.Factory4Day.LooseLoot!.AddTransformer(LooseLootTransformer(loot["factory"]));
        locations.Factory4Night.LooseLoot!.AddTransformer(LooseLootTransformer(loot["factory"]));

        var peacemakerId = templates["peacemaker"].NewId!;
        var cylinderId = templates["cylinder"].NewId!;
        var ammoPackId = templates["ammoPack"].NewId!;
        var ammoId = templates["cartridge"].NewId!;
        var ammoCaliber = templates["cartridge"].OverrideProperties!.Caliber!;

        foreach (var location in locations.GetDictionary().Values)
        {
            if (location.StaticLoot is null)
            {
                continue;
            }

            location.StaticAmmo.Add(ammoCaliber, [new()
            {
                Tpl = ammoId,
                RelativeProbability = 1
            }]);

            location.StaticLoot.AddTransformer((staticLoot) =>
            {
                if (staticLoot!.TryGetValue(ItemTpl.LOOTCONTAINER_SAFE, out var safe))
                {
                    safe.ItemDistribution = AddRange(safe.ItemDistribution, [new()
                    {
                        Tpl = peacemakerId,
                        RelativeProbability = 24
                    }]);
                }

                foreach (var boxTpl in new[] {
                    ItemTpl.LOOTCONTAINER_WEAPON_BOX_4X4,
                    ItemTpl.LOOTCONTAINER_WEAPON_BOX_5X2,
                    ItemTpl.LOOTCONTAINER_WEAPON_BOX_5X5,
                    ItemTpl.LOOTCONTAINER_WEAPON_BOX_6X3,
                    ItemTpl.LOOTCONTAINER_WOODEN_CRATE,
                    ItemTpl.LOOTCONTAINER_WOODEN_CRATE_5X2_2,
                })
                {
                    if (staticLoot.TryGetValue(boxTpl, out var box))
                    {
                        box.ItemDistribution = AddRange(box.ItemDistribution, [new()
                        {
                            Tpl = ammoPackId,
                            RelativeProbability = 146
                        }]);
                    }
                }

                foreach (var boxTpl in new[] {
                    ItemTpl.LOOTCONTAINER_WOODEN_AMMO_BOX,
                    ItemTpl.LOOTCONTAINER_WOODEN_AMMO_BOX_3X3_2,
                })
                {
                    if (staticLoot.TryGetValue(boxTpl, out var box))
                    {
                        box.ItemDistribution = AddRange(box.ItemDistribution, [new(){
                            Tpl = ammoId,
                            RelativeProbability = 1
                        }]);
                    }
                }

                return staticLoot;
            });
        }

        // add peacemaker to scavs
        var scavInventory = _db.GetBots().Types["assault"]!.BotInventory;
        scavInventory.Ammo.Add(ammoCaliber, new()
        {
            [ammoId] = 1
        });
        scavInventory.Equipment[EquipmentSlots.Holster].Add(peacemakerId, 9);
        scavInventory.Mods.Add(peacemakerId, new()
        {
            ["mod_magazine"] = [cylinderId]
        });
        scavInventory.Mods.Add(cylinderId, templates["cylinder"].OverrideProperties!.Slots!
            .Select((slot) => new KeyValuePair<string, HashSet<MongoId>>(
                slot.Name!, slot.Properties!.Filters!.First().Filter!)
            ).ToDictionary());

        // and pmcs
        _itemService.AddCustomWeaponToPMCs(peacemakerId, 7, "Holster");

        // allow in holster and pistol case
        var items = _db.GetItems();
        items[ItemTpl.INVENTORY_DEFAULT]!.Properties!.Slots!
            .First((slot) => (slot.Name == EquipmentSlots.Holster.ToString()))
            .Properties!.Filters!.First().Filter!.Add(peacemakerId);
        items[ItemTpl.LOCKABLECONTAINER_PISTOL_CASE]!.Properties!.Grids!
            .First().Properties!.Filters!.First().Filter!.Add(peacemakerId);

        return Task.CompletedTask;
    }

    protected static Func<LooseLoot?, LooseLoot?> LooseLootTransformer(Spawnpoint[] loot)
    {
        return (looseLoot) =>
        {
            looseLoot!.Spawnpoints = AddRange(looseLoot.Spawnpoints!, loot);
            return looseLoot;
        };
    }

    public static IEnumerable<T> AddRange<T>(IEnumerable<T> seq, T[] items)
    {
        var newSeq = seq.ToList();
        newSeq.AddRange(items);
        return newSeq;
    }
}
