using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Helpers.Server;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Mod;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Services.Modding.Custom;
using SPTarkov.Server.Core.Utils;
using Path = System.IO.Path;

namespace Peacemaker;

[Injectable(TypePriority = OnLoadOrder.Preload + 1)]
public class Mod(
    TemplateTable _templates,
    TradersTable _traders,
    GlobalTable _globals,
    LocationTable _locations,
    BotTable _bots,
    CustomItemService _itemService,
    ModHelper _modHelper,
    JsonUtil _json
) : IOnLoad
{
    protected string _modDir = _modHelper.GetAbsolutePathToModFolder();

    public async Task OnLoadAsync(CancellationToken cancellationToken)
    {
        var assort = await _json.DeserializeFromFileAsync<TraderAssort>(Path.Join(_modDir, "db", "assort.json"), cancellationToken);
        var loot = await _json.DeserializeFromFileAsync<Dictionary<string, Spawnpoint[]>>(Path.Join(_modDir, "db", "loot.json"), cancellationToken);
        var mastery = await _json.DeserializeFromFileAsync<Mastering>(Path.Join(_modDir, "db", "mastery.json"), cancellationToken);
        var preset = await _json.DeserializeFromFileAsync<Preset>(Path.Join(_modDir, "db", "preset.json"), cancellationToken);
        var templates = await _json.DeserializeFromFileAsync<Dictionary<string, NewItemFromCloneDetails>>(Path.Join(_modDir, "db", "templates.json"), cancellationToken);

        // add items to db, handbook, locales
        foreach (var template in templates!.Values)
        {
            _itemService.CreateItemFromClone(template);
        }

        // add mastery
        var masteries = _globals.Configuration.Mastering.ToList();
        masteries.Add(mastery!);
        _globals.Configuration.Mastering = masteries.ToArray();

        // add global default preset
        _globals.ItemPresets.Add(preset!.Id, preset);

        // add trader items
        var skier = _traders.GetTrader(Traders.SKIER)!.Assort;
        skier.Items.AddRange(assort!.Items);
        foreach (var (itemId, barter) in assort.BarterScheme)
        {
            skier.BarterScheme.Add(itemId, barter);
        }
        foreach (var (itemId, loyaltyLevel) in assort.LoyalLevelItems)
        {
            skier.LoyalLevelItems.Add(itemId, loyaltyLevel);
        }

        // add to loot pools
        _locations.RezervBase.LooseLoot!.AddTransformer(LooseLootTransformer(loot!["reserve"]));
        _locations.Woods.LooseLoot!.AddTransformer(LooseLootTransformer(loot["woods"]));
        _locations.Factory4Day.LooseLoot!.AddTransformer(LooseLootTransformer(loot["factory"]));
        _locations.Factory4Night.LooseLoot!.AddTransformer(LooseLootTransformer(loot["factory"]));

        var peacemakerId = templates["peacemaker"].NewId!;
        var cylinderId = templates["cylinder"].NewId!;
        var ammoPackId = templates["ammoPack"].NewId!;
        var ammoId = templates["cartridge"].NewId!;
        var ammoCaliber = templates["cartridge"].OverrideProperties!.Caliber!;

        foreach (var location in _locations.GetDictionary().Values)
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
        var scavInventory = _bots.Types["assault"]!.BotInventory;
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
        var items = _templates.Items;
        items[ItemTpl.INVENTORY_DEFAULT]!.Properties!.Slots!
            .First((slot) => (slot.Name == EquipmentSlots.Holster.ToString()))
            .Properties!.Filters!.First().Filter!.Add(peacemakerId);
        items[ItemTpl.LOCKABLECONTAINER_PISTOL_CASE]!.Properties!.Grids!
            .First().Properties!.Filters!.First().Filter!.Add(peacemakerId);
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
