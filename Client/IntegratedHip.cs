using System.Collections.Generic;
using System.Drawing;
using System.Globalization;

namespace DeadSignalNative
{
    // One illustration per weapon/skin. Both renderers use the same in-cell anchors.
    internal sealed class IntegratedHip
    {
        internal const string Key = "integratedHip";
        internal const string Path = "assets/weapons/red_dot/integrated_hip_ai.png";
        internal readonly Rectangle Cell;
        internal readonly PointF Lens, Muzzle;

        private IntegratedHip(int x, int y, int w, int h, float lx, float ly, float mx, float my)
        {
            Cell = new Rectangle(x,y,w,h);
            Lens = new PointF(lx,ly);
            Muzzle = new PointF(mx,my);
        }

        private static readonly Dictionary<string,IntegratedHip> poses = new Dictionary<string,IntegratedHip> {
            { "bunker_pistol", new IntegratedHip(2, 2, 313, 418, 0.409217f, 0.492372f, 0.406452f, 0.401526f) },
            { "bunker_shotgun", new IntegratedHip(319, 2, 313, 418, 0.570507f, 0.510402f, 0.323502f, 0.298890f) },
            { "bunker_smg", new IntegratedHip(636, 2, 313, 418, 0.630715f, 0.580267f, 0.240328f, 0.478014f) },
            { "bunker_rifle", new IntegratedHip(953, 2, 313, 418, 0.728111f, 0.611650f, 0.174194f, 0.304438f) },
            { "bunker_ak47", new IntegratedHip(1270, 2, 313, 418, 0.572350f, 0.291961f, 0.049770f, 0.162906f) },
            { "ww2_webley_mk_vi", new IntegratedHip(1587, 2, 313, 418, 0.323502f, 0.504317f, 0.047926f, 0.475540f) },
            { "ww2_sten_mk_ii", new IntegratedHip(2, 424, 313, 418, 0.719910f, 0.575309f, 0.380202f, 0.428106f) },
            { "ww2_captured_mp40", new IntegratedHip(319, 424, 313, 418, 0.625806f, 0.576727f, 0.336406f, 0.458909f) },
            { "ww2_thompson_m1a1", new IntegratedHip(636, 424, 624, 416, 0.738281f, 0.445972f, 0.286458f, 0.152259f) },
            { "dm_m9", new IntegratedHip(1264, 424, 298, 314, 0.460728f, 0.322024f, 0.150566f, 0.356749f) },
            { "dm_usp45", new IntegratedHip(1566, 424, 298, 315, 0.460174f, 0.298080f, 0.141570f, 0.320391f) },
            { "dm_glock18", new IntegratedHip(2, 846, 298, 305, 0.467240f, 0.336800f, 0.151472f, 0.358960f) },
            { "dm_deagle", new IntegratedHip(304, 846, 298, 308, 0.461686f, 0.293538f, 0.115002f, 0.321863f) },
            { "dm_mp5", new IntegratedHip(606, 846, 307, 294, 0.627635f, 0.560147f, 0.171741f, 0.403122f) },
            { "dm_ump45", new IntegratedHip(917, 846, 307, 314, 0.622010f, 0.521853f, 0.181021f, 0.348776f) },
            { "dm_mp7", new IntegratedHip(1228, 846, 307, 311, 0.588412f, 0.382114f, 0.089321f, 0.323823f) },
            { "dm_vector", new IntegratedHip(1539, 846, 307, 293, 0.601307f, 0.362465f, 0.132724f, 0.307961f) },
            { "dm_m4a1", new IntegratedHip(2, 1164, 308, 295, 0.669785f, 0.384664f, 0.161384f, 0.413433f) },
            { "dm_scar_h", new IntegratedHip(314, 1164, 308, 295, 0.693830f, 0.497279f, 0.071285f, 0.377349f) },
            { "dm_famas_f1", new IntegratedHip(626, 1164, 308, 296, 0.604069f, 0.298557f, 0.114494f, 0.386035f) },
            { "dm_r870", new IntegratedHip(938, 1164, 278, 276, 0.694930f, 0.411974f, 0.046236f, 0.208838f) },
            { "dm_m1014", new IntegratedHip(1220, 1164, 278, 280, 0.604560f, 0.366156f, 0.064407f, 0.186010f) },
            { "dm_aa12", new IntegratedHip(1502, 1164, 278, 280, 0.645729f, 0.362819f, 0.101322f, 0.184342f) },
            { "bunker_pistol_pink", new IntegratedHip(2, 1464, 313, 418, 0.402323f, 0.508635f, 0.400538f, 0.404520f) },
            { "bunker_pistol_red", new IntegratedHip(319, 1464, 313, 418, 0.402323f, 0.508635f, 0.401431f, 0.404520f) },
        };

        internal static IntegratedHip For(string id) { return poses[id]; }

        // Both platforms consume this exact atlas order, exported with each weapon.
        private static readonly string[] order = {"bunker_pistol","bunker_shotgun","bunker_smg","bunker_rifle","bunker_ak47","ww2_webley_mk_vi","ww2_sten_mk_ii","ww2_captured_mp40","ww2_thompson_m1a1","dm_m9","dm_usp45","dm_glock18","dm_deagle","dm_mp5","dm_ump45","dm_mp7","dm_vector","dm_m4a1","dm_scar_h","dm_famas_f1","dm_r870","dm_m1014","dm_aa12","bunker_pistol_pink","bunker_pistol_red"};
        internal static int Slot(string id) { return System.Array.IndexOf(order,id); }
        internal static string IdAt(int slot) { return order[slot]; }
        private static readonly IntegratedHip[] shotgunReload = CreateReload();
        private static IntegratedHip[] CreateReload()
        {
            var result = new IntegratedHip[3];
            var hip = For("bunker_shotgun");
            for (int i=0; i<result.Length; i++)
                result[i] = new IntegratedHip(636+317*i,1464,313,418,hip.Lens.X,hip.Lens.Y,hip.Muzzle.X,hip.Muzzle.Y);
            return result;
        }

        internal static IntegratedHip ForPose(string id, int row)
        {
            if (row < 2) return For(id);
            if (id != "bunker_shotgun") return null;
            return row < 5 ? shotgunReload[row-2] : For(id);
        }

        private string Descriptor()
        {
            return string.Format(CultureInfo.InvariantCulture,"{0},{1},{2},{3},{4:R},{5:R},{6:R},{7:R}",
                Cell.X,Cell.Y,Cell.Width,Cell.Height,Lens.X,Lens.Y,Muzzle.X,Muzzle.Y);
        }

        internal static string Describe(string id)
        {
            string basePose = For(id).Descriptor();
            if (id == "bunker_shotgun")
                foreach (var pose in shotgunReload) basePose += "|" + pose.Descriptor();
            if (id != "bunker_pistol") return basePose;
            return basePose + "|" + For(id+"_pink").Descriptor() + "|" + For(id+"_red").Descriptor();
        }
    }
}
