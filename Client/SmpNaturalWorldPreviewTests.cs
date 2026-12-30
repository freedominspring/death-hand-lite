using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        internal static void RunSmpNaturalWorldPreviews()
        {
            using (var form = new GameForm(true)) {
                form.smpSynchronousMeshTest = true;
                form.activeGameMode = ExplorationSmpGameMode; form.explorationSmpActive = true; form.running = true;
                form.activeRenderWidth = 960; form.activeRenderHeight = 540;
                form.explorationSmpInventory = new NativeSmpInventory();
                form.explorationSmpInventory.Items.Add(new NativeSmpInventoryItem { ItemId = "weapon_ak47", Label = "AK47", Quantity = 1,
                    Durability = 300, MaxDurability = 300, Weapon = new SmpWeaponSnapshot { Magazine = 30, Capacity = 30, Reserve = 970 } });
                string output = Path.Combine(Directory.GetCurrentDirectory(), "outputs", "diagnostics");
                Directory.CreateDirectory(output);
                string edition = AppDomain.CurrentDomain.FriendlyName.IndexOf("Local", StringComparison.OrdinalIgnoreCase) >= 0 ? "local" : "native";
                int[,] locations = { {80, 80}, {-320, -320}, {1024, -768} };
                for (int scene = 0; scene < locations.GetLength(0); scene++) {
                    form.explorationSmpX = locations[scene, 0] + 0.5; form.explorationSmpZ = locations[scene, 1] + 0.5;
                    form.explorationSmpY = SmpTerrainV3.Height(locations[scene, 0], locations[scene, 1]) + 2;
                    form.explorationSmpYaw = scene * 1.1 + 0.25; form.explorationSmpPitch = -0.08;
                    form.UpdateExplorationSmpClientChunk();
                    using (Graphics g = Graphics.FromImage(form.frame)) {
                        form.DrawExplorationSmpWorld(g); form.DrawExplorationSmpHeldItem(g); form.DrawExplorationSmpHud(g);
                    }
                    if (form.explorationSmpVoxelFaceBuffer.Count < 100) throw new Exception("Natural SMP preview has no terrain.");
                    using (Bitmap image = form.frame.Clone(new Rectangle(0, 0, 960, 540), form.frame.PixelFormat))
                        image.Save(Path.Combine(output, "smp_natural_" + edition + "_" + scene + ".png"), ImageFormat.Png);
                }
                Console.WriteLine("SMP production terrain: three natural-world surface/forest/cave-region previews at 960x540 PASS.");
            }
        }
    }
}
