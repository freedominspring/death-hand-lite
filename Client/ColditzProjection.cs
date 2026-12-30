using System;
using System.Drawing;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        private double castleProjectionAngle = double.NaN, castleProjectionFov = double.NaN;
        private double castleProjectionCos, castleProjectionSin, castleProjectionTan;
        private bool castleProjectionReady;

        private bool TryProjectCastleFace(double x0, double y0, double z0, double x1, double y1, double z1,
            double x2, double y2, double z2, double x3, double y3, double z3,
            out PointF[] points, out double depth, out bool clipped, double nearPlane = CastleNearPlane)
        {
            double fov = CurrentFov();
            if (!castleProjectionReady || castleProjectionAngle != playerAngle) {
                castleProjectionAngle = playerAngle;
                castleProjectionCos = Math.Cos(playerAngle); castleProjectionSin = Math.Sin(playerAngle);
            }
            if (!castleProjectionReady || castleProjectionFov != fov) {
                castleProjectionFov = fov; castleProjectionTan = Math.Tan(fov / 2.0);
            }
            castleProjectionReady = true;
            CastleClipVertex a = FastCastleVertex(x0, y0, z0), b = FastCastleVertex(x1, y1, z1);
            CastleClipVertex c = FastCastleVertex(x2, y2, z2), d = FastCastleVertex(x3, y3, z3);
            points = null; depth = 0; clipped = false;
            if (a.Forward < nearPlane && b.Forward < nearPlane &&
                c.Forward < nearPlane && d.Forward < nearPlane) { clipped = true; return false; }

            // Most faces need no clipping. Avoid the per-face source array, clipping list and
            // repeated trigonometry while retaining the original projection and rounding.
            if (a.Forward >= nearPlane && b.Forward >= nearPlane &&
                c.Forward >= nearPlane && d.Forward >= nearPlane) {
                if (castleProjectionTan <= .0001) return false;
                PointF pa, pb, pc, pd;
                if (!ProjectCastleVertex(a, out pa) || !ProjectCastleVertex(b, out pb) ||
                    !ProjectCastleVertex(c, out pc) || !ProjectCastleVertex(d, out pd)) return false;
                points = new[] { pa, pb, pc, pd };
                depth = (a.Forward + b.Forward + c.Forward + d.Forward) / 4.0;
                return true;
            }

            // Keep the original near-plane path for crossing faces, including its texture flag.
            return TryProjectCastleFaceReference(x0,y0,z0,x1,y1,z1,x2,y2,z2,x3,y3,z3,out points,out depth,out clipped,nearPlane);
        }

        private CastleClipVertex FastCastleVertex(double x, double y, double z)
        {
            double dx = x - renderCameraX, dy = y - renderCameraY;
            return new CastleClipVertex { Forward = dx * castleProjectionCos + dy * castleProjectionSin,
                Side = -dx * castleProjectionSin + dy * castleProjectionCos, Z = z };
        }

        private bool ProjectCastleVertex(CastleClipVertex vertex, out PointF point)
        {
            point = PointF.Empty;
            if (BadNumber(vertex.Forward) || vertex.Forward <= .001) return false;
            float x = (float)(RenderWidth / 2.0 + (vertex.Side / vertex.Forward) / castleProjectionTan * RenderWidth / 2.0);
            float y = (float)(ViewCenterY() + (RenderHeight * .52 - vertex.Z * RenderHeight) / vertex.Forward);
            if (float.IsNaN(x) || float.IsInfinity(x) || float.IsNaN(y) || float.IsInfinity(y)) return false;
            point = new PointF(x, y); return true;
        }
    }
}
