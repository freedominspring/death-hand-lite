using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Web.Script.Serialization;

namespace DeadSignalNative
{
    internal sealed class DeadSignalFrameScene
    {
        public readonly string BuildName;
        public readonly string CapturedUtc;
        public readonly string MapId;
        public readonly string GameMode;
        public readonly bool Running;
        public readonly bool Paused;
        public readonly bool GameOver;
        public readonly bool SplitScreen;
        public readonly FrameSceneCamera[] Cameras;
        public readonly FrameSceneMap Map;
        public readonly FrameSceneWorld World;
        public readonly FrameSceneSprites Sprites;
        public readonly FrameSceneWeapon[] Weapons;
        public readonly FrameSceneHud Hud;
        public readonly FrameSceneOverlays Overlays;
        public readonly FrameSceneMenu Menu;
        public readonly FrameSceneDetails Details;

        public DeadSignalFrameScene(string buildName, string capturedUtc, string mapId, string gameMode, bool running, bool paused, bool gameOver, bool splitScreen, FrameSceneCamera[] cameras, FrameSceneMap map, FrameSceneWorld world, FrameSceneSprites sprites, FrameSceneWeapon[] weapons, FrameSceneHud hud, FrameSceneOverlays overlays, FrameSceneMenu menu)
            : this(buildName, capturedUtc, mapId, gameMode, running, paused, gameOver, splitScreen, cameras, map, world, sprites, weapons, hud, overlays, menu, FrameSceneDetails.Empty())
        {
        }

        public DeadSignalFrameScene(string buildName, string capturedUtc, string mapId, string gameMode, bool running, bool paused, bool gameOver, bool splitScreen, FrameSceneCamera[] cameras, FrameSceneMap map, FrameSceneWorld world, FrameSceneSprites sprites, FrameSceneWeapon[] weapons, FrameSceneHud hud, FrameSceneOverlays overlays, FrameSceneMenu menu, FrameSceneDetails details)
        {
            BuildName = buildName ?? "";
            CapturedUtc = capturedUtc ?? "";
            MapId = mapId ?? "";
            GameMode = gameMode ?? "";
            Running = running;
            Paused = paused;
            GameOver = gameOver;
            SplitScreen = splitScreen;
            Cameras = cameras ?? new FrameSceneCamera[0];
            Map = map ?? new FrameSceneMap("", 0, 0, 0, 0, 0, 0, 0, 0, "", "");
            World = world ?? new FrameSceneWorld(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, false);
            Sprites = sprites ?? new FrameSceneSprites(0, 0, 0, 0, 0, 0, 0, 0, 0);
            Weapons = weapons ?? new FrameSceneWeapon[0];
            Hud = hud ?? new FrameSceneHud(0, 0, 0, 0, 0, 0, 0, "", "");
            Overlays = overlays ?? new FrameSceneOverlays(false, false, false, false, false, false, false, false, false, "");
            Menu = menu ?? new FrameSceneMenu(false, "", 0, "", "", 0);
            Details = details ?? FrameSceneDetails.Empty();
        }

        public Dictionary<string, object> ToDictionary()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["schema"] = "dead_signal_frame_scene_v2";
            d["buildName"] = BuildName;
            d["capturedUtc"] = CapturedUtc;
            d["mapId"] = MapId;
            d["gameMode"] = GameMode;
            d["running"] = Running;
            d["paused"] = Paused;
            d["gameOver"] = GameOver;
            d["splitScreen"] = SplitScreen;
            d["cameras"] = ArrayToList(Cameras);
            d["map"] = Map.ToDictionary();
            d["world"] = World.ToDictionary();
            d["sprites"] = Sprites.ToDictionary();
            d["weapons"] = ArrayToList(Weapons);
            d["hud"] = Hud.ToDictionary();
            d["overlays"] = Overlays.ToDictionary();
            d["menu"] = Menu.ToDictionary();
            d["details"] = Details.ToDictionary();
            d["validation"] = ValidateCompleteness().ToDictionary();
            return d;
        }

        public FrameSceneCompleteness ValidateCompleteness()
        {
            return FrameSceneCompleteness.Evaluate(this);
        }

        public string ToJson()
        {
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = int.MaxValue;
            return serializer.Serialize(ToDictionary());
        }

        public void WriteJson(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, ToJson());
        }

        private static List<object> ArrayToList<T>(T[] values) where T : IFrameSceneDictionary
        {
            List<object> list = new List<object>();
            if (values == null) return list;
            for (int i = 0; i < values.Length; i++)
            {
                if (values[i] != null) list.Add(values[i].ToDictionary());
            }
            return list;
        }
    }

    internal interface IFrameSceneDictionary
    {
        Dictionary<string, object> ToDictionary();
    }

    internal sealed class FrameSceneCamera : IFrameSceneDictionary
    {
        public readonly string Name;
        public readonly double X;
        public readonly double Y;
        public readonly double Z;
        public readonly double Yaw;
        public readonly double Pitch;
        public readonly double Lean;
        public readonly double Fov;
        public readonly bool ThirdPerson;
        public readonly string Stance;
        public readonly FrameSceneViewport Viewport;

        public FrameSceneCamera(string name, double x, double y, double z, double yaw, double pitch, double lean, double fov, bool thirdPerson, string stance, FrameSceneViewport viewport)
        {
            Name = name ?? "";
            X = x;
            Y = y;
            Z = z;
            Yaw = yaw;
            Pitch = pitch;
            Lean = lean;
            Fov = fov;
            ThirdPerson = thirdPerson;
            Stance = stance ?? "";
            Viewport = viewport ?? new FrameSceneViewport(0, 0, 0, 0);
        }

        public Dictionary<string, object> ToDictionary()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["name"] = Name;
            d["x"] = Round(X);
            d["y"] = Round(Y);
            d["z"] = Round(Z);
            d["yaw"] = Round(Yaw);
            d["pitch"] = Round(Pitch);
            d["lean"] = Round(Lean);
            d["fov"] = Round(Fov);
            d["thirdPerson"] = ThirdPerson;
            d["stance"] = Stance;
            d["viewport"] = Viewport.ToDictionary();
            return d;
        }

        private static double Round(double value) { return Math.Round(value, 5); }
    }

    internal sealed class FrameSceneViewport : IFrameSceneDictionary
    {
        public readonly int X;
        public readonly int Y;
        public readonly int Width;
        public readonly int Height;

        public FrameSceneViewport(int x, int y, int width, int height)
        {
            X = x;
            Y = y;
            Width = Math.Max(0, width);
            Height = Math.Max(0, height);
        }

        public Dictionary<string, object> ToDictionary()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["x"] = X;
            d["y"] = Y;
            d["width"] = Width;
            d["height"] = Height;
            return d;
        }
    }

    internal sealed class FrameSceneMap : IFrameSceneDictionary
    {
        public readonly string MapId;
        public readonly int Width;
        public readonly int Height;
        public readonly int Rooms;
        public readonly int Doors;
        public readonly int WallWindows;
        public readonly int WallBuys;
        public readonly int Spawns;
        public readonly int TextureKeys;
        public readonly string StartRoomId;
        public readonly string StartRoomName;

        public FrameSceneMap(string mapId, int width, int height, int rooms, int doors, int wallWindows, int wallBuys, int spawns, int textureKeys, string startRoomId, string startRoomName)
        {
            MapId = mapId ?? "";
            Width = Math.Max(0, width);
            Height = Math.Max(0, height);
            Rooms = Math.Max(0, rooms);
            Doors = Math.Max(0, doors);
            WallWindows = Math.Max(0, wallWindows);
            WallBuys = Math.Max(0, wallBuys);
            Spawns = Math.Max(0, spawns);
            TextureKeys = Math.Max(0, textureKeys);
            StartRoomId = startRoomId ?? "";
            StartRoomName = startRoomName ?? "";
        }

        public Dictionary<string, object> ToDictionary()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["mapId"] = MapId;
            d["width"] = Width;
            d["height"] = Height;
            d["rooms"] = Rooms;
            d["doors"] = Doors;
            d["wallWindows"] = WallWindows;
            d["wallBuys"] = WallBuys;
            d["spawns"] = Spawns;
            d["textureKeys"] = TextureKeys;
            d["startRoomId"] = StartRoomId;
            d["startRoomName"] = StartRoomName;
            return d;
        }
    }

    internal sealed class FrameSceneWorld : IFrameSceneDictionary
    {
        public readonly int ActiveDoors;
        public readonly int OpenDoors;
        public readonly int Props;
        public readonly int DestructibleProps;
        public readonly int Traps;
        public readonly int SpawnHoles;
        public readonly int WallPanels;
        public readonly int CastleFaces;
        public readonly int Boxes;
        public readonly int PathCells;
        public readonly bool PowerOn;

        public FrameSceneWorld(int activeDoors, int openDoors, int props, int destructibleProps, int traps, int spawnHoles, int wallPanels, int castleFaces, int boxes, int pathCells, bool powerOn)
        {
            ActiveDoors = Math.Max(0, activeDoors);
            OpenDoors = Math.Max(0, openDoors);
            Props = Math.Max(0, props);
            DestructibleProps = Math.Max(0, destructibleProps);
            Traps = Math.Max(0, traps);
            SpawnHoles = Math.Max(0, spawnHoles);
            WallPanels = Math.Max(0, wallPanels);
            CastleFaces = Math.Max(0, castleFaces);
            Boxes = Math.Max(0, boxes);
            PathCells = Math.Max(0, pathCells);
            PowerOn = powerOn;
        }

        public Dictionary<string, object> ToDictionary()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["activeDoors"] = ActiveDoors;
            d["openDoors"] = OpenDoors;
            d["props"] = Props;
            d["destructibleProps"] = DestructibleProps;
            d["traps"] = Traps;
            d["spawnHoles"] = SpawnHoles;
            d["wallPanels"] = WallPanels;
            d["castleFaces"] = CastleFaces;
            d["boxes"] = Boxes;
            d["pathCells"] = PathCells;
            d["powerOn"] = PowerOn;
            return d;
        }
    }

    internal sealed class FrameSceneSprites : IFrameSceneDictionary
    {
        public readonly int Zombies;
        public readonly int DeathmatchBots;
        public readonly int HordeBots;
        public readonly int RemotePlayers;
        public readonly int Pickups;
        public readonly int Corpses;
        public readonly int ThrownItems;
        public readonly int Effects;
        public readonly int Floaters;

        public FrameSceneSprites(int zombies, int deathmatchBots, int hordeBots, int remotePlayers, int pickups, int corpses, int thrownItems, int effects, int floaters)
        {
            Zombies = Math.Max(0, zombies);
            DeathmatchBots = Math.Max(0, deathmatchBots);
            HordeBots = Math.Max(0, hordeBots);
            RemotePlayers = Math.Max(0, remotePlayers);
            Pickups = Math.Max(0, pickups);
            Corpses = Math.Max(0, corpses);
            ThrownItems = Math.Max(0, thrownItems);
            Effects = Math.Max(0, effects);
            Floaters = Math.Max(0, floaters);
        }

        public Dictionary<string, object> ToDictionary()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["zombies"] = Zombies;
            d["deathmatchBots"] = DeathmatchBots;
            d["hordeBots"] = HordeBots;
            d["remotePlayers"] = RemotePlayers;
            d["pickups"] = Pickups;
            d["corpses"] = Corpses;
            d["thrownItems"] = ThrownItems;
            d["effects"] = Effects;
            d["floaters"] = Floaters;
            return d;
        }
    }

    internal sealed class FrameSceneWeapon : IFrameSceneDictionary
    {
        public readonly int Index;
        public readonly string Id;
        public readonly string Name;
        public readonly string Role;
        public readonly bool Owned;
        public readonly int Ammo;
        public readonly int Reserve;
        public readonly int MagazineSize;
        public readonly int UpgradeLevel;
        public readonly double AdsAmount;
        public readonly double ReloadProgress;
        public readonly double Recoil;

        public FrameSceneWeapon(int index, string id, string name, string role, bool owned, int ammo, int reserve, int magazineSize, int upgradeLevel, double adsAmount, double reloadProgress, double recoil)
        {
            Index = index;
            Id = id ?? "";
            Name = name ?? "";
            Role = role ?? "";
            Owned = owned;
            Ammo = Math.Max(0, ammo);
            Reserve = Math.Max(0, reserve);
            MagazineSize = Math.Max(0, magazineSize);
            UpgradeLevel = Math.Max(0, upgradeLevel);
            AdsAmount = Math.Round(adsAmount, 4);
            ReloadProgress = Math.Round(reloadProgress, 4);
            Recoil = Math.Round(recoil, 4);
        }

        public Dictionary<string, object> ToDictionary()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["index"] = Index;
            d["id"] = Id;
            d["name"] = Name;
            d["role"] = Role;
            d["owned"] = Owned;
            d["ammo"] = Ammo;
            d["reserve"] = Reserve;
            d["magazineSize"] = MagazineSize;
            d["upgradeLevel"] = UpgradeLevel;
            d["adsAmount"] = AdsAmount;
            d["reloadProgress"] = ReloadProgress;
            d["recoil"] = Recoil;
            return d;
        }
    }

    internal sealed class FrameSceneHud : IFrameSceneDictionary
    {
        public readonly int Wave;
        public readonly int Score;
        public readonly int Points;
        public readonly int Kills;
        public readonly double Health;
        public readonly double Armor;
        public readonly int Level;
        public readonly string Message;
        public readonly string Prompt;

        public FrameSceneHud(int wave, int score, int points, int kills, double health, double armor, int level, string message, string prompt)
        {
            Wave = Math.Max(0, wave);
            Score = Math.Max(0, score);
            Points = Math.Max(0, points);
            Kills = Math.Max(0, kills);
            Health = Math.Round(Math.Max(0.0, health), 3);
            Armor = Math.Round(Math.Max(0.0, armor), 3);
            Level = Math.Max(1, level);
            Message = message ?? "";
            Prompt = prompt ?? "";
        }

        public Dictionary<string, object> ToDictionary()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["wave"] = Wave;
            d["score"] = Score;
            d["points"] = Points;
            d["kills"] = Kills;
            d["health"] = Health;
            d["armor"] = Armor;
            d["level"] = Level;
            d["message"] = Message;
            d["prompt"] = Prompt;
            return d;
        }
    }

    internal sealed class FrameSceneOverlays : IFrameSceneDictionary
    {
        public readonly bool FullMapOpen;
        public readonly bool MatchScoreboardOpen;
        public readonly bool PauseMenu;
        public readonly bool ChatEntry;
        public readonly bool ThirdPerson;
        public readonly bool AdsHeld;
        public readonly bool PropDebug;
        public readonly bool WallBuyDebug;
        public readonly bool PersistentCorpses;
        public readonly string TextEntryMode;

        public FrameSceneOverlays(bool fullMapOpen, bool matchScoreboardOpen, bool pauseMenu, bool chatEntry, bool thirdPerson, bool adsHeld, bool propDebug, bool wallBuyDebug, bool persistentCorpses, string textEntryMode)
        {
            FullMapOpen = fullMapOpen;
            MatchScoreboardOpen = matchScoreboardOpen;
            PauseMenu = pauseMenu;
            ChatEntry = chatEntry;
            ThirdPerson = thirdPerson;
            AdsHeld = adsHeld;
            PropDebug = propDebug;
            WallBuyDebug = wallBuyDebug;
            PersistentCorpses = persistentCorpses;
            TextEntryMode = textEntryMode ?? "";
        }

        public Dictionary<string, object> ToDictionary()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["fullMapOpen"] = FullMapOpen;
            d["matchScoreboardOpen"] = MatchScoreboardOpen;
            d["pauseMenu"] = PauseMenu;
            d["chatEntry"] = ChatEntry;
            d["thirdPerson"] = ThirdPerson;
            d["adsHeld"] = AdsHeld;
            d["propDebug"] = PropDebug;
            d["wallBuyDebug"] = WallBuyDebug;
            d["persistentCorpses"] = PersistentCorpses;
            d["textEntryMode"] = TextEntryMode;
            return d;
        }
    }

    internal sealed class FrameSceneMenu : IFrameSceneDictionary
    {
        public readonly bool Visible;
        public readonly string Page;
        public readonly int SelectedIndex;
        public readonly string Status;
        public readonly string TextEntryValue;
        public readonly int HitTargets;

        public FrameSceneMenu(bool visible, string page, int selectedIndex, string status, string textEntryValue, int hitTargets)
        {
            Visible = visible;
            Page = page ?? "";
            SelectedIndex = Math.Max(0, selectedIndex);
            Status = status ?? "";
            TextEntryValue = textEntryValue ?? "";
            HitTargets = Math.Max(0, hitTargets);
        }

        public Dictionary<string, object> ToDictionary()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["visible"] = Visible;
            d["page"] = Page;
            d["selectedIndex"] = SelectedIndex;
            d["status"] = Status;
            d["textEntryValue"] = TextEntryValue;
            d["hitTargets"] = HitTargets;
            return d;
        }
    }

    internal sealed class FrameSceneRecord : IFrameSceneDictionary
    {
        public readonly int Index;
        public readonly string Kind;
        public readonly string Id;
        public readonly string Name;
        public readonly string State;
        public readonly double X;
        public readonly double Y;
        public readonly double W;
        public readonly double H;
        public readonly double Angle;
        public readonly Dictionary<string, object> Meta;

        public FrameSceneRecord(int index, string kind, string id, string name, string state, double x, double y, double w, double h, double angle, Dictionary<string, object> meta)
        {
            Index = index;
            Kind = kind ?? "";
            Id = id ?? "";
            Name = name ?? "";
            State = state ?? "";
            X = Round(x);
            Y = Round(y);
            W = Round(w);
            H = Round(h);
            Angle = Round(angle);
            Meta = meta ?? new Dictionary<string, object>();
        }

        public Dictionary<string, object> ToDictionary()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["index"] = Index;
            d["kind"] = Kind;
            d["id"] = Id;
            d["name"] = Name;
            d["state"] = State;
            d["x"] = X;
            d["y"] = Y;
            d["w"] = W;
            d["h"] = H;
            d["angle"] = Angle;
            d["meta"] = Meta;
            return d;
        }

        private static double Round(double value) { return Math.Round(value, 5); }
    }

    internal sealed class FrameSceneDetails : IFrameSceneDictionary
    {
        public readonly string SceneKind;
        public readonly string ContentSignature;
        public readonly string FreshnessKey;
        public readonly FrameSceneRecord[] MapRows;
        public readonly FrameSceneRecord[] Rooms;
        public readonly FrameSceneRecord[] Doors;
        public readonly FrameSceneRecord[] WallWindows;
        public readonly FrameSceneRecord[] WallBuys;
        public readonly FrameSceneRecord[] Props;
        public readonly FrameSceneRecord[] Traps;
        public readonly FrameSceneRecord[] SpawnHoles;
        public readonly FrameSceneRecord[] Spawns;
        public readonly FrameSceneRecord[] WeaponsMetadata;
        public readonly FrameSceneRecord[] WeaponSprites;
        public readonly FrameSceneRecord[] RecoilPatterns;
        public readonly FrameSceneRecord[] WeaponSway;
        public readonly FrameSceneRecord[] Characters;
        public readonly FrameSceneRecord[] CorpseSprites;
        public readonly FrameSceneRecord[] EnemyCategories;
        public readonly FrameSceneRecord[] PickupCatalog;
        public readonly FrameSceneRecord[] Throwables;
        public readonly FrameSceneRecord[] WorldStates;
        public readonly FrameSceneRecord[] ActorStates;
        public readonly FrameSceneRecord[] PickupStates;
        public readonly FrameSceneRecord[] CorpseStates;
        public readonly FrameSceneRecord[] UiSections;
        public readonly FrameSceneRecord[] MenuTargets;
        public readonly FrameSceneRecord[] TradingCards;
        public readonly FrameSceneRecord[] LeaderboardRows;
        public readonly FrameSceneRecord[] ChatLines;
        public readonly FrameSceneRecord[] MiningState;
        public readonly FrameSceneRecord[] ServerDialogs;

        public FrameSceneDetails(string sceneKind, string contentSignature, string freshnessKey, FrameSceneRecord[] mapRows, FrameSceneRecord[] rooms, FrameSceneRecord[] doors, FrameSceneRecord[] wallWindows, FrameSceneRecord[] wallBuys, FrameSceneRecord[] props, FrameSceneRecord[] traps, FrameSceneRecord[] spawnHoles, FrameSceneRecord[] spawns, FrameSceneRecord[] weaponsMetadata, FrameSceneRecord[] weaponSprites, FrameSceneRecord[] recoilPatterns, FrameSceneRecord[] weaponSway, FrameSceneRecord[] characters, FrameSceneRecord[] corpseSprites, FrameSceneRecord[] enemyCategories, FrameSceneRecord[] pickupCatalog, FrameSceneRecord[] throwables, FrameSceneRecord[] worldStates, FrameSceneRecord[] actorStates, FrameSceneRecord[] pickupStates, FrameSceneRecord[] corpseStates, FrameSceneRecord[] uiSections, FrameSceneRecord[] menuTargets, FrameSceneRecord[] tradingCards, FrameSceneRecord[] leaderboardRows, FrameSceneRecord[] chatLines, FrameSceneRecord[] miningState, FrameSceneRecord[] serverDialogs)
        {
            SceneKind = sceneKind ?? "";
            ContentSignature = contentSignature ?? "";
            FreshnessKey = freshnessKey ?? "";
            MapRows = mapRows ?? new FrameSceneRecord[0];
            Rooms = rooms ?? new FrameSceneRecord[0];
            Doors = doors ?? new FrameSceneRecord[0];
            WallWindows = wallWindows ?? new FrameSceneRecord[0];
            WallBuys = wallBuys ?? new FrameSceneRecord[0];
            Props = props ?? new FrameSceneRecord[0];
            Traps = traps ?? new FrameSceneRecord[0];
            SpawnHoles = spawnHoles ?? new FrameSceneRecord[0];
            Spawns = spawns ?? new FrameSceneRecord[0];
            WeaponsMetadata = weaponsMetadata ?? new FrameSceneRecord[0];
            WeaponSprites = weaponSprites ?? new FrameSceneRecord[0];
            RecoilPatterns = recoilPatterns ?? new FrameSceneRecord[0];
            WeaponSway = weaponSway ?? new FrameSceneRecord[0];
            Characters = characters ?? new FrameSceneRecord[0];
            CorpseSprites = corpseSprites ?? new FrameSceneRecord[0];
            EnemyCategories = enemyCategories ?? new FrameSceneRecord[0];
            PickupCatalog = pickupCatalog ?? new FrameSceneRecord[0];
            Throwables = throwables ?? new FrameSceneRecord[0];
            WorldStates = worldStates ?? new FrameSceneRecord[0];
            ActorStates = actorStates ?? new FrameSceneRecord[0];
            PickupStates = pickupStates ?? new FrameSceneRecord[0];
            CorpseStates = corpseStates ?? new FrameSceneRecord[0];
            UiSections = uiSections ?? new FrameSceneRecord[0];
            MenuTargets = menuTargets ?? new FrameSceneRecord[0];
            TradingCards = tradingCards ?? new FrameSceneRecord[0];
            LeaderboardRows = leaderboardRows ?? new FrameSceneRecord[0];
            ChatLines = chatLines ?? new FrameSceneRecord[0];
            MiningState = miningState ?? new FrameSceneRecord[0];
            ServerDialogs = serverDialogs ?? new FrameSceneRecord[0];
        }

        public static FrameSceneDetails Empty()
        {
            return new FrameSceneDetails("empty", "", "", null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null);
        }

        public static FrameSceneDetails Lightweight(NativeContent content, string sceneKind)
        {
            string signature = "";
            if (content != null)
            {
                signature = (content.MapId ?? "") + ":" +
                    content.MapW.ToString(CultureInfo.InvariantCulture) + "x" +
                    content.MapH.ToString(CultureInfo.InvariantCulture);
            }
            return new FrameSceneDetails(sceneKind, signature, "", null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null);
        }

        public static FrameSceneDetails FromContent(NativeContent content, string sceneKind, FrameSceneRecord[] actorStates, FrameSceneRecord[] pickupStates, FrameSceneRecord[] corpseStates, FrameSceneRecord[] uiSections, FrameSceneRecord[] menuTargets, FrameSceneRecord[] tradingCards, FrameSceneRecord[] leaderboardRows, FrameSceneRecord[] chatLines, FrameSceneRecord[] miningState, FrameSceneRecord[] serverDialogs)
        {
            NativeContent source = content ?? NativeContent.Load("bunker");
            return new FrameSceneDetails(
                sceneKind,
                BuildContentSignature(source),
                DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                BuildMapRows(source),
                BuildRooms(source),
                BuildDoors(source),
                BuildWallWindows(source),
                BuildWallBuys(source),
                BuildProps(source),
                BuildTraps(source),
                BuildSpawnHoles(source),
                BuildSpawns(source),
                BuildWeapons(source),
                BuildWeaponSprites(source),
                BuildRecoilPatterns(source),
                BuildWeaponSway(source),
                BuildCharacters(source),
                BuildCorpseSprites(source),
                BuildEnemyCategories(source),
                BuildPickupCatalog(source),
                BuildThrowables(source),
                BuildDefaultWorldStates(source),
                actorStates,
                pickupStates,
                corpseStates,
                uiSections,
                menuTargets,
                tradingCards,
                leaderboardRows,
                chatLines,
                miningState,
                serverDialogs);
        }

        public FrameSceneDetails WithWorldStates(FrameSceneRecord[] worldStates)
        {
            return new FrameSceneDetails(SceneKind, ContentSignature, FreshnessKey, MapRows, Rooms, Doors, WallWindows, WallBuys, Props, Traps, SpawnHoles, Spawns, WeaponsMetadata, WeaponSprites, RecoilPatterns, WeaponSway, Characters, CorpseSprites, EnemyCategories, PickupCatalog, Throwables, worldStates, ActorStates, PickupStates, CorpseStates, UiSections, MenuTargets, TradingCards, LeaderboardRows, ChatLines, MiningState, ServerDialogs);
        }

        public Dictionary<string, object> ToDictionary()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["sceneKind"] = SceneKind;
            d["contentSignature"] = ContentSignature;
            d["freshnessKey"] = FreshnessKey;
            d["mapRows"] = ArrayToList(MapRows);
            d["rooms"] = ArrayToList(Rooms);
            d["doors"] = ArrayToList(Doors);
            d["wallWindows"] = ArrayToList(WallWindows);
            d["wallBuys"] = ArrayToList(WallBuys);
            d["props"] = ArrayToList(Props);
            d["traps"] = ArrayToList(Traps);
            d["spawnHoles"] = ArrayToList(SpawnHoles);
            d["spawns"] = ArrayToList(Spawns);
            d["weaponsMetadata"] = ArrayToList(WeaponsMetadata);
            d["weaponSprites"] = ArrayToList(WeaponSprites);
            d["recoilPatterns"] = ArrayToList(RecoilPatterns);
            d["weaponSway"] = ArrayToList(WeaponSway);
            d["characters"] = ArrayToList(Characters);
            d["corpseSprites"] = ArrayToList(CorpseSprites);
            d["enemyCategories"] = ArrayToList(EnemyCategories);
            d["pickupCatalog"] = ArrayToList(PickupCatalog);
            d["throwables"] = ArrayToList(Throwables);
            d["worldStates"] = ArrayToList(WorldStates);
            d["actorStates"] = ArrayToList(ActorStates);
            d["pickupStates"] = ArrayToList(PickupStates);
            d["corpseStates"] = ArrayToList(CorpseStates);
            d["uiSections"] = ArrayToList(UiSections);
            d["menuTargets"] = ArrayToList(MenuTargets);
            d["tradingCards"] = ArrayToList(TradingCards);
            d["leaderboardRows"] = ArrayToList(LeaderboardRows);
            d["chatLines"] = ArrayToList(ChatLines);
            d["miningState"] = ArrayToList(MiningState);
            d["serverDialogs"] = ArrayToList(ServerDialogs);
            d["sectionCounts"] = BuildSectionCounts();
            return d;
        }

        public Dictionary<string, object> BuildSectionCounts()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["mapRows"] = MapRows.Length;
            d["rooms"] = Rooms.Length;
            d["doors"] = Doors.Length;
            d["wallWindows"] = WallWindows.Length;
            d["wallBuys"] = WallBuys.Length;
            d["props"] = Props.Length;
            d["traps"] = Traps.Length;
            d["spawnHoles"] = SpawnHoles.Length;
            d["spawns"] = Spawns.Length;
            d["weaponsMetadata"] = WeaponsMetadata.Length;
            d["weaponSprites"] = WeaponSprites.Length;
            d["recoilPatterns"] = RecoilPatterns.Length;
            d["weaponSway"] = WeaponSway.Length;
            d["characters"] = Characters.Length;
            d["corpseSprites"] = CorpseSprites.Length;
            d["enemyCategories"] = EnemyCategories.Length;
            d["pickupCatalog"] = PickupCatalog.Length;
            d["throwables"] = Throwables.Length;
            d["worldStates"] = WorldStates.Length;
            d["actorStates"] = ActorStates.Length;
            d["pickupStates"] = PickupStates.Length;
            d["corpseStates"] = CorpseStates.Length;
            d["uiSections"] = UiSections.Length;
            d["menuTargets"] = MenuTargets.Length;
            d["tradingCards"] = TradingCards.Length;
            d["leaderboardRows"] = LeaderboardRows.Length;
            d["chatLines"] = ChatLines.Length;
            d["miningState"] = MiningState.Length;
            d["serverDialogs"] = ServerDialogs.Length;
            return d;
        }

        private static FrameSceneRecord[] BuildMapRows(NativeContent content)
        {
            if (content == null || content.MapW <= 0 || content.MapH <= 0) return new FrameSceneRecord[0];
            FrameSceneRecord[] rows = new FrameSceneRecord[content.MapH];
            for (int y = 0; y < content.MapH; y++)
            {
                string[] cells = new string[content.MapW];
                for (int x = 0; x < content.MapW; x++) cells[x] = content.BaseMap[x, y].ToString(CultureInfo.InvariantCulture);
                Dictionary<string, object> meta = new Dictionary<string, object>();
                meta["tiles"] = string.Join(",", cells);
                rows[y] = new FrameSceneRecord(y, "map_row", "row_" + y.ToString("00", CultureInfo.InvariantCulture), "Map Row " + y.ToString(CultureInfo.InvariantCulture), "static", 0, y, content.MapW, 1, 0, meta);
            }
            return rows;
        }

        private static FrameSceneRecord[] BuildRooms(NativeContent content)
        {
            List<FrameSceneRecord> records = new List<FrameSceneRecord>();
            if (content == null) return records.ToArray();
            for (int i = 0; i < content.Rooms.Count; i++)
            {
                RoomDef room = content.Rooms[i];
                Dictionary<string, object> meta = new Dictionary<string, object>();
                meta["wallTex"] = room.WallTex;
                meta["floorTex"] = room.FloorTex;
                meta["floorNightTex"] = room.FloorNightTex;
                meta["exterior"] = room.Exterior;
                records.Add(new FrameSceneRecord(i, "room", room.Id, room.Name, room.Exterior ? "exterior" : "interior", room.X, room.Y, room.W, room.H, 0, meta));
            }
            return records.ToArray();
        }

        private static FrameSceneRecord[] BuildDoors(NativeContent content)
        {
            List<FrameSceneRecord> records = new List<FrameSceneRecord>();
            if (content == null) return records.ToArray();
            for (int i = 0; i < content.Doors.Count; i++)
            {
                DoorDef door = content.Doors[i];
                Dictionary<string, object> meta = new Dictionary<string, object>();
                meta["cost"] = door.Cost;
                meta["unlocks"] = door.Unlocks ?? "";
                records.Add(new FrameSceneRecord(i, "door", "door_" + i.ToString(CultureInfo.InvariantCulture), door.Name, "closed", door.X, door.Y, door.W, door.H, 0, meta));
            }
            return records.ToArray();
        }

        private static FrameSceneRecord[] BuildWallWindows(NativeContent content)
        {
            List<FrameSceneRecord> records = new List<FrameSceneRecord>();
            if (content == null) return records.ToArray();
            for (int i = 0; i < content.WallWindows.Count; i++)
            {
                WallWindowDef window = content.WallWindows[i];
                Dictionary<string, object> meta = new Dictionary<string, object>();
                meta["cellX"] = window.CellX;
                meta["cellY"] = window.CellY;
                meta["side"] = window.Side;
                meta["room"] = window.Room ?? "";
                meta["prop"] = window.Prop ?? "";
                meta["baseProp"] = window.BaseProp ?? "";
                meta["maxHp"] = window.MaxHp;
                meta["offsetMin"] = window.OffsetMin;
                meta["offsetMax"] = window.OffsetMax;
                meta["chamberDetail"] = window.Chamber != null ? window.Chamber.Detail ?? "" : "";
                meta["chamberBack"] = window.Chamber != null ? window.Chamber.Back.ToArgb().ToString(CultureInfo.InvariantCulture) : "";
                meta["chamberFloor"] = window.Chamber != null ? window.Chamber.Floor.ToArgb().ToString(CultureInfo.InvariantCulture) : "";
                meta["chamberCeil"] = window.Chamber != null ? window.Chamber.Ceil.ToArgb().ToString(CultureInfo.InvariantCulture) : "";
                meta["chamberSide"] = window.Chamber != null ? window.Chamber.Side.ToArgb().ToString(CultureInfo.InvariantCulture) : "";
                meta["chamberAccent"] = window.Chamber != null ? window.Chamber.Accent.ToArgb().ToString(CultureInfo.InvariantCulture) : "";
                records.Add(new FrameSceneRecord(i, "wall_window", "window_" + window.Id.ToString(CultureInfo.InvariantCulture), window.Prop, window.Broken ? "broken" : "intact", window.X, window.Y, 1, 1, 0, meta));
            }
            return records.ToArray();
        }

        private static FrameSceneRecord[] BuildWallBuys(NativeContent content)
        {
            List<FrameSceneRecord> records = new List<FrameSceneRecord>();
            if (content == null) return records.ToArray();
            for (int i = 0; i < content.WallBuys.Count; i++)
            {
                WallBuyDef buy = content.WallBuys[i];
                WeaponDef weapon = buy.Weapon >= 0 && buy.Weapon < content.Weapons.Count ? content.Weapons[buy.Weapon] : null;
                Dictionary<string, object> meta = new Dictionary<string, object>();
                meta["cellX"] = buy.CellX;
                meta["cellY"] = buy.CellY;
                meta["side"] = buy.Side;
                meta["face"] = buy.Face ?? "";
                meta["weaponIndex"] = buy.Weapon;
                meta["weaponId"] = weapon != null ? weapon.Id : "";
                meta["weaponName"] = weapon != null ? weapon.Name : "";
                meta["top"] = buy.Top;
                meta["bottom"] = buy.Bottom;
                records.Add(new FrameSceneRecord(i, "wall_buy", weapon != null ? weapon.Id : "wallbuy_" + i.ToString(CultureInfo.InvariantCulture), weapon != null ? weapon.Name : "Wall Buy", "available", buy.X, buy.Y, buy.OffsetMax - buy.OffsetMin, buy.Top - buy.Bottom, 0, meta));
            }
            return records.ToArray();
        }

        private static FrameSceneRecord[] BuildProps(NativeContent content)
        {
            List<FrameSceneRecord> records = new List<FrameSceneRecord>();
            if (content == null) return records.ToArray();
            for (int i = 0; i < content.Props.Count; i++)
            {
                PropDef prop = content.Props[i];
                PropVisualDef visual = null;
                if (!string.IsNullOrEmpty(prop.Key)) content.PropVisuals.TryGetValue(prop.Key, out visual);
                Dictionary<string, object> meta = new Dictionary<string, object>();
                meta["room"] = prop.Room ?? "";
                meta["scale"] = prop.Scale;
                meta["maxHp"] = prop.MaxHp > 0 ? prop.MaxHp : visual != null ? visual.MaxHp : 0;
                meta["floorAnchored"] = visual != null && visual.FloorAnchored;
                meta["flat"] = visual != null && visual.Flat;
                meta["footprintW"] = visual != null ? visual.FootprintW : 0.0;
                meta["footprintL"] = visual != null ? visual.FootprintL : 0.0;
                meta["solidRadius"] = visual != null ? visual.SolidRadius : 0.0;
                records.Add(new FrameSceneRecord(i, "prop", prop.Key, prop.Key, "placed", prop.X, prop.Y, visual != null ? visual.Aspect : 1.0, visual != null ? visual.Height : 0.6, prop.Angle, meta));
            }
            return records.ToArray();
        }

        private static FrameSceneRecord[] BuildTraps(NativeContent content)
        {
            List<FrameSceneRecord> records = new List<FrameSceneRecord>();
            if (content == null) return records.ToArray();
            for (int i = 0; i < content.Traps.Count; i++)
            {
                TrapDef trap = content.Traps[i];
                Dictionary<string, object> meta = new Dictionary<string, object>();
                meta["room"] = trap.Room ?? "";
                meta["cost"] = trap.Cost;
                records.Add(new FrameSceneRecord(i, "trap", "trap_" + i.ToString(CultureInfo.InvariantCulture), trap.Label, "idle", trap.X, trap.Y, 1, 1, 0, meta));
            }
            return records.ToArray();
        }

        private static FrameSceneRecord[] BuildSpawnHoles(NativeContent content)
        {
            List<FrameSceneRecord> records = new List<FrameSceneRecord>();
            if (content == null) return records.ToArray();
            for (int i = 0; i < content.SpawnHoles.Count; i++)
            {
                SpawnHoleDef hole = content.SpawnHoles[i];
                Dictionary<string, object> meta = new Dictionary<string, object>();
                meta["room"] = hole.Room ?? "";
                meta["hp"] = hole.Hp;
                meta["maxHp"] = hole.MaxHp;
                meta["spawnIndex"] = hole.SpawnIndex;
                records.Add(new FrameSceneRecord(i, "spawn_hole", "spawn_hole_" + i.ToString(CultureInfo.InvariantCulture), hole.Label, "barricadable", hole.X, hole.Y, 1, 1, 0, meta));
            }
            return records.ToArray();
        }

        private static FrameSceneRecord[] BuildSpawns(NativeContent content)
        {
            List<FrameSceneRecord> records = new List<FrameSceneRecord>();
            if (content == null) return records.ToArray();
            for (int i = 0; i < content.Spawns.Count; i++)
            {
                SpawnDef spawn = content.Spawns[i];
                Dictionary<string, object> meta = new Dictionary<string, object>();
                meta["room"] = spawn.Room ?? "";
                records.Add(new FrameSceneRecord(i, "spawn", "spawn_" + i.ToString(CultureInfo.InvariantCulture), spawn.Room, "available", spawn.X, spawn.Y, 1, 1, 0, meta));
            }
            return records.ToArray();
        }

        private static FrameSceneRecord[] BuildWeapons(NativeContent content)
        {
            List<FrameSceneRecord> records = new List<FrameSceneRecord>();
            if (content == null) return records.ToArray();
            for (int i = 0; i < content.Weapons.Count; i++)
            {
                WeaponDef weapon = content.Weapons[i];
                Dictionary<string, object> meta = new Dictionary<string, object>();
                meta["role"] = weapon.Role ?? "";
                meta["sound"] = weapon.Sound ?? "";
                meta["magSize"] = weapon.MagSize;
                meta["ammo"] = weapon.Ammo;
                meta["reserve"] = weapon.Reserve;
                meta["damage"] = weapon.Damage;
                meta["fireRate"] = weapon.FireRate;
                meta["reload"] = weapon.Reload;
                meta["spread"] = weapon.Spread;
                meta["pellets"] = weapon.Pellets;
                meta["buyCost"] = weapon.BuyCost;
                meta["ammoCost"] = weapon.AmmoCost;
                meta["owned"] = weapon.Owned;
                records.Add(new FrameSceneRecord(i, "weapon_metadata", weapon.Id, weapon.Name, weapon.Owned ? "start_owned" : "locked_or_wallbuy", 0, 0, 0, 0, 0, meta));
            }
            return records.ToArray();
        }

        private static FrameSceneRecord[] BuildWeaponSprites(NativeContent content)
        {
            List<FrameSceneRecord> records = new List<FrameSceneRecord>();
            if (content == null) return records.ToArray();
            for (int i = 0; i < content.WeaponSprites.Count; i++)
            {
                WeaponSpriteDef sprite = content.WeaponSprites[i];
                Dictionary<string, object> meta = new Dictionary<string, object>();
                meta["width"] = sprite.Width;
                meta["xOffset"] = sprite.XOffset;
                meta["yLift"] = sprite.YLift;
                meta["recoil"] = sprite.Recoil;
                meta["flashX"] = sprite.FlashX;
                meta["flashY"] = sprite.FlashY;
                meta["adsWidth"] = sprite.AdsWidth;
                meta["adsLift"] = sprite.AdsLift;
                meta["adsCrop"] = sprite.AdsCrop;
                records.Add(new FrameSceneRecord(i, "weapon_sprite", "weapon_sprite_" + i.ToString(CultureInfo.InvariantCulture), "Weapon Sprite " + i.ToString(CultureInfo.InvariantCulture), "ready", 0, 0, sprite.Width, sprite.AdsWidth, 0, meta));
            }
            return records.ToArray();
        }

        private static FrameSceneRecord[] BuildRecoilPatterns(NativeContent content)
        {
            List<FrameSceneRecord> records = new List<FrameSceneRecord>();
            if (content == null) return records.ToArray();
            for (int i = 0; i < content.RecoilPatterns.Count; i++)
            {
                List<RecoilPointDef> pattern = content.RecoilPatterns[i];
                Dictionary<string, object> meta = new Dictionary<string, object>();
                meta["steps"] = pattern != null ? pattern.Count : 0;
                records.Add(new FrameSceneRecord(i, "recoil_pattern", "recoil_" + i.ToString(CultureInfo.InvariantCulture), "Recoil " + i.ToString(CultureInfo.InvariantCulture), "ready", 0, 0, pattern != null ? pattern.Count : 0, 0, 0, meta));
            }
            return records.ToArray();
        }

        private static FrameSceneRecord[] BuildWeaponSway(NativeContent content)
        {
            List<FrameSceneRecord> records = new List<FrameSceneRecord>();
            if (content == null) return records.ToArray();
            for (int i = 0; i < content.WeaponSway.Count; i++)
            {
                WeaponSwayDef sway = content.WeaponSway[i];
                Dictionary<string, object> meta = new Dictionary<string, object>();
                meta["x"] = sway.X;
                meta["y"] = sway.Y;
                meta["angle"] = sway.Angle;
                meta["speed"] = sway.Speed;
                records.Add(new FrameSceneRecord(i, "weapon_sway", "sway_" + i.ToString(CultureInfo.InvariantCulture), "Sway " + i.ToString(CultureInfo.InvariantCulture), "ready", 0, 0, sway.X, sway.Y, sway.Angle, meta));
            }
            return records.ToArray();
        }

        private static FrameSceneRecord[] BuildCharacters(NativeContent content)
        {
            List<FrameSceneRecord> records = new List<FrameSceneRecord>();
            if (content == null) return records.ToArray();
            for (int i = 0; i < content.Characters.Count; i++)
            {
                CharacterDef character = content.Characters[i];
                Dictionary<string, object> meta = new Dictionary<string, object>();
                meta["row"] = character.Row;
                records.Add(new FrameSceneRecord(i, "character", "character_" + i.ToString(CultureInfo.InvariantCulture), character.Name, "selectable", 0, 0, 0, 0, 0, meta));
            }
            return records.ToArray();
        }

        private static FrameSceneRecord[] BuildCorpseSprites(NativeContent content)
        {
            List<FrameSceneRecord> records = new List<FrameSceneRecord>();
            if (content == null) return records.ToArray();
            for (int i = 0; i < content.CorpseSprites.Count; i++)
            {
                CorpseSpriteDef corpse = content.CorpseSprites[i];
                Dictionary<string, object> meta = new Dictionary<string, object>();
                meta["sourceX"] = corpse.Source.X;
                meta["sourceY"] = corpse.Source.Y;
                meta["sourceW"] = corpse.Source.Width;
                meta["sourceH"] = corpse.Source.Height;
                records.Add(new FrameSceneRecord(i, "corpse_sprite", "corpse_sprite_" + i.ToString(CultureInfo.InvariantCulture), "Corpse " + i.ToString(CultureInfo.InvariantCulture), "ready", 0, 0, corpse.Width, corpse.Length, 0, meta));
            }
            return records.ToArray();
        }

        private static FrameSceneRecord[] BuildEnemyCategories(NativeContent content)
        {
            List<FrameSceneRecord> records = new List<FrameSceneRecord>();
            if (content == null) return records.ToArray();
            for (int i = 0; i < content.Zombies.Count; i++)
            {
                ZombieCategoryDef enemy = content.Zombies[i];
                Dictionary<string, object> meta = new Dictionary<string, object>();
                meta["minWave"] = enemy.MinWave;
                meta["weight"] = enemy.Weight;
                meta["rare"] = enemy.Rare;
                meta["hp"] = enemy.Hp;
                meta["speed"] = enemy.Speed;
                meta["damage"] = enemy.Damage;
                meta["reward"] = enemy.Reward;
                meta["points"] = enemy.Points;
                records.Add(new FrameSceneRecord(i, "enemy_category", enemy.Key, enemy.Name, enemy.Rare ? "rare" : "common", 0, 0, enemy.Radius, enemy.Size, 0, meta));
            }
            return records.ToArray();
        }

        private static FrameSceneRecord[] BuildPickupCatalog(NativeContent content)
        {
            List<FrameSceneRecord> records = new List<FrameSceneRecord>();
            if (content == null) return records.ToArray();
            int index = 0;
            foreach (KeyValuePair<string, PickupVisualDef> pair in content.PickupVisuals)
            {
                PickupVisualDef pickup = pair.Value;
                Dictionary<string, object> meta = new Dictionary<string, object>();
                meta["frame"] = pickup.Frame;
                meta["sheet"] = pickup.Sheet ?? "";
                meta["scale"] = pickup.Scale;
                records.Add(new FrameSceneRecord(index, "pickup_catalog", pair.Key, pair.Key, "ready", 0, 0, pickup.Scale, pickup.Scale, 0, meta));
                index++;
            }
            return records.ToArray();
        }

        private static FrameSceneRecord[] BuildThrowables(NativeContent content)
        {
            List<FrameSceneRecord> records = new List<FrameSceneRecord>();
            if (content == null) return records.ToArray();
            for (int i = 0; i < content.Throwables.Count; i++)
            {
                ThrowableDef item = content.Throwables[i];
                Dictionary<string, object> meta = new Dictionary<string, object>();
                meta["max"] = item.Max;
                meta["speed"] = item.Speed;
                meta["fuse"] = item.Fuse;
                meta["radius"] = item.Radius;
                meta["damage"] = item.Damage;
                meta["duration"] = item.Duration;
                records.Add(new FrameSceneRecord(i, "throwable", item.Key, item.Label, "ready", 0, 0, item.Radius, item.Duration, 0, meta));
            }
            return records.ToArray();
        }

        private static FrameSceneRecord[] BuildDefaultWorldStates(NativeContent content)
        {
            List<FrameSceneRecord> records = new List<FrameSceneRecord>();
            if (content == null) return records.ToArray();
            for (int i = 0; i < content.Doors.Count; i++)
            {
                DoorDef door = content.Doors[i];
                Dictionary<string, object> meta = new Dictionary<string, object>();
                meta["cost"] = door.Cost;
                meta["unlocks"] = door.Unlocks ?? "";
                records.Add(new FrameSceneRecord(records.Count, "door_state", "door_" + i.ToString(CultureInfo.InvariantCulture), door.Name, "closed", door.X, door.Y, door.W, door.H, 0, meta));
            }
            for (int i = 0; i < content.WallWindows.Count; i++)
            {
                WallWindowDef window = content.WallWindows[i];
                Dictionary<string, object> meta = new Dictionary<string, object>();
                meta["hp"] = window.Hp;
                meta["maxHp"] = window.MaxHp;
                meta["cellX"] = window.CellX;
                meta["cellY"] = window.CellY;
                meta["side"] = window.Side;
                meta["chamberDetail"] = window.Chamber != null ? window.Chamber.Detail ?? "" : "";
                meta["chamberBack"] = window.Chamber != null ? window.Chamber.Back.ToArgb().ToString(CultureInfo.InvariantCulture) : "";
                meta["chamberFloor"] = window.Chamber != null ? window.Chamber.Floor.ToArgb().ToString(CultureInfo.InvariantCulture) : "";
                meta["chamberCeil"] = window.Chamber != null ? window.Chamber.Ceil.ToArgb().ToString(CultureInfo.InvariantCulture) : "";
                meta["chamberSide"] = window.Chamber != null ? window.Chamber.Side.ToArgb().ToString(CultureInfo.InvariantCulture) : "";
                meta["chamberAccent"] = window.Chamber != null ? window.Chamber.Accent.ToArgb().ToString(CultureInfo.InvariantCulture) : "";
                records.Add(new FrameSceneRecord(records.Count, "window_state", "window_" + window.Id.ToString(CultureInfo.InvariantCulture), window.Prop, window.Broken ? "broken" : "intact", window.X, window.Y, 1, 1, 0, meta));
            }
            for (int i = 0; i < content.SpawnHoles.Count; i++)
            {
                SpawnHoleDef hole = content.SpawnHoles[i];
                Dictionary<string, object> meta = new Dictionary<string, object>();
                meta["hp"] = hole.Hp;
                meta["maxHp"] = hole.MaxHp;
                meta["room"] = hole.Room ?? "";
                records.Add(new FrameSceneRecord(records.Count, "spawn_hole_state", "spawn_hole_" + i.ToString(CultureInfo.InvariantCulture), hole.Label, "repairable", hole.X, hole.Y, 1, 1, 0, meta));
            }
            for (int i = 0; i < content.Traps.Count; i++)
            {
                TrapDef trap = content.Traps[i];
                Dictionary<string, object> meta = new Dictionary<string, object>();
                meta["cost"] = trap.Cost;
                meta["room"] = trap.Room ?? "";
                records.Add(new FrameSceneRecord(records.Count, "trap_state", "trap_" + i.ToString(CultureInfo.InvariantCulture), trap.Label, "idle", trap.X, trap.Y, 1, 1, 0, meta));
            }
            for (int i = 0; i < content.Props.Count; i++)
            {
                PropDef prop = content.Props[i];
                Dictionary<string, object> meta = new Dictionary<string, object>();
                meta["room"] = prop.Room ?? "";
                meta["hp"] = prop.MaxHp;
                meta["maxHp"] = prop.MaxHp;
                records.Add(new FrameSceneRecord(records.Count, "prop_state", "prop_" + i.ToString(CultureInfo.InvariantCulture), prop.Key, "intact", prop.X, prop.Y, 1, 1, prop.Angle, meta));
            }
            return records.ToArray();
        }

        private static string BuildContentSignature(NativeContent content)
        {
            if (content == null) return "none";
            return (content.MapId ?? "map") + ":" +
                content.MapW.ToString(CultureInfo.InvariantCulture) + "x" +
                content.MapH.ToString(CultureInfo.InvariantCulture) + ":rooms=" +
                content.Rooms.Count.ToString(CultureInfo.InvariantCulture) + ":weapons=" +
                content.Weapons.Count.ToString(CultureInfo.InvariantCulture) + ":props=" +
                content.Props.Count.ToString(CultureInfo.InvariantCulture) + ":wallbuys=" +
                content.WallBuys.Count.ToString(CultureInfo.InvariantCulture);
        }

        private static List<object> ArrayToList(FrameSceneRecord[] values)
        {
            List<object> list = new List<object>();
            if (values == null) return list;
            for (int i = 0; i < values.Length; i++)
            {
                if (values[i] != null) list.Add(values[i].ToDictionary());
            }
            return list;
        }
    }

    internal sealed class FrameSceneCompleteness : IFrameSceneDictionary
    {
        public readonly bool Complete;
        public readonly bool Fresh;
        public readonly bool CamerasComplete;
        public readonly bool MapComplete;
        public readonly bool ContentComplete;
        public readonly bool RuntimeComplete;
        public readonly bool UiComplete;
        public readonly string Missing;

        public FrameSceneCompleteness(bool complete, bool fresh, bool camerasComplete, bool mapComplete, bool contentComplete, bool runtimeComplete, bool uiComplete, string missing)
        {
            Complete = complete;
            Fresh = fresh;
            CamerasComplete = camerasComplete;
            MapComplete = mapComplete;
            ContentComplete = contentComplete;
            RuntimeComplete = runtimeComplete;
            UiComplete = uiComplete;
            Missing = missing ?? "";
        }

        public static FrameSceneCompleteness Evaluate(DeadSignalFrameScene scene)
        {
            List<string> missing = new List<string>();
            bool fresh = IsFresh(scene != null ? scene.CapturedUtc : "");
            bool cameras = scene != null && scene.Cameras != null && scene.Cameras.Length >= (scene.SplitScreen ? 2 : 1);
            bool map = scene != null && scene.Map != null && scene.Map.Width > 0 && scene.Map.Height > 0 && scene.Details != null && scene.Details.MapRows.Length == scene.Map.Height;
            bool content = scene != null && scene.Details != null &&
                scene.Details.Rooms.Length > 0 &&
                scene.Details.WeaponsMetadata.Length > 0 &&
                scene.Details.WeaponSprites.Length > 0 &&
                scene.Details.WeaponSway.Length > 0 &&
                scene.Details.Characters.Length > 0 &&
                scene.Details.CorpseSprites.Length > 0;
            bool runtime = scene != null && scene.Details != null && scene.Details.ActorStates != null && scene.Details.PickupStates != null && scene.Details.CorpseStates != null && scene.Details.WorldStates.Length > 0;
            bool ui = scene != null && scene.Details != null && scene.Details.UiSections.Length > 0;

            string mode = scene != null ? (scene.GameMode ?? "") : "";
            if (mode.IndexOf("deathmatch", StringComparison.OrdinalIgnoreCase) >= 0 && scene != null && scene.Details.ActorStates.Length <= 0) runtime = false;
            if (mode.IndexOf("multiplayer", StringComparison.OrdinalIgnoreCase) >= 0 && scene != null && !HasKind(scene.Details.ActorStates, "remote_player")) runtime = false;
            if (mode.IndexOf("mining", StringComparison.OrdinalIgnoreCase) >= 0 && scene != null && scene.Details.MiningState.Length <= 0) ui = false;
            if (mode.IndexOf("card", StringComparison.OrdinalIgnoreCase) >= 0 && scene != null && scene.Details.TradingCards.Length <= 0) ui = false;
            if (mode.IndexOf("leaderboard", StringComparison.OrdinalIgnoreCase) >= 0 && scene != null && scene.Details.LeaderboardRows.Length <= 0) ui = false;
            if (mode.IndexOf("chat", StringComparison.OrdinalIgnoreCase) >= 0 && scene != null && (scene.Details.ChatLines.Length <= 0 || scene.Details.ServerDialogs.Length <= 0)) ui = false;
            if (scene != null && scene.Menu.Visible && scene.Details.MenuTargets.Length <= 0) ui = false;

            if (!fresh) missing.Add("fresh_capture");
            if (!cameras) missing.Add("cameras");
            if (!map) missing.Add("map_grid");
            if (!content) missing.Add("content_sections");
            if (!runtime) missing.Add("runtime_state");
            if (!ui) missing.Add("ui_sections");
            bool complete = missing.Count == 0;
            return new FrameSceneCompleteness(complete, fresh, cameras, map, content, runtime, ui, string.Join(",", missing.ToArray()));
        }

        public Dictionary<string, object> ToDictionary()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["complete"] = Complete;
            d["fresh"] = Fresh;
            d["camerasComplete"] = CamerasComplete;
            d["mapComplete"] = MapComplete;
            d["contentComplete"] = ContentComplete;
            d["runtimeComplete"] = RuntimeComplete;
            d["uiComplete"] = UiComplete;
            d["missing"] = Missing;
            return d;
        }

        private static bool HasKind(FrameSceneRecord[] records, string kind)
        {
            if (records == null) return false;
            for (int i = 0; i < records.Length; i++)
            {
                if (records[i] != null && string.Equals(records[i].Kind, kind, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        private static bool IsFresh(string capturedUtc)
        {
            DateTime captured;
            if (!DateTime.TryParse(capturedUtc, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out captured)) return false;
            return Math.Abs((DateTime.UtcNow - captured.ToUniversalTime()).TotalMinutes) <= 5.0;
        }
    }

    internal static class FrameSceneProbe
    {
        public static void Run(string buildName)
        {
            string cleanBuild = string.IsNullOrWhiteSpace(buildName) ? "Client" : buildName.Trim();
            string root = AppDomain.CurrentDomain.BaseDirectory;
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string outputDir = Path.Combine(root, "diagnostics", "frame_scene", "frame_scene_" + SafeName(cleanBuild) + "_" + stamp);
            Directory.CreateDirectory(outputDir);

            NativeContent bunker = NativeContent.Load("bunker");
            NativeContent colditz = NativeContent.Load("colditz");
            DeadSignalFrameScene[] scenes = new DeadSignalFrameScene[]
            {
                CreateProbeScene(cleanBuild, bunker, "bunker_horde", "horde_survival_probe", false, false),
                CreateProbeScene(cleanBuild, colditz, "colditz_horde", "horde_survival_probe", false, false),
                CreateProbeScene(cleanBuild, bunker, "split_screen", "horde_split_screen_probe", true, false),
                CreateProbeScene(cleanBuild, bunker, "deathmatch", "deathmatch_probe", false, false),
                CreateProbeScene(cleanBuild, bunker, "multiplayer", "multiplayer_probe", false, false),
                CreateProbeScene(cleanBuild, bunker, "mining", "mining_farm_probe", false, true),
                CreateProbeScene(cleanBuild, bunker, "inventory_cards", "inventory_cards_probe", false, true),
                CreateProbeScene(cleanBuild, bunker, "leaderboard", "leaderboard_probe", false, true),
                CreateProbeScene(cleanBuild, bunker, "chat_server_dialog", "menu_chat_server_probe", false, true)
            };
            string[] files = new string[]
            {
                "01_bunker_scene.json",
                "02_colditz_scene.json",
                "03_split_screen_scene.json",
                "04_deathmatch_scene.json",
                "05_multiplayer_scene.json",
                "06_mining_scene.json",
                "07_inventory_cards_scene.json",
                "08_leaderboard_scene.json",
                "09_chat_server_dialog_scene.json"
            };
            bool allComplete = true;
            for (int i = 0; i < scenes.Length; i++)
            {
                scenes[i].WriteJson(Path.Combine(outputDir, files[i]));
                if (!scenes[i].ValidateCompleteness().Complete) allComplete = false;
            }

            string reportPath = Path.Combine(outputDir, "frame_scene_report.md");
            using (StreamWriter writer = new StreamWriter(reportPath, false))
            {
                writer.WriteLine("# Dead Signal Frame Scene Probe");
                writer.WriteLine();
                writer.WriteLine("Build: `" + cleanBuild + "`");
                writer.WriteLine("Date UTC: `" + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("Schema: `dead_signal_frame_scene_v2`");
                writer.WriteLine();
                writer.WriteLine("The JSON files in this folder are immutable frame-scene packages. They include camera, viewport, exact map rows, content metadata, runtime actors/pickups/corpses, weapon state, HUD values, overlays, split-screen, multiplayer, mining, inventory/trading-card, leaderboard, chat, and server-dialog state without advancing gameplay.");
                writer.WriteLine();
                writer.WriteLine("| Scene | File | Complete | Missing |");
                writer.WriteLine("| --- | --- | --- | --- |");
                for (int i = 0; i < scenes.Length; i++)
                {
                    FrameSceneCompleteness validation = scenes[i].ValidateCompleteness();
                    writer.WriteLine("| " + scenes[i].Details.SceneKind + " | `" + files[i] + "` | " + (validation.Complete ? "yes" : "no") + " | " + (string.IsNullOrEmpty(validation.Missing) ? "-" : validation.Missing) + " |");
                }
            }

            Console.WriteLine("Frame scene probe complete.");
            Console.WriteLine("Folder: " + outputDir);
            Console.WriteLine("Report: " + reportPath);
            if (!allComplete)
            {
                throw new InvalidOperationException("Frame scene probe failed completeness validation. See " + reportPath);
            }
        }

        private static DeadSignalFrameScene CreateProbeScene(string buildName, NativeContent content, string sceneKind, string mode, bool split, bool menu)
        {
            FrameSceneViewport full = new FrameSceneViewport(0, 0, 1280, 720);
            FrameSceneViewport left = new FrameSceneViewport(0, 0, 640, 720);
            FrameSceneViewport right = new FrameSceneViewport(640, 0, 640, 720);
            FrameSceneCamera[] cameras = split
                ? new FrameSceneCamera[]
                {
                    new FrameSceneCamera("player1", content.PlayerStartX, content.PlayerStartY, 0.0, content.PlayerStartAngle, 0.0, 0.0, 1.0472, false, "standing", left),
                    new FrameSceneCamera("player2", content.PlayerStartX + 1.25, content.PlayerStartY + 0.75, 0.0, content.PlayerStartAngle + 0.35, 0.0, 0.0, 1.0472, false, "standing", right)
                }
                : new FrameSceneCamera[] { new FrameSceneCamera("player1", content.PlayerStartX, content.PlayerStartY, 0.0, content.PlayerStartAngle, 0.0, 0.0, 1.0472, false, "standing", full) };
            FrameSceneWeapon[] weapons = BuildProbeWeapons(content);
            FrameSceneRecord[] actors = BuildProbeActors(content, sceneKind, mode, split);
            FrameSceneRecord[] pickupStates = BuildProbePickupStates(content);
            FrameSceneRecord[] corpseStates = BuildProbeCorpseStates(content);
            FrameSceneRecord[] uiSections = BuildProbeUiSections(sceneKind, menu);
            FrameSceneRecord[] menuTargets = BuildProbeMenuTargets(sceneKind, menu);
            FrameSceneRecord[] tradingCards = BuildProbeTradingCards(sceneKind);
            FrameSceneRecord[] leaderboardRows = BuildProbeLeaderboardRows(sceneKind);
            FrameSceneRecord[] chatLines = BuildProbeChatLines(sceneKind);
            FrameSceneRecord[] miningState = BuildProbeMiningState(sceneKind);
            FrameSceneRecord[] serverDialogs = BuildProbeServerDialogs(sceneKind);
            FrameSceneDetails details = FrameSceneDetails.FromContent(content, sceneKind, actors, pickupStates, corpseStates, uiSections, menuTargets, tradingCards, leaderboardRows, chatLines, miningState, serverDialogs);
            return new DeadSignalFrameScene(
                buildName,
                DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                content.MapId,
                mode,
                !menu,
                menu,
                false,
                split,
                cameras,
                new FrameSceneMap(content.MapId, content.MapW, content.MapH, content.Rooms.Count, content.Doors.Count, content.WallWindows.Count, content.WallBuys.Count, content.Spawns.Count, content.Tex.Count, content.StartRoomId, content.StartRoomName),
                new FrameSceneWorld(content.Doors.Count, 0, content.Props.Count, CountDestructibleProps(content), content.Traps.Count, content.SpawnHoles.Count, content.WallWindows.Count, content.MapId == "colditz" ? 18 : 0, content.MysteryBox != null ? 1 : 0, Math.Max(0, content.MapW * content.MapH), false),
                new FrameSceneSprites(content.MapId == "colditz" ? 0 : 12, 11, split ? 1 : 0, 0, 6, 4, 2, 8, 5),
                weapons,
                new FrameSceneHud(1, 0, 500, 0, 100.0, 0.0, 1, menu ? "Choose a profile" : content.WaveLabel + " 1", ""),
                new FrameSceneOverlays(false, false, menu, false, false, false, false, false, true, menu ? "none" : "none"),
                new FrameSceneMenu(menu, menu ? sceneKind : "", 0, menu ? "Choose a profile" : "", "", menuTargets.Length),
                details);
        }

        private static FrameSceneRecord[] BuildProbeActors(NativeContent content, string sceneKind, string mode, bool split)
        {
            List<FrameSceneRecord> records = new List<FrameSceneRecord>();
            Dictionary<string, object> playerMeta = new Dictionary<string, object>();
            playerMeta["profile"] = "Probe Player";
            playerMeta["weapon"] = content.Weapons.Count > 0 ? content.Weapons[0].Id : "";
            records.Add(new FrameSceneRecord(0, "local_player", "player1", "Player 1", "alive", content.PlayerStartX, content.PlayerStartY, 0.42, 1.0, content.PlayerStartAngle, playerMeta));
            if (split)
            {
                Dictionary<string, object> splitMeta = new Dictionary<string, object>();
                splitMeta["profile"] = "Probe Player 2";
                splitMeta["weapon"] = content.Weapons.Count > 1 ? content.Weapons[1].Id : "";
                records.Add(new FrameSceneRecord(1, "split_player", "player2", "Player 2", "alive", content.PlayerStartX + 1.25, content.PlayerStartY + 0.75, 0.42, 1.0, content.PlayerStartAngle + 0.35, splitMeta));
            }
            if (mode.IndexOf("deathmatch", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                for (int i = 0; i < 4; i++)
                {
                    Dictionary<string, object> meta = new Dictionary<string, object>();
                    meta["skillTier"] = i == 0 ? "New" : i == 1 ? "Casual" : i == 2 ? "Regular" : "Veteran";
                    meta["weapon"] = content.Weapons.Count > i ? content.Weapons[i].Id : "";
                    records.Add(new FrameSceneRecord(records.Count, "deathmatch_bot", "bot_" + i.ToString(CultureInfo.InvariantCulture), "Probe Bot " + (i + 1).ToString(CultureInfo.InvariantCulture), "seeking", content.PlayerStartX + 2 + i, content.PlayerStartY + 1 + i * 0.5, 0.42, 1.0, content.PlayerStartAngle + i * 0.2, meta));
                }
            }
            else if (mode.IndexOf("multiplayer", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                Dictionary<string, object> meta = new Dictionary<string, object>();
                meta["networkId"] = "remote_probe_1";
                meta["weapon"] = content.Weapons.Count > 1 ? content.Weapons[1].Id : "";
                records.Add(new FrameSceneRecord(records.Count, "remote_player", "remote_probe_1", "Remote Friend", "alive", content.PlayerStartX + 2.25, content.PlayerStartY + 1.2, 0.42, 1.0, content.PlayerStartAngle + 0.4, meta));
            }
            else
            {
                int enemyCount = string.Equals(content.MapId, "colditz", StringComparison.OrdinalIgnoreCase) ? 3 : 4;
                for (int i = 0; i < enemyCount; i++)
                {
                    ZombieCategoryDef enemy = content.Zombies.Count > 0 ? content.Zombies[Math.Min(i, content.Zombies.Count - 1)] : null;
                    Dictionary<string, object> meta = new Dictionary<string, object>();
                    meta["category"] = enemy != null ? enemy.Key : "enemy";
                    meta["hp"] = enemy != null ? enemy.Hp : 60.0;
                    records.Add(new FrameSceneRecord(records.Count, "enemy", enemy != null ? enemy.Key + "_" + i.ToString(CultureInfo.InvariantCulture) : "enemy_" + i.ToString(CultureInfo.InvariantCulture), enemy != null ? enemy.Name : "Enemy", "active", content.PlayerStartX + 2 + i * 0.75, content.PlayerStartY + 2 + i * 0.45, enemy != null ? enemy.Radius : 0.25, enemy != null ? enemy.Size : 0.9, content.PlayerStartAngle + i * 0.4, meta));
                }
            }
            return records.ToArray();
        }

        private static FrameSceneRecord[] BuildProbePickupStates(NativeContent content)
        {
            List<FrameSceneRecord> records = new List<FrameSceneRecord>();
            string[] kinds = new string[] { "ammo", "health", "armor", "weapon", "nuke", "amuletShard" };
            for (int i = 0; i < kinds.Length; i++)
            {
                Dictionary<string, object> meta = new Dictionary<string, object>();
                meta["life"] = 12.0 - i;
                meta["kind"] = kinds[i];
                records.Add(new FrameSceneRecord(i, "pickup_state", "pickup_" + i.ToString(CultureInfo.InvariantCulture), kinds[i], "available", content.PlayerStartX + 1.2 + i * 0.4, content.PlayerStartY + 0.75, 0.35, 0.35, 0, meta));
            }
            return records.ToArray();
        }

        private static FrameSceneRecord[] BuildProbeCorpseStates(NativeContent content)
        {
            List<FrameSceneRecord> records = new List<FrameSceneRecord>();
            for (int i = 0; i < 2; i++)
            {
                Dictionary<string, object> meta = new Dictionary<string, object>();
                meta["frame"] = i;
                meta["age"] = 2.0 + i;
                records.Add(new FrameSceneRecord(i, "corpse_state", "corpse_" + i.ToString(CultureInfo.InvariantCulture), "Corpse " + i.ToString(CultureInfo.InvariantCulture), "persisting", content.PlayerStartX + 3.1 + i, content.PlayerStartY + 1.4, 0.72, 1.16, content.PlayerStartAngle, meta));
            }
            return records.ToArray();
        }

        private static FrameSceneRecord[] BuildProbeUiSections(string sceneKind, bool menu)
        {
            List<FrameSceneRecord> records = new List<FrameSceneRecord>();
            records.Add(new FrameSceneRecord(0, "ui_section", "hud", "HUD", "ready", 0, 0, 1280, 720, 0, Meta("required", true)));
            records.Add(new FrameSceneRecord(1, "ui_section", "chat", "Chat", sceneKind.IndexOf("chat", StringComparison.OrdinalIgnoreCase) >= 0 ? "open" : "available", 0, 0, 1280, 120, 0, Meta("required", sceneKind.IndexOf("chat", StringComparison.OrdinalIgnoreCase) >= 0)));
            records.Add(new FrameSceneRecord(2, "ui_section", "mining", "Mining Farm", sceneKind.IndexOf("mining", StringComparison.OrdinalIgnoreCase) >= 0 ? "open" : "available", 0, 0, 1280, 720, 0, Meta("required", sceneKind.IndexOf("mining", StringComparison.OrdinalIgnoreCase) >= 0)));
            records.Add(new FrameSceneRecord(3, "ui_section", "inventory_cards", "Inventory Cards", sceneKind.IndexOf("card", StringComparison.OrdinalIgnoreCase) >= 0 ? "open" : "available", 0, 0, 1280, 720, 0, Meta("required", sceneKind.IndexOf("card", StringComparison.OrdinalIgnoreCase) >= 0)));
            records.Add(new FrameSceneRecord(4, "ui_section", "leaderboard", "Leaderboard", sceneKind.IndexOf("leaderboard", StringComparison.OrdinalIgnoreCase) >= 0 ? "open" : "available", 0, 0, 1280, 720, 0, Meta("required", sceneKind.IndexOf("leaderboard", StringComparison.OrdinalIgnoreCase) >= 0)));
            records.Add(new FrameSceneRecord(5, "ui_section", "menu", "Menu", menu ? "open" : "available", 0, 0, 1280, 720, 0, Meta("required", menu)));
            return records.ToArray();
        }

        private static FrameSceneRecord[] BuildProbeMenuTargets(string sceneKind, bool menu)
        {
            if (!menu) return new FrameSceneRecord[0];
            string[] names = new string[] { "Start Game", "Maps", "Mining Farm", "Inventory", "Leaderboards", "Settings" };
            FrameSceneRecord[] records = new FrameSceneRecord[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                Dictionary<string, object> meta = new Dictionary<string, object>();
                meta["page"] = sceneKind;
                meta["action"] = names[i];
                records[i] = new FrameSceneRecord(i, "menu_target", "target_" + i.ToString(CultureInfo.InvariantCulture), names[i], i == 0 ? "focused" : "idle", 120 + (i % 2) * 460, 160 + (i / 2) * 90, 380, 64, 0, meta);
            }
            return records;
        }

        private static FrameSceneRecord[] BuildProbeTradingCards(string sceneKind)
        {
            List<FrameSceneRecord> records = new List<FrameSceneRecord>();
            records.Add(new FrameSceneRecord(0, "trading_card", "pink_pistol", "Pink Pistol", "official_market", 0, 0, 1, 5, 0, Meta("rarity", "rare")));
            records.Add(new FrameSceneRecord(1, "trading_card", "red_pistol", "Red Pistol", "official_market", 0, 0, 1, 1000, 0, Meta("rarity", "uncommon")));
            if (sceneKind.IndexOf("card", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                records.Add(new FrameSceneRecord(2, "owned_card", "pink_pistol_1", "Pink Pistol 1/5", "equipped_preview", 0, 0, 1, 5, 0, Meta("asset", "bunker_pistol")));
            }
            return records.ToArray();
        }

        private static FrameSceneRecord[] BuildProbeLeaderboardRows(string sceneKind)
        {
            List<FrameSceneRecord> records = new List<FrameSceneRecord>();
            records.Add(new FrameSceneRecord(0, "leaderboard_row", "row_1", "ProbePlayer", "global", 0, 0, 10, 12500, 0, Meta("kills", 220)));
            if (sceneKind.IndexOf("leaderboard", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                records.Add(new FrameSceneRecord(1, "leaderboard_run", "run_probe_1", "ProbePlayer Run", "survived", 0, 0, 8, 4270, 0, Meta("map", "bunker")));
            }
            return records.ToArray();
        }

        private static FrameSceneRecord[] BuildProbeChatLines(string sceneKind)
        {
            if (sceneKind.IndexOf("chat", StringComparison.OrdinalIgnoreCase) < 0) return new FrameSceneRecord[0];
            return new FrameSceneRecord[]
            {
                new FrameSceneRecord(0, "chat_line", "chat_1", "ProbePlayer", "lobby", 0, 0, 0, 0, 0, Meta("message", "Ready?")),
                new FrameSceneRecord(1, "chat_line", "chat_2", "Remote Friend", "match", 0, 0, 0, 0, 0, Meta("message", "Opening courtyard door."))
            };
        }

        private static FrameSceneRecord[] BuildProbeMiningState(string sceneKind)
        {
            List<FrameSceneRecord> records = new List<FrameSceneRecord>();
            records.Add(new FrameSceneRecord(0, "mining_state", "block_timer", "Next Block", "counting_down", 0, 0, 600, 100, 0, Meta("secondsRemaining", 420)));
            records.Add(new FrameSceneRecord(1, "mining_state", "farm_power", "Farm Power", "active", 0, 0, 128, 1000, 0, Meta("totalPower", 9400)));
            return records.ToArray();
        }

        private static FrameSceneRecord[] BuildProbeServerDialogs(string sceneKind)
        {
            if (sceneKind.IndexOf("chat", StringComparison.OrdinalIgnoreCase) < 0 && sceneKind.IndexOf("server", StringComparison.OrdinalIgnoreCase) < 0) return new FrameSceneRecord[0];
            return new FrameSceneRecord[]
            {
                new FrameSceneRecord(0, "server_dialog", "server_unavailable", "Server Unavailable", "closed", 0, 0, 520, 220, 0, Meta("blocking", true)),
                new FrameSceneRecord(1, "server_dialog", "server_address", "Server Address", "ready", 0, 0, 520, 220, 0, Meta("blocking", false))
            };
        }

        private static Dictionary<string, object> Meta(string key, object value)
        {
            Dictionary<string, object> meta = new Dictionary<string, object>();
            meta[key] = value;
            return meta;
        }

        private static FrameSceneWeapon[] BuildProbeWeapons(NativeContent content)
        {
            int count = Math.Min(4, content.Weapons.Count);
            if (count <= 0) return new FrameSceneWeapon[0];
            FrameSceneWeapon[] weapons = new FrameSceneWeapon[count];
            for (int i = 0; i < count; i++)
            {
                WeaponDef def = content.Weapons[i];
                weapons[i] = new FrameSceneWeapon(i, def.Id, def.Name, def.Role, def.Owned || i == 0, def.Owned || i == 0 ? def.MagSize : 0, Math.Max(0, def.Reserve), Math.Max(0, def.MagSize), 0, 0.0, 0.0, 0.0);
            }
            return weapons;
        }

        private static int CountDestructibleProps(NativeContent content)
        {
            int count = 0;
            if (content == null || content.Props == null || content.PropVisuals == null) return 0;
            for (int i = 0; i < content.Props.Count; i++)
            {
                PropVisualDef visual;
                PropDef prop = content.Props[i];
                if (prop.MaxHp > 0) { count++; continue; }
                if (content.PropVisuals.TryGetValue(prop.Key, out visual) && visual.MaxHp > 0) count++;
            }
            return count;
        }

        private static string SafeName(string value)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) value = value.Replace(c, '_');
            return value.Replace(' ', '_');
        }
    }
}
