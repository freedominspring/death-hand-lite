using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Web.Script.Serialization;

namespace DeadSignalNative
{
    internal sealed class NativeContent
    {
        public int MapW;
        public int MapH;
        public string MapId = "bunker";
        public string StartRoomId = "core";
        public string StartRoomName = "Operations Core";
        public double PlayerStartX = 25.0;
        public double PlayerStartY = 18.0;
        public double PlayerStartAngle = -Math.PI / 2.0;
        public string WaveLabel = "Wave";
        public string EnemyName = "zombie";
        public int ZombieVariantRows;
        public Dictionary<int, int> ZombieVariantRowOverrides = new Dictionary<int, int>();
        public int[,] BaseMap = new int[0, 0];
        public int[,] ArenaWallArt;
        public int[,] ArenaFloorArt;
        public double[,] ArenaWallHeights;
        public bool HasAuthoredDeathmatchSpawns;
        public readonly List<PointF> ArenaSites = new List<PointF>(2);
        public Color ArenaSkyTop, ArenaSkyBottom;
        public List<RoomDef> Rooms = new List<RoomDef>();
        public List<DoorDef> Doors = new List<DoorDef>();
        public List<SpawnDef> Spawns = new List<SpawnDef>();
        public List<WeaponDef> Weapons = new List<WeaponDef>();
        public Dictionary<string, PropVisualDef> PropVisuals = new Dictionary<string, PropVisualDef>();
        public List<PropDef> Props = new List<PropDef>();
        public List<WallBuyDef> WallBuys = new List<WallBuyDef>();
        public List<PerkDef> Perks = new List<PerkDef>();
        public List<TrapDef> Traps = new List<TrapDef>();
        public List<SpawnHoleDef> SpawnHoles = new List<SpawnHoleDef>();
        public List<ZombieCategoryDef> Zombies = new List<ZombieCategoryDef>();
        public Dictionary<string, PickupVisualDef> PickupVisuals = new Dictionary<string, PickupVisualDef>();
        public List<ThrowableDef> Throwables = new List<ThrowableDef>();
        public Dictionary<string, int> Tex = new Dictionary<string, int>();
        public List<WeaponSpriteDef> WeaponSprites = new List<WeaponSpriteDef>();
        public List<List<RecoilPointDef>> RecoilPatterns = new List<List<RecoilPointDef>>();
        public List<WeaponSwayDef> WeaponSway = new List<WeaponSwayDef>();
        public List<CharacterDef> Characters = new List<CharacterDef>();
        public Dictionary<string, WallWindowChamberDef> WallWindowChambers = new Dictionary<string, WallWindowChamberDef>();
        public List<WallWindowDef> WallWindows = new List<WallWindowDef>();
        public List<CorpseSpriteDef> CorpseSprites = new List<CorpseSpriteDef>();
        public BoxDef MysteryBox = new BoxDef();
        public BoxDef AmmoBox = new BoxDef { X = 25.8, Y = 18.4, Angle = 0.18, W = 0.88, L = 0.68, H = 0.52, Cost = 900 };
        public PointF PowerSwitch = new PointF(24.2f, 31.8f);
        public int LevelMax = 100;
        public double XpPerScore = 0.5;
        public int[] LevelXpTable = BuildDefaultLevelXpTable(100);
        public QuickReloadPerkDef QuickReloadPerk = new QuickReloadPerkDef();
        public Dictionary<string, string> Assets = new Dictionary<string, string>();

        public static NativeContent Load(string mapId = "bunker")
        {
            LiteArena arena = LiteArenaPack.Find(mapId);
            string fileName = string.Equals(mapId, "colditz", StringComparison.OrdinalIgnoreCase) ? "dead_signal_content_colditz.json" : "dead_signal_content.json";
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "content", fileName);
            if (!File.Exists(path) && !string.Equals(fileName, "dead_signal_content.json", StringComparison.OrdinalIgnoreCase))
            {
                path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "content", "dead_signal_content.json");
            }
            if (!File.Exists(path)) return Fallback();

            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = int.MaxValue;
            Dictionary<string, object> root = serializer.DeserializeObject(File.ReadAllText(path)) as Dictionary<string, object>;
            if (root == null) return Fallback();

            NativeContent content = new NativeContent();
            content.MapW = Int(root, "mapW", 0);
            content.MapH = Int(root, "mapH", 0);
            content.ReadMapMetadata(root);
            content.ReadConstants(root);
            content.ReadTex(root);
            content.ReadMap(root);
            content.ReadRooms(root);
            content.ReadDoors(root);
            content.ReadSpawns(root);
            content.ReadWeapons(root);
            content.ReadWeaponPresentation(root);
            content.ReadPropVisuals(root);
            content.ReadProps(root);
            content.ReadWallBuys(root);
            content.ReadPerks(root);
            content.ReadTraps(root);
            content.ReadSpawnHoles(root);
            content.ReadZombies(root);
            content.ReadPickups(root);
            content.ReadThrowables(root);
            content.ReadCharacters(root);
            content.ReadWallWindows(root);
            content.ReadCorpseSprites(root);
            content.ReadMysteryBox(root);
            content.ReadAssets(root);
            LiteArenaPack.RegisterPreviewArt(content);
            if (fileName == "dead_signal_content.json") Beacon70.Install(content, arena == null);
            if (arena != null) LiteArenaPack.Install(content, arena, AppDomain.CurrentDomain.BaseDirectory);
            return content.MapW > 0 && content.MapH > 0 && content.Rooms.Count > 0 ? content : Fallback();
        }

        private void ReadMapMetadata(Dictionary<string, object> root)
        {
            MapId = Str(root, "mapId", "bunker");
            StartRoomId = Str(root, "startRoomId", "core");
            StartRoomName = Str(root, "startRoomName", "Operations Core");
            Dictionary<string, object> start = Obj(root, "playerStart");
            PlayerStartX = Dbl(start, "x", 25.0);
            PlayerStartY = Dbl(start, "y", 18.0);
            PlayerStartAngle = Dbl(start, "angle", -Math.PI / 2.0);
            WaveLabel = Str(root, "waveLabel", "Wave");
            EnemyName = Str(root, "enemyName", "zombie");
        }

        private void ReadConstants(Dictionary<string, object> root)
        {
            ZombieVariantRows = Math.Max(0, Math.Min(8, Int(root, "zombieVariantRows", 0)));
            LevelMax = Math.Max(1, Int(root, "LEVEL_MAX", 100));
            XpPerScore = Dbl(root, "XP_PER_SCORE", 0.5);
            object[] table = Array(root, "LEVEL_XP_TABLE");
            if (table.Length > 0)
            {
                LevelXpTable = new int[Math.Max(LevelMax, table.Length)];
                for (int i = 0; i < LevelXpTable.Length; i++)
                {
                    LevelXpTable[i] = i < table.Length ? ToInt(table[i], 0) : LevelXpTable[Math.Max(0, i - 1)];
                }
            }
            else
            {
                LevelXpTable = BuildDefaultLevelXpTable(LevelMax);
            }
            if (LiteOffline.Enabled && LevelMax == 100 && LevelXpTable.Length == 100)
            {
                int step = Math.Max(1, LevelXpTable[99] - LevelXpTable[98]);
                System.Array.Resize(ref LevelXpTable, 105);
                for (int i = 100; i < 105; i++)
                    LevelXpTable[i] = LevelXpTable[i - 1] + step + step * (i - 99) / 20;
                LevelMax = LevelXpTable.Length;
            }

            Dictionary<string, object> quick = Obj(root, "QUICK_RELOAD_PERK");
            QuickReloadPerk = new QuickReloadPerkDef
            {
                Key = Str(quick, "key", "quickReload"),
                Label = Str(quick, "label", "Quick Reload"),
                Cost = Int(quick, "cost", 2000),
                ReloadMultiplier = Dbl(quick, "reloadMultiplier", 0.68)
            };
        }

        private void ReadTex(Dictionary<string, object> root)
        {
            Dictionary<string, object> tex = Obj(root, "TEX");
            foreach (KeyValuePair<string, object> pair in tex)
            {
                Tex[pair.Key] = ToInt(pair.Value, 0);
            }
        }

        private void ReadMap(Dictionary<string, object> root)
        {
            object[] rows = Array(root, "baseMap");
            if (rows.Length == 0) return;
            MapH = rows.Length;
            MapW = ((object[])rows[0]).Length;
            BaseMap = new int[MapW, MapH];
            for (int y = 0; y < MapH; y++)
            {
                object[] cols = rows[y] as object[] ?? new object[0];
                for (int x = 0; x < MapW && x < cols.Length; x++)
                {
                    BaseMap[x, y] = ToInt(cols[x], 1);
                }
            }
        }

        private void ReadRooms(Dictionary<string, object> root)
        {
            foreach (Dictionary<string, object> item in ObjectArray(root, "roomDefs"))
            {
                Rooms.Add(new RoomDef
                {
                    Id = Str(item, "id", "room"),
                    Name = Str(item, "name", "Room"),
                    X = Int(item, "x", 0),
                    Y = Int(item, "y", 0),
                    W = Int(item, "w", 1),
                    H = Int(item, "h", 1),
                    WallTex = Int(item, "wallTex", 0),
                    FloorTex = Int(item, "floorTex", 12),
                    FloorNightTex = Int(item, "floorNightTex", Int(item, "floorTex", 12)),
                    FloorA = ColorFrom(Str(item, "floorA", "#171512")),
                    FloorB = ColorFrom(Str(item, "floorB", "#050505")),
                    CeilA = ColorFrom(Str(item, "ceilA", "#151923")),
                    CeilB = ColorFrom(Str(item, "ceilB", "#090909")),
                    Exterior = Bool(item, "exterior", false)
                });
            }
        }

        private void ReadDoors(Dictionary<string, object> root)
        {
            foreach (Dictionary<string, object> item in ObjectArray(root, "doors"))
            {
                Doors.Add(new DoorDef
                {
                    X = Int(item, "x", 0),
                    Y = Int(item, "y", 0),
                    W = Int(item, "w", 1),
                    H = Int(item, "h", 1),
                    Cost = Int(item, "cost", 0),
                    Name = Str(item, "name", "Door"),
                    Unlocks = Str(item, "unlocks", "")
                });
            }
        }

        private void ReadSpawns(Dictionary<string, object> root)
        {
            foreach (Dictionary<string, object> item in ObjectArray(root, "spawns"))
            {
                Spawns.Add(new SpawnDef
                {
                    X = Dbl(item, "x", 1),
                    Y = Dbl(item, "y", 1),
                    Room = Str(item, "room", "core")
                });
            }
        }

        private void ReadWeapons(Dictionary<string, object> root)
        {
            foreach (Dictionary<string, object> item in ObjectArray(root, "weapons"))
            {
                Weapons.Add(new WeaponDef
                {
                    Id = Str(item, "id", Str(item, "name", "weapon")),
                    Role = Str(item, "role", ""),
                    Sound = Str(item, "sound", ""),
                    Name = Str(item, "name", "Weapon"),
                    Damage = Dbl(item, "damage", 20),
                    MagSize = Int(item, "magSize", 10),
                    Ammo = Int(item, "ammo", 10),
                    Reserve = Int(item, "reserve", 40),
                    FireRate = Dbl(item, "fireRate", 0.2),
                    Reload = Dbl(item, "reload", 1.2),
                    Spread = Dbl(item, "spread", 0.04),
                    Pellets = Int(item, "pellets", 1),
                    Owned = Bool(item, "owned", false),
                    BuyCost = Int(item, "buyCost", 0),
                    AmmoCost = Int(item, "ammoCost", 500),
                    WallLabel = Str(item, "wallLabel", Str(item, "name", "Weapon")),
                    ViewKick = Dbl(item, "viewKick", double.NaN),
                    RecoilReturn = Dbl(item, "recoilReturn", double.NaN),
                    RecoilDelay = Dbl(item, "recoilDelay", double.NaN),
                    RecoilSpeed = Dbl(item, "recoilSpeed", double.NaN),
                    RecoilHold = Dbl(item, "recoilHold", double.NaN),
                    RecoilRecover = Dbl(item, "recoilRecover", double.NaN),
                    KickRecover = Dbl(item, "kickRecover", double.NaN),
                    Shake = Dbl(item, "shake", double.NaN),
                    Bloom = Dbl(item, "bloom", double.NaN),
                    AdsSpread = Dbl(item, "adsSpread", double.NaN),
                    Falloff = Dbl(item, "falloff", double.NaN),
                    MinFalloff = Dbl(item, "minFalloff", double.NaN),
                    HeadMult = Dbl(item, "headMult", double.NaN),
                    ArmorMult = Dbl(item, "armorMult", double.NaN),
                    LimbMult = Dbl(item, "limbMult", double.NaN),
                    ReloadCommit = Dbl(item, "reloadCommit", double.NaN),
                    ReloadAction = Str(item, "reloadAction", "")
                });
            }
        }

        private void ReadWeaponPresentation(Dictionary<string, object> root)
        {
            foreach (Dictionary<string, object> item in ObjectArray(root, "weaponSprites"))
            {
                WeaponSprites.Add(new WeaponSpriteDef
                {
                    Width = Dbl(item, "width", 380),
                    XOffset = Dbl(item, "xOffset", 0),
                    YLift = Dbl(item, "yLift", 360),
                    Recoil = Dbl(item, "recoil", 24),
                    FlashX = Dbl(item, "flashX", 0.6),
                    FlashY = Dbl(item, "flashY", 0.42),
                    FlashR = Dbl(item, "flashR", 24),
                    AdsWidth = Dbl(item, "adsWidth", 430),
                    AdsLift = Dbl(item, "adsLift", 360),
                    AdsCrop = Dbl(item, "adsCrop", 555),
                    AdsFlashX = Dbl(item, "adsFlashX", 0.5),
                    AdsFlashY = Dbl(item, "adsFlashY", 0.48),
                    AdsFlashR = Dbl(item, "adsFlashR", 18)
                });
            }

            object[] patterns = Array(root, "recoilPatterns");
            for (int i = 0; i < patterns.Length; i++)
            {
                List<RecoilPointDef> points = new List<RecoilPointDef>();
                object[] entries = patterns[i] as object[] ?? new object[0];
                for (int j = 0; j < entries.Length; j++)
                {
                    Dictionary<string, object> item = entries[j] as Dictionary<string, object>;
                    if (item == null) continue;
                    points.Add(new RecoilPointDef
                    {
                        X = Dbl(item, "x", 0),
                        Y = Dbl(item, "y", 8)
                    });
                }
                RecoilPatterns.Add(points);
            }

            foreach (Dictionary<string, object> item in ObjectArray(root, "weaponSway"))
            {
                WeaponSway.Add(new WeaponSwayDef
                {
                    X = Dbl(item, "x", 4),
                    Y = Dbl(item, "y", 2.5),
                    Angle = Dbl(item, "angle", 0.012),
                    Speed = Dbl(item, "speed", 1)
                });
            }
        }

        private void ReadPropVisuals(Dictionary<string, object> root)
        {
            Dictionary<string, object> visuals = Obj(root, "environmentPropVisuals");
            foreach (KeyValuePair<string, object> pair in visuals)
            {
                Dictionary<string, object> item = pair.Value as Dictionary<string, object>;
                if (item == null) continue;
                PropVisuals[pair.Key] = new PropVisualDef
                {
                    Key = pair.Key,
                    Frame = Int(item, "frame", 0),
                    CrackedFrame = Int(item, "crackedFrame", -1),
                    Color = ColorFrom(Str(item, "color", "#e0c080")),
                    Height = Dbl(item, "height", 0.6),
                    Aspect = Dbl(item, "aspect", 1.0),
                    SolidRadius = Dbl(item, "solidRadius", 0),
                    HitRadius = Dbl(item, "hitRadius", 0.34),
                    MaxHp = Int(item, "maxHp", 0),
                    Flat = Bool(item, "flat", false),
                    FloorAnchored = Bool(item, "floorAnchored", false),
                    FootprintW = Dbl(item, "footprintW", 0),
                    FootprintL = Dbl(item, "footprintL", 0),
                    Explosive = Bool(item, "explosive", false),
                    BlastRadius = Dbl(item, "blastRadius", 0),
                    BlastDamage = Dbl(item, "blastDamage", 0),
                    ShootThrough = Bool(item, "shootThrough", false),
                    Jumpable = Bool(item, "jumpable", false),
                    JumpClearZ = Dbl(item, "jumpClearZ", 0.35),
                    Glass = Bool(item, "glass", false),
                    BrokenProp = Str(item, "brokenProp", "")
                };
            }
        }

        private void ReadProps(Dictionary<string, object> root)
        {
            foreach (Dictionary<string, object> item in ObjectArray(root, "environmentProps"))
            {
                Props.Add(new PropDef
                {
                    X = Dbl(item, "x", 0),
                    Y = Dbl(item, "y", 0),
                    Key = Str(item, "prop", "crate"),
                    Room = Str(item, "room", "core"),
                    Angle = Dbl(item, "angle", 0),
                    Scale = Dbl(item, "scale", 1),
                    MaxHp = Int(item, "maxHp", 0)
                });
            }
        }

        private void ReadWallBuys(Dictionary<string, object> root)
        {
            foreach (Dictionary<string, object> item in ObjectArray(root, "wallBuys"))
            {
                WallBuys.Add(new WallBuyDef
                {
                    X = Dbl(item, "x", 0),
                    Y = Dbl(item, "y", 0),
                    CellX = Int(item, "cellX", 0),
                    CellY = Int(item, "cellY", 0),
                    Side = Int(item, "side", 0),
                    Face = Str(item, "face", ""),
                    OffsetMin = Dbl(item, "offsetMin", 0.18),
                    OffsetMax = Dbl(item, "offsetMax", 0.82),
                    Top = Dbl(item, "top", 0.27),
                    Bottom = Dbl(item, "bottom", 0.73),
                    Weapon = Int(item, "weapon", 0)
                });
            }
        }

        private void ReadPerks(Dictionary<string, object> root)
        {
            foreach (Dictionary<string, object> item in ObjectArray(root, "perkMachines"))
            {
                Perks.Add(new PerkDef
                {
                    X = Dbl(item, "x", 0),
                    Y = Dbl(item, "y", 0),
                    Room = Str(item, "room", "core"),
                    Key = Str(item, "perk", "quickReload"),
                    Cost = Int(item, "cost", 2000),
                    Label = Str(item, "label", "Quick Reload"),
                    CellX = Int(item, "cellX", -1),
                    CellY = Int(item, "cellY", -1),
                    Side = Int(item, "side", 0),
                    Face = Str(item, "face", ""),
                    OffsetMin = Dbl(item, "offsetMin", 0.18),
                    OffsetMax = Dbl(item, "offsetMax", 0.82),
                    Top = Dbl(item, "top", 0.23),
                    Bottom = Dbl(item, "bottom", 0.78)
                });
            }
        }

        private void ReadTraps(Dictionary<string, object> root)
        {
            foreach (Dictionary<string, object> item in ObjectArray(root, "traps"))
            {
                Traps.Add(new TrapDef
                {
                    X = Dbl(item, "x", 0),
                    Y = Dbl(item, "y", 0),
                    Room = Str(item, "room", "core"),
                    Cost = Int(item, "cost", 700),
                    Label = Str(item, "label", "Trap")
                });
            }
        }

        private void ReadSpawnHoles(Dictionary<string, object> root)
        {
            foreach (Dictionary<string, object> item in ObjectArray(root, "spawnHoles"))
            {
                SpawnHoles.Add(new SpawnHoleDef
                {
                    X = Dbl(item, "x", 0),
                    Y = Dbl(item, "y", 0),
                    Room = Str(item, "room", "core"),
                    Hp = Dbl(item, "hp", 50),
                    InitialHp = Dbl(item, "initialHp", 50),
                    MaxHp = Dbl(item, "maxHp", 100),
                    Label = Str(item, "label", "Breach"),
                    SpawnIndex = Int(item, "spawnIndex", 0)
                });
            }
        }

        private void ReadZombies(Dictionary<string, object> root)
        {
            foreach (Dictionary<string, object> item in ObjectArray(root, "zombieCategories"))
            {
                int rows = Math.Max(0, Math.Min(8, Int(item, "variantRows", 0)));
                if (rows > 0) ZombieVariantRowOverrides[Int(item, "frame", 0)] = rows;
                Zombies.Add(new ZombieCategoryDef
                {
                    Key = Str(item, "key", "rotter"),
                    Name = Str(item, "name", "Rotter"),
                    Frame = Int(item, "frame", 0),
                    MinWave = Int(item, "minWave", 1),
                    Ramp = Dbl(item, "ramp", 1),
                    Weight = Dbl(item, "weight", 1),
                    GrowthWeight = Dbl(item, "growthWeight", 0),
                    Rare = Bool(item, "rare", false),
                    RareChance = Dbl(item, "rareChance", 0),
                    RareChanceGrowth = Dbl(item, "rareChanceGrowth", 0),
                    MaxRareChance = Dbl(item, "maxRareChance", 0),
                    Hp = Dbl(item, "hp", 60),
                    HpGrowth = Dbl(item, "hpGrowth", 8),
                    LateHp = Dbl(item, "lateHp", 3),
                    Speed = Dbl(item, "speed", 0.7),
                    SpeedGrowth = Dbl(item, "speedGrowth", 0.02),
                    Damage = Dbl(item, "damage", 8),
                    DamageEvery = Dbl(item, "damageEvery", 6),
                    Radius = Dbl(item, "radius", 0.25),
                    Size = Dbl(item, "size", 0.9),
                    Flank = Dbl(item, "flank", 0.04),
                    Avoid = Dbl(item, "avoid", 1.1),
                    Reward = Int(item, "reward", 100),
                    Points = Int(item, "points", 70),
                    Accent = ColorFrom(Str(item, "accent", "#9ee45b"))
                });
            }
        }

        private void ReadPickups(Dictionary<string, object> root)
        {
            Dictionary<string, object> visuals = Obj(root, "pickupVisuals");
            foreach (KeyValuePair<string, object> pair in visuals)
            {
                Dictionary<string, object> item = pair.Value as Dictionary<string, object>;
                if (item == null) continue;
                PickupVisuals[pair.Key] = new PickupVisualDef
                {
                    Key = pair.Key,
                    Frame = Int(item, "frame", 0),
                    Sheet = Str(item, "sheet", "pickup"),
                    Color = ColorFrom(Str(item, "color", "#ffffff")),
                    Scale = Dbl(item, "scale", 1)
                };
            }
        }

        private void ReadThrowables(Dictionary<string, object> root)
        {
            foreach (Dictionary<string, object> item in ObjectArray(root, "throwableTypes"))
            {
                Throwables.Add(new ThrowableDef
                {
                    Key = Str(item, "key", "grenade"),
                    Label = Str(item, "label", "Grenade"),
                    Max = Int(item, "max", 3),
                    Speed = Dbl(item, "speed", 7),
                    Fuse = Dbl(item, "fuse", 0.8),
                    Radius = Dbl(item, "radius", 2),
                    Damage = Dbl(item, "damage", 100),
                    Duration = Dbl(item, "duration", 0),
                    Color = ColorFrom(Str(item, "color", "#9ed36f"))
                });
            }
        }

        private void ReadCharacters(Dictionary<string, object> root)
        {
            foreach (Dictionary<string, object> item in ObjectArray(root, "characters"))
            {
                Characters.Add(new CharacterDef
                {
                    Name = Str(item, "name", "Survivor"),
                    Row = Int(item, "row", Characters.Count)
                });
            }
        }

        private void ReadWallWindows(Dictionary<string, object> root)
        {
            Dictionary<string, object> chambers = Obj(root, "wallWindowChambers");
            foreach (KeyValuePair<string, object> pair in chambers)
            {
                Dictionary<string, object> item = pair.Value as Dictionary<string, object>;
                if (item == null) continue;
                WallWindowChambers[pair.Key] = ReadWindowChamber(item);
            }

            foreach (Dictionary<string, object> item in ObjectArray(root, "wallWindows"))
            {
                WallWindowChamberDef chamber = null;
                Dictionary<string, object> chamberObj = Obj(item, "chamber");
                if (chamberObj.Count > 0)
                {
                    chamber = ReadWindowChamber(chamberObj);
                }
                string room = Str(item, "room", "core");
                if (chamber == null)
                {
                    WallWindowChambers.TryGetValue(room, out chamber);
                }
                if (chamber == null)
                {
                    WallWindowChambers.TryGetValue("core", out chamber);
                }
                WallWindows.Add(new WallWindowDef
                {
                    Id = Int(item, "id", WallWindows.Count),
                    CellX = Int(item, "cellX", 0),
                    CellY = Int(item, "cellY", 0),
                    Side = Int(item, "side", 0),
                    OffsetMin = Dbl(item, "offsetMin", 0.15),
                    OffsetMax = Dbl(item, "offsetMax", 0.85),
                    Room = room,
                    Prop = Str(item, "prop", "glassWindow"),
                    BaseProp = Str(item, "baseProp", Str(item, "prop", "glassWindow")),
                    X = Dbl(item, "x", 0),
                    Y = Dbl(item, "y", 0),
                    MaxHp = Dbl(item, "maxHp", 34),
                    Hp = Dbl(item, "hp", Dbl(item, "maxHp", 34)),
                    Broken = Bool(item, "broken", false),
                    Hurt = Dbl(item, "hurt", 0),
                    Chamber = chamber ?? new WallWindowChamberDef()
                });
            }
        }

        private WallWindowChamberDef ReadWindowChamber(Dictionary<string, object> item)
        {
            return new WallWindowChamberDef
            {
                Ceil = ColorFrom(Str(item, "ceil", "#28313a")),
                Back = ColorFrom(Str(item, "back", "#12191f")),
                Floor = ColorFrom(Str(item, "floor", "#070b0d")),
                Side = ColorFrom(Str(item, "side", "#050709")),
                Accent = ColorFrom(Str(item, "accent", "#8affd3")),
                Detail = Str(item, "detail", "")
            };
        }

        private void ReadCorpseSprites(Dictionary<string, object> root)
        {
            foreach (Dictionary<string, object> item in ObjectArray(root, "corpseSprites"))
            {
                Dictionary<string, object> source = Obj(item, "source");
                CorpseSprites.Add(new CorpseSpriteDef
                {
                    Source = new Rectangle(
                        Int(source, "x", 0),
                        Int(source, "y", 0),
                        Int(source, "w", 1),
                        Int(source, "h", 1)),
                    Width = Dbl(item, "width", 0.72),
                    Length = Dbl(item, "length", 1.16)
                });
            }
        }

        private void ReadMysteryBox(Dictionary<string, object> root)
        {
            Dictionary<string, object> item = Obj(root, "mysteryBox");
            MysteryBox.X = Dbl(item, "x", 42.1);
            MysteryBox.Y = Dbl(item, "y", 32.3);
            MysteryBox.W = Dbl(item, "w", 0.92);
            MysteryBox.L = Dbl(item, "l", 0.72);
            MysteryBox.H = Dbl(item, "h", 0.68);
            MysteryBox.Angle = Dbl(item, "angle", -0.22);
            MysteryBox.Cost = Int(item, "cost", 950);
            Dictionary<string, object> ammo = Obj(root, "ammoBox");
            AmmoBox.X = Dbl(ammo, "x", 25.8);
            AmmoBox.Y = Dbl(ammo, "y", 18.4);
            AmmoBox.W = Dbl(ammo, "w", 0.88);
            AmmoBox.L = Dbl(ammo, "l", 0.68);
            AmmoBox.H = Dbl(ammo, "h", 0.52);
            AmmoBox.Angle = Dbl(ammo, "angle", 0.18);
            AmmoBox.Cost = Int(ammo, "cost", 900);
            Dictionary<string, object> power = Obj(root, "powerSwitch");
            PowerSwitch = new PointF((float)Dbl(power, "x", 24.2), (float)Dbl(power, "y", 31.8));
        }

        private void ReadAssets(Dictionary<string, object> root)
        {
            Dictionary<string, object> assets = Obj(root, "assets");
            foreach (KeyValuePair<string, object> pair in assets)
            {
                Assets[pair.Key] = Convert.ToString(pair.Value, CultureInfo.InvariantCulture) ?? "";
            }
        }

        public RoomDef RoomAt(double x, double y)
        {
            for (int i = 0; i < Rooms.Count; i++)
            {
                RoomDef room = Rooms[i];
                if (x >= room.X && x < room.X + room.W && y >= room.Y && y < room.Y + room.H) return room;
            }
            return Rooms.Count > 0 ? Rooms[0] : new RoomDef { Id = "core", Name = "Operations Core" };
        }

        public bool IsInside(int x, int y)
        {
            return x >= 0 && y >= 0 && x < MapW && y < MapH;
        }

        private static NativeContent Fallback()
        {
            NativeContent content = new NativeContent();
            content.MapW = 20;
            content.MapH = 16;
            content.BaseMap = new int[20, 16];
            for (int y = 0; y < 16; y++)
            {
                for (int x = 0; x < 20; x++)
                {
                    content.BaseMap[x, y] = x == 0 || y == 0 || x == 19 || y == 15 ? 1 : 0;
                }
            }
            content.Rooms.Add(new RoomDef { Id = "core", Name = "Operations Core", X = 0, Y = 0, W = 20, H = 16, FloorA = Color.FromArgb(23, 21, 18), FloorB = Color.Black, CeilA = Color.FromArgb(21, 25, 35), CeilB = Color.Black });
            content.Spawns.Add(new SpawnDef { X = 17.5, Y = 2.5, Room = "core" });
            content.Weapons.Add(new WeaponDef { Id = "bunker_pistol", Role = "pistol", Sound = "pistol", Name = "Pistol", Damage = 28, MagSize = 12, Ammo = 12, Reserve = 96, FireRate = 0.18, Reload = 0.92, Spread = 0.016, Pellets = 1, Owned = true });
            content.WeaponSprites.Add(new WeaponSpriteDef());
            content.WeaponSway.Add(new WeaponSwayDef());
            content.RecoilPatterns.Add(new List<RecoilPointDef> { new RecoilPointDef { X = 0, Y = 8 } });
            content.Characters.Add(new CharacterDef { Name = "Bunker Guard", Row = 0 });
            content.CorpseSprites.Add(new CorpseSpriteDef { Source = new Rectangle(0, 0, 1, 1), Width = 0.72, Length = 1.16 });
            content.Zombies.Add(new ZombieCategoryDef { Key = "rotter", Name = "Rotter", Frame = 0, MinWave = 1, Weight = 1, Hp = 62, HpGrowth = 8, Speed = 0.7, SpeedGrowth = 0.02, Damage = 8, Radius = 0.25, Size = 0.88, Reward = 100, Points = 70, Accent = Color.FromArgb(158, 228, 91) });
            return content;
        }

        public WeaponSpriteDef WeaponSpriteFor(int index)
        {
            if (WeaponSprites.Count == 0) return new WeaponSpriteDef();
            return WeaponSprites[Math.Max(0, Math.Min(WeaponSprites.Count - 1, index))];
        }

        public WeaponSwayDef WeaponSwayFor(int index)
        {
            if (WeaponSway.Count == 0) return new WeaponSwayDef();
            return WeaponSway[Math.Max(0, Math.Min(WeaponSway.Count - 1, index))];
        }

        public RecoilPointDef RecoilPointFor(int index, int step)
        {
            if (RecoilPatterns.Count == 0) return new RecoilPointDef { X = 0, Y = 8 };
            List<RecoilPointDef> pattern = RecoilPatterns[Math.Max(0, Math.Min(RecoilPatterns.Count - 1, index))];
            if (pattern.Count == 0) return new RecoilPointDef { X = 0, Y = 8 };
            return pattern[Math.Abs(step) % pattern.Count];
        }

        public CharacterDef CharacterFor(int index)
        {
            if (Characters.Count == 0) return new CharacterDef { Name = "Survivor", Row = 0 };
            return Characters[Math.Max(0, Math.Min(Characters.Count - 1, index))];
        }

        public CorpseSpriteDef CorpseSpriteFor(int index)
        {
            if (CorpseSprites.Count == 0) return new CorpseSpriteDef { Source = new Rectangle(0, 0, 1, 1), Width = 0.72, Length = 1.16 };
            return CorpseSprites[Math.Abs(index) % CorpseSprites.Count];
        }

        public int CharacterCount
        {
            get { return Math.Max(1, Characters.Count); }
        }

        public double QuickReloadMultiplier
        {
            get { return Clamp(QuickReloadPerk.ReloadMultiplier, 0.25, 1.0); }
        }

        public static string FindWorkspaceRoot()
        {
            return AppDomain.CurrentDomain.BaseDirectory;
        }

        private static int[] BuildDefaultLevelXpTable(int levelMax)
        {
            int max = Math.Max(1, levelMax);
            int[] table = new int[max];
            int total = 0;
            table[0] = 0;
            for (int level = 1; level < max; level++)
            {
                int need = (int)Math.Round((520 + level * 72 + level * level * 4.5) * 2.0);
                total += need;
                table[level] = total;
            }
            return table;
        }

        private static double Clamp(double value, double min, double max)
        {
            return Math.Max(min, Math.Min(max, value));
        }

        internal static Color ColorFrom(string hex)
        {
            if (string.IsNullOrWhiteSpace(hex)) return Color.White;
            string clean = hex.Trim();
            if (clean.StartsWith("#", StringComparison.Ordinal)) clean = clean.Substring(1);
            if (clean.Length == 3)
            {
                clean = new string(new[] { clean[0], clean[0], clean[1], clean[1], clean[2], clean[2] });
            }
            int value;
            if (!int.TryParse(clean, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value)) return Color.White;
            return Color.FromArgb((value >> 16) & 255, (value >> 8) & 255, value & 255);
        }

        private static Dictionary<string, object> Obj(Dictionary<string, object> source, string key)
        {
            object value;
            if (!source.TryGetValue(key, out value) || value == null) return new Dictionary<string, object>();
            return value as Dictionary<string, object> ?? new Dictionary<string, object>();
        }

        private static object[] Array(Dictionary<string, object> source, string key)
        {
            object value;
            if (!source.TryGetValue(key, out value) || value == null) return new object[0];
            return value as object[] ?? new object[0];
        }

        private static IEnumerable<Dictionary<string, object>> ObjectArray(Dictionary<string, object> source, string key)
        {
            object[] values = Array(source, key);
            for (int i = 0; i < values.Length; i++)
            {
                Dictionary<string, object> item = values[i] as Dictionary<string, object>;
                if (item != null) yield return item;
            }
        }

        private static string Str(Dictionary<string, object> source, string key, string fallback)
        {
            object value;
            if (!source.TryGetValue(key, out value) || value == null) return fallback;
            return Convert.ToString(value, CultureInfo.InvariantCulture) ?? fallback;
        }

        private static int Int(Dictionary<string, object> source, string key, int fallback)
        {
            object value;
            if (!source.TryGetValue(key, out value) || value == null) return fallback;
            return ToInt(value, fallback);
        }

        private static int ToInt(object value, int fallback)
        {
            try { return Convert.ToInt32(value, CultureInfo.InvariantCulture); }
            catch { return fallback; }
        }

        private static double Dbl(Dictionary<string, object> source, string key, double fallback)
        {
            object value;
            if (!source.TryGetValue(key, out value) || value == null) return fallback;
            try { return Convert.ToDouble(value, CultureInfo.InvariantCulture); }
            catch { return fallback; }
        }

        private static bool Bool(Dictionary<string, object> source, string key, bool fallback)
        {
            object value;
            if (!source.TryGetValue(key, out value) || value == null) return fallback;
            try { return Convert.ToBoolean(value, CultureInfo.InvariantCulture); }
            catch { return fallback; }
        }
    }

    internal sealed class RoomDef
    {
        public string Id = "";
        public string Name = "";
        public int X;
        public int Y;
        public int W;
        public int H;
        public int WallTex;
        public int FloorTex;
        public int FloorNightTex;
        public Color FloorA = Color.Black;
        public Color FloorB = Color.Black;
        public Color CeilA = Color.Black;
        public Color CeilB = Color.Black;
        public bool Exterior;
    }

    internal sealed class DoorDef { public int X; public int Y; public int W = 1; public int H = 1; public int Cost; public string Name = ""; public string Unlocks = ""; }
    internal sealed class SpawnDef { public double X; public double Y; public string Room = "core"; }
    internal sealed class WeaponDef
    {
        public string Id = "";
        public string Role = "";
        public string Sound = "";
        public string Name = "";
        public int MagSize;
        public int Ammo;
        public int Reserve;
        public double Damage;
        public double FireRate;
        public double Reload;
        public double Spread;
        public int Pellets;
        public bool Owned;
        public int BuyCost;
        public int AmmoCost;
        public string WallLabel = "";
        public double ViewKick = double.NaN;
        public double RecoilReturn = double.NaN;
        public double RecoilDelay = double.NaN;
        public double RecoilSpeed = double.NaN;
        public double RecoilHold = double.NaN;
        public double RecoilRecover = double.NaN;
        public double KickRecover = double.NaN;
        public double Shake = double.NaN;
        public double Bloom = double.NaN;
        public double AdsSpread = double.NaN;
        public double Falloff = double.NaN;
        public double MinFalloff = double.NaN;
        public double HeadMult = double.NaN;
        public double ArmorMult = double.NaN;
        public double LimbMult = double.NaN;
        public double ReloadCommit = double.NaN;
        public string ReloadAction = "";
    }
    internal sealed class PropDef { public double X; public double Y; public string Key = ""; public string Room = ""; public double Angle; public double Scale = 1; public int MaxHp; }
    internal sealed class PropVisualDef { public string Key = ""; public int Frame; public int CrackedFrame = -1; public Color Color = Color.White; public double Height = 0.6; public double Aspect = 1; public double SolidRadius; public double HitRadius = 0.34; public int MaxHp; public bool Flat; public bool FloorAnchored; public double FootprintW; public double FootprintL; public bool Explosive; public double BlastRadius; public double BlastDamage; public bool ShootThrough; public bool Jumpable; public double JumpClearZ = 0.35; public bool Glass; public string BrokenProp = ""; }
    internal sealed class WallBuyDef { public double X; public double Y; public int CellX; public int CellY; public int Side; public string Face = ""; public double OffsetMin = 0.18; public double OffsetMax = 0.82; public double Top = 0.27; public double Bottom = 0.73; public int Weapon; }
    internal sealed class PerkDef { public double X; public double Y; public string Room = ""; public string Key = ""; public int Cost; public string Label = ""; public int CellX = -1; public int CellY = -1; public int Side; public string Face = ""; public double OffsetMin = 0.18; public double OffsetMax = 0.82; public double Top = 0.23; public double Bottom = 0.78; }
    internal sealed class TrapDef { public double X; public double Y; public string Room = ""; public int Cost; public string Label = ""; }
    internal sealed class SpawnHoleDef { public double X; public double Y; public string Room = ""; public double Hp; public double InitialHp; public double MaxHp = 100; public int SpawnIndex; public string Label = ""; }
    internal sealed class ZombieCategoryDef { public string Key = ""; public string Name = ""; public int Frame; public int MinWave = 1; public double Ramp = 1; public double Weight = 1; public double GrowthWeight; public bool Rare; public double RareChance; public double RareChanceGrowth; public double MaxRareChance; public double Hp = 60; public double HpGrowth = 8; public double LateHp; public double Speed = 0.7; public double SpeedGrowth = 0.02; public double Damage = 8; public double DamageEvery = 6; public double Radius = 0.25; public double Size = 0.9; public double Flank = 0.04; public double Avoid = 1.1; public int Reward = 100; public int Points = 70; public Color Accent = Color.White; }
    internal sealed class PickupVisualDef { public string Key = ""; public int Frame; public string Sheet = "pickup"; public Color Color = Color.White; public double Scale = 1; }
    internal sealed class ThrowableDef { public string Key = ""; public string Label = ""; public int Max; public double Speed; public double Fuse; public double Radius; public double Damage; public double Duration; public Color Color = Color.White; }
    internal sealed class WeaponSpriteDef { public double Width = 380; public double XOffset; public double YLift = 360; public double Recoil = 24; public double FlashX = 0.6; public double FlashY = 0.42; public double FlashR = 24; public double AdsWidth = 430; public double AdsLift = 360; public double AdsCrop = 555; public double AdsFlashX = 0.5; public double AdsFlashY = 0.48; public double AdsFlashR = 18; }
    internal sealed class RecoilPointDef { public double X; public double Y = 8; }
    internal sealed class WeaponSwayDef { public double X = 4; public double Y = 2.5; public double Angle = 0.012; public double Speed = 1; }
    internal sealed class CharacterDef { public string Name = "Survivor"; public int Row; }
    internal sealed class WallWindowChamberDef { public Color Ceil = Color.FromArgb(40, 49, 58); public Color Back = Color.FromArgb(18, 25, 31); public Color Floor = Color.FromArgb(7, 11, 13); public Color Side = Color.FromArgb(5, 7, 9); public Color Accent = Color.FromArgb(138, 255, 211); public string Detail = ""; }
    internal sealed class WallWindowDef { public int Id; public int CellX; public int CellY; public int Side; public double OffsetMin = 0.15; public double OffsetMax = 0.85; public string Room = ""; public string Prop = "glassWindow"; public string BaseProp = "glassWindow"; public double X; public double Y; public double MaxHp = 34; public double Hp = 34; public bool Broken; public double Hurt; public WallWindowChamberDef Chamber = new WallWindowChamberDef(); }
    internal sealed class CorpseSpriteDef { public Rectangle Source = new Rectangle(0, 0, 1, 1); public double Width = 0.72; public double Length = 1.16; }
    internal sealed class QuickReloadPerkDef { public string Key = "quickReload"; public string Label = "Quick Reload"; public int Cost = 2000; public double ReloadMultiplier = 0.68; }
    internal sealed class BoxDef { public double X; public double Y; public double Angle = -0.22; public double W = 0.9; public double L = 0.7; public double H = 0.7; public int Cost = 950; }
}
