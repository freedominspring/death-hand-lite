using System;
namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        private static void CheckDirectionalCrawler(GameForm form)
        {
            form.activeRenderWidth = BaseRenderWidth; form.activeRenderHeight = BaseRenderHeight;
            form.audio.Enabled = false; form.currentRunId = ""; form.onlineReady = false;
            form.running = true; form.paused = form.gameOver = false; form.thirdPerson = false;
            form.worldProps.Clear(); form.zombies.Clear();
            var enemy = new Zombie { X = form.playerX + Math.Cos(form.playerAngle) * 1.5,
                Y = form.playerY + Math.Sin(form.playerAngle) * 1.5, Hp = 10000, MaxHp = 10000 };
            foreach (var category in form.content.Zombies)
                if (category.Key == "crawler") { enemy.Category = category; enemy.Type = category.Frame; enemy.Size = category.Size; }
            DirectionalCheck(enemy.Category != null, "Missing crawler test type");
            form.zombies.Add(enemy);
            form.weaponIndex = 0;
            Weapon weapon = form.weapons[0]; weapon.Spread = 0; weapon.AdsSpread = 1; weapon.ViewKick = 0;
            double yaw = form.playerAngle, bearing = Math.Atan2(form.playerY - enemy.Y, form.playerX - enemy.X);
            for (int d = 0; d < 8; d++)
            {
                enemy.Facing = bearing - d * Math.PI / 4;
                foreach (double depth in new[] { 2.0, 5.0, 12.0 })
                {
                    double size = form.ProjectedZombieSize(enemy, depth);
                    double feet = form.ViewCenterY() + form.RenderHeight * .52 / depth;
                    double head; bool inside;
                    DirectionalCheck(form.TryDirectionalCrawlerShot(enemy, form.playerX, form.playerY,
                        feet, feet, size, out head, out inside), "Missing cached crawler view");
                    DirectionalCheck(form.TryDirectionalCrawlerShot(enemy, form.playerX, form.playerY,
                        head, feet, size, out head, out inside) && inside, "Visible crawler head rejected");
                    double ignored; bool emptyBand;
                    form.TryDirectionalCrawlerShot(enemy, form.playerX, form.playerY, feet - size * .76,
                        feet, size, out ignored, out emptyBand);
                    DirectionalCheck(!emptyBand, "Old empty crawler head band accepted");
                    // ThirdPersonConsiderAim's conversion is algebraically the same padded canvas.
                    double visualSize = size * 1.7;
                    double visualFeet = 390;
                    double visualHead; bool visualInside;
                    form.TryDirectionalCrawlerShot(enemy, form.playerX, form.playerY, visualFeet, visualFeet,
                        visualSize, out visualHead, out visualInside);
                    double mappedShot = feet - size * ((visualFeet - visualHead) / visualSize);
                    DirectionalCheck(Math.Abs(mappedShot - head) < 1e-8, "Crawler camera mapping applied twice");
                }
                foreach (bool visibleHead in new[] { true, false })
                {
                    form.playerAngle = yaw; form.pitch = 0; form.fireCooldown = form.reloadTimer = 0;
                    weapon.Ammo = weapon.MagSize; enemy.LastHitHeadshot = false;
                    double forward = (enemy.X-form.playerX)*Math.Cos(yaw)+(enemy.Y-form.playerY)*Math.Sin(yaw);
                    double size = form.ProjectedZombieSize(enemy, forward);
                    double feet = form.ViewCenterY() + BaseRenderHeight * .52 / forward;
                    double head; bool inside;
                    form.TryDirectionalCrawlerShot(enemy, form.playerX, form.playerY, feet, feet, size, out head, out inside);
                    double aimY = visibleHead ? head : feet - size * .76;
                    form.pitch = ShotScreenCenterY() - aimY;
                    double hp = enemy.Hp;
                    form.FireWeapon();
                    DirectionalCheck(visibleHead ? enemy.Hp < hp && enemy.LastHitHeadshot : enemy.Hp == hp,
                        "Actual crawler fire " + (visibleHead ? "head hit" : "empty-band miss") + " failed at view " + d);
                }
            }
            form.zombies.Clear();
            Console.WriteLine("Crawler aim PASS: all eight visible-head hits and former empty-band misses; three depths and single camera-coordinate conversion.");
        }
    }
}
