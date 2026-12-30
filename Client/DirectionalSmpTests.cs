using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        private static int CheckDirectionalSmp(GameForm form, string output)
        {
            form.assets.Directions.WarmSmp();
            var entities = new List<NativeSmpEntity>();
            for (int frame = 0; frame < 8; frame++)
                entities.Add(new NativeSmpEntity { Id = "smp_" + frame, Kind = "enemy", EnemyFrame = frame });
            entities.Add(new NativeSmpEntity { Id = "smp_boss", Kind = "enemy", Boss = true });
            var roles = new HashSet<string>(DirectionalNpcKeys.Values);
            foreach (string role in roles)
                entities.Add(new NativeSmpEntity { Id = role, Kind = "npc", Role = role.Substring(4) });
            entities.Add(new NativeSmpEntity { Id = "smp_player", Kind = "player" });
            int count = 0;
            foreach (NativeSmpEntity entity in entities)
            using (var contact = new Bitmap(1024, 172))
            using (var drawing = System.Drawing.Graphics.FromImage(contact))
            {
                drawing.Clear(Color.FromArgb(26, 32, 37));
                for (int d = 0; d < 8; d++)
                {
                    form.explorationSmpX = Math.Cos(d * Math.PI / 4) * 4;
                    form.explorationSmpZ = Math.Sin(d * Math.PI / 4) * 4;
                    using (var image = new Bitmap(256, 320))
                    {
                        using (var canvas = ShooterCanvas.FromImage(image))
                            DirectionalCheck(form.DrawDirectionalSmpActor(canvas, entity, new SmpVector(0, 0, 0),
                                128, 280, 160), "SMP legacy fallthrough: " + entity.Id);
                        Rectangle bounds = OpaqueBounds(image, 0);
                        DirectionalCheck(bounds.Height > 20 && Math.Abs(bounds.Bottom - 280) <= 3,
                            "SMP floor anchor: " + entity.Id + "/" + d);
                        drawing.DrawImage(image, new Rectangle(d * 128, 0, 128, 160));
                    }
                    count++;
                }
                contact.Save(Path.Combine(output, entity.Id + "-smp-production.png"), ImageFormat.Png);
            }
            Console.WriteLine("SMP directional production PASS: " + count + " grounded enemy, boss, role and player views.");
            return count;
        }
    }
}
