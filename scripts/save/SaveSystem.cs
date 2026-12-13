using Godot;
using Microsoft.Data.Sqlite;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using IronfallGodot.Core;
using IronfallGodot.Crafting;
using IronfallGodot.Inventory;
using IronfallGodot.Player;
using FileAccess = Godot.FileAccess;

namespace IronfallGodot.Save;

public partial class SaveSystem : Node
{
    public static SaveSystem Instance { get; private set; } = null!;

    private string _userDataDir = "";
    private string _metaDbPath = "";
    private string _activeWorldDbPath = "";

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    public override void _EnterTree()
    {
        Instance = this;
        _userDataDir = ProjectSettings.GlobalizePath("user://data");
        Directory.CreateDirectory(_userDataDir);
        SeedBundledDatabases();
        _metaDbPath = Path.Combine(_userDataDir, "ironfall.db");
        _activeWorldDbPath = Path.Combine(_userDataDir, "world_official_eu_2x.db");
    }

    private void SeedBundledDatabases()
    {
        string[] bundled =
        {
            "ironfall.db",
            "world_official_eu_2x.db",
            "world_community_solo_duo.db",
            "world_modded_3x_arena.db",
            "world_modded_5x_raid.db",
        };
        foreach (var file in bundled)
        {
            string dst = Path.Combine(_userDataDir, file);
            if (File.Exists(dst)) continue;
            string res = $"res://data/{file}";
            if (!FileAccess.FileExists(res)) continue;
            using var f = FileAccess.Open(res, FileAccess.ModeFlags.Read);
            if (f == null) continue;
            byte[] bytes = f.GetBuffer((long)f.GetLength());
            File.WriteAllBytes(dst, bytes);
        }
    }

    private static T SafeDeserialize<T>(string? json, T fallback)
    {
        if (string.IsNullOrWhiteSpace(json)) return fallback;
        try
        {
            return JsonSerializer.Deserialize<T>(json, JsonOpts) ?? fallback;
        }
        catch (Exception ex)
        {
            GD.PushWarning($"[SaveSystem] Corrupted JSON field ignored: {ex.Message}");
            return fallback;
        }
    }

    private static void EnsureMetaSchema(SqliteConnection conn)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
CREATE TABLE IF NOT EXISTS servers (
    id TEXT PRIMARY KEY,
    name TEXT NOT NULL,
    description TEXT NOT NULL DEFAULT '',
    category TEXT NOT NULL DEFAULT 'official',
    region TEXT NOT NULL DEFAULT 'EU',
    map_name TEXT NOT NULL DEFAULT 'Ironfall Island',
    map_size INTEGER NOT NULL DEFAULT 2600,
    wipe_schedule TEXT NOT NULL DEFAULT 'Weekly',
    last_wipe_at INTEGER NOT NULL DEFAULT 0,
    max_players INTEGER NOT NULL DEFAULT 60,
    gather_scale REAL NOT NULL DEFAULT 2.0,
    craft_scale REAL NOT NULL DEFAULT 1.0,
    status TEXT NOT NULL DEFAULT 'online',
    db_file TEXT,
    wipe_id TEXT DEFAULT 'wipe_1',
    mode TEXT DEFAULT 'PvP'
);
CREATE TABLE IF NOT EXISTS server_favorites (
    token TEXT NOT NULL,
    server_id TEXT NOT NULL,
    created_at INTEGER NOT NULL DEFAULT 0,
    PRIMARY KEY (token, server_id)
);
CREATE TABLE IF NOT EXISTS workshop_skins (
    id TEXT PRIMARY KEY,
    title TEXT NOT NULL,
    description TEXT NOT NULL DEFAULT '',
    category TEXT NOT NULL DEFAULT 'weapon',
    target_item_id TEXT NOT NULL DEFAULT '',
    author_token TEXT NOT NULL DEFAULT 'local_player',
    author_name TEXT NOT NULL DEFAULT 'Выживший',
    finish_json TEXT NOT NULL DEFAULT '{}',
    published INTEGER NOT NULL DEFAULT 1,
    likes INTEGER NOT NULL DEFAULT 0,
    dislikes INTEGER NOT NULL DEFAULT 0,
    favorites_count INTEGER NOT NULL DEFAULT 0,
    created_at INTEGER NOT NULL DEFAULT 0,
    updated_at INTEGER NOT NULL DEFAULT 0
);";
        cmd.ExecuteNonQuery();
    }

    private static void EnsureWorldSchema(SqliteConnection conn)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
CREATE TABLE IF NOT EXISTS players (
    id TEXT PRIMARY KEY,
    token TEXT UNIQUE NOT NULL,
    name TEXT NOT NULL,
    x REAL NOT NULL,
    y REAL NOT NULL,
    z REAL NOT NULL,
    yaw REAL NOT NULL DEFAULT 0,
    pitch REAL NOT NULL DEFAULT 0,
    hp REAL NOT NULL DEFAULT 100,
    hunger REAL NOT NULL DEFAULT 500,
    thirst REAL NOT NULL DEFAULT 250,
    temp REAL NOT NULL DEFAULT 20,
    rad REAL NOT NULL DEFAULT 0,
    alive INTEGER NOT NULL DEFAULT 1,
    killed_by TEXT,
    kills INTEGER NOT NULL DEFAULT 0,
    deaths INTEGER NOT NULL DEFAULT 0,
    clan_id TEXT,
    friends_json TEXT NOT NULL DEFAULT '[]',
    inventory_json TEXT NOT NULL DEFAULT '[]',
    hotbar_json TEXT NOT NULL DEFAULT '[]',
    armor_json TEXT,
    selected_hotbar INTEGER NOT NULL DEFAULT 0,
    unlocked_recipes_json TEXT NOT NULL DEFAULT '[]',
    updated_at INTEGER NOT NULL DEFAULT 0,
    last_death_json TEXT,
    character_id TEXT DEFAULT 'survivor',
    hair_style TEXT DEFAULT 'default',
    appearance_wipe_id TEXT,
    born_at INTEGER DEFAULT 0,
    xp INTEGER DEFAULT 0,
    level INTEGER DEFAULT 1,
    stats_json TEXT DEFAULT '{}',
    achievements_json TEXT DEFAULT '[]',
    equipment_json TEXT DEFAULT '{}',
    equipped_skins_json TEXT DEFAULT '{}',
    prefix TEXT DEFAULT ''
);
CREATE TABLE IF NOT EXISTS structures (
    id TEXT PRIMARY KEY,
    type TEXT NOT NULL,
    tier TEXT NOT NULL,
    x REAL NOT NULL,
    y REAL NOT NULL,
    z REAL NOT NULL,
    rot_y REAL NOT NULL,
    hp REAL NOT NULL,
    max_hp REAL NOT NULL,
    owner_id TEXT NOT NULL,
    owner_name TEXT NOT NULL,
    clan_id TEXT,
    has_code_lock INTEGER NOT NULL DEFAULT 0,
    code_hash TEXT,
    is_locked INTEGER NOT NULL DEFAULT 0,
    is_open INTEGER NOT NULL DEFAULT 0,
    authorized_ids_json TEXT NOT NULL DEFAULT '[]',
    created_at INTEGER NOT NULL DEFAULT 0,
    skin_id TEXT
);
CREATE TABLE IF NOT EXISTS sleeping_bags (
    id TEXT PRIMARY KEY,
    owner_id TEXT NOT NULL,
    name TEXT NOT NULL,
    x REAL NOT NULL,
    y REAL NOT NULL,
    z REAL NOT NULL,
    cooldown_until INTEGER NOT NULL DEFAULT 0
);
CREATE TABLE IF NOT EXISTS containers (
    id TEXT PRIMARY KEY,
    type TEXT NOT NULL,
    x REAL NOT NULL,
    y REAL NOT NULL,
    z REAL NOT NULL,
    rot_y REAL NOT NULL DEFAULT 0,
    items_json TEXT NOT NULL DEFAULT '[]',
    structure_id TEXT,
    respawn_at INTEGER NOT NULL DEFAULT 0
);
CREATE TABLE IF NOT EXISTS corpses (
    id TEXT PRIMARY KEY,
    player_id TEXT NOT NULL,
    player_name TEXT NOT NULL,
    x REAL NOT NULL,
    y REAL NOT NULL,
    z REAL NOT NULL,
    yaw REAL NOT NULL DEFAULT 0,
    items_json TEXT NOT NULL DEFAULT '[]',
    created_at INTEGER NOT NULL DEFAULT 0,
    corpse_expires_at INTEGER NOT NULL DEFAULT 0
);
CREATE TABLE IF NOT EXISTS world_drops (
    id TEXT PRIMARY KEY,
    item_id TEXT NOT NULL,
    qty INTEGER NOT NULL,
    ammo INTEGER,
    durability REAL,
    x REAL NOT NULL,
    y REAL NOT NULL,
    z REAL NOT NULL,
    rot_y REAL NOT NULL DEFAULT 0,
    created_at INTEGER NOT NULL DEFAULT 0,
    expires_at INTEGER NOT NULL DEFAULT 0
);";
        cmd.ExecuteNonQuery();
    }

    public List<ServerInfo> LoadServers()
    {
        var list = new List<ServerInfo>();
        try
        {
            using var conn = new SqliteConnection($"Data Source={_metaDbPath}");
            conn.Open();
            EnsureMetaSchema(conn);

            var favs = new HashSet<string>();
            using (var fc = conn.CreateCommand())
            {
                fc.CommandText = "SELECT server_id FROM server_favorites WHERE token = 'local_player'";
                using var r = fc.ExecuteReader();
                while (r.Read()) favs.Add(r.GetString(0));
            }

            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT id, name, description, category, region, map_name, map_size, wipe_schedule, last_wipe_at, max_players, gather_scale, craft_scale, status, db_file, wipe_id, mode FROM servers";
            using var r2 = cmd.ExecuteReader();
            while (r2.Read())
            {
                string id = r2.GetString(0);
                string fallbackDb = $"world_{id.Replace('-', '_')}.db";
                string? rawDb = r2.IsDBNull(13) ? null : r2.GetString(13);
                string dbFile = string.IsNullOrWhiteSpace(rawDb) ? fallbackDb : Path.GetFileName(rawDb);
                list.Add(new ServerInfo
                {
                    Id = id,
                    Name = r2.IsDBNull(1) ? id : r2.GetString(1),
                    Description = r2.IsDBNull(2) ? "" : r2.GetString(2),
                    Category = r2.IsDBNull(3) ? "official" : r2.GetString(3),
                    Region = r2.IsDBNull(4) ? "EU" : r2.GetString(4),
                    MapName = r2.IsDBNull(5) ? "Ironfall Island" : r2.GetString(5),
                    MapSize = r2.IsDBNull(6) ? 2600 : r2.GetInt32(6),
                    WipeSchedule = r2.IsDBNull(7) ? "Weekly" : r2.GetString(7),
                    LastWipeAt = r2.IsDBNull(8) ? 0 : r2.GetInt64(8),
                    MaxPlayers = r2.IsDBNull(9) ? 60 : r2.GetInt32(9),
                    GatherScale = r2.IsDBNull(10) ? 2f : r2.GetFloat(10),
                    CraftScale = r2.IsDBNull(11) ? 1f : r2.GetFloat(11),
                    Status = r2.IsDBNull(12) ? "online" : r2.GetString(12),
                    DbFile = dbFile,
                    WipeId = r2.IsDBNull(14) ? "wipe_1" : r2.GetString(14),
                    Mode = r2.IsDBNull(15) ? "PvP" : r2.GetString(15),
                    Favorite = favs.Contains(id),
                });
            }
        }
        catch (Exception ex)
        {
            GD.PushError($"[SaveSystem] Failed to load servers: {ex.Message}");
        }
        return list;
    }

    public void ToggleFavoriteServer(string serverId, bool fav)
    {
        try
        {
            using var conn = new SqliteConnection($"Data Source={_metaDbPath}");
            conn.Open();
            EnsureMetaSchema(conn);
            using var cmd = conn.CreateCommand();
            if (fav)
            {
                cmd.CommandText = "INSERT OR IGNORE INTO server_favorites (token, server_id, created_at) VALUES ('local_player', $sid, $ts)";
                cmd.Parameters.AddWithValue("$ts", DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            }
            else
            {
                cmd.CommandText = "DELETE FROM server_favorites WHERE token = 'local_player' AND server_id = $sid";
            }
            cmd.Parameters.AddWithValue("$sid", serverId);
            cmd.ExecuteNonQuery();
        }
        catch (Exception ex)
        {
            GD.PushWarning($"[SaveSystem] ToggleFavoriteServer error: {ex.Message}");
        }
    }

    public List<WorkshopSkinDef> LoadWorkshopSkins()
    {
        var byId = new Dictionary<string, WorkshopSkinDef>();
        foreach (var sk in GameData.Instance.DefaultSkins)
        {
            if (!string.IsNullOrEmpty(sk.Id))
                byId[sk.Id] = sk;
        }
        if (!File.Exists(_metaDbPath)) return new List<WorkshopSkinDef>(byId.Values);

        try
        {
            using var conn = new SqliteConnection($"Data Source={_metaDbPath}");
            conn.Open();
            EnsureMetaSchema(conn);
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT id, title, description, category, target_item_id, author_token, author_name, finish_json, published, likes, dislikes, favorites_count FROM workshop_skins";
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                try
                {
                    string id = r.GetString(0);
                    var fin = SafeDeserialize(r.IsDBNull(7) ? "{}" : r.GetString(7), new SkinFinishConfig());
                    byId[id] = new WorkshopSkinDef
                    {
                        Id = id,
                        Title = r.IsDBNull(1) ? id : r.GetString(1),
                        Description = r.IsDBNull(2) ? "" : r.GetString(2),
                        Category = r.IsDBNull(3) ? "weapon" : r.GetString(3),
                        TargetItemId = r.IsDBNull(4) ? (fin.LegacyTargetId ?? "") : r.GetString(4),
                        AuthorToken = r.IsDBNull(5) ? "official" : r.GetString(5),
                        AuthorName = r.IsDBNull(6) ? "Ironfall" : r.GetString(6),
                        Finish = fin,
                        Published = r.IsDBNull(8) || r.GetInt32(8) != 0,
                        Likes = r.IsDBNull(9) ? 0 : r.GetInt32(9),
                        Dislikes = r.IsDBNull(10) ? 0 : r.GetInt32(10),
                        FavoritesCount = r.IsDBNull(11) ? 0 : r.GetInt32(11),
                    };
                }
                catch { }
            }
        }
        catch (Exception ex)
        {
            GD.PushWarning($"[SaveSystem] LoadWorkshopSkins error: {ex.Message}");
        }
        return new List<WorkshopSkinDef>(byId.Values);
    }

    public void SaveCustomSkin(WorkshopSkinDef skin)
    {
        try
        {
            using var conn = new SqliteConnection($"Data Source={_metaDbPath}");
            conn.Open();
            EnsureMetaSchema(conn);
            long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"INSERT OR REPLACE INTO workshop_skins
                (id, title, description, category, target_item_id, author_token, author_name, finish_json, published, likes, dislikes, favorites_count, created_at, updated_at)
                VALUES ($id, $title, $desc, $cat, $tgt, $tok, $auth, $fin, $pub, $likes, $dislikes, $favs, $ts, $ts)";
            cmd.Parameters.AddWithValue("$id", skin.Id);
            cmd.Parameters.AddWithValue("$title", skin.Title);
            cmd.Parameters.AddWithValue("$desc", skin.Description);
            cmd.Parameters.AddWithValue("$cat", skin.EffectiveCategory);
            cmd.Parameters.AddWithValue("$tgt", skin.EffectiveTargetId);
            cmd.Parameters.AddWithValue("$tok", string.IsNullOrEmpty(skin.AuthorToken) ? "local_player" : skin.AuthorToken);
            cmd.Parameters.AddWithValue("$auth", skin.AuthorName);
            cmd.Parameters.AddWithValue("$fin", JsonSerializer.Serialize(skin.Finish));
            cmd.Parameters.AddWithValue("$pub", skin.Published ? 1 : 0);
            cmd.Parameters.AddWithValue("$likes", skin.Likes);
            cmd.Parameters.AddWithValue("$dislikes", skin.Dislikes);
            cmd.Parameters.AddWithValue("$favs", skin.FavoritesCount);
            cmd.Parameters.AddWithValue("$ts", now);
            cmd.ExecuteNonQuery();
        }
        catch (Exception ex)
        {
            GD.PushError($"[SaveSystem] SaveCustomSkin error: {ex.Message}");
        }
    }

    public void SelectWorldDatabase(string? dbFile)
    {
        Directory.CreateDirectory(_userDataDir);
        string safeName = string.IsNullOrWhiteSpace(dbFile) ? "world_official_eu_2x.db" : Path.GetFileName(dbFile.Trim());
        if (!safeName.EndsWith(".db", StringComparison.OrdinalIgnoreCase))
            safeName += ".db";

        _activeWorldDbPath = Path.Combine(_userDataDir, safeName);
        if (!File.Exists(_activeWorldDbPath))
        {
            string resPath = $"res://data/{safeName}";
            if (FileAccess.FileExists(resPath))
            {
                using var f = FileAccess.Open(resPath, FileAccess.ModeFlags.Read);
                if (f != null) File.WriteAllBytes(_activeWorldDbPath, f.GetBuffer((long)f.GetLength()));
            }
        }

        using var conn = new SqliteConnection($"Data Source={_activeWorldDbPath}");
        conn.Open();
        EnsureWorldSchema(conn);
    }

    public void SaveWorldState(PlayerController player, CraftingManager crafting, IEnumerable<StructureState> structures, IEnumerable<SleepingBagInfo> bags)
    {
        if (string.IsNullOrEmpty(_activeWorldDbPath)) return;
        try
        {
            using var conn = new SqliteConnection($"Data Source={_activeWorldDbPath}");
            conn.Open();
            EnsureWorldSchema(conn);
            using var tx = conn.BeginTransaction();
            long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

            var statsJson = JsonSerializer.Serialize(player.Vitals.ExportStats());
            using (var cmd = conn.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = @"INSERT OR REPLACE INTO players
                    (id, token, name, x, y, z, yaw, pitch, hp, hunger, thirst, temp, rad, alive, inventory_json, hotbar_json, equipment_json, selected_hotbar, unlocked_recipes_json, xp, level, stats_json, achievements_json, updated_at)
                    VALUES ('local_player', 'local_player', $name, $x, $y, $z, $yaw, $pitch, $hp, $hun, $thi, $tmp, $rad, $alive, $inv, $hot, $eq, $sel, $rec, $xp, $lvl, $stats, $ach, $ts)";
                cmd.Parameters.AddWithValue("$name", GameConfig.Instance.Current.PlayerName);
                cmd.Parameters.AddWithValue("$x", player.GlobalPosition.X);
                cmd.Parameters.AddWithValue("$y", player.GlobalPosition.Y);
                cmd.Parameters.AddWithValue("$z", player.GlobalPosition.Z);
                cmd.Parameters.AddWithValue("$yaw", player.BodyYaw);
                cmd.Parameters.AddWithValue("$pitch", player.LookPitch);
                cmd.Parameters.AddWithValue("$hp", player.Vitals.Hp);
                cmd.Parameters.AddWithValue("$hun", player.Vitals.Hunger);
                cmd.Parameters.AddWithValue("$thi", player.Vitals.Thirst);
                cmd.Parameters.AddWithValue("$tmp", player.Vitals.Temperature);
                cmd.Parameters.AddWithValue("$rad", player.Vitals.Radiation);
                cmd.Parameters.AddWithValue("$alive", player.Vitals.Status == "alive" ? 1 : 0);
                cmd.Parameters.AddWithValue("$inv", JsonSerializer.Serialize(player.Inventory.Main));
                cmd.Parameters.AddWithValue("$hot", JsonSerializer.Serialize(player.Inventory.Hotbar));
                cmd.Parameters.AddWithValue("$eq", JsonSerializer.Serialize(player.Inventory.Equipment));
                cmd.Parameters.AddWithValue("$sel", player.Inventory.SelectedHotbarIndex);
                cmd.Parameters.AddWithValue("$rec", JsonSerializer.Serialize(crafting.UnlockedRecipes));
                cmd.Parameters.AddWithValue("$xp", player.Vitals.Xp);
                cmd.Parameters.AddWithValue("$lvl", player.Vitals.Level);
                cmd.Parameters.AddWithValue("$stats", statsJson);
                cmd.Parameters.AddWithValue("$ach", JsonSerializer.Serialize(player.Vitals.UnlockedAchievements));
                cmd.Parameters.AddWithValue("$ts", now);
                cmd.ExecuteNonQuery();
            }

            using (var del = conn.CreateCommand()) { del.Transaction = tx; del.CommandText = "DELETE FROM structures"; del.ExecuteNonQuery(); }
            foreach (var s in structures)
            {
                using var sc = conn.CreateCommand();
                sc.Transaction = tx;
                sc.CommandText = @"INSERT INTO structures (id, type, tier, x, y, z, rot_y, hp, max_hp, owner_id, owner_name, has_code_lock, code_hash, is_locked, is_open, authorized_ids_json, created_at, skin_id)
                                   VALUES ($id, $t, $tier, $x, $y, $z, $ry, $hp, $mhp, $oid, $oname, $hcl, $pin, $lck, $opn, $auth, $ts, $skin)";
                sc.Parameters.AddWithValue("$id", s.Id);
                sc.Parameters.AddWithValue("$t", s.Type);
                sc.Parameters.AddWithValue("$tier", s.Tier);
                sc.Parameters.AddWithValue("$x", s.X);
                sc.Parameters.AddWithValue("$y", s.Y);
                sc.Parameters.AddWithValue("$z", s.Z);
                sc.Parameters.AddWithValue("$ry", s.RotY);
                sc.Parameters.AddWithValue("$hp", s.Hp);
                sc.Parameters.AddWithValue("$mhp", s.MaxHp);
                sc.Parameters.AddWithValue("$oid", s.OwnerId);
                sc.Parameters.AddWithValue("$oname", s.OwnerName);
                sc.Parameters.AddWithValue("$hcl", s.HasCodeLock ? 1 : 0);
                sc.Parameters.AddWithValue("$pin", (object?)s.PinCode ?? DBNull.Value);
                sc.Parameters.AddWithValue("$lck", s.IsLocked ? 1 : 0);
                sc.Parameters.AddWithValue("$opn", s.IsOpen ? 1 : 0);
                sc.Parameters.AddWithValue("$auth", JsonSerializer.Serialize(s.AuthorizedIds));
                sc.Parameters.AddWithValue("$ts", now);
                sc.Parameters.AddWithValue("$skin", (object?)s.SkinId ?? DBNull.Value);
                sc.ExecuteNonQuery();
            }

            using (var delB = conn.CreateCommand()) { delB.Transaction = tx; delB.CommandText = "DELETE FROM sleeping_bags WHERE owner_id = 'local_player'"; delB.ExecuteNonQuery(); }
            foreach (var b in bags)
            {
                using var bc = conn.CreateCommand();
                bc.Transaction = tx;
                bc.CommandText = "INSERT INTO sleeping_bags (id, owner_id, name, x, y, z, cooldown_until) VALUES ($id, $oid, $name, $x, $y, $z, 0)";
                bc.Parameters.AddWithValue("$id", b.Id);
                bc.Parameters.AddWithValue("$oid", b.OwnerId);
                bc.Parameters.AddWithValue("$name", b.Name);
                bc.Parameters.AddWithValue("$x", b.X);
                bc.Parameters.AddWithValue("$y", b.Y);
                bc.Parameters.AddWithValue("$z", b.Z);
                bc.ExecuteNonQuery();
            }

            tx.Commit();
        }
        catch (Exception ex)
        {
            GD.PushError($"[SaveSystem] SaveWorldState error: {ex.Message}");
        }
    }

    public bool LoadWorldState(PlayerController player, CraftingManager crafting, Action<StructureState> addStructure, List<SleepingBagInfo> bags)
    {
        if (string.IsNullOrEmpty(_activeWorldDbPath) || !File.Exists(_activeWorldDbPath)) return false;

        using var conn = new SqliteConnection($"Data Source={_activeWorldDbPath}");
        conn.Open();
        EnsureWorldSchema(conn);

        bool loadedPlayer = false;
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "SELECT x, y, z, hp, hunger, thirst, temp, rad, alive, inventory_json, hotbar_json, equipment_json, selected_hotbar, unlocked_recipes_json, xp, level, achievements_json, stats_json FROM players WHERE token = 'local_player' LIMIT 1";
            using var r = cmd.ExecuteReader();
            if (r.Read())
            {
                loadedPlayer = true;
                player.TeleportTo(new Vector3(r.GetFloat(0), r.GetFloat(1) + 0.2f, r.GetFloat(2)));
                player.Vitals.Hp = r.IsDBNull(3) ? 100f : r.GetFloat(3);
                player.Vitals.Hunger = r.IsDBNull(4) ? GameConstants.MaxHunger : r.GetFloat(4);
                player.Vitals.Thirst = r.IsDBNull(5) ? GameConstants.MaxThirst : r.GetFloat(5);
                player.Vitals.Temperature = r.IsDBNull(6) ? 21f : r.GetFloat(6);
                player.Vitals.Radiation = r.IsDBNull(7) ? 0f : r.GetFloat(7);
                player.Vitals.Status = (!r.IsDBNull(8) && r.GetInt32(8) == 0) ? "dead" : "alive";

                var mainArr = SafeDeserialize<ItemStack?[]?>(r.IsDBNull(9) ? null : r.GetString(9), null);
                if (mainArr != null) Array.Copy(mainArr, player.Inventory.Main, Math.Min(mainArr.Length, InventorySystem.MainSlotsCount));

                var hotArr = SafeDeserialize<ItemStack?[]?>(r.IsDBNull(10) ? null : r.GetString(10), null);
                if (hotArr != null) Array.Copy(hotArr, player.Inventory.Hotbar, Math.Min(hotArr.Length, InventorySystem.HotbarSlotsCount));

                var eqMap = SafeDeserialize<Dictionary<string, ItemStack?>?>(r.IsDBNull(11) ? null : r.GetString(11), null);
                if (eqMap != null) foreach (var kv in eqMap) player.Inventory.Equipment[kv.Key] = kv.Value;

                player.Inventory.SelectHotbar(r.IsDBNull(12) ? 0 : Math.Clamp(r.GetInt32(12), 0, InventorySystem.HotbarSlotsCount - 1));

                var rec = SafeDeserialize<List<string>?>(r.IsDBNull(13) ? null : r.GetString(13), null);
                if (rec != null) foreach (var id in rec) crafting.UnlockedRecipes.Add(id);

                player.Vitals.Xp = r.IsDBNull(14) ? 0 : r.GetInt32(14);
                player.Vitals.Level = r.IsDBNull(15) ? 1 : Math.Max(1, r.GetInt32(15));

                var achs = SafeDeserialize<List<string>>(r.IsDBNull(16) ? null : r.GetString(16), new());
                foreach (var a in achs) player.Vitals.UnlockedAchievements.Add(a);

                var stats = SafeDeserialize<PlayerStatsData>(r.IsDBNull(17) ? null : r.GetString(17), new());
                player.Vitals.ImportStats(stats);

                EventBus.Instance.EmitInventoryChanged();
                EventBus.Instance.EmitVitalsChanged();
            }
        }

        using (var sc = conn.CreateCommand())
        {
            sc.CommandText = "SELECT id, type, tier, x, y, z, rot_y, hp, max_hp, owner_id, owner_name, has_code_lock, code_hash, is_locked, is_open, authorized_ids_json, skin_id FROM structures";
            using var r = sc.ExecuteReader();
            while (r.Read())
            {
                addStructure(new StructureState
                {
                    Id = r.GetString(0),
                    Type = r.GetString(1),
                    Tier = r.GetString(2),
                    X = r.GetFloat(3),
                    Y = r.GetFloat(4),
                    Z = r.GetFloat(5),
                    RotY = r.GetFloat(6),
                    Hp = r.GetFloat(7),
                    MaxHp = r.GetFloat(8),
                    OwnerId = r.IsDBNull(9) ? "local_player" : r.GetString(9),
                    OwnerName = r.IsDBNull(10) ? "Выживший" : r.GetString(10),
                    HasCodeLock = !r.IsDBNull(11) && r.GetInt32(11) != 0,
                    PinCode = r.IsDBNull(12) ? null : r.GetString(12),
                    IsLocked = !r.IsDBNull(13) && r.GetInt32(13) != 0,
                    IsOpen = !r.IsDBNull(14) && r.GetInt32(14) != 0,
                    AuthorizedIds = SafeDeserialize(r.IsDBNull(15) ? null : r.GetString(15), new List<string>()),
                    SkinId = r.IsDBNull(16) ? null : r.GetString(16),
                });
            }
        }

        bags.Clear();
        using (var bc = conn.CreateCommand())
        {
            bc.CommandText = "SELECT id, owner_id, name, x, y, z FROM sleeping_bags WHERE owner_id = 'local_player'";
            using var r = bc.ExecuteReader();
            while (r.Read())
            {
                bags.Add(new SleepingBagInfo
                {
                    Id = r.GetString(0),
                    OwnerId = r.GetString(1),
                    Name = r.GetString(2),
                    X = r.GetFloat(3),
                    Y = r.GetFloat(4),
                    Z = r.GetFloat(5),
                });
            }
        }
        return loadedPlayer;
    }

    public void WipeActiveWorld()
    {
        if (string.IsNullOrEmpty(_activeWorldDbPath) || !File.Exists(_activeWorldDbPath)) return;
        using var conn = new SqliteConnection($"Data Source={_activeWorldDbPath}");
        conn.Open();
        EnsureWorldSchema(conn);
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM players; DELETE FROM structures; DELETE FROM sleeping_bags; DELETE FROM containers; DELETE FROM corpses; DELETE FROM world_drops;";
        cmd.ExecuteNonQuery();
    }
}
