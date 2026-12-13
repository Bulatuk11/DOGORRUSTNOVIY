using Godot;
using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace IronfallGodot.Core;

public partial class GameData : Node
{
    public static GameData Instance { get; private set; } = null!;

    public Dictionary<string, ItemDef> Items { get; private set; } = new();
    public List<RecipeDef> Recipes { get; private set; } = new();
    public Dictionary<string, RecipeDef> RecipesById { get; private set; } = new();
    public List<TraderOfferDef> TraderOffers { get; private set; } = new();
    public Dictionary<string, BuildingPieceConfig> BuildingConfig { get; private set; } = new();
    public List<string> BuildRadialOrder { get; private set; } = new();
    public Dictionary<string, float> TierHpMultiplier { get; private set; } = new();
    public Dictionary<string, RecipeIngredient> TierUpgradeCost { get; private set; } = new();
    public Dictionary<string, string> TierLabels { get; private set; } = new();
    public List<AchievementDef> Achievements { get; private set; } = new();
    public Dictionary<string, VehicleConfigDef> VehicleConfigs { get; private set; } = new();
    public Dictionary<string, List<string>> WeaponAllowedSlots { get; private set; } = new();
    public Dictionary<string, List<RecipeIngredient>> RecyclerYields { get; private set; } = new();
    public Dictionary<string, List<RecipeIngredient>> CampfireCookMap { get; private set; } = new();
    public Dictionary<string, SmeltMapEntry> StationSmeltMap { get; private set; } = new();
    public Dictionary<string, ViewmodelPoseConfig> ViewmodelPoses { get; private set; } = new();
    public Dictionary<string, WeaponMetaDef> WeaponMeta { get; private set; } = new();
    public Dictionary<int, List<TechTreeNodeDef>> TechTrees { get; private set; } = new();
    public float BarrelBreakMaxHp { get; private set; } = GameConstants.BarrelBreakMaxHp;
    public Dictionary<string, ContainerLootConfig> LootConfigs { get; private set; } = new();
    public Dictionary<string, MaterialManifestEntry> Materials { get; private set; } = new();
    public List<WorkshopSkinDef> DefaultSkins { get; private set; } = new();
    public List<SkinOptionDef> SkinCategories { get; private set; } = new();
    public List<SkinOptionDef> SkinPatterns { get; private set; } = new();
    public List<SkinOptionDef> SkinTargetOptions { get; private set; } = new();
    public List<CharacterDef> Characters { get; private set; } = new();
    public List<HairStyleDef> HairStyles { get; private set; } = new();
    public string DefaultCharacterId { get; private set; } = "survivor";
    public string DefaultHairStyle { get; private set; } = "default";
    public uint DefaultWorldSeed { get; private set; } = GameConstants.DefaultWorldSeed;
    public List<PoiDef> Pois { get; private set; } = new();
    public List<MicroPoiDef> MicroPois { get; private set; } = new();
    public List<RoadPolylineDef> RoadPolylines { get; private set; } = new();
    public List<WaterfallSiteDef> WaterfallSites { get; private set; } = new();
    public List<MonumentInstanceMeta> MonumentInstances { get; private set; } = new();

    private readonly Random _rng = new();

    public override void _EnterTree()
    {
        Instance = this;
        LoadAll();
    }

    private static string? ReadText(string resPath)
{
    using var f = Godot.FileAccess.Open(resPath, Godot.FileAccess.ModeFlags.Read);
    if (f == null)
    {
        GD.PushError($"[GameData] Failed to open {resPath}: {Godot.FileAccess.GetOpenError()}");
        return null;
    }
    return f.GetAsText();
}

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private static T? TryLoadJson<T>(string resPath) where T : class
    {
        try
        {
            string? text = ReadText(resPath);
            if (string.IsNullOrWhiteSpace(text)) return null;
            return JsonSerializer.Deserialize<T>(text, JsonOpts);
        }
        catch (Exception ex)
        {
            GD.PushError($"[GameData] JSON parse error in {resPath}: {ex.Message}");
            return null;
        }
    }

    private void LoadAll()
    {
        var itemsRoot = TryLoadJson<ItemsFileRoot>("res://data/items.json");
        if (itemsRoot != null)
        {
            Items = itemsRoot.Items ?? new();
            Recipes = itemsRoot.Recipes ?? new();
            RecipesById.Clear();
            foreach (var r in Recipes)
                if (!string.IsNullOrEmpty(r.Id)) RecipesById[r.Id] = r;
            TraderOffers = itemsRoot.TraderOffers ?? new();
            BuildingConfig = itemsRoot.BuildingConfig ?? new();
            BuildRadialOrder = itemsRoot.BuildRadialOrder ?? new();
            TierHpMultiplier = itemsRoot.TierHpMultiplier ?? new();
            TierUpgradeCost = itemsRoot.TierUpgradeCost ?? new();
            TierLabels = itemsRoot.TierLabels ?? new();
            Achievements = itemsRoot.Achievements ?? new();
            VehicleConfigs = itemsRoot.VehicleConfig ?? new();
            WeaponAllowedSlots = itemsRoot.WeaponAllowedSlots ?? new();
            RecyclerYields = itemsRoot.RecyclerYields ?? new();
            ViewmodelPoses = itemsRoot.ViewmodelPoses ?? new();
            if (itemsRoot.CampfireCookMap != null)
            {
                foreach (var kv in itemsRoot.CampfireCookMap)
                    CampfireCookMap[kv.Key] = kv.Value.Out ?? new();
            }
            if (itemsRoot.StationSmeltMap != null)
                StationSmeltMap = itemsRoot.StationSmeltMap;
        }

        var treeRoot = TryLoadJson<ResearchTreeRoot>("res://data/research_tree.json");
        TechTrees[1] = treeRoot?.Wb1 ?? new();
        TechTrees[2] = treeRoot?.Wb2 ?? new();
        TechTrees[3] = treeRoot?.Wb3 ?? new();

        var lootRoot = TryLoadJson<LootFileRoot>("res://data/loot_config.json");
        if (lootRoot != null)
        {
            if (lootRoot.BarrelBreakMaxHp > 0f) BarrelBreakMaxHp = lootRoot.BarrelBreakMaxHp;
            LootConfigs = lootRoot.Configs ?? new();
        }

        var worldRoot = TryLoadJson<WorldConfigRoot>("res://data/world_config.json");
        if (worldRoot != null)
        {
            DefaultWorldSeed = worldRoot.DefaultWorldSeed != 0 ? worldRoot.DefaultWorldSeed : GameConstants.DefaultWorldSeed;
            Pois = worldRoot.Pois ?? new();
            MicroPois = worldRoot.MicroPois ?? new();
            RoadPolylines = worldRoot.RoadPolylines ?? new();
            WaterfallSites = worldRoot.WaterfallSites ?? new();
        }

        MonumentInstances = TryLoadJson<List<MonumentInstanceMeta>>("res://data/monument_instances.json") ?? new();
        Materials = TryLoadJson<Dictionary<string, MaterialManifestEntry>>("res://data/materials.json") ?? new();
        WeaponMeta = TryLoadJson<Dictionary<string, WeaponMetaDef>>("res://data/weapon_meta.json") ?? new();

        var skinsRoot = TryLoadJson<SkinsFileRoot>("res://data/skins.json");
        if (skinsRoot != null)
        {
            DefaultSkins = skinsRoot.DefaultWorkshopSkins ?? new();
            SkinCategories = skinsRoot.Categories ?? new();
            SkinPatterns = skinsRoot.Patterns ?? new();
            SkinTargetOptions = skinsRoot.TargetOptions ?? new();
        }

        var charsRoot = TryLoadJson<CharactersFileRoot>("res://data/characters.json");
        if (charsRoot != null)
        {
            Characters = charsRoot.Characters ?? new();
            HairStyles = charsRoot.HairStyles ?? new();
            if (!string.IsNullOrEmpty(charsRoot.DefaultCharacterId)) DefaultCharacterId = charsRoot.DefaultCharacterId;
            if (!string.IsNullOrEmpty(charsRoot.DefaultHairStyle)) DefaultHairStyle = charsRoot.DefaultHairStyle;
        }
        if (HairStyles.Count == 0)
        {
            HairStyles = new List<HairStyleDef>
            {
                new() { Id = "default", Name = "Стандартная" },
                new() { Id = "mohawk", Name = "Ирокез" },
                new() { Id = "short_crop", Name = "Короткая стрижка" },
            };
        }

        GD.Print($"[GameData] Loaded {Items.Count} items, {Recipes.Count} recipes, {Achievements.Count} achievements, {LootConfigs.Count} loot configs, {Pois.Count} POIs, {MonumentInstances.Count} monument chunks.");
    }

    public ItemDef? GetItem(string id) => Items.TryGetValue(id, out var d) ? d : null;

    public EffectiveWeaponStats GetEffectiveWeaponStats(ItemDef def, List<string>? attachments)
    {
        var stats = new EffectiveWeaponStats
        {
            Damage = def.Damage ?? 20f,
            Range = def.Range ?? 90f,
            Spread = def.Spread ?? 0.03f,
            Recoil = def.Recoil ?? 0.04f,
            MagSize = def.MagSize ?? 1,
            FireRate = def.FireRate ?? 0.35f,
            ReloadTime = def.ReloadTime ?? 2.0f,
            AdsZoom = def.Id == "bolt_sniper" ? 2.4f : def.Id == "crossbow" ? 1.55f : 1.25f,
        };
        if (attachments == null) return stats;
        foreach (var mod in attachments)
        {
            switch (mod)
            {
                case "holo_sight":
                    stats.HasHoloSight = true;
                    stats.Spread *= 0.85f;
                    stats.AdsZoom = MathF.Max(stats.AdsZoom, 1.45f);
                    break;
                case "handmade_sight":
                    stats.HasHandmadeSight = true;
                    stats.Spread *= 0.92f;
                    stats.AdsZoom = MathF.Max(stats.AdsZoom, 1.32f);
                    break;
                case "silencer":
                    stats.IsSuppressed = true;
                    stats.Damage *= 0.88f;
                    stats.Recoil *= 0.82f;
                    stats.Spread *= 0.90f;
                    break;
                case "weapon_flashlight":
                    stats.HasFlashlight = true;
                    break;
                case "laser_sight":
                    stats.HasLaser = true;
                    stats.Spread *= 0.72f;
                    stats.Recoil *= 0.86f;
                    break;
                case "extended_mag":
                    stats.HasExtendedMag = true;
                    if (stats.MagSize > 1)
                        stats.MagSize = (int)MathF.Ceiling(stats.MagSize * 1.35f);
                    break;
            }
        }
        return stats;
    }

    public string? GetCompatibleAttachmentSlot(string weaponItemId, string modItemId)
    {
        if (!WeaponAllowedSlots.TryGetValue(weaponItemId, out var allowed)) return null;
        var modDef = GetItem(modItemId);
        if (modDef?.AttachmentSlot == null) return null;
        return allowed.Contains(modDef.AttachmentSlot) ? modDef.AttachmentSlot : null;
    }

    public List<ItemStack?> RollLoot(string containerType)
    {
        if (!LootConfigs.TryGetValue(containerType, out var cfg) || cfg.Capacity <= 0)
            return new List<ItemStack?> { null, null, null, null, null, null };

        int capacity = Math.Max(1, cfg.Capacity);
        var outSlots = new List<ItemStack?>(new ItemStack?[capacity]);
        int cursor = 0;
        foreach (var rule in cfg.Slots)
        {
            if (cursor >= capacity) break;
            if (_rng.NextDouble() > rule.Chance || rule.Pool.Count == 0) continue;

            float totalW = 0f;
            foreach (var e in rule.Pool) totalW += MathF.Max(0.01f, e.Weight);
            double roll = _rng.NextDouble() * totalW;
            LootEntryConfig chosen = rule.Pool[0];
            foreach (var e in rule.Pool)
            {
                roll -= MathF.Max(0.01f, e.Weight);
                if (roll <= 0) { chosen = e; break; }
            }

            int minQ = Math.Max(1, chosen.MinQty);
            int maxQ = Math.Max(minQ, chosen.MaxQty);
            int qty = maxQ > minQ ? _rng.Next(minQ, maxQ + 1) : minQ;
            var def = GetItem(chosen.ItemId);
            outSlots[cursor++] = new ItemStack
            {
                ItemId = chosen.ItemId,
                Qty = Math.Max(1, qty),
                Ammo = chosen.Ammo ?? (def?.MagSize != null ? def.MagSize : null),
                Durability = (def?.IsRanged == true || def?.IsMelee == true) ? 100f : null,
            };
        }
        return outSlots;
    }

    public List<RecipeIngredient>? GetRecycleYield(string itemId)
    {
        if (RecyclerYields.TryGetValue(itemId, out var explicitYield)) return explicitYield;
        var recipe = Recipes.Find(r => r.OutputItemId == itemId);
        if (recipe == null) return null;
        var list = new List<RecipeIngredient>();
        foreach (var ing in recipe.Ingredients)
        {
            int q = Math.Max(1, (int)MathF.Floor((ing.Qty * 0.5f) / Math.Max(1, recipe.OutputQty)));
            list.Add(new RecipeIngredient { ItemId = ing.ItemId, Qty = q });
        }
        return list;
    }

    private class ItemsFileRoot
    {
        [JsonPropertyName("items")] public Dictionary<string, ItemDef>? Items { get; set; }
        [JsonPropertyName("recipes")] public List<RecipeDef>? Recipes { get; set; }
        [JsonPropertyName("traderOffers")] public List<TraderOfferDef>? TraderOffers { get; set; }
        [JsonPropertyName("buildingConfig")] public Dictionary<string, BuildingPieceConfig>? BuildingConfig { get; set; }
        [JsonPropertyName("buildRadialOrder")] public List<string>? BuildRadialOrder { get; set; }
        [JsonPropertyName("tierHpMultiplier")] public Dictionary<string, float>? TierHpMultiplier { get; set; }
        [JsonPropertyName("tierUpgradeCost")] public Dictionary<string, RecipeIngredient>? TierUpgradeCost { get; set; }
        [JsonPropertyName("tierLabels")] public Dictionary<string, string>? TierLabels { get; set; }
        [JsonPropertyName("achievements")] public List<AchievementDef>? Achievements { get; set; }
        [JsonPropertyName("vehicleConfig")] public Dictionary<string, VehicleConfigDef>? VehicleConfig { get; set; }
        [JsonPropertyName("weaponAllowedSlots")] public Dictionary<string, List<string>>? WeaponAllowedSlots { get; set; }
        [JsonPropertyName("recyclerYields")] public Dictionary<string, List<RecipeIngredient>>? RecyclerYields { get; set; }
        [JsonPropertyName("campfireCookMap")] public Dictionary<string, CookMapEntry>? CampfireCookMap { get; set; }
        [JsonPropertyName("stationSmeltMap")] public Dictionary<string, SmeltMapEntry>? StationSmeltMap { get; set; }
        [JsonPropertyName("viewmodelPoses")] public Dictionary<string, ViewmodelPoseConfig>? ViewmodelPoses { get; set; }
    }

    public class CookMapEntry
    {
        [JsonPropertyName("out")] public List<RecipeIngredient>? Out { get; set; }
    }

    public class SmeltMapEntry
    {
        [JsonPropertyName("out")] public List<RecipeIngredient>? Out { get; set; }
        [JsonPropertyName("byproduct")] public RecipeIngredient? Byproduct { get; set; }
    }

    private class ResearchTreeRoot
    {
        [JsonPropertyName("wb1")] public List<TechTreeNodeDef>? Wb1 { get; set; }
        [JsonPropertyName("wb2")] public List<TechTreeNodeDef>? Wb2 { get; set; }
        [JsonPropertyName("wb3")] public List<TechTreeNodeDef>? Wb3 { get; set; }
    }

    private class LootFileRoot
    {
        [JsonPropertyName("barrelBreakMaxHp")] public float BarrelBreakMaxHp { get; set; }
        [JsonPropertyName("configs")] public Dictionary<string, ContainerLootConfig>? Configs { get; set; }
    }

    private class WorldConfigRoot
    {
        [JsonPropertyName("defaultWorldSeed")] public uint DefaultWorldSeed { get; set; }
        [JsonPropertyName("pois")] public List<PoiDef>? Pois { get; set; }
        [JsonPropertyName("microPois")] public List<MicroPoiDef>? MicroPois { get; set; }
        [JsonPropertyName("roadPolylines")] public List<RoadPolylineDef>? RoadPolylines { get; set; }
        [JsonPropertyName("waterfallSites")] public List<WaterfallSiteDef>? WaterfallSites { get; set; }
    }

    private class SkinsFileRoot
    {
        [JsonPropertyName("categories")] public List<SkinOptionDef>? Categories { get; set; }
        [JsonPropertyName("patterns")] public List<SkinOptionDef>? Patterns { get; set; }
        [JsonPropertyName("targetOptions")] public List<SkinOptionDef>? TargetOptions { get; set; }
        [JsonPropertyName("defaultWorkshopSkins")] public List<WorkshopSkinDef>? DefaultWorkshopSkins { get; set; }
    }

    private class CharactersFileRoot
    {
        [JsonPropertyName("characters")] public List<CharacterDef>? Characters { get; set; }
        [JsonPropertyName("hairStyles")] public List<HairStyleDef>? HairStyles { get; set; }
        [JsonPropertyName("defaultCharacterId")] public string? DefaultCharacterId { get; set; }
        [JsonPropertyName("defaultHairStyle")] public string? DefaultHairStyle { get; set; }
    }
}
