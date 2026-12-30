using System;
using System.Drawing;
using Graphics = DeadSignalNative.ShooterCanvas;

namespace DeadSignalNative
{
    internal partial class GameForm
    {
        // v9 import contract: fixed transparent cells, foot at y=306. No per-frame auto-cropping.
        private const double ThirdPersonFootFraction = 306.0 / 320.0;

        private void DrawThirdPersonAnimatedFrame(Graphics g, Bitmap sheet, Rectangle dest, Rectangle source, double kick, float alpha, bool redDot = false)
        {
            int recoil = (int)Math.Round(Clamp(kick, 0, 1) * Math.Min(4, dest.Height * .012));
            dest.Offset(-recoil, recoil / 2);
            DrawPlayerSheetFrame(g, sheet, dest, source, alpha);
            if (redDot) DrawThirdPersonOptic(g, sheet, source, dest, alpha);
        }

        private bool SelectThirdPersonPose(ref Bitmap sheet, ref Rectangle source, int character,
            bool front, string actorStance, double reloadRemaining, double reloadTotal,
            double meleeRemaining, double throwRemaining, double throwTotal)
        {
            bool melee = meleeRemaining > 0.0, throwing = throwRemaining > 0.0;
            bool reload = reloadRemaining > 0.0;
            bool prone = actorStance == "prone", crouch = actorStance == "crouch";
            if (!melee && !throwing && !reload && !prone && !crouch) return false;
            int row = Math.Max(0, Math.Min(2, content.CharacterFor(character).Row));
            bool pistol = sheet != null && sheet.Width == 6912 && (source.X / 192) % 18 < 3;
            if (pistol && !melee && !throwing)
            {
                string key = "thirdPersonPistolPoses";
                if (assets.Has("playerWeaponRedPistolSheet") && ReferenceEquals(sheet, assets["playerWeaponRedPistolSheet"])) key += "Red";
                else if (assets.Has("playerWeaponPinkPistolSheet") && ReferenceEquals(sheet, assets["playerWeaponPinkPistolSheet"])) key += "Pink";
                if (!assets.Has(key)) return false;
                sheet = assets[key];
                int col = (reload ? 4 : prone ? 2 : 0) + (front ? 1 : 0);
                source = new Rectangle(col * 320, row * 320, 320, 320);
                return true;
            }
            string actionKey = row == 0 ? "thirdPersonActionsGuard" : row == 1 ? "thirdPersonActionsMedic" : "thirdPersonActionsScavenger";
            if (!assets.Has(actionKey)) return false;
            int column = front ? 1 : 0, actionRow = 0;
            if (melee)
            {
                actionRow = 2;
                if (meleeRemaining < MeleeAnimationSeconds * 0.62) column += 2;
            }
            else if (throwing)
            {
                actionRow = 3;
                if (throwRemaining < Math.Max(.01, throwTotal) * (1.0 - GrenadeThrowReleaseProgress)) column += 2;
            }
            else if (reload)
            {
                actionRow = 1;
                if (reloadRemaining < Math.Max(.01, reloadTotal) * .5) column += 2;
            }
            else if (prone) column += 2;
            sheet = assets[actionKey];
            source = new Rectangle(column * 320, actionRow * 320, 320, 320);
            return true;
        }

        private int ThirdPersonSpriteTop(SpriteProjection p, int height)
        {
            double feet = WorldSpriteFeet(p);
            return (int)Math.Round(feet - height * ThirdPersonFootFraction);
        }

        private void DrawThirdPersonBody(Graphics g)
        {
            bool moving = playerVelX * playerVelX + playerVelY * playerVelY > .0144 || slideTimer > 0 || vaultTimer > 0;
            int frame = moving ? Math.Abs((int)(playerBob * .36)) % 3 : 1;
            int character = splitScreenRenderPlayerIndex == 2 && splitSecondPlayer != null ? splitSecondPlayer.Character : profile.Character;
            Weapon active = weaponIndex >= 0 && weaponIndex < weapons.Length ? weapons[weaponIndex] : null;
            string stanceName = stance == Stance.Prone ? "prone" : stance == Stance.Crouch ? "crouch" : "stand";
            string skin = RedPistolSkinEquipped(active) ? "red_pistol" : PinkPistolSkinEquipped(active) ? "pink_pistol" : "";
            double maxBodyWidth = Math.Max(1, RenderWidth / 2.0 - 32);
            int height = Math.Max(1, (int)Math.Min(RenderHeight * .54, maxBodyWidth * 320.0 / 256.0));
            int directionalWidth = (int)Math.Round(height * 256.0 / 320.0);
            int directionalTop;
            if (TryDrawDirectionalPlayer(g, character, active, skin, playerX, playerY, playerAngle,
                ThirdPersonBodyCenterX(directionalWidth), RenderHeight - 51, height, stanceName, moving, playerBob,
                weaponKick, reloadTimer, reloadDuration, meleeTimer, throwTimer,
                active != null && active.RedDotEquipped, 1f, out directionalTop, true, throwDuration,seatHit[splitScreenRenderPlayerIndex==2?1:0])) return;
            Bitmap sheet = PlayerWeaponSheetForActiveWeapon(active);
            if (sheet == null) return;
            Rectangle source = PlayerWeaponSheetSource(sheet, character, weaponIndex, frame, false);
            // Preserve authored knife/grenade/prone silhouettes and legacy assets when directional art is unavailable.
            SelectThirdPersonPose(ref sheet, ref source, character, false, stanceName,
                reloadTimer, reloadDuration, meleeTimer, throwTimer, throwDuration);
            height = Math.Max(1, (int)Math.Min(height, maxBodyWidth * source.Height / source.Width));
            int width = (int)(height * (source.Width / (double)source.Height));
            double feet = RenderHeight - 51;
            int center = (int)ThirdPersonBodyCenterX(width);
            Rectangle dest = new Rectangle(center - width / 2, (int)(feet - height * ThirdPersonFootFraction), width, height);
            DrawThirdPersonAnimatedFrame(g, sheet, dest, source, weaponKick, 1f, active != null && active.RedDotEquipped);
        }
    }
}
