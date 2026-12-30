using System;
using System.Drawing;
using Graphics = DeadSignalNative.ShooterCanvas;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        private string[] directionalZombieKeys = new string[0];
        private static readonly string[] DirectionalSmpEnemies = { "smp_0", "smp_1", "smp_2", "smp_3", "smp_4", "smp_5", "smp_6", "smp_7" };
        private static readonly System.Collections.Generic.Dictionary<string, string> DirectionalNpcKeys =
            new System.Collections.Generic.Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                {"guard","npc_guard"},{"merchant","npc_merchant"},{"trader","npc_merchant"},{"banker","npc_banker"},
                {"magician","npc_magician"},{"doctor","npc_doctor"},{"medic","npc_doctor"},{"gunsmith","npc_gunsmith"},
                {"blacksmith","npc_blacksmith"},{"carpenter","npc_carpenter"},{"farmer","npc_farmer"}
            };

        private void PrepareDirectionalActorKeys()
        {
            int count = 0;
            foreach (var category in content.Zombies) count = Math.Max(count, category.Frame + 1);
            directionalZombieKeys = new string[count];
            foreach (var category in content.Zombies)
                directionalZombieKeys[category.Frame] = (content.MapId == "colditz" ? "colditz_" : "bunker_") + category.Key;
        }

        private bool DrawDirectionalZombie(Graphics g, SpriteProjection p, int size, double fallEase)
        {
            Zombie z = p.Zombie;
            if (assets == null || assets.Directions == null || z.Category == null) return false;
            DirectionalActorFrame frame;
            string key = z.Type >= 0 && z.Type < directionalZombieKeys.Length ? directionalZombieKeys[z.Type] : null;
            int direction = DirectionalActorSprites.ViewIndex(renderCameraX, renderCameraY, z.X, z.Y, z.Facing);
            if (!assets.Directions.TryFrame(key, direction, out frame)) return false;
            double gait = z.Moving * Math.Sin(z.Phase);
            double reaction = z.ReactionDuration > 0 ? Clamp(z.ReactionTimer / z.ReactionDuration, 0, 1) : 0;
            double attack = Clamp(z.AttackPose / .58, 0, 1);
            double emerge = Clamp(z.SpawnRise, 0, 1);
            int side = z.LastHitSide == 0 ? 1 : z.LastHitSide;
            double lean = gait * .025 + z.ReactionSide * reaction * (.04 + z.ReactionKind * .018);
            if (z.DeathFallStarted) lean += side * fallEase *
                (z.DeathStyle == DeathStyle.FallBackward ? -.92 : z.DeathStyle == DeathStyle.SpinOut ? 1.35 : 1.08);
            else lean += Math.Sin(attack * Math.PI) * .04;
            float height = (float)(size * 320.0 / 300.0);
            float width = height * 256f / 320f;
            float floor = (float)WorldSpriteFeet(p);
            var saved = g.Save();
            try
            {
                g.TranslateTransform((float)p.ScreenX + (float)(gait * size * .012), floor + (float)(emerge * size * .4));
                g.RotateTransform((float)(lean * 180 / Math.PI));
                g.ScaleTransform((float)(1 + fallEase * .12), (float)Math.Max(.28, 1 - fallEase * .65 - reaction * .035));
                Rectangle dest = Rectangle.Round(new RectangleF(-width * .5f, -height * (float)frame.FootFraction, width, height));
                DrawProfiledImageAlpha(g, frame.Image, dest, 0, 0, frame.Image.Width, frame.Image.Height,
                    (float)(1 - emerge * .16), "drawimage_sprites", true);
            }
            finally { g.Restore(saved); }
            return true;
        }

        private bool DrawDirectionalSmpActor(Graphics g, NativeSmpEntity entity, SmpVector position, float x, float feet, float height)
        {
            if (assets == null || assets.Directions == null) return false;
            string key;
            if (entity.IsBoss) key = "smp_boss";
            else if (entity.IsEnemy) key = DirectionalSmpEnemies[Math.Max(0, Math.Min(7, SmpEnemyFrame(entity)))];
            else if (entity.IsNpc)
            {
                if (!DirectionalNpcKeys.TryGetValue(entity.Role ?? "", out key)) return false;
            }
            else if (entity.IsPlayer) key = "player_0_4";
            else return false;
            SmpCamera camera = CurrentSmpCamera();
            DirectionalActorFrame frame;
            if (!assets.Directions.TryFrame(key, DirectionalActorSprites.ViewIndex(camera.X, camera.Z, position.X, position.Z, entity.Yaw), out frame)) return false;
            bool moving = entity.AnimationFrame == 1 || entity.AiState == "pursuing" || entity.AiState == "walking";
            double step = moving ? Math.Sin(SmpNpcMotion.Now * 8 + entity.Id.GetHashCode() * .01) : 0;
            double attack = entity.AnimationFrame == 2 || entity.AiState == "windup" ? Math.Sin(SmpNpcMotion.Now * 12) : 0;
            float h = height * 320f / 300f, w = h * .8f;
            var saved = g.Save();
            try
            {
                g.TranslateTransform(x, feet);
                g.RotateTransform((float)(step * 1.5 + attack * 2.5));
                Rectangle dest = Rectangle.Round(new RectangleF(-w * .5f, -h * (float)frame.FootFraction, w, h));
                DrawProfiledImageAlpha(g, frame.Image, dest, 0, 0, frame.Image.Width, frame.Image.Height, 1f, "drawimage_sprites", true);
            }
            finally { g.Restore(saved); }
            return true;
        }
    }
}

