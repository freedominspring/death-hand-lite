using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace DeadSignalNative
{
    internal static class ExplorationSmpBlocks
    {
        public const int Air = 0;
        public const int Grass = 1;
        public const int Dirt = 2;
        public const int Stone = 3;
        public const int ApocalypseConcrete = 4;
        public const int CastleStone = 5;
        public const int ForestLoam = 6;
        public const int FuturistAlloy = 7;
        public const int AlienCrystal = 8;
        public const int Bedrock = 9;
        public const int WoodLog = 10;
        public const int IronOre = 11;
        public const int CoalOre = 12;
        public const int WoodPlanks = 13;
        public const int Leaves = 14;
        public const int CampLantern = 20;
        public const int FieldBedroll = 21;
        public const int StorageCrate = 22;
        public const int WaypointFlag = 23;
        public const int CookPot = 24;
        public const int WaterPurifier = 25;
        public const int BarricadeKit = 26;
        public const int RepairBenchKit = 27;
        public const int ClaimBeacon = 28;
        public const int BlueprintLectern = 29;
        public const int TravelAnchor = 30;
        public const int FieldWorkbenchStation = 31;
        public const int GardenPlot = 32;
        public const int FieldForgeStation = 33;
        public const int FieldGunsmithStation = 34;
        public const int FieldScienceFabricatorStation = 35;
        public const int FieldArcaneAltarStation = 36;
        public const int FieldAmmoPressStation = 37;
        public const int FieldMedicalStation = 38;

        public static bool IsValid(int blockId)
        {
            return (blockId >= Air && blockId <= Leaves) || (blockId >= CampLantern && blockId <= FieldMedicalStation);
        }
    }

    internal sealed class ExplorationSmpChunk
    {
        public int X;
        public int Y;
        public int Z;
        public int Size;
        public string Key = "";
        public string Seed = "";
        public string Biome = "";
        public string Hash = "";
        public int[] Blocks = new int[0];
        public int NonAirBlocks;
        public int SurfaceSample;
        public int EditCount;
        public int GeneratorVersion = 1;
    }

    internal sealed class ExplorationSmpBiomeInfo
    {
        public string Id = "";
        public string Name = "";
        public string Theme = "";
        public bool AllowsVillages;
        public bool NightEnemies;
    }

    internal sealed class ExplorationSmpHarvestNode
    {
        public string NodeId = "";
        public string NodeType = "";
        public string Label = "";
        public string OutputSummary = "";
        public string Skill = "";
        public int Frame;
        public int X;
        public int Y;
        public int Z;
        public int BlockId;
    }

    internal static class ExplorationSmpHarvestNodes
    {
        public static ExplorationSmpHarvestNode ForBlock(int x, int y, int z, int blockId, string biomeId)
        {
            int id = Math.Max(0, blockId);
            if (id > ExplorationSmpBlocks.WoodPlanks) return null;
            if (id == ExplorationSmpBlocks.Air) return null;
            uint hash = Hash(x, y, z, id);
            string biome = (biomeId ?? "").Trim().ToLowerInvariant();
            string nodeType = "";
            if (id == ExplorationSmpBlocks.Grass && hash % 36u == 0u) nodeType = Choice(hash, "berries", "medicinal_herb", "cave_mushroom");
            else if (id == ExplorationSmpBlocks.Dirt && hash % 22u == 0u) nodeType = Choice(hash, "medicinal_herb", "cave_mushroom");
            else if (id == ExplorationSmpBlocks.Stone && hash % 20u == 0u) nodeType = Choice(hash, "raw_iron", "coal", "oil", "tool_cache");
            else if (id == ExplorationSmpBlocks.ApocalypseConcrete && hash % 28u == 0u) nodeType = Choice(hash, "copper_scrap", "scrap_metal", "ammo_pouch", "tool_cache", "oil");
            else if (id == ExplorationSmpBlocks.CastleStone && hash % 22u == 0u) nodeType = Choice(hash, "scrap_metal", "tool_cache", "medicinal_herb", "ammo_pouch");
            else if (id == ExplorationSmpBlocks.FuturistAlloy && hash % 74u == 0u) nodeType = Choice(hash, "circuit", "energy_cells", "scrap_metal");
            else if (id == ExplorationSmpBlocks.AlienCrystal && hash % 86u == 0u) nodeType = biome == "deep_dungeon" ? Choice(hash, "deep_core", "crystal", "alien_fungus") : Choice(hash, "crystal", "alien_fungus");
            else if (id == ExplorationSmpBlocks.Bedrock && hash % (biome == "deep_dungeon" ? 34u : 7u) == 0u) nodeType = biome == "deep_dungeon" ? Choice(hash, "deep_core", "coal", "crystal") : "deep_core";
            else if (id == ExplorationSmpBlocks.WoodLog && hash % 42u == 0u) nodeType = Choice(hash, "wood_resin", "tool_cache", "berries");
            else if (id == ExplorationSmpBlocks.IronOre && hash % 90u == 0u) nodeType = Choice(hash, "raw_iron", "raw_iron", "copper_scrap");
            else if (id == ExplorationSmpBlocks.CoalOre && hash % 90u == 0u) nodeType = Choice(hash, "coal", "coal", "oil");
            else if (id == ExplorationSmpBlocks.WoodPlanks && hash % 30u == 0u) nodeType = Choice(hash, "wood_resin", "tool_cache");
            if (string.IsNullOrWhiteSpace(nodeType)) return null;
            ExplorationSmpHarvestNode node = NodeByType(nodeType);
            if (node == null) return null;
            node.X = x;
            node.Y = y;
            node.Z = z;
            node.BlockId = id;
            node.NodeId = "smp_harvest:" + x.ToString(CultureInfo.InvariantCulture) + ":" + y.ToString(CultureInfo.InvariantCulture) + ":" + z.ToString(CultureInfo.InvariantCulture) + ":" + node.NodeType;
            return node;
        }

        private static uint Hash(int x, int y, int z, int blockId)
        {
            unchecked
            {
                uint h = 0x045d9f3bu;
                h ^= (uint)(x * 73856093);
                h ^= (uint)(y * 19349663);
                h ^= (uint)(z * 83492791);
                h ^= (uint)(blockId * (int)2654435761u);
                h ^= h >> 16;
                h *= 2246822507u;
                h ^= h >> 13;
                return h;
            }
        }

        private static string Choice(uint hash, params string[] choices)
        {
            if (choices == null || choices.Length == 0) return "";
            return choices[(int)(hash % (uint)choices.Length)] ?? "";
        }

        private static ExplorationSmpHarvestNode NodeByType(string nodeType)
        {
            switch ((nodeType ?? "").Trim().ToLowerInvariant())
            {
                case "berries": return Node("berries", "Wild Berries", "Ration x1", "survival", 0);
                case "medicinal_herb": return Node("medicinal_herb", "Medicinal Herb", "Medicinal Herb x1", "survival", 1);
                case "raw_iron": return Node("raw_iron", "Raw Iron Seam", "Raw Iron x2", "mining", 2);
                case "coal": return Node("coal", "Coal Seam", "Coal Chunk x2", "mining", 3);
                case "copper_scrap": return Node("copper_scrap", "Copper Scrap", "Copper Scrap x2", "building", 4);
                case "scrap_metal": return Node("scrap_metal", "Scrap Metal", "Scrap Metal x2", "building", 5);
                case "wood_resin": return Node("wood_resin", "Wood Resin", "Wood Resin x1", "survival", 6);
                case "cave_mushroom": return Node("cave_mushroom", "Cave Mushroom", "Cave Mushroom x1", "survival", 7);
                case "crystal": return Node("crystal", "Crystal Growth", "Alien Crystal Shard x2", "magic", 8);
                case "alien_fungus": return Node("alien_fungus", "Alien Fungus", "Alien Fungus x1", "magic", 9);
                case "circuit": return Node("circuit", "Circuit Scrap", "Circuit Scrap x2", "firearms", 10);
                case "energy_cells": return Node("energy_cells", "Energy Cell Cluster", "Energy Cells x8", "firearms", 11);
                case "ammo_pouch": return Node("ammo_pouch", "Old Ammo Pouch", "Pistol Rounds x12", "firearms", 12);
                case "tool_cache": return Node("tool_cache", "Tool Parts Cache", "Tool Parts x1", "building", 13);
                case "oil": return Node("oil", "Oil Sample", "Oil Sample x1", "exploration", 14);
                case "deep_core": return Node("deep_core", "Deep Core Fragment", "Deep Core Fragment x1", "exploration", 15);
                default: return null;
            }
        }

        private static ExplorationSmpHarvestNode Node(string nodeType, string label, string outputSummary, string skill, int frame)
        {
            return new ExplorationSmpHarvestNode
            {
                NodeType = nodeType,
                Label = label,
                OutputSummary = outputSummary,
                Skill = skill,
                Frame = Math.Max(0, Math.Min(15, frame))
            };
        }
    }

    internal sealed class ExplorationSmpSurveyMarker
    {
        public string MarkerId = "";
        public string MarkerType = "";
        public string Label = "";
        public string Summary = "";
        public string Skill = "";
        public int Frame;
        public int X;
        public int Y;
        public int Z;
        public int BlockId;
        public int Xp;
    }

    internal static class ExplorationSmpSurveyMarkers
    {
        public static ExplorationSmpSurveyMarker ForBlock(int x, int y, int z, int blockId, string biomeId)
        {
            int id = Math.Max(0, blockId);
            if (id > ExplorationSmpBlocks.WoodPlanks) return null;
            if (id == ExplorationSmpBlocks.Air) return null;
            uint hash = Hash(x, y, z, id);
            string biome = (biomeId ?? "").Trim().ToLowerInvariant();
            string markerType = "";

            if (biome == "deep_dungeon" && (id == ExplorationSmpBlocks.Bedrock || id == ExplorationSmpBlocks.Stone || id == ExplorationSmpBlocks.CastleStone) && hash % 9u == 0u) markerType = "dungeon_sigil";
            else if (biome == "zombie_apocalypse" && id == ExplorationSmpBlocks.ApocalypseConcrete && hash % 13u == 0u) markerType = "apocalypse_route";
            else if (biome == "oppressed_germany" && id == ExplorationSmpBlocks.CastleStone && hash % 13u == 0u) markerType = "checkpoint_map";
            else if ((biome == "peaceful_forest" || biome == "forest") && (id == ExplorationSmpBlocks.WoodLog || id == ExplorationSmpBlocks.WoodPlanks || id == ExplorationSmpBlocks.ForestLoam || id == ExplorationSmpBlocks.Grass) && hash % 17u == 0u) markerType = "forest_trail";
            else if (biome == "river_valley" && (id == ExplorationSmpBlocks.Dirt || id == ExplorationSmpBlocks.Stone || id == ExplorationSmpBlocks.Grass) && hash % 17u == 0u) markerType = "river_gauge";
            else if (biome == "industrial_ruins" && (id == ExplorationSmpBlocks.ApocalypseConcrete || id == ExplorationSmpBlocks.IronOre || id == ExplorationSmpBlocks.CoalOre) && hash % 15u == 0u) markerType = "industrial_caution";
            else if (biome == "futurist_zone" && id == ExplorationSmpBlocks.FuturistAlloy && hash % 11u == 0u) markerType = "futurist_relay";
            else if (biome == "alien_crashlands" && id == ExplorationSmpBlocks.AlienCrystal && hash % 11u == 0u) markerType = "alien_rune";
            else if (id == ExplorationSmpBlocks.Stone && hash % 61u == 0u) markerType = "dungeon_sigil";

            if (string.IsNullOrWhiteSpace(markerType)) return null;
            ExplorationSmpSurveyMarker marker = MarkerByType(markerType);
            if (marker == null) return null;
            marker.X = x;
            marker.Y = y;
            marker.Z = z;
            marker.BlockId = id;
            marker.MarkerId = "smp_survey:" + x.ToString(CultureInfo.InvariantCulture) + ":" + y.ToString(CultureInfo.InvariantCulture) + ":" + z.ToString(CultureInfo.InvariantCulture) + ":" + marker.MarkerType;
            return marker;
        }

        private static uint Hash(int x, int y, int z, int blockId)
        {
            unchecked
            {
                uint h = 0x6d2b79f5u;
                h ^= (uint)(x * 73856093);
                h ^= (uint)(y * 19349663);
                h ^= (uint)(z * 83492791);
                h ^= (uint)(blockId * (int)2654435761u);
                h ^= h >> 16;
                h *= 2246822507u;
                h ^= h >> 13;
                return h;
            }
        }

        private static ExplorationSmpSurveyMarker MarkerByType(string markerType)
        {
            switch ((markerType ?? "").Trim().ToLowerInvariant())
            {
                case "apocalypse_route": return Marker("apocalypse_route", "Evacuation Survey Tag", "Old route scratches describe nearby danger lanes.", 0, 10);
                case "checkpoint_map": return Marker("checkpoint_map", "Checkpoint Survey Plaque", "Pinned map scraps record patrol and gate lines.", 1, 11);
                case "forest_trail": return Marker("forest_trail", "Forest Trail Marker", "Carved marks point toward forage and safe footing.", 2, 9);
                case "river_gauge": return Marker("river_gauge", "River Gauge Plate", "A water gauge helps read valley crossings.", 3, 10);
                case "industrial_caution": return Marker("industrial_caution", "Industrial Survey Plate", "Rusty hazard plates identify salvage routes.", 4, 11);
                case "futurist_relay": return Marker("futurist_relay", "Futurist Relay Plate", "A live relay panel maps power flow through the block.", 5, 12);
                case "alien_rune": return Marker("alien_rune", "Alien Rune Marker", "Crystal glyphs hum with mapped alien geometry.", 6, 13);
                case "dungeon_sigil": return Marker("dungeon_sigil", "Dungeon Depth Sigil", "A cracked warning sigil marks a deeper route.", 7, 14);
                default: return null;
            }
        }

        private static ExplorationSmpSurveyMarker Marker(string markerType, string label, string summary, int frame, int xp)
        {
            return new ExplorationSmpSurveyMarker
            {
                MarkerType = markerType,
                Label = label,
                Summary = summary,
                Skill = "exploration",
                Frame = Math.Max(0, Math.Min(7, frame)),
                Xp = Math.Max(0, Math.Min(1000, xp))
            };
        }
    }

    internal sealed class ExplorationSmpProspectSample
    {
        public string SampleId = "";
        public string SampleType = "";
        public string Label = "";
        public string Hint = "";
        public string Resource = "";
        public string Skill = "";
        public int Frame;
        public int X;
        public int Y;
        public int Z;
        public int BlockId;
        public int Xp;
    }

    internal static class ExplorationSmpProspectSamples
    {
        public static ExplorationSmpProspectSample ForBlock(int x, int y, int z, int blockId, string biomeId)
        {
            int id = Math.Max(0, blockId);
            if (id > ExplorationSmpBlocks.WoodPlanks) return null;
            if (id == ExplorationSmpBlocks.Air) return null;
            uint hash = Hash(x, y, z, id);
            string biome = (biomeId ?? "").Trim().ToLowerInvariant();
            string sampleType = "";

            if (id == ExplorationSmpBlocks.IronOre && hash % 9u == 0u) sampleType = "iron_chip";
            else if (id == ExplorationSmpBlocks.CoalOre && hash % 9u == 0u) sampleType = "coal_sample";
            else if (id == ExplorationSmpBlocks.ApocalypseConcrete && hash % 18u == 0u) sampleType = Choice(hash, "copper_glint", "oil_stain");
            else if (id == ExplorationSmpBlocks.Stone && hash % 37u == 0u) sampleType = Choice(hash, "iron_chip", "coal_sample", "oil_stain");
            else if (id == ExplorationSmpBlocks.CastleStone && hash % 31u == 0u) sampleType = Choice(hash, "iron_chip", "copper_glint");
            else if (id == ExplorationSmpBlocks.Bedrock && (biome == "deep_dungeon" || hash % 43u == 0u) && hash % 19u == 0u) sampleType = "deep_core";
            else if (id == ExplorationSmpBlocks.AlienCrystal && hash % 17u == 0u) sampleType = "alien_crystal";
            else if (id == ExplorationSmpBlocks.FuturistAlloy && hash % 17u == 0u) sampleType = "futurist_circuit";
            else if ((id == ExplorationSmpBlocks.WoodLog || id == ExplorationSmpBlocks.ForestLoam || id == ExplorationSmpBlocks.Grass) && (biome == "peaceful_forest" || biome == "forest" || biome == "river_valley") && hash % 21u == 0u) sampleType = "forest_resin";

            if (string.IsNullOrWhiteSpace(sampleType)) return null;
            ExplorationSmpProspectSample sample = SampleByType(sampleType);
            if (sample == null) return null;
            sample.X = x;
            sample.Y = y;
            sample.Z = z;
            sample.BlockId = id;
            sample.SampleId = "smp_prospect:" + x.ToString(CultureInfo.InvariantCulture) + ":" + y.ToString(CultureInfo.InvariantCulture) + ":" + z.ToString(CultureInfo.InvariantCulture) + ":" + sample.SampleType;
            return sample;
        }

        private static uint Hash(int x, int y, int z, int blockId)
        {
            unchecked
            {
                uint h = 0x7f4a7c15u;
                h ^= (uint)(x * 73856093);
                h ^= (uint)(y * 19349663);
                h ^= (uint)(z * 83492791);
                h ^= (uint)(blockId * (int)2654435761u);
                h ^= h >> 16;
                h *= 2246822507u;
                h ^= h >> 13;
                return h;
            }
        }

        private static string Choice(uint hash, params string[] choices)
        {
            if (choices == null || choices.Length == 0) return "";
            return choices[(int)(hash % (uint)choices.Length)] ?? "";
        }

        private static ExplorationSmpProspectSample SampleByType(string sampleType)
        {
            switch ((sampleType ?? "").Trim().ToLowerInvariant())
            {
                case "iron_chip": return Sample("iron_chip", "Iron Chip Sample", "Iron-bearing stone nearby. Metal tools and firearm parts start here.", "Raw Iron", "mining", 0, 9);
                case "coal_sample": return Sample("coal_sample", "Coal Seam Sample", "Coal and carbon-rich seams can fuel ammunition and forge work.", "Coal Chunk", "mining", 1, 9);
                case "copper_glint": return Sample("copper_glint", "Copper Scrap Glint", "Broken concrete can hide wire, scrap, and simple machine parts.", "Copper Scrap", "building", 2, 8);
                case "oil_stain": return Sample("oil_stain", "Oil Stain Sample", "Dark seepage marks maintenance oil for jammed weapons and machines.", "Oil Sample", "exploration", 3, 9);
                case "deep_core": return Sample("deep_core", "Deep Core Shard Mark", "Rare deep layers can expose unstable core fragments.", "Deep Core Fragment", "exploration", 4, 13);
                case "alien_crystal": return Sample("alien_crystal", "Alien Crystal Vein", "Alien growths point toward crystal shards and plasma crafting.", "Alien Crystal Shard", "magic", 5, 12);
                case "futurist_circuit": return Sample("futurist_circuit", "Futurist Circuit Vein", "Powered alloy panels can contain circuits and energy cells.", "Circuit Scrap", "firearms", 6, 12);
                case "forest_resin": return Sample("forest_resin", "Forest Resin Sample", "Healthy bark and loam can reveal resin, herbs, and forage.", "Wood Resin", "survival", 7, 8);
                default: return null;
            }
        }

        private static ExplorationSmpProspectSample Sample(string sampleType, string label, string hint, string resource, string skill, int frame, int xp)
        {
            return new ExplorationSmpProspectSample
            {
                SampleType = sampleType,
                Label = label,
                Hint = hint,
                Resource = resource,
                Skill = skill,
                Frame = Math.Max(0, Math.Min(7, frame)),
                Xp = Math.Max(0, Math.Min(1000, xp))
            };
        }
    }

    internal sealed class ExplorationSmpAttributeShrine
    {
        public string ShrineId = "";
        public string ShrineType = "";
        public string Attribute = "";
        public string Label = "";
        public string Lesson = "";
        public string Skill = "";
        public int Frame;
        public int X;
        public int Y;
        public int Z;
        public int BlockId;
        public int Xp;
    }

    internal static class ExplorationSmpAttributeShrines
    {
        public static ExplorationSmpAttributeShrine ForBlock(int x, int y, int z, int blockId, string biomeId)
        {
            int id = Math.Max(0, blockId);
            if (id <= ExplorationSmpBlocks.Air || id > ExplorationSmpBlocks.WoodPlanks) return null;
            uint hash = Hash(x, y, z, id);
            string biome = (biomeId ?? "").Trim().ToLowerInvariant();
            string shrineType = "";

            if ((id == ExplorationSmpBlocks.IronOre || id == ExplorationSmpBlocks.Stone || id == ExplorationSmpBlocks.CastleStone) && hash % 47u == 0u) shrineType = "strength_forge";
            else if ((id == ExplorationSmpBlocks.WoodPlanks || id == ExplorationSmpBlocks.ApocalypseConcrete || id == ExplorationSmpBlocks.FuturistAlloy) && hash % 53u == 0u) shrineType = "dexterity_path";
            else if ((id == ExplorationSmpBlocks.ForestLoam || id == ExplorationSmpBlocks.Grass || id == ExplorationSmpBlocks.Dirt) && (biome == "peaceful_forest" || biome == "forest" || biome == "river_valley") && hash % 43u == 0u) shrineType = "endurance_ward";
            else if ((id == ExplorationSmpBlocks.FuturistAlloy || id == ExplorationSmpBlocks.ApocalypseConcrete || id == ExplorationSmpBlocks.CoalOre) && (biome == "futurist_zone" || biome == "industrial_ruins" || hash % 5u == 0u) && hash % 41u == 0u) shrineType = "intelligence_codex";
            else if ((id == ExplorationSmpBlocks.AlienCrystal || id == ExplorationSmpBlocks.ForestLoam || id == ExplorationSmpBlocks.CastleStone) && (biome == "alien_crashlands" || biome == "peaceful_forest" || biome == "oppressed_germany" || hash % 7u == 0u) && hash % 37u == 0u) shrineType = "wisdom_moon";
            else if ((id == ExplorationSmpBlocks.Stone || id == ExplorationSmpBlocks.Bedrock || id == ExplorationSmpBlocks.Dirt) && hash % 59u == 0u) shrineType = "perception_compass";
            else if ((id == ExplorationSmpBlocks.WoodPlanks || id == ExplorationSmpBlocks.CastleStone || id == ExplorationSmpBlocks.Grass) && hash % 61u == 0u) shrineType = "charisma_mask";

            if (string.IsNullOrWhiteSpace(shrineType)) return null;
            ExplorationSmpAttributeShrine shrine = ShrineByType(shrineType);
            if (shrine == null) return null;
            shrine.X = x;
            shrine.Y = y;
            shrine.Z = z;
            shrine.BlockId = id;
            shrine.ShrineId = "smp_attribute:" + x.ToString(CultureInfo.InvariantCulture) + ":" + y.ToString(CultureInfo.InvariantCulture) + ":" + z.ToString(CultureInfo.InvariantCulture) + ":" + shrine.ShrineType;
            return shrine;
        }

        private static uint Hash(int x, int y, int z, int blockId)
        {
            unchecked
            {
                uint h = 0x51ed2705u;
                h ^= (uint)(x * 73856093);
                h ^= (uint)(y * 19349663);
                h ^= (uint)(z * 83492791);
                h ^= (uint)(blockId * (int)2654435761u);
                h ^= h >> 16;
                h *= 2246822507u;
                h ^= h >> 13;
                return h;
            }
        }

        private static ExplorationSmpAttributeShrine ShrineByType(string shrineType)
        {
            switch ((shrineType ?? "").Trim().ToLowerInvariant())
            {
                case "strength_forge": return Shrine("strength_forge", "strength", "Strength Forge Plaque", "Heavy work, mining rhythm, and braced strikes harden raw strength.", "mining", 0, 18);
                case "dexterity_path": return Shrine("dexterity_path", "dexterity", "Dexterity Path Plaque", "Footwork, weapon handling, and clean reload habits sharpen dexterity.", "firearms", 1, 18);
                case "endurance_ward": return Shrine("endurance_ward", "endurance", "Endurance Ward Plaque", "Long marches, ration discipline, and harsh weather build endurance.", "survival", 2, 18);
                case "intelligence_codex": return Shrine("intelligence_codex", "intelligence", "Intelligence Codex Plaque", "Gears, plans, and patient repair work develop intelligence.", "building", 3, 18);
                case "wisdom_moon": return Shrine("wisdom_moon", "wisdom", "Wisdom Moon Plaque", "Quiet attention, healing lore, and strange signs deepen wisdom.", "magic", 4, 18);
                case "perception_compass": return Shrine("perception_compass", "perception", "Perception Compass Plaque", "Survey marks, sound discipline, and route reading improve perception.", "exploration", 5, 18);
                case "charisma_mask": return Shrine("charisma_mask", "charisma", "Charisma Mask Plaque", "Stories, bargains, and civic promises strengthen charisma.", "social", 6, 18);
                default: return null;
            }
        }

        private static ExplorationSmpAttributeShrine Shrine(string shrineType, string attribute, string label, string lesson, string skill, int frame, int xp)
        {
            return new ExplorationSmpAttributeShrine
            {
                ShrineType = shrineType,
                Attribute = attribute,
                Label = label,
                Lesson = lesson,
                Skill = skill,
                Frame = Math.Max(0, Math.Min(7, frame)),
                Xp = Math.Max(0, Math.Min(1000, xp))
            };
        }
    }

    internal static class ExplorationSmpWorld
    {
        public const string Seed = "dead-signal-exploration-smp-alpha";
        private static int generatorVersion = 1;
        public static int GeneratorVersion {get {return generatorVersion;}}
        public static void SelectGenerator(int version)
        {
            if(version!=1&&version!=2&&version!=3) throw new InvalidOperationException("Unsupported SMP world generator: "+version);
            generatorVersion=version;
        }
        public const int ChunkSize = 16;
        public const int MaxBlockId = ExplorationSmpBlocks.FieldMedicalStation;
        public const int DayLengthSeconds = 1800;
        public const int NightStartMinute = 19 * 60;
        public const int NightEndMinute = 5 * 60;
        public const int MinY = -2048;
        public const int DungeonLayerHeight = 16;
        public const int DungeonMaxDepth = 96;

        public static string ChunkKey(int chunkX, int chunkY, int chunkZ)
        {
            return chunkX.ToString(CultureInfo.InvariantCulture) + ":" +
                   chunkY.ToString(CultureInfo.InvariantCulture) + ":" +
                   chunkZ.ToString(CultureInfo.InvariantCulture);
        }

        public static string LocalBlockKey(int x, int y, int z)
        {
            return x.ToString(CultureInfo.InvariantCulture) + "," +
                   y.ToString(CultureInfo.InvariantCulture) + "," +
                   z.ToString(CultureInfo.InvariantCulture);
        }

        public static int Flatten(int x, int y, int z)
        {
            return (y * ChunkSize + z) * ChunkSize + x;
        }

        public static ExplorationSmpChunk GenerateChunk(int chunkX, int chunkY, int chunkZ, IDictionary<string, int> edits)
        {
            ExplorationSmpChunk chunk = new ExplorationSmpChunk();
            chunk.X = chunkX;
            chunk.Y = chunkY;
            chunk.Z = chunkZ;
            chunk.Size = ChunkSize;
            chunk.Key = ChunkKey(chunkX, chunkY, chunkZ);
            chunk.Seed = Seed;
            chunk.GeneratorVersion = GeneratorVersion;
            chunk.Biome = BiomeForChunkLayer(chunkX, chunkY, chunkZ);
            chunk.Blocks = new int[ChunkSize * ChunkSize * ChunkSize];

            int nonAir = 0;
            int sampleSurface = 0;
            for (int y = 0; y < ChunkSize; y++)
            {
                int worldY = chunkY * ChunkSize + y;
                for (int z = 0; z < ChunkSize; z++)
                {
                    int worldZ = chunkZ * ChunkSize + z;
                    for (int x = 0; x < ChunkSize; x++)
                    {
                        int worldX = chunkX * ChunkSize + x;
                        int block = BaseBlockForWorld(worldX, worldY, worldZ, chunk.Biome);
                        chunk.Blocks[Flatten(x, y, z)] = block;
                        if (block != ExplorationSmpBlocks.Air) nonAir++;
                        if (x == ChunkSize / 2 && z == ChunkSize / 2) sampleSurface = SurfaceHeight(worldX, worldZ, chunk.Biome);
                    }
                }
            }

            int editCount = 0;
            if (edits != null)
            {
                foreach (KeyValuePair<string, int> pair in edits)
                {
                    int x;
                    int y;
                    int z;
                    if (!TryParseLocalBlockKey(pair.Key, out x, out y, out z)) continue;
                    if (x < 0 || x >= ChunkSize || y < 0 || y >= ChunkSize || z < 0 || z >= ChunkSize) continue;
                    if (!ExplorationSmpBlocks.IsValid(pair.Value)) continue;
                    int index = Flatten(x, y, z);
                    int before = chunk.Blocks[index];
                    chunk.Blocks[index] = pair.Value;
                    if (before == ExplorationSmpBlocks.Air && pair.Value != ExplorationSmpBlocks.Air) nonAir++;
                    else if (before != ExplorationSmpBlocks.Air && pair.Value == ExplorationSmpBlocks.Air) nonAir--;
                    editCount++;
                }
            }

            chunk.NonAirBlocks = Math.Max(0, nonAir);
            chunk.SurfaceSample = sampleSurface;
            chunk.EditCount = editCount;
            chunk.Hash = HashChunk(chunk);
            return chunk;
        }

        public static bool TryParseLocalBlockKey(string key, out int x, out int y, out int z)
        {
            x = 0;
            y = 0;
            z = 0;
            if (string.IsNullOrWhiteSpace(key)) return false;
            string[] parts = key.Split(',');
            if (parts.Length != 3) return false;
            return int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out x) &&
                   int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out y) &&
                   int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out z);
        }

        public static string BiomeForChunk(int chunkX, int chunkZ)
        {
            return GeneratorVersion==3 ? SmpTerrainV3.Biome(chunkX,chunkZ) : GeneratorVersion==2 ? SmpTerrainV2.Biome(chunkX,chunkZ) : LegacyBiomeForChunk(chunkX,chunkZ);
        }

        internal static string LegacyBiomeForChunk(int chunkX, int chunkZ)
        {
            if (Math.Abs(chunkX) <= 1 && Math.Abs(chunkZ) <= 1) return "peaceful_forest";
            int noise = Math.Abs(Noise(chunkX, chunkZ, 91)) % 100;
            if (noise < 12) return "peaceful_forest";
            if (noise < 24) return "zombie_apocalypse";
            if (noise < 35) return "oppressed_germany";
            if (noise < 46) return "river_valley";
            if (noise < 56) return "industrial_ruins";
            if (noise < 66) return "snowy_highlands";
            if (noise < 76) return "desert_outpost";
            if (noise < 86) return "futurist_zone";
            if (noise < 94) return "alien_crashlands";
            return "deep_dungeon";
        }

        public static bool IsDungeonChunkY(int chunkY)
        {
            return chunkY < 0;
        }

        public static bool IsDungeonY(int worldY)
        {
            return worldY < 0;
        }

        public static int PositiveMod(int value, int divisor)
        {
            if (divisor <= 0) return 0;
            int result = value % divisor;
            return result < 0 ? result + divisor : result;
        }

        public static int DungeonDepthLevelFromY(int worldY)
        {
            if (worldY >= 0) return 0;
            int raw = (int)Math.Floor(Math.Abs((double)worldY) / DungeonLayerHeight) + 1;
            return Math.Max(1, Math.Min(DungeonMaxDepth, raw));
        }

        public static int DungeonStandingYForChunk(int chunkY)
        {
            if (!IsDungeonChunkY(chunkY)) return 0;
            return chunkY * ChunkSize + 2;
        }

        public static string BiomeForChunkLayer(int chunkX, int chunkY, int chunkZ)
        {
            return IsDungeonChunkY(chunkY) ? "deep_dungeon" : BiomeForChunk(chunkX, chunkZ);
        }

        public static ExplorationSmpBiomeInfo BiomeInfo(string biomeId)
        {
            string id = string.IsNullOrWhiteSpace(biomeId) ? "peaceful_forest" : biomeId.Trim().ToLowerInvariant();
            ExplorationSmpBiomeInfo info = new ExplorationSmpBiomeInfo();
            info.Id = id;
            info.NightEnemies = true;
            info.AllowsVillages = true;
            if (id == "zombie_apocalypse") { info.Name = "Zombie Apocalypse"; info.Theme = "ruined suburbs, barricades, roaming undead after dark"; info.AllowsVillages = false; return info; }
            if (id == "oppressed_germany") { info.Name = "Oppressed Germany"; info.Theme = "occupied towns, stone roads, patrol routes, resistance contacts"; return info; }
            if (id == "river_valley") { info.Name = "River Valley"; info.Theme = "bridges, farms, fishing villages, bandit crossings"; return info; }
            if (id == "industrial_ruins") { info.Name = "Industrial Ruins"; info.Theme = "factories, scrap, old rail yards, hostile scavengers"; info.AllowsVillages = false; return info; }
            if (id == "snowy_highlands") { info.Name = "Snowy Highlands"; info.Theme = "mountain passes, cabins, wolf-like monsters after dark"; return info; }
            if (id == "desert_outpost") { info.Name = "Desert Outpost"; info.Theme = "dry canyons, adobe settlements, raiders at night"; return info; }
            if (id == "futurist_zone") { info.Name = "Futurist Zone"; info.Theme = "hover roads, energy pylons, saucers, alien infantry"; return info; }
            if (id == "alien_crashlands") { info.Name = "Alien Crashlands"; info.Theme = "crystal fields, wrecked saucers, high-risk night enemies"; info.AllowsVillages = false; return info; }
            if (id == "deep_dungeon") { info.Name = "Deep Dungeon"; info.Theme = "underground ruins that grow more dangerous the deeper you dig"; info.AllowsVillages = false; return info; }
            info.Name = "Peaceful Forest";
            info.Theme = "woods, wildlife, resources, occasional friendly villages";
            return info;
        }

        public static bool IsNight(double serverSeconds)
        {
            int second = (int)Math.Floor(Math.Max(0.0, serverSeconds)) % DayLengthSeconds;
            int minuteOfDay = (int)Math.Floor(second / (double)DayLengthSeconds * 1440.0);
            return minuteOfDay >= NightStartMinute || minuteOfDay < NightEndMinute;
        }

        public static string TimeLabel(double serverSeconds)
        {
            int second = (int)Math.Floor(Math.Max(0.0, serverSeconds)) % DayLengthSeconds;
            int minuteOfDay = (int)Math.Floor(second / (double)DayLengthSeconds * 1440.0);
            int hour = minuteOfDay / 60;
            int minute = minuteOfDay % 60;
            return hour.ToString("00", CultureInfo.InvariantCulture) + ":" + minute.ToString("00", CultureInfo.InvariantCulture);
        }

        public static bool HasVillage(int chunkX, int chunkZ)
        {
            ExplorationSmpBiomeInfo info = BiomeInfo(BiomeForChunk(chunkX, chunkZ));
            if (!info.AllowsVillages) return false;
            return Math.Abs(Noise(chunkX / 3, chunkZ / 3, 711)) % 100 < 9;
        }

        public static string VillageName(int chunkX, int chunkZ)
        {
            string[] prefixes = { "Ash", "River", "Iron", "Oak", "Star", "Hollow", "Brass", "Cold", "Green", "Signal" };
            string[] suffixes = { "ford", "watch", "bridge", "stead", "haven", "gate", "field", "cross", "hill", "port" };
            int a = Math.Abs(Noise(chunkX, chunkZ, 812)) % prefixes.Length;
            int b = Math.Abs(Noise(chunkX, chunkZ, 813)) % suffixes.Length;
            return prefixes[a] + suffixes[b];
        }

        public static string NpcGreeting(string biomeId, bool night)
        {
            ExplorationSmpBiomeInfo info = BiomeInfo(biomeId);
            if (night) return "Stay near the lanterns. The roads belong to monsters after dark.";
            if (info.Id == "futurist_zone") return "The saucers are quiet by day, but the towers still watch us.";
            if (info.Id == "oppressed_germany") return "Keep your voice low. Patrols pass through this street on a schedule.";
            if (info.Id == "zombie_apocalypse") return "No village here. Only barricades, empty stores, and trouble.";
            return "Traveler, check the notice board before you head beyond the village.";
        }

        public static int SurfaceHeight(int worldX, int worldZ, string biome)
        {
            if(GeneratorVersion==3) return SmpTerrainV3.Height(worldX,worldZ);
            if(GeneratorVersion==2) return SmpTerrainV2.Height(worldX,worldZ);
            return LegacySurfaceHeight(worldX,worldZ,biome);
        }

        internal static int LegacySurfaceHeight(int worldX,int worldZ,string biome)
        {
            int baseHeight = string.Equals(biome, "futurist_zone", StringComparison.OrdinalIgnoreCase) ? 26 :
                string.Equals(biome, "oppressed_germany", StringComparison.OrdinalIgnoreCase) ? 30 :
                string.Equals(biome, "deep_dungeon", StringComparison.OrdinalIgnoreCase) ? 18 : 24;
            int ridge = Math.Abs(Noise(worldX / 3, worldZ / 3, 17)) % 12;
            int fine = Math.Abs(Noise(worldX, worldZ, 23)) % 5;
            return baseHeight + ridge - 4 + fine;
        }

        public static int BaseBlockForWorld(int worldX, int worldY, int worldZ, string biome)
        {
            return GeneratorVersion==3 ? SmpTerrainV3.Block(worldX,worldY,worldZ,biome) : GeneratorVersion==2 ? SmpTerrainV2.Block(worldX,worldY,worldZ,biome) : LegacyBaseBlockForWorld(worldX,worldY,worldZ,biome);
        }

        internal static int LegacyBaseBlockForWorld(int worldX, int worldY, int worldZ, string biome)
        {
            // Match the server's frozen v1 terrain while chunks are in flight.
            if (IsDungeonY(worldY))
            {
                if (worldY <= MinY + 4) return ExplorationSmpBlocks.Bedrock;
                int localY = PositiveMod(worldY, DungeonLayerHeight);
                int depth = DungeonDepthLevelFromY(worldY);
                if (localY == 0) return depth >= 8 ? ExplorationSmpBlocks.Bedrock : ExplorationSmpBlocks.Stone;
                if (localY >= 7)
                {
                    if (Math.Abs(Noise(worldX, worldZ, worldY + 9901)) % 41 == 0) return depth >= 5 ? ExplorationSmpBlocks.AlienCrystal : ExplorationSmpBlocks.CoalOre;
                    if (Math.Abs(Noise(worldX, worldZ, worldY + 9902)) % 35 == 0) return ExplorationSmpBlocks.IronOre;
                    return depth >= 4 ? ExplorationSmpBlocks.CastleStone : ExplorationSmpBlocks.Stone;
                }
                if (localY == 1 && Math.Abs(Noise(worldX, worldZ, worldY + 9903)) % 31 == 0) return ExplorationSmpBlocks.CoalOre;
                return ExplorationSmpBlocks.Air;
            }
            int surface = LegacySurfaceHeight(worldX, worldZ, biome);
            if (worldY == surface + 1 &&
                (string.Equals(biome, "peaceful_forest", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(biome, "river_valley", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(biome, "snowy_highlands", StringComparison.OrdinalIgnoreCase)))
            {
                int trunkNoise = Math.Abs(Noise(worldX / 2, worldZ / 2, 333));
                if (trunkNoise % 19 == 0) return ExplorationSmpBlocks.WoodLog;
            }
            if (worldY > surface) return ExplorationSmpBlocks.Air;
            if (worldY == surface)
            {
                if (string.Equals(biome, "futurist_zone", StringComparison.OrdinalIgnoreCase)) return ExplorationSmpBlocks.FuturistAlloy;
                if (string.Equals(biome, "oppressed_germany", StringComparison.OrdinalIgnoreCase)) return ExplorationSmpBlocks.CastleStone;
                if (string.Equals(biome, "zombie_apocalypse", StringComparison.OrdinalIgnoreCase)) return ExplorationSmpBlocks.ApocalypseConcrete;
                return ExplorationSmpBlocks.Grass;
            }
            if (worldY > surface - 4)
            {
                if (string.Equals(biome, "temperate_forest", StringComparison.OrdinalIgnoreCase) || string.Equals(biome, "peaceful_forest", StringComparison.OrdinalIgnoreCase)) return ExplorationSmpBlocks.ForestLoam;
                return ExplorationSmpBlocks.Dirt;
            }
            if (string.Equals(biome, "futurist_zone", StringComparison.OrdinalIgnoreCase) && Math.Abs(Noise(worldX, worldZ, worldY)) % 97 == 0)
            {
                return ExplorationSmpBlocks.AlienCrystal;
            }
            if (Math.Abs(Noise(worldX, worldZ, worldY + 1703)) % 83 == 0) return ExplorationSmpBlocks.IronOre;
            if (Math.Abs(Noise(worldX, worldZ, worldY + 1801)) % 61 == 0) return ExplorationSmpBlocks.CoalOre;
            return ExplorationSmpBlocks.Stone;
        }

        public static string HashChunk(ExplorationSmpChunk chunk)
        {
            using (SHA256 sha = SHA256.Create())
            {
                StringBuilder builder = new StringBuilder();
                builder.Append(Seed).Append('|').Append(GeneratorVersion.ToString(CultureInfo.InvariantCulture)).Append('|');
                builder.Append(chunk.Key).Append('|').Append(chunk.Biome).Append('|');
                for (int i = 0; i < chunk.Blocks.Length; i++)
                {
                    builder.Append(chunk.Blocks[i].ToString(CultureInfo.InvariantCulture)).Append(',');
                }
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(builder.ToString()));
                StringBuilder hex = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++) hex.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
                return hex.ToString();
            }
        }

        private static int Noise(int x, int z, int salt)
        {
            unchecked
            {
                int h = 17;
                h = h * 31 + x;
                h = h * 31 + z;
                h = h * 31 + salt;
                h ^= (h << 13);
                h ^= (int)((uint)h >> 17);
                h ^= (h << 5);
                return h;
            }
        }
    }

    internal static class ExplorationSmpSelfTest
    {
        public static void Run(string label)
        {
            Dictionary<string, int> edit = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            edit[ExplorationSmpWorld.LocalBlockKey(3, 4, 5)] = ExplorationSmpBlocks.Air;

            ExplorationSmpChunk a = ExplorationSmpWorld.GenerateChunk(0, 1, 0, edit);
            ExplorationSmpChunk b = ExplorationSmpWorld.GenerateChunk(0, 1, 0, edit);
            ExplorationSmpChunk c = ExplorationSmpWorld.GenerateChunk(1, 1, 0, null);

            if (a.Blocks.Length != ExplorationSmpWorld.ChunkSize * ExplorationSmpWorld.ChunkSize * ExplorationSmpWorld.ChunkSize) throw new InvalidOperationException("Exploration SMP chunk size regressed.");
            if (!string.Equals(a.Hash, b.Hash, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Exploration SMP generator is not deterministic.");
            if (string.Equals(a.Hash, c.Hash, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Exploration SMP chunk coordinate hash collision.");
            if (a.Blocks[ExplorationSmpWorld.Flatten(3, 4, 5)] != ExplorationSmpBlocks.Air) throw new InvalidOperationException("Exploration SMP block edit overlay failed.");
            edit[ExplorationSmpWorld.LocalBlockKey(4, 4, 5)] = ExplorationSmpBlocks.WoodPlanks;
            ExplorationSmpChunk d = ExplorationSmpWorld.GenerateChunk(0, 1, 0, edit);
            if (d.Blocks[ExplorationSmpWorld.Flatten(4, 4, 5)] != ExplorationSmpBlocks.WoodPlanks) throw new InvalidOperationException("Exploration SMP resource block edit overlay failed.");
            if (!ExplorationSmpBlocks.IsValid(ExplorationSmpBlocks.IronOre) || !ExplorationSmpBlocks.IsValid(ExplorationSmpBlocks.CoalOre)) throw new InvalidOperationException("Exploration SMP resource block IDs are invalid.");
            if (!string.Equals(ExplorationSmpWorld.BiomeForChunk(5, 5), "futurist_zone", StringComparison.OrdinalIgnoreCase) &&
                ExplorationSmpWorld.BiomeForChunk(5, 5).Length == 0) throw new InvalidOperationException("Exploration SMP biome selection failed.");
            ExplorationSmpChunk dungeon = ExplorationSmpWorld.GenerateChunk(0, -1, 0, null);
            if (!string.Equals(dungeon.Biome, "deep_dungeon", StringComparison.OrdinalIgnoreCase) || dungeon.NonAirBlocks <= 0) throw new InvalidOperationException("Exploration SMP dungeon layer generation failed.");

            // Golden digest captured from the actual 0.379 server before its
            // generator was extracted. Includes surface, negative and deep cells.
            using (SHA256 sha = SHA256.Create())
            {
                int[] layers = { -128, -30, -6, -1, 0, 1, 2, 20 };
                for (int i = -7; i <= 7; i++)
                foreach (int y in layers)
                {
                    ExplorationSmpChunk sample = ExplorationSmpWorld.GenerateChunk(i * 17, y, i * 11 + 3, null);
                    byte[] bytes = new byte[sample.Blocks.Length];
                    for (int j = 0; j < bytes.Length; j++) bytes[j] = (byte)sample.Blocks[j];
                    sha.TransformBlock(bytes, 0, bytes.Length, bytes, 0);
                }
                sha.TransformFinalBlock(new byte[0], 0, 0);
                string digest = BitConverter.ToString(sha.Hash).Replace("-", "").ToLowerInvariant();
                if (digest != "d38169e5912f8f8adbde8cd77b702aabfea670566f68f6bea843793e514f635c")
                    throw new InvalidOperationException("SMP client/server terrain contract mismatch: " + digest);
            }
            Console.WriteLine(label + " Exploration SMP self-test passed. " + a.Key + " " + a.Biome + " " + a.Hash.Substring(0, 12) + " (120 server-golden chunks)");
        }
    }
}
