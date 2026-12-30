using System;
using System.Drawing;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        private static double WorldSpriteDepth(SpriteProjection projection)
        {
            return Math.Max(.1, projection.ForwardDepth > 0 ? projection.ForwardDepth : projection.Depth);
        }

        private int WorldSpriteSize(SpriteProjection projection, double worldHeight)
        {
            return (int)Clamp(RenderHeight * worldHeight / WorldSpriteDepth(projection), 1, RenderHeight * 9.0);
        }

        private double WorldSpriteFeet(SpriteProjection projection)
        {
            // Same floor plane and camera height as ProjectWorldPoint / BuildFloorQuad.
            return ViewCenterY() + RenderHeight * .52 / WorldSpriteDepth(projection);
        }

        private double ZombieGroundOffset(double size, double forward)
        {
            return RenderHeight * .52 / Math.Max(.1, forward) - size * .42;
        }

        private static double ZombieSideScale(double facing)
        {
            double side = Math.Sin(facing);
            return 1.0 - .28 * side * side;
        }

        private int ZombieVariantRowCount(int frame)
        {
            int rows;
            return content != null && content.ZombieVariantRowOverrides.TryGetValue(frame, out rows)
                ? rows : cachedZombieVariantRows;
        }

        private void DrawSmpWorldContactShadow(Graphics g, NativeSmpEntity entity, SmpVector position)
        {
            SmpCamera camera = CurrentSmpCamera();
            double floor = position.Y - (entity.IsPlayer ? 1 : 0) + .012;
            double radius = entity.IsBoss ? .7 : entity.IsEnemy || entity.IsNpc || entity.IsPlayer ? .34 : .42;
            double depth, near, far;
            if (smpFaceProjector.Project(camera, new SmpVector(position.X-radius,floor,position.Z-radius),
                new SmpVector(position.X+radius,floor,position.Z-radius),
                new SmpVector(position.X+radius,floor,position.Z+radius),
                new SmpVector(position.X-radius,floor,position.Z+radius),
                ref smpContactShadowPoints,out depth,out near,out far) == 0) return;
            g.FillPolygon(drawCache.Brush(Color.FromArgb(76,0,0,0)), smpContactShadowPoints);
        }
        private PointF[] smpContactShadowPoints;
    }
}
