using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Web.Script.Serialization;

namespace DeadSignalNative
{
    internal sealed class RendererContractField
    {
        public readonly string Area;
        public readonly string Field;
        public readonly string RequiredFor;
        public readonly string CurrentSource;
        public readonly string Status;
        public readonly string Notes;

        public RendererContractField(string area, string field, string requiredFor, string currentSource, string status, string notes)
        {
            Area = area ?? "";
            Field = field ?? "";
            RequiredFor = requiredFor ?? "";
            CurrentSource = currentSource ?? "";
            Status = status ?? "";
            Notes = notes ?? "";
        }

        public bool RequiredForProduction
        {
            get { return RequiredFor.IndexOf("production", StringComparison.OrdinalIgnoreCase) >= 0; }
        }

        public bool Ready
        {
            get { return string.Equals(Status, "ready", StringComparison.OrdinalIgnoreCase); }
        }

        public Dictionary<string, object> ToDictionary()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["area"] = Area;
            d["field"] = Field;
            d["requiredFor"] = RequiredFor;
            d["currentSource"] = CurrentSource;
            d["status"] = Status;
            d["notes"] = Notes;
            return d;
        }
    }

    internal sealed class RendererContractValidation
    {
        public bool Passed;
        public string Summary = "";
        public readonly List<string> Reasons = new List<string>();

        public void Fail(string reason)
        {
            Passed = false;
            if (!string.IsNullOrWhiteSpace(reason)) Reasons.Add(reason);
        }
    }

    internal static class DeadSignalRendererContract
    {
        public const string ContractSchema = "dead_signal_renderer_contract_v3";
        public const string ProductionFlag = "DEAD_SIGNAL_OPENGL_PRODUCTION";

        public static bool ProductionOpenGlRequested()
        {
            string value = (Environment.GetEnvironmentVariable(ProductionFlag) ?? "").Trim().ToLowerInvariant();
            return value == "1" || value == "true" || value == "yes" || value == "on";
        }

        public static List<RendererContractField> RequiredFields()
        {
            List<RendererContractField> fields = new List<RendererContractField>();
            Add(fields, "Frame", "schema, build name, capture timestamp, map id, game mode, running/paused/game-over flags", "production", "DeadSignalFrameScene", "ready", "The frame-scene envelope exists and is serialized by the frame-scene probe.");
            Add(fields, "Frame", "freshness and texture/content signatures", "production", "DeadSignalOpenGlFrameCompositionPass plus production atlas, present, wall, floor, static geometry, billboard, and weapon probes", "ready", "Live candidate rejects stale scene or stale texture metadata before overlaying. Production probes now validate atlas upload cadence, no-diagnostic frame presentation, real wall-source stability, world-space floor/ceiling texture stability, anchored static geometry, billboard crop/mask safety, and first-person weapon overlay coverage.");
            Add(fields, "Map", "map dimensions, rooms, doors, wall windows, wall buys, spawns, texture key count", "production", "NativeContent plus FrameSceneMap", "ready", "High-level map metadata is available for both Bunker and Colditz.");
            Add(fields, "Map", "exact map grid, wall texture ids, floor texture ids, ceiling texture ids, room ids", "production", "NativeContent.Load(mapId)", "ready", "The OpenGL extraction layer can reload current map content by map id.");
            Add(fields, "Camera", "per-viewport x, y, z, yaw, pitch, lean, FOV, stance, third-person flag, viewport rectangle", "production", "FrameSceneCamera", "ready", "Single-player and split-screen cameras are captured.");
            Add(fields, "Walls", "raycast wall slices with distance, texture id, texture u, side, screen position", "production", "GpuWallScene.Build plus DeadSignalOpenGlProductionWallPass", "ready", "Production wall probe renders real Bunker and Colditz wall slices from NativeContent, ray-hit depth, and textureAtlas source rectangles, then validates reference deltas and movement stability.");
            Add(fields, "Floors/Ceilings", "perspective floor, ceiling, and sky quads with world-space UV source", "production", "GpuFloorScene.Build plus DeadSignalOpenGlProductionFloorCeilingProbe", "ready", "Production floor/ceiling probe validates world-space UV stability, Bunker mood interiors, Colditz closed-room ceilings, exterior sky/courtyard views, outside-to-inside transitions, and split-screen single-upload density.");
            Add(fields, "Static Geometry", "Colditz castle faces, roofs, towers, gates, parapets, and scenic segments", "production", "GpuCastleScene.Build", "ready", "Colditz scenic structures have extracted segmented geometry.");
            Add(fields, "Static Geometry", "Bunker boxes, furniture, wall attachments, mystery box, ammo box, barriers, crystals, and floor props", "production", "GpuPropScene.Build plus FrameSceneDetails worldStates", "ready", "World-prop extraction exists and the frame scene now lists live prop state for production routing.");
            Add(fields, "Doors/Windows", "door open states, locked states, window chamber state, barricade/spawn-hole repair state", "production", "FrameSceneDetails worldStates and production wall feature quads", "partial", "Per-object door, window, trap, spawn-hole, and prop state is exported, and Prompt 5 validates wall-window chamber metadata plus wall-attached feature coverage. Production still needs exact door animation phase and lock UI command extraction.");
            Add(fields, "Sprites", "enemies, soldiers, zombies, bots, remote players, pickups, corpses, drops, thrown items, effects, floaters", "production staged", "FrameSceneDetails actor/pickup/corpse records plus DeadSignalOpenGlProductionBillboardProbe", "ready", "Version 0.207 validates real billboard sprite frames, distance scaling, wall occlusion, wall-buy visibility, enemy/corpse/pickup/drop/effect coverage, and split-screen hit-marker ownership.");
            Add(fields, "Third Person", "exact character sprite row/frame/source rectangle, equipped weapon skin, death/respawn visibility", "production staged", "DeadSignalOpenGlProductionBillboardProbe plus gameplay sprite sheets", "ready", "Version 0.207 fixes the OpenGL billboard pass to slice the real 72-column directional player sheet and generated gun-only pink/red pistol samples, so adjacent third-person frames and whole-character card tints are rejected by the production billboard gate.");
            Add(fields, "Weapons", "selected weapon, ammo, reserve, upgrade level, ADS, reload progress, recoil", "production", "FrameSceneWeapon", "ready", "Core weapon state is captured.");
            Add(fields, "Weapons", "exact first-person sprite frame, reload stage, melee/grenade/amulet frame, card skin mask", "production staged", "GpuWeaponOverlayScene cached atlas art plus DeadSignalOpenGlProductionWeaponOverlayProbe", "ready", "Version 0.208 validates real Bunker and Colditz first-person weapon art, ADS shot-center alignment, reload/sprint/recoil poses, Thompson staging, melee, grenade, amulet healing, split-screen ownership, card-skin masks, and no chroma/white background leaks. Live OpenGL composition now warms the real cached weapon atlas instead of falling back to blocky placeholder weapons.");
            Add(fields, "HUD", "health, armor, ammo, score, points, wave, level, XP bar, magicka, prompts, hit markers, kill markers, low-health warnings", "production", "FrameSceneHud and overlay telemetry", "partial", "Basic HUD values exist. Production needs exact draw commands and player-specific split-screen ownership.");
            Add(fields, "Menus", "profile/menu page, selected index, text entry, hit targets, controller focus, mouse focus", "production", "FrameSceneMenu", "partial", "Menu state is summarized. Production OpenGL needs exact widgets, text clipping, scroll state, and input targets.");
            Add(fields, "Multiplayer", "remote players, lobby, chat, invitations, quickplay, scoreboard, dropped weapons, death/respawn state", "production", "FrameSceneDetails remote player, chat, lobby, pickup, and UI state", "partial", "Prompt 2 serializes remote transforms and major online overlays. Production still needs every world event and per-player overlay command one-to-one.");
            Add(fields, "Split Screen", "independent P1/P2 cameras, HUD ownership, prompts, hit markers, map/scoreboard ownership", "production", "FrameSceneCamera plus gameplay state", "partial", "Viewports exist. Production needs all player-owned overlay events and effects separated.");
            Add(fields, "Economy UI", "mining farm, market cards, inventory stacks, public ledger, transfer dialogs, serial numbers", "production", "FrameSceneDetails miningState and tradingCards", "partial", "Prompt 2 exports mining timers, farm summary, official cards, owned cards, and market cards. Production still needs full ledger row extraction and card-shop widget draw commands.");
            Add(fields, "Post Effects", "damage cracks, fog, searchlights, muzzle flashes, explosion glow, blackout, screen shake", "production", "gameplay effects lists and postfx probe", "partial", "Effect counts exist. Production needs exact effect quads, strength, ownership, and timing.");
            Add(fields, "Text", "all HUD/menu/chat/leaderboard/card text with clipping and glyph coverage", "production", "OpenGL text atlas probes", "partial", "Text atlas probes exist, but production needs full text command extraction instead of probe labels.");
            Add(fields, "No Placeholder Rule", "production OpenGL must refuse fake walls, gradients, labels, probe blocks, checkerboards, and FrameScene fallbacks", "production", "DeadSignalRendererContract.ValidateProductionOpenGlFrame", "ready", "The production guard fails closed when a layer uses diagnostic fallback data.");
            return fields;
        }

        public static RendererContractValidation ValidateProductionOpenGlFrame(DeadSignalOpenGlFrameCompositionFrame frame, DeadSignalFrameScene frameScene, bool menuVisible)
        {
            RendererContractValidation validation = new RendererContractValidation();
            validation.Passed = true;

            if (frame == null)
            {
                validation.Fail("No OpenGL frame was produced.");
                return Finish(validation);
            }
            if (frame.Scene == null)
            {
                validation.Fail("No OpenGL scene metadata was produced.");
                return Finish(validation);
            }
            if (frameScene == null)
            {
                validation.Fail("Production OpenGL requires a real DeadSignalFrameScene.");
            }
            if (frame.Kind == DeadSignalOpenGlFrameCompositionSceneKind.FallbackDialog)
            {
                validation.Fail("Fallback dialog is diagnostic only.");
            }
            if (!frame.Scene.UsesFrameSceneData)
            {
                validation.Fail("Scene does not use live frame-scene data.");
            }
            if (frame.Scene.StaleSceneData)
            {
                validation.Fail("Scene data is stale.");
            }
            if (frame.Scene.StaleTextureData)
            {
                validation.Fail("Texture/content metadata is stale.");
            }
            if (!menuVisible && (frameScene == null || frameScene.Menu == null || !frameScene.Menu.Visible))
            {
                if (!frame.Scene.HasFloorCeiling) validation.Fail("Missing floor/ceiling pass.");
                if (!frame.Scene.HasWalls) validation.Fail("Missing wall pass.");
                if (!frame.Scene.HasScenicGeometry) validation.Fail("Missing static/scenic geometry pass.");
                if (!frame.Scene.HasBillboards) validation.Fail("Missing sprite/billboard pass.");
                if (!frame.Scene.HasWeaponOverlay) validation.Fail("Missing first-person weapon pass.");
                if (!frame.Scene.HasHudOverlay) validation.Fail("Missing HUD pass.");
            }
            if (!frame.Scene.AlphaRulesOk) validation.Fail("Alpha rules are not validated.");
            if (!frame.Scene.DepthRulesOk) validation.Fail("Depth rules are not validated.");

            int fallbackLayers = 0;
            int diagnosticLayers = 0;
            for (int i = 0; i < frame.Scene.Layers.Count; i++)
            {
                DeadSignalOpenGlFrameCompositionLayer layer = frame.Scene.Layers[i];
                if (layer == null) continue;
                string source = layer.SourcePass ?? "";
                string name = layer.Name ?? "";
                if (IsDiagnosticFallbackSource(source, name))
                {
                    fallbackLayers++;
                    validation.Fail("Layer `" + name + "` uses diagnostic/fallback source `" + source + "`.");
                }
                if (IsDiagnosticLabelOrProbe(name, source))
                {
                    diagnosticLayers++;
                    validation.Fail("Layer `" + name + "` is still diagnostic/probe-only.");
                }
                if (!menuVisible && name.IndexOf("live_", StringComparison.OrdinalIgnoreCase) >= 0 && !layer.UsesExtractedData && name.IndexOf("separator", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    validation.Fail("Layer `" + name + "` is not backed by extracted game data.");
                }
            }

            for (int i = 0; i < RequiredFields().Count; i++)
            {
                RendererContractField field = RequiredFields()[i];
                if (field.RequiredForProduction && !field.Ready)
                {
                    validation.Fail("Contract field not production-ready: " + field.Area + " / " + field.Field + " (" + field.Status + ").");
                }
            }

            if (fallbackLayers > 0 || diagnosticLayers > 0)
            {
                validation.Fail("Production no-placeholder rule failed.");
            }
            return Finish(validation);
        }

        public static void WriteContractReport(string buildName, string outputDir)
        {
            Directory.CreateDirectory(outputDir);
            List<RendererContractField> fields = RequiredFields();
            string reportPath = Path.Combine(outputDir, "renderer_contract_report.md");
            string jsonPath = Path.Combine(outputDir, "renderer_contract_fields.json");
            string csvPath = Path.Combine(outputDir, "renderer_contract_fields.csv");

            int ready = 0;
            int partial = 0;
            int missing = 0;
            for (int i = 0; i < fields.Count; i++)
            {
                if (string.Equals(fields[i].Status, "ready", StringComparison.OrdinalIgnoreCase)) ready++;
                else if (string.Equals(fields[i].Status, "partial", StringComparison.OrdinalIgnoreCase)) partial++;
                else if (string.Equals(fields[i].Status, "missing", StringComparison.OrdinalIgnoreCase)) missing++;
            }

            using (StreamWriter writer = new StreamWriter(reportPath, false))
            {
                writer.WriteLine("# Dead Signal Renderer Contract");
                writer.WriteLine();
                writer.WriteLine("Build: `" + (buildName ?? "") + "`");
                writer.WriteLine("Date UTC: `" + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) + "`");
                writer.WriteLine("Schema: `" + ContractSchema + "`");
                writer.WriteLine();
                writer.WriteLine("This report freezes what a production OpenGL renderer must consume before it can replace the playable compatibility renderer.");
                writer.WriteLine();
                writer.WriteLine("## No-Placeholder Production Rule");
                writer.WriteLine();
                writer.WriteLine("A production OpenGL path must fail closed if any required world, sprite, weapon, HUD, menu, split-screen, multiplayer, mining, inventory, or trading-card data is missing, stale, approximated, or supplied by a diagnostic probe. It may not invent fake walls, fake floors, gradient rooms, checkerboards, probe labels, colored blocks, synthetic sprites, or `FrameScene ... fallback` layers and still call the frame production-ready.");
                writer.WriteLine();
                writer.WriteLine("Runtime guard: `" + ProductionFlag + "=1` forces the live OpenGL candidate through this contract and refuses the overlay when the contract fails.");
                writer.WriteLine();
                writer.WriteLine("## Current Summary");
                writer.WriteLine();
                writer.WriteLine("| Ready | Partial | Missing | Total |");
                writer.WriteLine("|---:|---:|---:|---:|");
                writer.WriteLine("| " + ready.ToString(CultureInfo.InvariantCulture) + " | " + partial.ToString(CultureInfo.InvariantCulture) + " | " + missing.ToString(CultureInfo.InvariantCulture) + " | " + fields.Count.ToString(CultureInfo.InvariantCulture) + " |");
                writer.WriteLine();
                writer.WriteLine("## Required Fields");
                writer.WriteLine();
                writer.WriteLine("| Area | Field | Required for | Current source | Status | Notes |");
                writer.WriteLine("|---|---|---|---|---|---|");
                for (int i = 0; i < fields.Count; i++)
                {
                    RendererContractField f = fields[i];
                    writer.WriteLine("| " + Md(f.Area) + " | " + Md(f.Field) + " | " + Md(f.RequiredFor) + " | " + Md(f.CurrentSource) + " | " + Md(f.Status) + " | " + Md(f.Notes) + " |");
                }
                writer.WriteLine();
                writer.WriteLine("## Acceptance Gate");
                writer.WriteLine();
                writer.WriteLine("- The current contract has no `missing` fields after frame-scene schema v2.");
                writer.WriteLine("- A later production OpenGL rollout must either make every `partial` field `ready` or explicitly scope it out of the rendered mode.");
                writer.WriteLine("- The production guard must reject the current diagnostic live candidate until every required field is real extracted game data.");
            }

            List<object> json = new List<object>();
            for (int i = 0; i < fields.Count; i++) json.Add(fields[i].ToDictionary());
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = int.MaxValue;
            File.WriteAllText(jsonPath, serializer.Serialize(json));

            using (StreamWriter writer = new StreamWriter(csvPath, false))
            {
                writer.WriteLine("area,field,required_for,current_source,status,notes");
                for (int i = 0; i < fields.Count; i++)
                {
                    RendererContractField f = fields[i];
                    writer.WriteLine(Csv(f.Area) + "," + Csv(f.Field) + "," + Csv(f.RequiredFor) + "," + Csv(f.CurrentSource) + "," + Csv(f.Status) + "," + Csv(f.Notes));
                }
            }
        }

        private static RendererContractValidation Finish(RendererContractValidation validation)
        {
            if (validation == null) validation = new RendererContractValidation();
            validation.Passed = validation.Reasons.Count == 0;
            validation.Summary = validation.Passed ? "production renderer contract passed" : string.Join("; ", validation.Reasons.ToArray());
            return validation;
        }

        private static void Add(List<RendererContractField> fields, string area, string field, string requiredFor, string currentSource, string status, string notes)
        {
            fields.Add(new RendererContractField(area, field, requiredFor, currentSource, status, notes));
        }

        private static bool IsDiagnosticFallbackSource(string source, string name)
        {
            source = source ?? "";
            name = name ?? "";
            return source.IndexOf("FrameScene", StringComparison.OrdinalIgnoreCase) >= 0 && source.IndexOf("fallback", StringComparison.OrdinalIgnoreCase) >= 0 ||
                source.IndexOf("diagnostic", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("fallback", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool IsDiagnosticLabelOrProbe(string name, string source)
        {
            name = name ?? "";
            source = source ?? "";
            return name.IndexOf("probe", StringComparison.OrdinalIgnoreCase) >= 0 ||
                source.IndexOf("probe", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static string Md(string value)
        {
            value = value ?? "";
            return value.Replace("|", "\\|").Replace("\r", " ").Replace("\n", " ");
        }

        private static string Csv(string value)
        {
            value = value ?? "";
            if (value.IndexOfAny(new char[] { ',', '"', '\r', '\n' }) < 0) return value;
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }
    }

    internal static class RendererContractProbe
    {
        public static void Run(string buildName)
        {
            string cleanBuild = string.IsNullOrWhiteSpace(buildName) ? "Client" : buildName.Trim();
            string root = AppDomain.CurrentDomain.BaseDirectory;
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string outputDir = Path.Combine(root, "diagnostics", "renderer_contract", "renderer_contract_" + SafeName(cleanBuild) + "_" + stamp);
            DeadSignalRendererContract.WriteContractReport(cleanBuild, outputDir);

            List<RendererContractField> fields = DeadSignalRendererContract.RequiredFields();
            bool hasReadyNoPlaceholderRule = false;
            bool hasMissingOrPartial = false;
            for (int i = 0; i < fields.Count; i++)
            {
                RendererContractField field = fields[i];
                if (string.Equals(field.Area, "No Placeholder Rule", StringComparison.OrdinalIgnoreCase) && field.Ready) hasReadyNoPlaceholderRule = true;
                if (field.RequiredForProduction && !field.Ready) hasMissingOrPartial = true;
            }
            if (!hasReadyNoPlaceholderRule) throw new InvalidOperationException("Renderer contract is missing the production no-placeholder rule.");
            if (!hasMissingOrPartial) throw new InvalidOperationException("Renderer contract unexpectedly claims every production field is ready. Recheck the prompt 1 inventory.");
            if (!ProductionGuardRejectsDiagnosticFallback()) throw new InvalidOperationException("Renderer production guard did not reject diagnostic fallback geometry.");

            Console.WriteLine("Renderer contract probe complete.");
            Console.WriteLine("Folder: " + outputDir);
            Console.WriteLine("Report: " + Path.Combine(outputDir, "renderer_contract_report.md"));
            Console.WriteLine("Production guard flag: " + DeadSignalRendererContract.ProductionFlag + "=1");
        }

        private static bool ProductionGuardRejectsDiagnosticFallback()
        {
            DeadSignalOpenGlFrameCompositionScene scene = new DeadSignalOpenGlFrameCompositionScene(1280, 720);
            scene.UsesFrameSceneData = true;
            scene.SourceMapId = "bunker";
            scene.SourceGameMode = "horde";
            scene.AlphaRulesOk = true;
            scene.DepthRulesOk = true;
            scene.HasFloorCeiling = true;
            scene.HasWalls = true;
            scene.HasScenicGeometry = true;
            scene.HasBillboards = true;
            scene.HasWeaponOverlay = true;
            scene.HasHudOverlay = true;
            DeadSignalOpenGlFrameCompositionLayer wall = scene.AddLayer("02_live_walls", 20);
            wall.SourcePass = "FrameScene wall fallback";
            wall.UsesExtractedData = false;
            wall.SourceQuads = 12;
            DeadSignalOpenGlFrameCompositionFrame frame = new DeadSignalOpenGlFrameCompositionFrame(DeadSignalOpenGlFrameCompositionSceneKind.BunkerGameplay, scene, null, 0, 0, 0, 12, 72, 1);
            RendererContractValidation validation = DeadSignalRendererContract.ValidateProductionOpenGlFrame(frame, CreateMinimalFrameScene(), false);
            return !validation.Passed && validation.Summary.IndexOf("no-placeholder", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static DeadSignalFrameScene CreateMinimalFrameScene()
        {
            FrameSceneCamera camera = new FrameSceneCamera("player1", 5.0, 5.0, 0.0, 0.0, 0.0, 0.0, Math.PI / 3.0, false, "standing", new FrameSceneViewport(0, 0, 1280, 720));
            return new DeadSignalFrameScene(
                "Renderer Contract Probe",
                DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                "bunker",
                "horde",
                true,
                false,
                false,
                false,
                new FrameSceneCamera[] { camera },
                new FrameSceneMap("bunker", 1, 1, 1, 0, 0, 0, 0, 1, "start", "Start"),
                new FrameSceneWorld(0, 0, 0, 0, 0, 0, 0, 0, 0, 1, false),
                new FrameSceneSprites(1, 0, 0, 0, 0, 0, 0, 0, 0),
                new FrameSceneWeapon[] { new FrameSceneWeapon(0, "pistol", "Pistol", "sidearm", true, 7, 21, 7, 0, 0.0, 0.0, 0.0) },
                new FrameSceneHud(1, 0, 500, 0, 100.0, 0.0, 1, "", ""),
                new FrameSceneOverlays(false, false, false, false, false, false, false, false, true, "none"),
                new FrameSceneMenu(false, "", 0, "", "", 0));
        }

        private static string SafeName(string value)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) value = value.Replace(c, '_');
            return value.Replace(' ', '_');
        }
    }
}
