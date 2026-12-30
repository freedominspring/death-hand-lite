using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        // One small sheet of the original artwork. The desktop HUD uploads it alongside
        // its typeface, not as 24 independent textures. Order: unified/hud/prompts.rs.
        internal static void ExportInputPrompts(string directory)
        {
            string[] names = {
                "controller_a", "controller_b", "controller_x", "controller_y",
                "controller_lb", "controller_rb", "controller_lt", "controller_rt",
                "controller_dpad_up", "controller_dpad_down", "controller_dpad_left", "controller_dpad_right",
                "controller_lstick_click", "controller_rstick_click", "controller_start", "controller_view",
                "controller_dpad", "keyboard_arrows", "keycap_blank", "mouse_left",
                "mouse_right", "warning_ammo_empty", "controller_lstick", "controller_rstick"
            };
            const int cell = 96;
            Directory.CreateDirectory(directory);
            using (var sheet = new Bitmap(8 * cell, 3 * cell))
            {
                using (var g = Graphics.FromImage(sheet))
                {
                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                    g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    for (int i = 0; i < names.Length; ++i)
                    {
                        string key = "input_" + names[i];
                        using (var source = NativeAssets.DecodePrompt(key, AndroidAssetPath("assets/ui/input_prompts/" + key + ".png")))
                        {
                            if (source == null) throw new InvalidDataException("Missing input artwork: " + key);
                            Rectangle trim = NativeAssets.OpaqueBounds(source, 1, Math.Max(3, Math.Min(source.Width, source.Height) / 80));
                            if (trim.IsEmpty) throw new InvalidDataException("Empty input artwork: " + key);
                            var slot = new Rectangle(i % 8 * cell + 4, i / 8 * cell + 4, cell - 8, cell - 8);
                            g.DrawImage(source, FitImage(slot, trim.Width, trim.Height), trim, GraphicsUnit.Pixel);
                            DrawPromptLegend(g, slot, key);
                        }
                    }
                }
                Rectangle bounds = new Rectangle(0, 0, sheet.Width, sheet.Height);
                var data = sheet.LockBits(bounds, System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                try
                {
                    byte[] row = new byte[bounds.Width * 4];
                    using (var stream = File.Create(Path.Combine(directory, "input-prompts.bgra")))
                    for (int y = 0; y < bounds.Height; y++)
                    {
                        System.Runtime.InteropServices.Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), row, 0, row.Length);
                        stream.Write(row, 0, row.Length);
                    }
                }
                finally { sheet.UnlockBits(data); }
            }
        }

        private static void DrawPromptLegend(Graphics g, Rectangle slot, string key)
        {
            int x = slot.X, y = slot.Y;
            if (key == "input_controller_lstick_click" || key == "input_controller_rstick_click")
            {
                // Both original click sprites say RS. Keep the stick and click arrow,
                // but typeset the actual input, large enough for split-screen.
                var cap = new Rectangle(x + 16, y + 2, 43, 26);
                using (var face = new SolidBrush(Color.FromArgb(39, 36, 32)))
                using (var font = new Font("Segoe UI", 22, FontStyle.Bold, GraphicsUnit.Pixel))
                using (var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
                {
                    g.FillEllipse(face, cap);
                    g.DrawString(key == "input_controller_lstick_click" ? "LS" : "RS", font, Brushes.White, cap, format);
                }
            }
            else if (key == "input_controller_start" || key == "input_controller_view")
            {
                // The source engravings are black on black at HUD size.
                using (var pen = new Pen(Color.White, 4))
                {
                    if (key == "input_controller_start")
                    {
                        for (int dy = 34; dy <= 54; dy += 10)
                            g.DrawLine(pen, x + 27, y + dy, x + 61, y + dy);
                    }
                    else
                    {
                        g.DrawRectangle(pen, x + 21, y + 29, 29, 20);
                        g.FillRectangle(Brushes.Black, x + 33, y + 36, 35, 26);
                        g.DrawRectangle(pen, x + 36, y + 39, 29, 20);
                    }
                }
            }
        }

        internal static void ExportLiteAndroidData(string directory)
        {
            ExportInputPrompts(directory);
            foreach (string map in new[] { "bunker", "colditz" })
            {
                NativeContent content = NativeContent.Load(map);
                Weapon[] loadout = Weapon.CreateLoadout(content);
                if(map=="bunker")ExportHipHardware(content,directory);
                if (content.MapId != map || content.Rooms.Count == 0) throw new InvalidDataException("Missing authored map " + map);
                string output = Path.Combine(directory, map);
                Directory.CreateDirectory(output);
                {
                    string directions=Environment.GetEnvironmentVariable("DHLITE_ANDROID_EXPORT_CONTENT_ROOT") ?? AppDomain.CurrentDomain.BaseDirectory;
                    for(int n=0;n<content.Zombies.Count;n++)WriteAndroidDirections(directions,map+"_"+content.Zombies[n].Key,Path.Combine(output,"dir-"+n+".png"));
                    if(map=="bunker")for(int c=0;c<3;c++)for(int g=0;g<8;g++)
                        WriteAndroidDirections(directions,"player_"+c+"_"+(g==6?"pink":g==7?"red":g.ToString()),Path.Combine(directory,"actor-"+(c*8+g)+".png"));
                    if(map=="bunker"){
                        string[] poses={"crouch","prone","reload","melee","throw","prone_pistol","prone_pink","prone_red"};
                        for(int c=0;c<3;c++)for(int k=0;k<poses.Length;k++)
                            WriteAndroidDirections(directions,"player_"+c+"_pose_"+poses[k],Path.Combine(directory,"pose-"+(c*8+k)+".png"));
                    }
                }
                if (map == "bunker")
                {
                    using (var menu = new GameForm(true,new Profile(),deferTestAssets: true))
                    foreach (string button in new[] { "a","b","x","y","lt","rt" }) {
                        using (var source = NativeAssets.DecodePadButton(button,AndroidAssetPath("assets/ui/input_prompts/input_controller_" + button + ".png")))
                        using (var icon = new Bitmap(80,80))
                        using (var g = Graphics.FromImage(icon)) {
                            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                            Rectangle trim=menu.PromptIconSourceRect(source,"input_controller_"+button);
                            g.DrawImage(source,FitImage(new Rectangle(0,0,80,80),trim.Width,trim.Height),trim,GraphicsUnit.Pixel);
                            icon.Save(Path.Combine(directory,"prompt-" + button + ".png"),System.Drawing.Imaging.ImageFormat.Png);
                        }
                    }
                    using(var fire=new Bitmap(AndroidAssetPath("assets/explosion_fire_sheet.png"))){
                        int w=fire.Width/8;
                        for(int i=0;i<8;i++)WriteAndroidFrame(fire,new Rectangle(i*w,0,w,fire.Height),Path.Combine(directory,"blast-"+i+".png"));
                    }
                    foreach(string key in new[]{"miningRigSheet","miningBlockSheet"})
                        File.Copy(AndroidAssetPath(content.Assets[key]),Path.Combine(directory,key+".png"));
                    File.WriteAllLines(Path.Combine(directory, "levels.txt"), Array.ConvertAll(content.LevelXpTable,
                        value => value.ToString(CultureInfo.InvariantCulture)), new UTF8Encoding(false));
                    foreach (string color in new[] { "pink", "red" })
                        File.Copy(AndroidAssetPath(content.Assets[color + "PistolCard"]), Path.Combine(directory, color + "-card.png"));
                }
                using (var tuning = new GameForm(true, new Profile(), deferTestAssets: true))
                using (var writer = new StreamWriter(Path.Combine(output, "rules.tsv"), false, new UTF8Encoding(false)))
                {
                    // Resolve the same authored values AND role defaults as the playable Windows form.
                    tuning.weapons = loadout;
                    writer.WriteLine("DHA1");
                    if (map=="bunker") using(var directions=new DirectionalActorSprites(Environment.GetEnvironmentVariable("DHLITE_ANDROID_EXPORT_CONTENT_ROOT") ?? AppDomain.CurrentDomain.BaseDirectory)){
                        for(int f=0;f<8;f++){
                            DirectionalActorFrame frame;
                            if(!directions.TryFrame("bunker_crawler",f,out frame)) throw new InvalidDataException("Missing crawler facing");
                            var body=tuning.ThirdPersonAimFrameBody(frame.Image);
                            WriteAndroidRow(writer,"crawler",f,body.Top*320,body.Bottom*320);
                        }
                    }
                    WriteAndroidRow(writer, "start", content.StartRoomId);
                    if (map == "colditz") WriteAndroidCastleMaterials(content, writer);
                    // Preserve the map's exact atlas rectangles and physical floor dimensions.
                    using(var source=OpenAndroidArt(content,"corpseSheet"))
                    using(var atlas=new Bitmap(512,((content.CorpseSprites.Count+3)/4)*160,System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                    using(var g=Graphics.FromImage(atlas)){
                        if(content.CorpseSprites.Count<1 || content.CorpseSprites.Count>16)throw new InvalidDataException("Unexpected corpse sheet");
                        g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                        for(int i=0;i<content.CorpseSprites.Count;i++){
                            CorpseSpriteDef corpse=content.CorpseSprites[i];
                            using(var cell=source.Clone(corpse.Source,System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                                g.DrawImage(cell,new Rectangle((i%4)*128+1,(i/4)*160+1,126,158));
                            WriteAndroidRow(writer,"corpse",corpse.Width,corpse.Length);
                        }
                        atlas.Save(Path.Combine(output,"corpses.png"),System.Drawing.Imaging.ImageFormat.Png);
                    }
                    WriteAndroidRow(writer,"station","power",content.PowerSwitch.X,content.PowerSwitch.Y,0,"Power switch","",0);
                    WriteAndroidRow(writer,"station","box",content.MysteryBox.X,content.MysteryBox.Y,content.MysteryBox.Cost,"Mystery box","",0);
                    var ammo=content.AmmoBox;
                    // The inherited Bunker default is inside rock on Colditz.
                    double ammoX=map=="colditz"?44.5:ammo.X,ammoY=map=="colditz"?35.5:ammo.Y;
                    if(!content.IsInside((int)ammoX,(int)ammoY) || content.BaseMap[(int)ammoX,(int)ammoY]!=0)
                        throw new InvalidDataException("Ammo box must be on a walkable tile: "+map);
                    WriteAndroidRow(writer,"station","ammo",ammoX,ammoY,Math.Max(1,ammo.Cost),"Ammo box","",0);
                    WriteAndroidRow(writer,"ammocase",ammo.Angle,ammo.W,ammo.L,ammo.H);
                    var mystery=content.MysteryBox;
                    WriteAndroidRow(writer,"mysterycase",mystery.Angle,mystery.W,mystery.L,mystery.H);
                    ExportAndroidStations(output);
                    foreach(var h in content.SpawnHoles)WriteAndroidRow(writer,"breach",h.X,h.Y,h.Room,h.Hp,h.MaxHp,h.Label);
                    using(var sheet=OpenAndroidArt(content,"spawnHoleSheet")){
                        int w=sheet.Width/3;
                        for(int i=0;i<3;i++)WriteAndroidFrame(sheet,new Rectangle(i*w,0,w,sheet.Height),Path.Combine(output,"breach-"+i+".png"));
                    }
                    foreach(var window in content.WallWindows){
                        PropVisualDef glass=content.PropVisuals[window.Prop], broken;
                        bool replacement=content.PropVisuals.TryGetValue(glass.BrokenProp,out broken);
                        WriteAndroidRow(writer,"window",window.X,window.Y,window.CellX,window.CellY,window.Side,window.OffsetMin,window.OffsetMax,
                            window.Hp,window.MaxHp,glass.Frame,glass.CrackedFrame,replacement?broken.Frame:-1,window.Broken?1:0);
                    }
                    foreach(var perk in content.Perks)
                    {
                        WriteAndroidRow(writer,"station","perk",perk.X,perk.Y,perk.Cost,perk.Label,perk.Room,content.QuickReloadMultiplier);
                        if(perk.CellX>=0 && perk.CellY>=0 && perk.Face.Length>0)
                            WriteAndroidRow(writer,"perkpanel",perk.CellX,perk.CellY,perk.Face,perk.OffsetMin,perk.OffsetMax,1-perk.Bottom,1-perk.Top,perk.Room);
                    }
                    foreach(var trap in content.Traps)WriteAndroidRow(writer,"station","trap",trap.X,trap.Y,trap.Cost,trap.Label,trap.Room,0);
                    using(var sheet=OpenAndroidArt(content,"perkStationSheet")){
                        int w=sheet.Width/2;
                        for(int i=0;i<2;i++)WriteAndroidFrame(sheet,new Rectangle(i*w,0,w,sheet.Height),Path.Combine(output,"perk-"+i+".png"));
                    }
                    foreach (DoorDef door in content.Doors) WriteAndroidRow(writer, "door", door.Cost, door.Name, door.Unlocks);
                    foreach (SpawnDef spawn in content.Spawns) WriteAndroidRow(writer, "spawn", spawn.X, spawn.Y, spawn.Room);
                    foreach (PointF spawn in DeathmatchArena.BuildSpawns(content, PlayerBodyRadius))
                        WriteAndroidRow(writer, "arena", spawn.X, spawn.Y);
                    foreach (WallBuyDef buy in content.WallBuys)
                    {
                        // The Thompson's inherited buy point is inside the wall behind its south-facing sign.
                        if (map == "colditz" && content.Weapons[buy.Weapon].Id == "ww2_thompson_m1a1")
                            WriteAndroidRow(writer, "buy", buy.CellX + (buy.OffsetMin + buy.OffsetMax) * 0.5, buy.CellY + 1.65, buy.Weapon);
                        else
                            WriteAndroidRow(writer, "buy", buy.X, buy.Y, buy.Weapon);
                        WriteAndroidRow(writer, "panel",buy.CellX,buy.CellY,buy.Face,buy.OffsetMin,buy.OffsetMax,1-buy.Bottom,1-buy.Top,buy.Weapon);
                    }
                    foreach(PropDef prop in content.Props)
                    {
                        PropVisualDef v;
                        if(!content.PropVisuals.TryGetValue(prop.Key,out v))continue;
                        PropVisualDef replacement;
                        bool glass=v.Glass && content.PropVisuals.ContainsKey(v.BrokenProp);
                        replacement=glass?content.PropVisuals[v.BrokenProp]:v;
                        WriteAndroidRow(writer,"prop",prop.X,prop.Y,prop.Angle,prop.Key,v.Frame,v.Height*prop.Scale,
                            (v.FootprintW>.01?v.FootprintW:Math.Max(.42,v.Height*Math.Max(.8,v.Aspect)))*prop.Scale,
                            (v.FootprintL>.01?v.FootprintL:Math.Max(.32,v.Height*.82))*prop.Scale,
                            v.Flat?1:0,v.SolidRadius*prop.Scale,prop.MaxHp>0?prop.MaxHp:v.MaxHp,v.HitRadius,v.ShootThrough?1:0,
                            v.Explosive?Math.Max(1.8,v.BlastRadius):0,v.Explosive?Math.Max(85,v.BlastDamage):0,
                            v.Glass?v.CrackedFrame:-1,glass?replacement.Frame:-1,replacement.Flat?1:0,replacement.Height*prop.Scale,
                            replacement.FootprintW*prop.Scale,replacement.FootprintL*prop.Scale,replacement.SolidRadius*prop.Scale,
                            v.Jumpable?1:0,prop.Room,v.FloorAnchored?1:0);
                    }
                    using (var env = OpenAndroidArt(content,"environmentSheet"))
                    {
                        var saved=new System.Collections.Generic.HashSet<int>();
                        foreach(PropVisualDef v in content.PropVisuals.Values)
                        {
                            if(v.CrackedFrame>=0 && v.CrackedFrame<48 && saved.Add(v.CrackedFrame)){
                                int cw=env.Width/48;
                                WriteAndroidFrame(env,AndroidVisibleBounds(env,new Rectangle(v.CrackedFrame*cw,0,cw,env.Height)),Path.Combine(output,"prop-"+v.CrackedFrame+".png"));
                            }
                            if(v.Frame<0||v.Frame>=48||!saved.Add(v.Frame))continue;
                            int w=env.Width/48;
                            Rectangle box=AndroidVisibleBounds(env,new Rectangle(v.Frame*w,0,w,env.Height));
                            WriteAndroidFrame(env,box,Path.Combine(output,"prop-"+v.Frame+".png"));
                            if(v.Key=="crate")WriteAndroidFrame(env,new Rectangle(box.X+box.Width/3,box.Y+box.Height/3,Math.Max(1,box.Width/3),Math.Max(1,box.Height/3)),Path.Combine(output,"wood.png"));
                        }
                    }
                    if(map=="colditz")
                        using(var atlas=OpenAndroidArt(content,"textureAtlas"))
                        {
                            int index;
                            if(!content.Tex.TryGetValue("atticFloor",out index))index=3;
                            int w=atlas.Width/4,h=atlas.Height/12;
                            WriteAndroidFrame(atlas,new Rectangle((index%4)*w,(index/4)*h,w,h),Path.Combine(output,"furniture.png"));
                        }
                    using(var panels=OpenAndroidArt(content,"wallBuySheet"))
                    {
                        if(panels.Width%content.Weapons.Count!=0)throw new InvalidDataException("Incomplete wall-buy atlas: "+map);
                        for(int i=0;i<content.Weapons.Count;i++){
                            string id=content.Weapons[i].Id;
                            string dst=Path.Combine(output,"panel-"+id+".png");
                            string key=DedicatedWallBuyAssetKey(loadout[i]);
                            if(!string.IsNullOrEmpty(key)&&content.Assets.ContainsKey(key))
                                using(var dedicated=OpenAndroidArt(content,key))
                                    WriteAndroidWallPanel(dedicated,new Rectangle(0,0,dedicated.Width,dedicated.Height),id,dst);
                            else{
                                int w=panels.Width/content.Weapons.Count;
                                WriteAndroidWallPanel(panels,new Rectangle(i*w,0,w,panels.Height),id,dst);
                            }
                            WriteAndroidRow(writer,"panelart",id,"panel-"+id+".png",!string.IsNullOrEmpty(key)&&content.Assets.ContainsKey(key)?key:"wallBuySheet");
                        }
                    }
                    if(content.Assets.ContainsKey("knifeMeleeSheet"))
                        using(var sheet=OpenAndroidArt(content,"knifeMeleeSheet")){
                            int w=sheet.Width/4;
                            for(int i=0;i<4;i++)WriteAndroidFrame(sheet,new Rectangle(i*w,0,w,sheet.Height),Path.Combine(output,"knifeMeleeSheet"+i+".png"));
                        }
                    if(content.Assets.ContainsKey("amuletHealSheet"))
                        ExportAndroidAmulet(content,output);
                    int item=0;
                    foreach(string key in new[]{"ammo","health","armor","grenade","molotov","decoy","double","instakill","speed","maxammo","nuke","amuletshard"}){
                        PickupVisualDef v;
                        if(content.PickupVisuals.TryGetValue(key,out v)){
                            bool thrown=v.Sheet=="throwable",common=v.Sheet=="pickup"||string.IsNullOrEmpty(v.Sheet);
                            string art=thrown?"throwableSheet":common?"pickupSheet":v.Sheet;
                            string destination=Path.Combine(output,"loot-"+item+".png");
                            if(!thrown && !common)
                            {
                                using(var decoded=NativeAssets.CreateDeferred(content,AppDomain.CurrentDomain.BaseDirectory,null,false))
                                {
                                    Bitmap image=decoded[art];
                                    if(image==null)throw new InvalidDataException("Missing pickup "+art);
                                    WriteAndroidFrame(image,AndroidVisibleBounds(image,new Rectangle(0,0,image.Width,image.Height)),destination);
                                }
                            }
                            else using(var sheet=OpenAndroidArt(content,art)){
                                int w=sheet.Width/(thrown?3:common?7:1);
                                int pad=thrown?4:common?8:0;
                                Rectangle r=new Rectangle(v.Frame*w+pad,pad,w-2*pad,sheet.Height-2*pad);
                                WriteAndroidFrame(sheet,AndroidVisibleBounds(sheet,r),destination);
                            }
                        }
                        item++;
                    }
                    if(content.Assets.ContainsKey("grenadeThrowSheet"))using(var sheet=OpenAndroidArt(content,"grenadeThrowSheet")){
                        int w=sheet.Width/6;for(int i=0;i<6;i++)WriteAndroidFrame(sheet,new Rectangle(i*w,0,w,sheet.Height),Path.Combine(output,"throw-"+i+".png"));
                    }
                    foreach (ZombieCategoryDef enemy in content.Zombies)
                        WriteAndroidRow(writer, "enemy", enemy.Key, enemy.MinWave, enemy.Weight, enemy.Hp, enemy.HpGrowth,
                            enemy.Speed, enemy.SpeedGrowth, enemy.Damage, enemy.Radius, enemy.Size, enemy.Reward, enemy.Points,
                            enemy.Rare ? 1 : 0, enemy.RareChance, enemy.RareChanceGrowth, enemy.MaxRareChance,
                            enemy.Ramp, enemy.GrowthWeight, enemy.LateHp, enemy.DamageEvery, enemy.Name,enemy.Flank,enemy.Avoid,enemy.Frame);
                    using (var hip = OpenAndroidArt(content, "weaponSheet"))
                    using (var ads = OpenAndroidArt(content, "weaponAdsSheet"))
                    {
                        if (map == "bunker")
                            using(var original = new Bitmap(AndroidAssetPath("assets/weapon_anim_sheet.png")))
                                Beacon70.CheckLegacySheet(original,hip);
                        int columns = content.Weapons.Count;
                        int hipRows = hip.Height >= 1800 ? 6 : 3;
                        int hipWidth = hip.Width / columns, hipHeight = hip.Height / hipRows;
                        int adsWidth = ads.Width / columns, pad = Math.Min(8, adsWidth / 10);
                        // Kept separate from authored wall indices and starting classes.
                        if (map == "bunker")
                        {
                            MultiplayerArmory.Append(content);
                            loadout = tuning.weapons = Weapon.CreateLoadout(content);
                        }
                        using (var armory = map == "bunker" ? new StreamWriter(Path.Combine(directory, "armory.tsv"), false, new UTF8Encoding(false)) : null)
                        for (int i = 0; i < content.Weapons.Count; i++)
                        {
                            WeaponDef weapon = content.Weapons[i];
                            MultiplayerArmory.Entry extra = MultiplayerArmory.Find(weapon.Id);
                            int pose = extra == null ? i : extra.Pose;
                            WeaponSpriteDef sprite = content.WeaponSpriteFor(i);
                            WeaponSwayDef sway = content.WeaponSwayFor(i);
                            int crop = (int)Clamp(sprite.AdsCrop, 0.0, ads.Height - 2);
                            Rectangle adsRect = new Rectangle(pose * adsWidth + pad, crop, adsWidth - 2 * pad, ads.Height - crop - 2);
                            bool thompson = weapon.Id == "ww2_thompson_m1a1" && content.Assets.ContainsKey("thompsonHipSprite");
                            Bitmap exactAds = null;
                            if (thompson)
                            {
                                exactAds = OpenAndroidArt(content, "thompsonAdsSprite");
                                adsRect = AndroidVisibleBounds(exactAds, new Rectangle(0, 0, exactAds.Width, exactAds.Height));
                            }
                            ArmoryFrames frames = ArmoryFrames.For(weapon.Id);
                            PointF anchor = frames!=null ? new PointF(frames.Sight.X*adsRect.Width,frames.Sight.Y*adsRect.Height)
                                : IronSight(weapon.Id,exactAds ?? ads, adsRect, null);
                            PointF barrelIdle=HipBarrel(weapon.Id,false),barrelFire=HipBarrel(weapon.Id,true);
                            if(frames!=null)barrelIdle=barrelFire=frames.Muzzle;
                            RedDotSight.Artwork optic=RedDotSight.ForWeapon(weapon.Id,false,false);
                            bool beacon = weapon.Id == Beacon70.Id;
                            if(optic==null&&!beacon)throw new InvalidDataException("Missing optic metadata "+weapon.Id);
                            if(beacon) {
                                for(int f=0;f<Beacon70.Frames;f++)
                                    File.Copy(AndroidAssetPath(content.Assets[Beacon70.FrameKey(f)]),Path.Combine(output,"beacon-"+f+".png"));
                            } else if (extra == null) File.Copy(AndroidAssetPath(content.Assets[optic.AssetKey]),Path.Combine(output,"optic-"+i+".png"));
                            if(weapon.Id=="bunker_pistol")for(int k=1;k<=2;k++){
                                var skinOptic=RedDotSight.ForWeapon(weapon.Id,k==1,k==2);
                                File.Copy(AndroidAssetPath(content.Assets[skinOptic.AssetKey]),Path.Combine(output,"optic-skin-"+k+".png"));
                                WriteAndroidRow(writer,"skinoptic",k,skinOptic.AnchorX,skinOptic.AnchorY,skinOptic.WindowHeight);
                            }
                            object[] fields = { "weapon", weapon.Id, weapon.Name, weapon.Role, weapon.Sound,
                                weapon.MagSize, weapon.Ammo, weapon.Reserve, weapon.Owned ? 1 : 0,
                                weapon.Damage, weapon.FireRate, weapon.Reload, weapon.Spread, weapon.Pellets,
                                weapon.BuyCost, weapon.AmmoCost, tuning.WeaponAdsSpreadMultiplier(i),
                                tuning.HeadshotMultiplierForWeapon(i),
                                Math.Max(240.0, sprite.Width), sprite.XOffset, sprite.YLift, Math.Max(300.0, sprite.AdsWidth),
                                (double)anchor.X / adsRect.Width, (double)anchor.Y / adsRect.Height,beacon?.5:optic.AnchorX,beacon?.31:optic.AnchorY,beacon?.08:optic.WindowHeight,
                                DirectionalPlayerPresentation.WeaponGroup(loadout[i]),tuning.ReloadAmmoCommitProgress(i),
                                loadout[i].IsAutomatic ? 1 : 0, loadout[i].Falloff, loadout[i].MinFalloff, tuning.CloseDamageBoostForWeapon(i),
                                tuning.DamageMultiplierForZone(HitZone.Armor,i), tuning.DamageMultiplierForZone(HitZone.Limb,i),
                                tuning.WeaponViewKickScale(i), tuning.WeaponRecoilReturnAmount(i), tuning.WeaponRecoilRecoveryDelay(i),
                                tuning.WeaponRecoilRecoverySpeed(i), AndroidRecoilPattern(content,i),sprite.Recoil,
                                tuning.WeaponRecoilHoldTime(i),tuning.WeaponRecoilRecoverRate(i),tuning.WeaponKickRecoverRate(i),
                                sway.X,sway.Y,sway.Angle,sway.Speed,extra == null ? i : i - columns + MultiplayerArmory.OriginalCount,
                                AndroidSightMounts(weapon.Id,hipRows),
                                barrelIdle.X,barrelIdle.Y,barrelFire.X,barrelFire.Y };
                            if (extra != null)
                            {
                                Array.Resize(ref fields, fields.Length + 2);
                                fields[54] = frames.Descriptor();
                                fields[55] = extra.Level;
                                WriteAndroidRow(armory,fields);
                                continue;
                            }
                            WriteAndroidRow(writer,fields);
                            if (thompson)
                                using (var sheet = OpenAndroidArt(content,"thompsonReloadSheet"))
                                    for (int f = 0; f < 4; f++)
                                        WriteAndroidFrame(sheet,new Rectangle(f*(sheet.Width/4),0,sheet.Width/4,sheet.Height),
                                            Path.Combine(output,"thompson-reload-"+f+".png"));
                            if(!thompson && hipRows>=6) for(int f=0;f<4;f++){
                                var cell=new Rectangle(i*hipWidth,(2+f)*hipHeight,hipWidth,hipHeight);
                                WriteAndroidFrame(hip,cell,Path.Combine(output,"reload-"+i+"-"+f+".png"));
                                if(map=="bunker" && i==0)WriteAndroidSkins(hip,cell,output,4+f);
                            }
                            for (int frame = 0; frame < 3; frame++)
                            {
                                string destination = Path.Combine(output, "weapon-" + i + "-" + frame + ".png");
                                if (thompson)
                                {
                                    string key = frame == 1 ? "thompsonFiringSprite" : frame == 2 ? "thompsonReloadSheet" : "thompsonHipSprite";
                                    using (Bitmap image = OpenAndroidArt(content, key))
                                    {
                                        int w = frame == 2 ? image.Width / 4 : image.Width;
                                        WriteAndroidFrame(image, new Rectangle(frame == 2 ? w : 0, 0, w, image.Height), destination);
                                    }
                                }
                                else
                                {
                                    int row = frame == 2 && hipRows == 6 ? 3 : frame;
                                    WriteAndroidFrame(hip, new Rectangle(i * hipWidth, row * hipHeight, hipWidth, hipHeight), destination);
                                    if (map == "bunker" && i == 0)
                                        WriteAndroidSkins(hip, new Rectangle(0, row * hipHeight, hipWidth, hipHeight), output, frame);
                                }
                            }
                            using (exactAds) WriteAndroidFrame(exactAds ?? ads, adsRect, Path.Combine(output, "weapon-" + i + "-3.png"));
                            if (map == "bunker" && i == 0) WriteAndroidSkins(ads, adsRect, output, 3);
                        }
                    }
                    using (var sheet = OpenAndroidArt(content, "zombieVariantSheet"))
                    {
                        int cols = content.Zombies.Count;
                        int w = sheet.Width / cols;
                        int rows = content.ZombieVariantRows > 0 ? content.ZombieVariantRows : sheet.Height >= w * 3 ? 3 : 2;
                        int h = sheet.Height / rows;
                        for (int i = 0; i < cols; i++)
                        {
                            Rectangle r = new Rectangle(i * w, 0, w, h);
                            WriteAndroidFrame(sheet, AndroidVisibleBounds(sheet, r), Path.Combine(output, "enemy-" + i + ".png"));
                        }
                    }
                    if (content.Assets.ContainsKey("zombieAttackSheet"))
                        using (var sheet = OpenAndroidArt(content, "zombieAttackSheet"))
                        {
                            int w = sheet.Width / content.Zombies.Count, h = sheet.Height / 4;
                            for (int i = 0; i < content.Zombies.Count; i++)
                                WriteAndroidFrame(sheet, AndroidVisibleBounds(sheet, new Rectangle(i * w, h, w, h)),
                                    Path.Combine(output, "enemy-attack-" + i + ".png"));
                        }
                    // The original pistol contact sheet has irregular spacing. Use one
                    // complete front-facing cell from the same strip as live players.
                    using (var player = new Bitmap(Path.Combine(directory, "actor-0.png")))
                    {
                        Rectangle first = new Rectangle(0, 0, player.Width / 8, player.Height);
                        WriteAndroidFrame(player, AndroidVisibleBounds(player, first), Path.Combine(output, "player.png"));
                    }
                }
                foreach (var entry in new[] { "textureAtlas", "castleStoneTexture", "castleRoofTexture", "castleGateTexture" })
                {
                    if (!content.Assets.ContainsKey(entry)) continue;
                    string source = AndroidAssetPath(content.Assets[entry]);
                    File.Copy(source, Path.Combine(output, entry + ".png"), true);
                }
                File.Move(Path.Combine(directory, map + ".dhs"), Path.Combine(output, "scene.dhs"));
            }
            foreach(var arena in LiteArenaPack.Added) {
                NativeContent content=NativeContent.Load(arena.Id);
                string output=Path.Combine(directory,arena.Id);
                Directory.CreateDirectory(output);
                File.Copy(AndroidAssetPath(content.Assets["textureAtlas"]),Path.Combine(output,"textureAtlas.png"));
                File.Copy(AndroidAssetPath(content.Assets["arenaPreview_"+arena.Id]),Path.Combine(output,"landmark.jpg"));
                File.Move(Path.Combine(directory,arena.Id+".dhs"),Path.Combine(output,"scene.dhs"));
                using(var writer=new StreamWriter(Path.Combine(output,"rules.tsv"),false,new UTF8Encoding(false))) {
                    writer.WriteLine("DHA1");
                    WriteAndroidRow(writer,"start",content.StartRoomId);
                    var starts = DeathmatchArena.BuildSpawns(content, PlayerBodyRadius, true);
                    for (int i = 0; i < starts.Count; i++)
                        WriteAndroidRow(writer,i < content.Spawns.Count ? "arena" : "solo",starts[i].X,starts[i].Y);
                    foreach(PointF site in content.ArenaSites)
                        WriteAndroidRow(writer,"site",site.X,site.Y);
                }
            }
        }

        // Ask the Windows renderer for its own per-face crop. Do not infer tower/wall detail from a texture ID.
        private static void WriteAndroidCastleMaterials(NativeContent content, StreamWriter writer)
        {
            using (var form = new GameForm(true, new Profile(), deferTestAssets: true))
            using (var stone = OpenAndroidArt(content, "castleStoneTexture"))
            using (var roof = OpenAndroidArt(content, "castleRoofTexture"))
            using (var gate = OpenAndroidArt(content, "castleGateTexture"))
            {
                try {
                    form.content = content; form.running = true; form.paused = form.gameOver = false;
                    int index = 0;
                    foreach (var face in form.CastleWorldFaces()) {
                        int material = face.Detail == "roof" ? 1 : face.Detail == "gate" ? 2 : 0;
                        var art = material == 0 ? stone : material == 1 ? roof : gate;
                        var projected = new CastleFaceProjection(null, 0, face.Day, face.Shade, face.Detail,
                            face.Alpha, face.U, face.V, face.Width, face.Height, true);
                        var crop = form.CastleTextureSourceForFace(art, projected);
                        WriteAndroidRow(writer, "facadeUV", index++, material, (crop.Left + .5) / art.Width,
                            (crop.Top + .5) / art.Height, (crop.Right - .5) / art.Width, (crop.Bottom - .5) / art.Height);
                    }
                } finally {
                    form.timer.Dispose(); form.assets.Dispose(); form.performance.Dispose(); form.drawCache.Dispose();
                }
            }
        }

        private static void WriteAndroidDirections(string root,string key,string path)
        {
            // Export is single-pass. Do not retain the decoded roster until the last sheet.
            using(var bank=new DirectionalActorSprites(root))
            using(Bitmap result=new Bitmap(2048,320,System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            using(Graphics graphics=Graphics.FromImage(result)){
                for(int dir=0;dir<8;dir++){
                    DirectionalActorFrame frame;
                    if(!bank.TryFrame(key,dir,out frame))throw new InvalidDataException("Missing directional artwork: "+key+" direction "+dir);
                    graphics.DrawImageUnscaled(frame.Image,dir*256,0);
                }
                result.Save(path,System.Drawing.Imaging.ImageFormat.Png);
            }
        }

        private static string AndroidSightMounts(string id,int rows)
        {
            if(!CombatProgressionRules.CanMountRedDot(id))return "-";
            var result=new string[7];
            bool armory=ArmoryFrames.For(id)!=null;
            for(int f=0;f<result.Length;f++){
                // Slots 0,1 are hip/fire, 2 is fallback reload, 3..6 are the four timed stages.
                int row=f<2?f:f==2?(rows==6?3:2):rows==6?f-1:2;
                OpticMount mount=armory?ArmoryHipMount(id,f<2?0:f==4?3:2):hipOpticMounts[id][row];
                result[f]=string.Format(CultureInfo.InvariantCulture,"{0:R},{1:R},{2:R},{3},{4:R}",mount.X,mount.Y,mount.Width,IntegratedHip.Slot(id),mount.Angle);
            }
            return string.Join(";",result) + "|" + IntegratedHip.Describe(id);
        }

        private static void WriteAndroidSkins(Bitmap sheet, Rectangle crop, string output, int index)
        {
            foreach (bool red in new[] { false, true })
            using (Bitmap frame = sheet.Clone(crop, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            {
                Rectangle bounds = new Rectangle(0, 0, frame.Width, frame.Height);
                var data = frame.LockBits(bounds, System.Drawing.Imaging.ImageLockMode.ReadWrite, frame.PixelFormat);
                try
                {
                    int[] pixels = new int[Math.Abs(data.Stride) / 4 * frame.Height];
                    System.Runtime.InteropServices.Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
                    if (red) ApplyPistolCardSkinFrame(pixels, data.Stride, frame.Height, bounds, true);
                    else ApplyPinkPistolFrame(pixels, data.Stride, frame.Height, bounds);
                    System.Runtime.InteropServices.Marshal.Copy(pixels, 0, data.Scan0, pixels.Length);
                }
                finally { frame.UnlockBits(data); }
                frame.Save(Path.Combine(output, (red ? "red" : "pink") + "-pistol-" + index + ".png"), System.Drawing.Imaging.ImageFormat.Png);
            }
        }

        private static void ExportHipHardware(NativeContent content,string directory)
        {
            File.Copy(AndroidAssetPath(IntegratedHip.Path),Path.Combine(directory,"integrated-hip.png"),true);
            string armory=Directory.CreateDirectory(Path.Combine(directory,"armory")).FullName;
            foreach(string key in ArmoryFrames.Sheets){
                string path=AndroidAssetPath(ArmoryFrames.Root+key+".png");
                string target=Path.Combine(armory,key+".png");
                if(key=="flash" || key=="hands" || key=="sighted"){ File.Copy(path,target,true); continue; }
                using(var sheet=new Bitmap(path)){
                    ArmoryFrames.PrepareReloadFrames(key,sheet);
                    sheet.Save(target,System.Drawing.Imaging.ImageFormat.Png);
                }
            }
            using(var raw=OpenAndroidArt(content,"redDotHardware")){
                var cells=new Rectangle[6];
                for(int i=0;i<6;i++){
                    var cell=new Rectangle(i%2*(raw.Width/2),i/2*(raw.Height/3),raw.Width/2,raw.Height/3);
                    using(var part=raw.Clone(cell,System.Drawing.Imaging.PixelFormat.Format32bppArgb)){
                        cells[i]=OpaqueBounds(part,20); cells[i].Offset(cell.Location);
                    }
                }
                using(var lit=LitHipHardware(raw,cells))
                    foreach(int i in new[]{0,1,5}) WriteAndroidFrame(lit,cells[i],Path.Combine(directory,"hip-optic-"+i+".png"));
            }
        }
        private static string AndroidAssetPath(string relative)
        {
            if (string.IsNullOrWhiteSpace(relative)) throw new InvalidDataException("Empty asset path.");
            string root = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "assets")) + Path.DirectorySeparatorChar;
            string path = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, relative));
            if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase) || !File.Exists(path))
                throw new InvalidDataException("Missing or invalid Android asset: " + relative);
            return path;
        }

        private static Bitmap OpenAndroidArt(NativeContent content, string key)
        {
            string path = AndroidAssetPath(content.Assets[key]);
            if (!key.StartsWith("thompson", StringComparison.OrdinalIgnoreCase) && key != "corpseSheet" && key != "thirdPersonPistolPoses")
                return new Bitmap(path);
            using (var raw = new Bitmap(path))
            {
                var decoded = new Bitmap(raw.Width, raw.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                using (var graphics = Graphics.FromImage(decoded))
                {
                    graphics.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
                    graphics.DrawImageUnscaled(raw, 0, 0);
                }
                NativeAssets.ClearConnectedChromaBackground(decoded, key.StartsWith("thompson", StringComparison.OrdinalIgnoreCase));
                return decoded;
            }
        }

        private static void ExportAndroidStations(string output)
        {
            const int size=96;
            using(var atlas=new Bitmap(7*size,size,System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            using(var g=System.Drawing.Graphics.FromImage(atlas))
            {
                // Cell order is shared with the mobile station mesh: ammo (front, side, lid),
                // mystery (front, side, right, lid). These are the exact Windows face textures.
                string[] faces={"front","side","top","front","side","right","top"};
                for(int i=0;i<faces.Length;i++)
                    using(Bitmap face=i<3?CreateAmmoBoxTexture(faces[i]):CreateMysteryBoxTexture(faces[i]))
                        g.DrawImageUnscaled(face,i*size,0);
                atlas.Save(Path.Combine(output,"station-cases.png"),System.Drawing.Imaging.ImageFormat.Png);
            }
            WriteAndroidStationMarker(output,"power-off","P",Color.FromArgb(255,110,93));
            WriteAndroidStationMarker(output,"power-on","ON",Color.FromArgb(112,208,111));
            WriteAndroidStationMarker(output,"trap-off","T",Color.FromArgb(214,106,56));
            WriteAndroidStationMarker(output,"trap-on","!",Color.FromArgb(247,211,106));
        }

        private static void WriteAndroidStationMarker(string output,string name,string label,Color accent)
        {
            using(var image=new Bitmap(64,64,System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            using(var g=System.Drawing.Graphics.FromImage(image))
            using(var fill=new SolidBrush(accent))
            using(var ink=new SolidBrush(Color.FromArgb(18,15,10)))
            using(var frame=new Pen(ink,2))
            using(var font=new Font("Segoe UI",18,FontStyle.Bold))
            using(var layout=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center})
            {
                g.FillRectangle(fill,1,1,62,62);
                g.DrawRectangle(frame,1,1,62,62);
                g.DrawString(label,font,ink,new RectangleF(0,0,64,64),layout);
                image.Save(Path.Combine(output,name+".png"),System.Drawing.Imaging.ImageFormat.Png);
            }
        }

        private static void WriteAndroidWallPanel(Bitmap atlas, Rectangle cell, string id, string output)
        {
            // The AI source bakes old prices into these plates. Keep the weapon artwork and
            // leave current buy/refill pricing to the game prompt.
            Rectangle plate;
            switch(id)
            {
                case "bunker_ak47": plate=new Rectangle(140,750,163,46); break;
                case "ww2_webley_mk_vi": plate=new Rectangle(114,681,200,79); break;
                case "ww2_sten_mk_ii": plate=new Rectangle(131,732,170,68); break;
                case "ww2_captured_mp40": plate=new Rectangle(135,702,171,69); break;
                case "ww2_lee_enfield_no4": plate=new Rectangle(196,678,147,57); break;
                case "ww2_captured_kar98k": plate=new Rectangle(159,686,173,63); break;
                case "ww2_thompson_m1a1": plate=new Rectangle(126,679,173,61); break;
                default: WriteAndroidFrame(atlas,cell,output); return;
            }
            using(var frame=atlas.Clone(cell,System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            using(var g=System.Drawing.Graphics.FromImage(frame))
            using(var background=new SolidBrush(Color.FromArgb(31,27,22)))
            using(var ink=new SolidBrush(Color.FromArgb(226,194,131)))
            using(var font=new Font("Segoe UI",23,FontStyle.Bold,GraphicsUnit.Pixel))
            using(var layout=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center})
            {
                g.ScaleTransform(cell.Width/443f,cell.Height/887f);
                g.FillRectangle(background,plate);
                g.DrawString("SUPPLY",font,ink,plate,layout);
                frame.Save(output,System.Drawing.Imaging.ImageFormat.Png);
            }
        }

        private static void ExportAndroidAmulet(NativeContent content, string output)
        {
            const string key = "amuletHealSheet";
            using (var assets = NativeAssets.CreateDeferred(content, AppDomain.CurrentDomain.BaseDirectory, null, false))
            {
                Bitmap sheet = assets[key];
                if (sheet == null || sheet.Width % 4 != 0) throw new InvalidDataException("Invalid Colditz healing sheet.");
                int width = sheet.Width / 4;
                for (int i = 0; i < 4; i++)
                {
                    using (var frame = sheet.Clone(new Rectangle(i * width, 0, width, sheet.Height), System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                    {
                        // The Windows GPU pass also removes light cell dividers after chroma-keying the sheet.
                        GpuWeaponPassControl.ClearEdgeBackground(frame);
                        frame.Save(Path.Combine(output, key + i + ".png"), System.Drawing.Imaging.ImageFormat.Png);
                    }
                }
            }
        }

        private static void WriteAndroidFrame(Bitmap sheet, Rectangle rectangle, string output)
        {
            using (Bitmap frame = sheet.Clone(rectangle, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                frame.Save(output, System.Drawing.Imaging.ImageFormat.Png);
        }

        private static Rectangle AndroidVisibleBounds(Bitmap sheet, Rectangle cell)
        {
            int x0 = cell.Right, y0 = cell.Bottom, x1 = cell.Left, y1 = cell.Top;
            for (int y = cell.Top; y < cell.Bottom; y++)
                for (int x = cell.Left; x < cell.Right; x++)
                    if (sheet.GetPixel(x, y).A > 35)
                    {
                        x0 = Math.Min(x0, x); y0 = Math.Min(y0, y);
                        x1 = Math.Max(x1, x); y1 = Math.Max(y1, y);
                    }
            return x0 <= x1 && y0 <= y1 ? Rectangle.FromLTRB(x0, y0, x1 + 1, y1 + 1) : cell;
        }

        private static string AndroidRecoilPattern(NativeContent content, int i)
        {
            int count = content.RecoilPatterns.Count == 0 ? 1 :
                Math.Max(1,content.RecoilPatterns[Math.Min(i,content.RecoilPatterns.Count-1)].Count);
            var pairs = new string[count];
            for (int k=0;k<count;k++) {
                var point=content.RecoilPointFor(i,k);
                pairs[k]=string.Format(CultureInfo.InvariantCulture,"{0:R},{1:R}",point.X,point.Y);
            }
            return string.Join(";",pairs);
        }

        private static void WriteAndroidRow(StreamWriter writer, params object[] fields)
        {
            for (int i = 0; i < fields.Length; i++)
            {
                if (i != 0) writer.Write('\t');
                string value = fields[i] is double ? ((double)fields[i]).ToString("R", CultureInfo.InvariantCulture) :
                    Convert.ToString(fields[i], CultureInfo.InvariantCulture);
                if (value.IndexOfAny(new[] { '\t', '\r', '\n' }) >= 0) throw new InvalidDataException("Invalid export field.");
                writer.Write(value);
            }
            writer.WriteLine();
        }
    }
}
