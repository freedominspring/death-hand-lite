using System;
namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        private bool TryDirectionalCrawlerBounds(Zombie enemy, double viewerX, double viewerY, out ThirdPersonAimBody bounds)
        {
            bounds = null;
            if (content.MapId != "bunker" || enemy.Category == null || enemy.Category.Key != "crawler" ||
                assets == null || assets.Directions == null) return false;
            DirectionalActorFrame frame;
            int direction = DirectionalActorSprites.ViewIndex(viewerX, viewerY, enemy.X, enemy.Y, enemy.Facing);
            if (!assets.Directions.TryFrame("bunker_crawler", direction, out frame)) return false;
            bounds = ThirdPersonAimFrameBody(frame.Image);
            return bounds.Bottom > bounds.Top;
        }

        private void WarmDirectionalEnemyAimBodies()
        {
            if (content.MapId != "bunker" || assets == null || assets.Directions == null) return;
            for (int direction = 0; direction < 8; direction++)
            {
                DirectionalActorFrame frame;
                if (assets.Directions.TryFrame("bunker_crawler", direction, out frame)) ThirdPersonAimFrameBody(frame.Image);
            }
        }

        // Both camera paths already express shots in the same floor-anchored canvas.
        // Adjust the low silhouette's target, not shot pitch a second time.
        private bool TryDirectionalCrawlerShot(Zombie enemy, double viewerX, double viewerY, double shotY,
            double feet, double size, out double headY, out bool inside)
        {
            headY = 0; inside = false;
            ThirdPersonAimBody bounds;
            if (size <= 0 || !TryDirectionalCrawlerBounds(enemy, viewerX, viewerY, out bounds)) return false;
            double top = bounds.Top * 320, bottom = bounds.Bottom * 320;
            double sourceY = 300 + (shotY - feet) * 300 / size;
            double head = top + Math.Min(22, (bottom - top) * .16);
            headY = feet + (head - 300) * size / 300;
            inside = sourceY >= top - 2 && sourceY <= bottom + 2;
            return true;
        }
    }
}
