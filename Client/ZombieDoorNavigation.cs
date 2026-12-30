using System;
using System.Drawing;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        // Read live rectangles: an actor must not cross a door even when a cached
        // collision/path query preceded a same-tick door change.
        private bool ZombieDoorBlocksSweep(double x, double y, double endX, double endY, double radius)
        {
            if (BadNumber(x) || BadNumber(y) || BadNumber(endX) || BadNumber(endY)) return true;
            double left = Math.Min(x, endX) - radius, right = Math.Max(x, endX) + radius;
            double top = Math.Min(y, endY) - radius, bottom = Math.Max(y, endY) + radius;
            foreach (WorldDoor door in worldDoors)
            {
                if (door == null || door.Open || door.W <= 0 || door.H <= 0) continue;
                double maxX = door.X + (double)door.W, maxY = door.Y + (double)door.H;
                if (right < door.X || left > maxX || bottom < door.Y || top > maxY) continue;
                // Contact at the expanded boundary may separate from the door.
                // Reject penetration/crossing, not an outward retreat from contact.
                if ((x <= door.X - radius && endX < x) || (x >= maxX + radius && endX > x)
                    || (y <= door.Y - radius && endY < y) || (y >= maxY + radius && endY > y)) continue;
                double enter = 0, leave = 1;
                if (ThirdPersonClipAxis(x, endX - x, door.X - radius, maxX + radius, ref enter, ref leave)
                    && ThirdPersonClipAxis(y, endY - y, door.Y - radius, maxY + radius, ref enter, ref leave))
                    return true;
            }
            return false;
        }

        private bool ZombieLocalRecoveryClear(Zombie z, PointF point)
        {
            if (z == null || BadNumber(z.X) || BadNumber(z.Y) || BadNumber(point.X) || BadNumber(point.Y)) return false;
            double dx = point.X - z.X, dy = point.Y - z.Y;
            if (dx * dx + dy * dy > 0.75 * 0.75 || !CanZombieStandAt(point.X, point.Y, z.Radius)
                || ZombieDoorBlocksSweep(z.X, z.Y, point.X, point.Y, z.Radius)) return false;
            int left = FastFloor(Math.Min(z.X, point.X) - z.Radius);
            int right = FastFloor(Math.Max(z.X, point.X) + z.Radius);
            int top = FastFloor(Math.Min(z.Y, point.Y) - z.Radius);
            int bottom = FastFloor(Math.Max(z.Y, point.Y) + z.Radius);
            for (int y = top; y <= bottom; y++)
            for (int x = left; x <= right; x++)
            {
                if (TileAt(x, y) <= 0) continue;
                double fraction = ThirdPersonBoxFraction(z.X, z.Y, dx, dy,
                    x - z.Radius, y - z.Radius, x + 1.0 + z.Radius, y + 1.0 + z.Radius);
                if (fraction >= 1) continue;
                double ox = z.X - Clamp(z.X, x, x + 1.0), oy = z.Y - Clamp(z.Y, y, y + 1.0);
                // Only leave a pre-existing edge overlap, never enter/cross a wall.
                if (fraction > 0 || ox * dx + oy * dy <= 0) return false;
            }
            foreach (WorldProp prop in PerformanceCollisionQuery(z.X, z.Y, point.X, point.Y, z.Radius))
            {
                if (prop.Destroyed || !IsRoomUnlocked(prop.Room)) continue;
                double radius = z.Radius + VisualFor(prop.Key).SolidRadius * prop.Scale;
                if (radius <= z.Radius) continue;
                double fraction = ThirdPersonCircleFraction(z.X, z.Y, dx, dy, prop.X, prop.Y, radius);
                if (fraction >= 1) continue;
                double ox = z.X - prop.X, oy = z.Y - prop.Y;
                if (fraction > 0 || ox * dx + oy * dy < 0) return false;
            }
            return true;
        }

        private bool TryLocalZombieRecovery(Zombie z)
        {
            // A valid standing actor needs a route, not a new position. Recovery
            // is only a small outward correction from an existing collision.
            if (z == null || BadNumber(z.X) || BadNumber(z.Y) || CanZombieStandAt(z.X, z.Y, z.Radius)) return false;
            for (int ring = 1; ring <= 6; ring++)
            for (int direction = 0; direction < 16; direction++)
            {
                double angle = direction * Math.PI / 8.0;
                PointF point = new PointF((float)(z.X + Math.Cos(angle) * ring * 0.12),
                    (float)(z.Y + Math.Sin(angle) * ring * 0.12));
                if (TrySetZombieRescuePosition(z, point)) return true;
            }
            return false;
        }
    }
}
