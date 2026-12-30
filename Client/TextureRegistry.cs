using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Web.Script.Serialization;

namespace DeadSignalNative
{
    internal sealed class DeadSignalTextureRegistry
    {
        public const string Schema = "dead_signal_texture_registry_v1";

        public readonly string ClientRoot;
        public readonly List<TextureRegistryEntry> Entries = new List<TextureRegistryEntry>();
        public readonly List<string> Warnings = new List<string>();
        public readonly Dictionary<string, TextureAtlasMetadata> Atlases = new Dictionary<string, TextureAtlasMetadata>(StringComparer.OrdinalIgnoreCase);

        private static readonly string[] AtlasGroups = new[]
        {
            "bunker_world_textures",
            "colditz_textures",
            "weapons",
            "zombies",
            "soldiers",
            "players",
            "pickups",
            "cards",
            "ui_icons",
            "hud",
            "effects",
            "misc"
        };

        public DeadSignalTextureRegistry(string clientRoot)
        {
            ClientRoot = clientRoot ?? "";
        }

        public static DeadSignalTextureRegistry Build()
        {
            string root = Path.GetFullPath(AppDomain.CurrentDomain.BaseDirectory);
            DeadSignalTextureRegistry registry = new DeadSignalTextureRegistry(root);
            Dictionary<string, TextureRegistryEntry> byPath = new Dictionary<string, TextureRegistryEntry>(StringComparer.OrdinalIgnoreCase);
            registry.ScanAssetFolder(byPath);
            registry.ReadContentReferences(byPath, "bunker");
            registry.ReadContentReferences(byPath, "colditz");
            registry.AssignAtlasLocations();
            return registry;
        }

        public Dictionary<string, object> ToDictionary()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["schema"] = Schema;
            d["clientRoot"] = ".";
            d["clientRootPolicy"] = "All sourcePath values are relative to this client folder.";
            d["generatedUtc"] = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
            d["textureCount"] = Entries.Count;
            d["warningCount"] = Warnings.Count;
            List<object> entries = new List<object>();
            for (int i = 0; i < Entries.Count; i++) entries.Add(Entries[i].ToDictionary());
            d["entries"] = entries;
            List<object> warnings = new List<object>();
            for (int i = 0; i < Warnings.Count; i++) warnings.Add(Warnings[i]);
            d["warnings"] = warnings;
            List<object> atlases = new List<object>();
            foreach (string group in AtlasGroups)
            {
                TextureAtlasMetadata atlas;
                if (Atlases.TryGetValue(group, out atlas)) atlases.Add(atlas.ToDictionary());
            }
            d["atlases"] = atlases;
            return d;
        }

        public void WriteJson(string path)
        {
            WriteJson(path, ToDictionary());
        }

        public void WriteAtlasFiles(string folder)
        {
            Directory.CreateDirectory(folder);
            foreach (string group in AtlasGroups)
            {
                TextureAtlasMetadata atlas;
                if (!Atlases.TryGetValue(group, out atlas)) atlas = new TextureAtlasMetadata(group);
                WriteJson(Path.Combine(folder, "atlas_" + group + ".json"), atlas.ToDictionary());
            }
        }

        private void ScanAssetFolder(Dictionary<string, TextureRegistryEntry> byPath)
        {
            string assetsRoot = Path.Combine(ClientRoot, "assets");
            if (!Directory.Exists(assetsRoot))
            {
                Warnings.Add("Missing assets folder: assets");
                return;
            }

            string[] files = Directory.GetFiles(assetsRoot, "*.*", SearchOption.AllDirectories);
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < files.Length; i++)
            {
                string ext = Path.GetExtension(files[i]).ToLowerInvariant();
                if (ext != ".png" && ext != ".jpg" && ext != ".jpeg") continue;
                string full = Path.GetFullPath(files[i]);
                string relative = RelativePath(ClientRoot, full);
                int width = 0;
                int height = 0;
                string warning = "";
                try
                {
                    using (Bitmap bitmap = new Bitmap(full))
                    {
                        width = bitmap.Width;
                        height = bitmap.Height;
                    }
                }
                catch (Exception ex)
                {
                    warning = "Could not load image dimensions for " + relative + ": " + ex.GetType().Name;
                    Warnings.Add(warning);
                }

                TextureRegistryEntry entry = new TextureRegistryEntry("file:" + relative, relative, width, height);
                if (warning.Length > 0) entry.Warnings.Add(warning);
                byPath[NormalizePath(relative)] = entry;
                Entries.Add(entry);
            }
        }

        private void ReadContentReferences(Dictionary<string, TextureRegistryEntry> byPath, string mapId)
        {
            NativeContent content = NativeContent.Load(mapId);
            if (content == null || content.Assets == null || content.Assets.Count == 0)
            {
                Warnings.Add("No asset references found for map: " + mapId);
                return;
            }

            foreach (KeyValuePair<string, string> pair in content.Assets)
            {
                string raw = pair.Value ?? "";
                string combined = Path.GetFullPath(Path.Combine(ClientRoot, raw.Replace('/', Path.DirectorySeparatorChar)));
                if (!IsInside(ClientRoot, combined))
                {
                    string outside = "Asset reference leaves client folder: " + mapId + ":" + pair.Key + " => " + raw;
                    Warnings.Add(outside);
                    TextureRegistryEntry outsideEntry = new TextureRegistryEntry(mapId + ":" + pair.Key, raw, 0, 0);
                    outsideEntry.Missing = true;
                    outsideEntry.Warnings.Add(outside);
                    outsideEntry.AssetKeys.Add(pair.Key);
                    outsideEntry.MapIds.Add(mapId);
                    outsideEntry.AtlasGroup = "misc";
                    Entries.Add(outsideEntry);
                    continue;
                }

                string relative = RelativePath(ClientRoot, combined);
                TextureRegistryEntry entry;
                if (!byPath.TryGetValue(NormalizePath(relative), out entry))
                {
                    string missing = "Missing referenced texture: " + mapId + ":" + pair.Key + " => " + relative;
                    Warnings.Add(missing);
                    entry = new TextureRegistryEntry(mapId + ":" + pair.Key, relative, 0, 0);
                    entry.Missing = true;
                    entry.Warnings.Add(missing);
                    byPath[NormalizePath(relative)] = entry;
                    Entries.Add(entry);
                }

                AddUnique(entry.AssetKeys, pair.Key);
                AddUnique(entry.MapIds, mapId);
            }
        }

        private void AssignAtlasLocations()
        {
            for (int i = 0; i < Entries.Count; i++)
            {
                TextureRegistryEntry entry = Entries[i];
                entry.AtlasGroup = Classify(entry);
            }

            for (int i = 0; i < AtlasGroups.Length; i++)
            {
                string group = AtlasGroups[i];
                TextureAtlasMetadata atlas = new TextureAtlasMetadata(group);
                List<TextureRegistryEntry> groupEntries = new List<TextureRegistryEntry>();
                for (int e = 0; e < Entries.Count; e++)
                {
                    if (string.Equals(Entries[e].AtlasGroup, group, StringComparison.OrdinalIgnoreCase)) groupEntries.Add(Entries[e]);
                }
                groupEntries.Sort(delegate(TextureRegistryEntry a, TextureRegistryEntry b)
                {
                    return string.Compare(a.SourcePath, b.SourcePath, StringComparison.OrdinalIgnoreCase);
                });

                int x = 0;
                int y = 0;
                int rowH = 0;
                const int padding = 2;
                const int maxWidth = 4096;
                for (int e = 0; e < groupEntries.Count; e++)
                {
                    TextureRegistryEntry entry = groupEntries[e];
                    if (entry.Missing || entry.Width <= 0 || entry.Height <= 0)
                    {
                        entry.AtlasX = -1;
                        entry.AtlasY = -1;
                        continue;
                    }
                    if (x > 0 && x + entry.Width > maxWidth)
                    {
                        x = 0;
                        y += rowH + padding;
                        rowH = 0;
                    }
                    entry.AtlasX = x;
                    entry.AtlasY = y;
                    atlas.Entries.Add(new TextureAtlasEntry(entry.Id, entry.SourcePath, entry.Width, entry.Height, entry.AtlasX, entry.AtlasY));
                    x += entry.Width + padding;
                    if (entry.Height > rowH) rowH = entry.Height;
                    if (x > atlas.Width) atlas.Width = x;
                    int bottom = y + rowH;
                    if (bottom > atlas.Height) atlas.Height = bottom;
                }
                atlas.Width = Math.Max(1, Math.Min(maxWidth, atlas.Width));
                atlas.Height = Math.Max(1, atlas.Height);
                Atlases[group] = atlas;
            }
        }

        private static string Classify(TextureRegistryEntry entry)
        {
            string text = (entry.SourcePath + " " + string.Join(" ", entry.AssetKeys.ToArray()) + " " + string.Join(" ", entry.MapIds.ToArray())).ToLowerInvariant();
            bool colditz = Contains(entry.MapIds, "colditz") || text.IndexOf("colditz", StringComparison.OrdinalIgnoreCase) >= 0;
            if (text.Contains("economy/cards") || text.Contains("pistolcard") || text.Contains("card.png") || text.Contains("card_") || text.Contains("preview")) return "cards";
            if (text.Contains("ui/input_prompts") || text.Contains("input_") || text.Contains("button") || text.Contains("icon")) return "ui_icons";
            if (text.Contains("wave_announcement") || text.Contains("hud")) return "hud";
            if (text.Contains("impact") || text.Contains("effect") || text.Contains("explosion") || text.Contains("fire")) return "effects";
            if (text.Contains("castle") || text.Contains("colditz_source_textures") || text.Contains("colditz_texture_atlas") || text.Contains("stone") || text.Contains("roof") || text.Contains("gate")) return "colditz_textures";
            if (text.Contains("weapon") || text.Contains("wallbuy") || text.Contains("wall_buy") || text.Contains("ak47") || text.Contains("thompson") || text.Contains("pistol") || text.Contains("mp40") || text.Contains("kar98") || text.Contains("enfield") || text.Contains("sten") || text.Contains("webley") || text.Contains("knife") || text.Contains("grenade_throw") || text.Contains("ww2 weapons")) return "weapons";
            if (text.Contains("player") || text.Contains("third_person")) return "players";
            if (colditz && (text.Contains("guard") || text.Contains("soldier") || text.Contains("corpse") || text.Contains("reaction") || text.Contains("attack") || text.Contains("variant"))) return "soldiers";
            if (text.Contains("zombie") || text.Contains("corpse") || text.Contains("reaction") || text.Contains("attack") || text.Contains("variant")) return "zombies";
            if (text.Contains("pickup") || text.Contains("amulet") || text.Contains("perk") || text.Contains("spawn_hole") || text.Contains("throwable") || text.Contains("environment") || text.Contains("miner") || text.Contains("mining") || text.Contains("marketplace")) return "pickups";
            if (colditz || text.Contains("texture_atlas")) return colditz ? "colditz_textures" : "bunker_world_textures";
            return "misc";
        }

        private static bool Contains(List<string> values, string needle)
        {
            for (int i = 0; i < values.Count; i++)
            {
                if (string.Equals(values[i], needle, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        private static void AddUnique(List<string> values, string value)
        {
            if (string.IsNullOrEmpty(value)) return;
            for (int i = 0; i < values.Count; i++)
            {
                if (string.Equals(values[i], value, StringComparison.OrdinalIgnoreCase)) return;
            }
            values.Add(value);
        }

        private static bool IsInside(string root, string path)
        {
            string cleanRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            string cleanPath = Path.GetFullPath(path);
            return cleanPath.StartsWith(cleanRoot, StringComparison.OrdinalIgnoreCase);
        }

        private static string NormalizePath(string path)
        {
            return (path ?? "").Replace('\\', '/').TrimStart('/').ToLowerInvariant();
        }

        private static string RelativePath(string root, string path)
        {
            Uri rootUri = new Uri(Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar);
            Uri pathUri = new Uri(Path.GetFullPath(path));
            return Uri.UnescapeDataString(rootUri.MakeRelativeUri(pathUri).ToString()).Replace('/', Path.DirectorySeparatorChar).Replace('\\', '/');
        }

        private static void WriteJson(string path, object value)
        {
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = int.MaxValue;
            File.WriteAllText(path, serializer.Serialize(value));
        }
    }

    internal sealed class TextureRegistryEntry
    {
        public readonly string Id;
        public readonly string SourcePath;
        public readonly int Width;
        public readonly int Height;
        public readonly List<string> AssetKeys = new List<string>();
        public readonly List<string> MapIds = new List<string>();
        public readonly List<string> Warnings = new List<string>();
        public bool Missing;
        public string AtlasGroup = "misc";
        public int AtlasX = -1;
        public int AtlasY = -1;

        public TextureRegistryEntry(string id, string sourcePath, int width, int height)
        {
            Id = id ?? "";
            SourcePath = (sourcePath ?? "").Replace('\\', '/');
            Width = Math.Max(0, width);
            Height = Math.Max(0, height);
        }

        public Dictionary<string, object> ToDictionary()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["id"] = Id;
            d["sourcePath"] = SourcePath;
            d["width"] = Width;
            d["height"] = Height;
            d["missing"] = Missing;
            d["atlasGroup"] = AtlasGroup;
            d["atlasX"] = AtlasX;
            d["atlasY"] = AtlasY;
            d["assetKeys"] = new List<string>(AssetKeys);
            d["mapIds"] = new List<string>(MapIds);
            d["warnings"] = new List<string>(Warnings);
            return d;
        }
    }

    internal sealed class TextureAtlasEntry
    {
        public readonly string Id;
        public readonly string SourcePath;
        public readonly int Width;
        public readonly int Height;
        public readonly int X;
        public readonly int Y;

        public TextureAtlasEntry(string id, string sourcePath, int width, int height, int x, int y)
        {
            Id = id ?? "";
            SourcePath = (sourcePath ?? "").Replace('\\', '/');
            Width = Math.Max(0, width);
            Height = Math.Max(0, height);
            X = x;
            Y = y;
        }

        public Dictionary<string, object> ToDictionary()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["id"] = Id;
            d["sourcePath"] = SourcePath;
            d["x"] = X;
            d["y"] = Y;
            d["width"] = Width;
            d["height"] = Height;
            return d;
        }
    }

    internal sealed class TextureAtlasMetadata
    {
        public readonly string Group;
        public int Width = 1;
        public int Height = 1;
        public readonly List<TextureAtlasEntry> Entries = new List<TextureAtlasEntry>();

        public TextureAtlasMetadata(string group)
        {
            Group = group ?? "misc";
        }

        public Dictionary<string, object> ToDictionary()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["schema"] = "dead_signal_texture_atlas_v1";
            d["group"] = Group;
            d["virtualAtlasWidth"] = Width;
            d["virtualAtlasHeight"] = Height;
            d["entryCount"] = Entries.Count;
            List<object> entries = new List<object>();
            for (int i = 0; i < Entries.Count; i++) entries.Add(Entries[i].ToDictionary());
            d["entries"] = entries;
            return d;
        }
    }

    internal static class TextureRegistryProbe
    {
        public static void Run(string buildName)
        {
            string cleanBuild = string.IsNullOrWhiteSpace(buildName) ? "Client" : buildName.Trim();
            string root = AppDomain.CurrentDomain.BaseDirectory;
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string outputDir = Path.Combine(root, "diagnostics", "texture_registry", "texture_registry_" + SafeName(cleanBuild) + "_" + stamp);
            Directory.CreateDirectory(outputDir);

            DeadSignalTextureRegistry registry = DeadSignalTextureRegistry.Build();
            string contentRegistryPath = Path.Combine(root, "content", "texture_registry.json");
            string contentAtlasDir = Path.Combine(root, "content", "texture_atlases");
            registry.WriteJson(contentRegistryPath);
            registry.WriteAtlasFiles(contentAtlasDir);
            registry.WriteJson(Path.Combine(outputDir, "texture_registry.json"));
            registry.WriteAtlasFiles(Path.Combine(outputDir, "texture_atlases"));

            string reportPath = Path.Combine(outputDir, "texture_registry_report.md");
            using (StreamWriter writer = new StreamWriter(reportPath, false))
            {
                writer.WriteLine("# Dead Signal Texture Registry Probe");
                writer.WriteLine();
                writer.WriteLine("Build: `" + cleanBuild + "`");
                writer.WriteLine("Date UTC: `" + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("Client folder: `" + root.TrimEnd(Path.DirectorySeparatorChar) + "`");
                writer.WriteLine("Registry schema: `" + DeadSignalTextureRegistry.Schema + "`");
                writer.WriteLine();
                writer.WriteLine("This registry scans only this build's self-contained `assets` folder and content references. It does not search the workspace root, the HTML output folder, the other native build, or any missing-files staging folder.");
                writer.WriteLine();
                writer.WriteLine("- Registry: `content/texture_registry.json`");
                writer.WriteLine("- Atlas metadata folder: `content/texture_atlases`");
                writer.WriteLine("- Texture count: `" + registry.Entries.Count.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("- Warning count: `" + registry.Warnings.Count.ToString(CultureInfo.InvariantCulture) + "`");
                writer.WriteLine();
                writer.WriteLine("## Atlas Groups");
                writer.WriteLine();
                writer.WriteLine("| Group | Entries | Virtual size |");
                writer.WriteLine("|---|---:|---:|");
                foreach (KeyValuePair<string, TextureAtlasMetadata> pair in registry.Atlases)
                {
                    writer.WriteLine("| `" + pair.Key + "` | " + pair.Value.Entries.Count.ToString(CultureInfo.InvariantCulture) + " | " + pair.Value.Width.ToString(CultureInfo.InvariantCulture) + "x" + pair.Value.Height.ToString(CultureInfo.InvariantCulture) + " |");
                }
                if (registry.Warnings.Count > 0)
                {
                    writer.WriteLine();
                    writer.WriteLine("## Warnings");
                    writer.WriteLine();
                    for (int i = 0; i < registry.Warnings.Count; i++) writer.WriteLine("- " + registry.Warnings[i]);
                }
            }

            Console.WriteLine("Texture registry probe complete.");
            Console.WriteLine("Folder: " + outputDir);
            Console.WriteLine("Report: " + reportPath);
            Console.WriteLine("Registry: " + contentRegistryPath);
            Console.WriteLine("Warnings: " + registry.Warnings.Count.ToString(CultureInfo.InvariantCulture));
        }

        private static string SafeName(string value)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) value = value.Replace(c, '_');
            return value.Replace(' ', '_');
        }
    }
}
