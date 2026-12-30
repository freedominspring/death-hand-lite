using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.Serialization;
using System.Threading;

namespace DeadSignalNative
{
    internal static class SmpWeaponActionTests
    {
        private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private static void Set(GameForm form, string name, object value) { typeof(GameForm).GetField(name, Flags).SetValue(form, value); }
        private static object Get(GameForm form, string name) { return typeof(GameForm).GetField(name, Flags).GetValue(form); }
        private static object Call(GameForm form, string name, params object[] args) { return typeof(GameForm).GetMethod(name, Flags).Invoke(form, args); }
        private static void Check(bool ok, string reason) { if (!ok) throw new Exception("SMP weapon regression: " + reason); }

        private static GameForm Fixture(out NativeSmpInventoryItem item, out SmpRequestPump pump)
        {
            var form = (GameForm)FormatterServices.GetUninitializedObject(typeof(GameForm));
            var inventory = new NativeSmpInventory();
            item = new NativeSmpInventoryItem { ItemId = "weapon_ak47", Quantity = 1, Durability = 100, MaxDurability = 100,
                Weapon = new SmpWeaponSnapshot { Magazine = 30, Capacity = 30, Reserve = 60, ReloadMs = 2400, IntervalMs = 120 } };
            inventory.Items.Add(item);
            pump = new SmpRequestPump();
            var profile = new Profile { ServerUrl = "http://127.0.0.1:1", UserId = "fixture", ProfileId = "fixture", AimMode = "toggle", ControllerEnabled = false };
            Set(form, "profile", profile); Set(form, "serverClient", new NativeServerClient(profile));
            Set(form, "explorationSmpRequests", pump); Set(form, "smpFireInputs", new SmpFireInputBuffer());
            Set(form, "smpWeaponRequestGeneration", pump.Generation); Set(form, "smpReloadRequestedWeapon", "");
            Set(form, "smpEquippedWeapon", item.ItemId); Set(form, "explorationSmpInventory", inventory);
            Set(form, "explorationSmpActive", true); Set(form, "explorationSmpCombatMode", true); Set(form, "explorationSmpHealth", 100);
            return form;
        }

        private static void ReloadIntent()
        {
            NativeSmpInventoryItem item; SmpRequestPump pump;
            GameForm form = Fixture(out item, out pump);
            using (var release = new ManualResetEvent(false))
            {
                // Keep all fixture mutations local: the queued reload must never reach HTTP.
                pump.Enqueue("fixture-block", delegate { release.WaitOne(); return new NativeServerResult { Ok = true }; }, delegate { });
                try {
                    var buffer = (SmpFireInputBuffer)Get(form, "smpFireInputs");
                    double now = Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
                    buffer.Add(new SmpFireInput { WeaponId = item.ItemId, Created = now }, 30, now);
                    buffer.Begin(now, false);
                    buffer.Add(new SmpFireInput { WeaponId = item.ItemId, Created = now }, 30, now);
                    Set(form, "smpWeaponPending", true); Set(form, "smpPendingWeaponAction", "fire"); Set(form, "smpWeaponRetry", .12);
                    Call(form, "ReloadSmpWeapon");
                    Check((string)Get(form, "smpReloadRequestedWeapon") == item.ItemId && buffer.Count == 1,
                        "reload press during full-snapshot/in-flight fire was lost or left unsent shots");
                    Check(((string)Call(form, "SmpWeaponLabel", "AK47")).Contains("Reload queued"), "queued reload has no feedback");
                    Set(form, "smpWeaponRetry", 0.0);
                    Call(form, "SubmitSmpWeapon", "fire");
                    Check(buffer.Count == 1, "held trigger overtook requested reload");
                    item.Weapon.Magazine = 29; item.Weapon.Sequence = 7;
                    buffer.Complete(false); Set(form, "smpWeaponPending", false);
                    Call(form, "UpdateSmpWeapons", .13, true);
                    Check((bool)Get(form, "smpWeaponPending") && (string)Get(form, "smpPendingWeaponAction") == "reload" &&
                        (string)Get(form, "smpReloadRequestedWeapon") == "", "reload not dispatched after shot acknowledgement");
                    Check(item.Weapon.Magazine == 29 && item.Weapon.Reserve == 60 && item.Weapon.Sequence == 7,
                        "reload intent mutated authoritative ammo/sequence");
                } finally {
                    pump.Cancel(); release.Set();
                    var watch = Stopwatch.StartNew();
                    while (pump.Count > 0 && watch.ElapsedMilliseconds < 3000) { pump.Drain(); Thread.Sleep(1); }
                    Check(pump.Count == 0, "fixture pump did not drain");
                }
            }
            form = Fixture(out item, out pump); item.Weapon.Magazine = 10;
            Set(form, "smpWeaponRetry", .12);
            Call(form, "ReloadSmpWeapon");
            Check((string)Get(form, "smpReloadRequestedWeapon") == item.ItemId, "shot cooldown swallowed reload");
            Call(form, "UpdateSmpWeapons", 0.0, false);
            Check((string)Get(form, "smpReloadRequestedWeapon") == "", "overlay retained a deferred attack action");
            Set(form, "paused", true); Call(form, "ReloadSmpWeapon");
            Check((string)Get(form, "smpReloadRequestedWeapon") == "", "paused reload armed a later action");
            Set(form, "paused", false); Call(form, "ReloadSmpWeapon");
            Set(form, "smpEquippedWeapon", "weapon_pistol");
            Call(form, "UpdateSmpWeapons", 0.0, true);
            Check((string)Get(form, "smpReloadRequestedWeapon") == "", "reload moved to a different weapon");
            Set(form, "smpEquippedWeapon", item.ItemId); Call(form, "ReloadSmpWeapon"); pump.Cancel();
            Call(form, "SyncSmpWeaponRequestGeneration");
            Check((string)Get(form, "smpReloadRequestedWeapon") == "", "new session retained reload intent");
        }

        private static void ReloadPose(string output)
        {
            NativeSmpInventoryItem item; SmpRequestPump pump;
            GameForm form = Fixture(out item, out pump);
            var content = new NativeContent();
            content.Assets["weaponSheet"] = "fixture"; content.Assets["weaponAdsSheet"] = "fixture";
            content.WeaponSprites.Add(new WeaponSpriteDef { AdsCrop = 0 });
            using (NativeAssets assets = NativeAssets.CreateDeferred(content, "", delegate(string key, string path) {
                var bitmap = new Bitmap(50, 30);
                using (Graphics paint = Graphics.FromImage(bitmap)) paint.Clear(key == "weaponSheet" ? Color.Red : Color.Blue);
                return bitmap;
            }, false))
            using (var bitmap = new Bitmap(640, 360, PixelFormat.Format32bppPArgb))
            using (Graphics paint = Graphics.FromImage(bitmap))
            {
                Set(form, "content", content); Set(form, "assets", assets);
                Set(form, "activeRenderWidth", 640); Set(form, "activeRenderHeight", 360);
                Set(form, "smpAds", 1.0); Set(form, "smpMuzzle", .07);
                item.Weapon.Reloading = true; item.Weapon.ReloadRemaining = 1.2; item.Weapon.Received = Stopwatch.GetTimestamp();
                Check((bool)Call(form, "DrawSmpGunPose", paint), "reload pose missing");
                int red = 0, blue = 0;
                for (int y = 0; y < bitmap.Height; y += 4) for (int x = 0; x < bitmap.Width; x += 4) {
                    Color pixel = bitmap.GetPixel(x, y);
                    if (pixel.R > 200) red++;
                    if (pixel.B > 200) blue++;
                }
                Check(red > 100 && blue == 0, "lingering ADS/firing prediction hid authoritative reload pose");
                if (!string.IsNullOrEmpty(output)) bitmap.Save(Path.Combine(output, "reload_ads_priority.png"), ImageFormat.Png);
            }
        }

        internal static void Run(string output = null)
        {
            ReloadIntent(); ReloadPose(output);
            NativeSmpInventoryItem item; SmpRequestPump pump;
            GameForm form = Fixture(out item, out pump);
            foreach (int block in new[] { 31, 34 })
                Check((string)Call(form, "SmpHeldActionKindForBlock", block) == "axe", "wood station uses wrong mining pose");
            foreach (int block in new[] { 33, 35, 36, 37, 38 })
                Check((string)Call(form, "SmpHeldActionKindForBlock", block) == "pick", "metal station uses wrong mining pose");
            Console.WriteLine("SMP weapon regressions: held-fire reload priority, cooldown/ACK retention, ammo authority, overlay/equip/session cancellation, reload over ADS PASS");
        }
    }
}
