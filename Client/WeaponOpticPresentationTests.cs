using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        internal static void RunLiteOpticTest(string output)
        {
            string old = Profile.TestDataDirectory;
            Profile.TestDataDirectory = Path.Combine(Path.GetTempPath(),"lite-optic-"+Guid.NewGuid().ToString("N"));
            try
            {
                for (int map=0; map<2; map++)
                using (var f=new GameForm(true,Profile.CreateNew("Glass "+map,""),deferTestAssets:true,rustHosted:true))
                {
                    f.audio.Enabled=false;
                    f.profileActivationReady=true;
                    f.selectedMapIndex=map;
                    f.activeGameMode=f.pendingGameMode=HordeGameMode;
                    f.LoadContentForCurrentMap();
                    f.ResetRun();
                    f.running=true;
                    f.paused=f.gameOver=false;
                    int count=0;
                    foreach (Weapon weapon in f.weapons)
                        if (CombatProgressionRules.CanMountRedDot(weapon.Id)) count++;
                    Console.WriteLine(f.content.MapId+" eligible: "+count);
                    RequireShooter(count == (map==0?19:18),"Missing eligible weapons");
                    if(map==0)TestReloadLayers(f);
                    TestWeaponOpticPoses(f, Path.Combine(output,f.content.MapId), true);
                    TestRedDotSkinArtwork(f);
                    f.CheckWheel(output);
                }
            }
            finally { Profile.TestDataDirectory=old; }
        }

        private void CheckWheel(string output)
        {
            // Disposable game form only. Drive the same button edges used by XInput.
            profile.ControllerEnabled=true;
            playerHp=100;
            foreach(var gun in weapons) gun.Owned=false;
            weapons[0].Owned=weapons[1].Owned=true;
            weaponIndex=0;
            Action<ushort,double,double,double> frame=(buttons,x,y,dt)=>{
                previousControllerState=controllerState;
                controllerState=new NativeGamepadState{Connected=true,Buttons=buttons,LeftX=x,LeftY=y};
                HandleWheel(dt);
            };
            frame(NativeXInput.Y,0,0,.02); frame(0,0,0,.04);
            RequireShooter(weaponIndex==1 && !CurrentWheel.Open,"Y tap");
            frame(NativeXInput.Y,-1,0,.26);
            RequireShooter(CurrentWheel.Open && CurrentWheel.Choice==0 && !wheels[1].Open,"per-seat selection");
            frame(0,0,0,.01); RequireShooter(weaponIndex==0,"release to equip");
            frame(NativeXInput.Y,1,0,.3); frame(NativeXInput.Y,0,0,.02); frame(0,0,0,.01);
            RequireShooter(weaponIndex==0,"center should cancel");
            frame(NativeXInput.Y,1,0,.3); frame(NativeXInput.Y|NativeXInput.B,1,0,.01); frame(0,0,0,.01);
            RequireShooter(!CurrentWheel.Pending && weaponIndex==0,"B should cancel");
            frame(NativeXInput.Y,0,0,.02); frame(NativeXInput.Y|NativeXInput.B,0,0,.02); frame(0,0,0,.01);
            RequireShooter(!CurrentWheel.Pending && weaponIndex==0,"heal chord swallowed");
            foreach(var gun in weapons) gun.Owned=true;
            frame(NativeXInput.Y,0,1,.30);
            using(var image=new Bitmap(960,540))
            using(var canvas=ShooterCanvas.FromImage(image))
            {
                canvas.Clear(Color.DarkSlateGray);
                DrawWeaponWheel(canvas,new Rectangle(0,0,480,540),0,weapons,weaponIndex);
                if(CurrentWheel.Pages>1) {
                    frame(NativeXInput.Y|NativeXInput.RightShoulder,0,1,.02);
                    frame(NativeXInput.Y,0,1,.02);
                    RequireShooter(CurrentWheel.Choice==8,"page two");
                }
                DrawWeaponWheel(canvas,new Rectangle(480,0,480,540),0,weapons,weaponIndex);
                image.Save(Path.Combine(output,content.MapId+"-wheel.png"),ImageFormat.Png);
            }
            frame(0,0,0,.02);
            Console.WriteLine("Wheel tap/hold/release, cancel, heal chord, seat isolation and pagination PASS");
        }

        private static void TestReloadLayers(GameForm form)
        {
            int cells=0;
            foreach(Weapon weapon in form.weapons){
                var art=ArmoryFrames.For(weapon.Id);
                if(art==null)continue;
                Bitmap sheet=form.assets[art.Key];
                for(int col=2;col<=3;col++){
                    Rectangle r=art.Cells[col];
                    // The animated hand is rendered separately, never as an extra
                    // fingertip above it. Leave the right-hand layer intact.
                    int top=col==2?57:24;
                    for(int i=top;i<100;i++)
                        for(int j=0;j<27;j++)
                            RequireShooter(sheet.GetPixel(r.X+j*r.Width/100,r.Y+i*r.Height/100).A<128,
                                "Leftover hand in "+weapon.Id+" pose "+col);
                    int kept=0;
                    for(int i=0;i<100;i+=4)for(int j=50;j<100;j+=4)
                        if(sheet.GetPixel(r.X+j*r.Width/100,r.Y+i*r.Height/100).A>160)kept++;
                    RequireShooter(kept>36,"Lost right-hand artwork in "+weapon.Id);
                    cells++;
                }
            }
            RequireShooter(cells==34,"Incomplete armory reload coverage");
        }

        private static void TestMountFoot(Bitmap image, Rectangle src, OpticMount mount, string pose)
        {
            int solid=0;
            for(int i=-4;i<=4;i++){
                double offset = i*.083*mount.Width*src.Width;
                int x=(int)(mount.X*src.Width+offset);
                int y=(int)(mount.Y*src.Height+offset*Math.Sin(mount.Angle*Math.PI/180));
                if(x>=0 && x<src.Width && y>=0 && y<src.Height && image.GetPixel(src.X+x,src.Y+y).A>160)solid++;
            }
            RedDotSightTests.Check(solid>=6,"Poor contact: "+pose+" ("+solid+"/9)");
        }

        private static void CheckIntegratedPose(Bitmap sheet,string id)
        {
            var pose=IntegratedHip.For(id);
            var cell=pose.Cell;
            RedDotSightTests.Check(sheet.Width==2048 && sheet.Height==2048 &&
                new Rectangle(0,0,sheet.Width,sheet.Height).Contains(cell),"invalid hip cell "+id);
            int lit=0, metal=0;
            for(int dy=-6;dy<=6;dy++)for(int dx=-6;dx<=6;dx++){
                Color c=sheet.GetPixel(cell.X+(int)(cell.Width*pose.Lens.X)+dx,cell.Y+(int)(cell.Height*pose.Lens.Y)+dy);
                if(c.A>180 && c.R>150 && c.R>c.G+65 && c.R>c.B+65) lit++;
                Color barrel=sheet.GetPixel(cell.X+(int)(cell.Width*pose.Muzzle.X)+dx,cell.Y+(int)(cell.Height*pose.Muzzle.Y)+dy);
                if(barrel.A>100)metal++;
            }
            RedDotSightTests.Check(lit>0 && metal>0,"unregistered lens or muzzle: "+id);
            if(id=="dm_ump45")RedDotSightTests.Check(pose.Lens.X>.5,"UMP optic moved back to muzzle end");
        }

        private static void TestWeaponOpticPoses(GameForm form, string output, bool firstPersonOnly=false)
        {
            Directory.CreateDirectory(output);
            RedDotSightTests.Check(form.EnsureOpticHardware(), "missing non-ADS AI optic artwork");
            foreach (Weapon weapon in form.weapons)
            {
                if(!CombatProgressionRules.CanMountRedDot(weapon.Id))continue;
                Bitmap integrated=form.assets[IntegratedHip.Key];
                CheckIntegratedPose(integrated,weapon.Id);
                if(weapon.Id=="bunker_pistol"){
                    CheckIntegratedPose(integrated,"bunker_pistol_red");
                    CheckIntegratedPose(integrated,"bunker_pistol_pink");
                }
                int index = Array.IndexOf(form.weapons, weapon);
                Weapon active = form.weapons[index]; active.Owned = active.RedDotEquipped = true;
                form.weaponIndex = index;
                Bitmap atlas = form.assets["weaponSheet"];
                var art=ArmoryFrames.For(active.Id);
                if(art!=null)
                {
                    foreach(int col in new[]{0,2,3})
                        TestMountFoot(form.assets[art.Key],art.Cells[col],ArmoryHipMount(active.Id,col),active.Id+" col "+col);
                    TestRenderedOpticPoses(form,output,active,960);
                    TestRenderedOpticPoses(form,output,active,480);
                    continue;
                }
                int cellWidth = atlas.Width / MultiplayerArmory.Columns(form.weapons.Length), cellHeight = atlas.Height / 6;
                using (var contact = new Bitmap(6 * 313, 418, PixelFormat.Format32bppPArgb))
                using (var g = ShooterCanvas.FromImage(contact))
                {
                    g.Clear(Color.FromArgb(62, 72, 82));
                    for (int row = 0; row < 6; row++)
                    {
                        Rectangle src = new Rectangle(index * cellWidth, row * cellHeight, cellWidth, cellHeight);
                        Bitmap image = atlas; Bitmap custom = null;
                        if (form.IsThompsonM1A1(active))
                        {
                            string key = row >= 2 && row <= 4 ? "thompsonReloadSheet" : row == 1 ? "thompsonFiringSprite" : "thompsonHipSprite";
                            custom = image = form.assets[key];
                            src = key == "thompsonReloadSheet" ? new Rectangle((row-2)*image.Width/4, 0, image.Width/4, image.Height) :
                                key == "thompsonFiringSprite" ? form.AssetOpaqueRect(key,8) : new Rectangle(0,0,image.Width,image.Height);
                        }
                        var staged=IntegratedHip.ForPose(active.Id,row);
                        if(staged!=null) {image=integrated; src=staged.Cell;}
                        double fit = Math.Min(313.0 / src.Width, 418.0 / src.Height);
                        int w = (int)Math.Round(src.Width * fit), h = (int)Math.Round(src.Height * fit);
                        Rectangle dest = new Rectangle(row*313+(313-w)/2,418-h,w,h);
                        if(staged!=null) {g.DrawImage(image,dest,src,GraphicsUnit.Pixel);continue;}
                        OpticMount mount;
                        RedDotSightTests.Check(form.HipWeaponOpticMount(active,row,custom,src,out mount),"uncovered hip/reload pose: "+active.Id);
                        TestMountFoot(image,src,mount,active.Id+" row "+row);
                        if (active.Id == "bunker_pistol")
                            RedDotSightTests.Check(row < 5 ? mount.X > .45 : mount.X < .30 && mount.Y > .61,
                                "pistol optic outside authored rear-slide region: row " + row);
                        g.DrawImage(image, dest, src, System.Drawing.GraphicsUnit.Pixel);
                        form.DrawHipWeaponOptic(g,active,dest,row,custom,src,1);
                    }
                    contact.Save(Path.Combine(output, active.Id+"_hip_reload.png"),ImageFormat.Png);
                }
                TestRenderedOpticPoses(form, output, active, 960);
                TestRenderedOpticPoses(form, output, active, 480);
                if (form.IsThompsonM1A1(active))
                {
                    Bitmap image=form.assets["thompsonReloadSheet"];
                    using(var contact=new Bitmap(4*624,416,PixelFormat.Format32bppPArgb))
                    using(var g=ShooterCanvas.FromImage(contact))
                    {
                        g.Clear(Color.FromArgb(62,72,82));
                        for(int i=0;i<4;i++)
                        {
                            Rectangle src=new Rectangle(i*image.Width/4,0,image.Width/4,image.Height);
                            Rectangle dest=new Rectangle(i*624,0,624,416);
                            OpticMount mount;
                            RedDotSightTests.Check(form.HipWeaponOpticMount(active,2,image,src,out mount),"missing dedicated Thompson reload cell");
                            TestMountFoot(image,src,mount,"Thompson custom reload "+i);
                            g.DrawImage(image,dest,src,System.Drawing.GraphicsUnit.Pixel);
                            form.DrawHipWeaponOptic(g,active,dest,2,image,src,1);
                        }
                        contact.Save(Path.Combine(output,"thompson_all_four_reload_cells.png"),ImageFormat.Png);
                    }
                }
            }
            Console.WriteLine("First-person pose contacts and 960/480 renders PASS: "+form.content.MapId);
            if(firstPersonOnly)return;
            foreach (string key in new[] { "playerWeaponSheet", "playerWeaponPinkPistolSheet", "playerWeaponRedPistolSheet",
                "thirdPersonActionsGuard", "thirdPersonActionsMedic", "thirdPersonActionsScavenger",
                "thirdPersonPistolPoses", "thirdPersonPistolPosesPink", "thirdPersonPistolPosesRed" })
            {
                Bitmap sheet = form.assets[key];
                int cw = sheet.Width == 6912 ? 192 : 320;
                int columns = sheet.Width/cw, rows = sheet.Height/320;
                using(var contact = new Bitmap(sheet.Width, sheet.Height,PixelFormat.Format32bppPArgb))
                using(var g = ShooterCanvas.FromImage(contact))
                {
                    g.Clear(Color.FromArgb(62,72,82));
                    for(int row=0;row<rows;row++) for(int col=0;col<columns;col++)
                    {
                        Rectangle src=new Rectangle(col*cw,row*320,cw,320);
                        Rectangle dest=new Rectangle(col*cw,row*320,cw,320);
                        OpticMount mount;
                        bool firearm = sheet.Width != 1280 || row < 2;
                        RedDotSightTests.Check(form.ThirdPersonOpticMount(sheet,src,out mount)==firearm,"optic on knife/grenade or missing gun pose");
                        if(firearm) CheckOpticContact(sheet,src,mount,key+" cell "+col+","+row,10);
                        form.DrawThirdPersonAnimatedFrame(g,sheet,dest,src,0,1,true);
                    }
                    contact.Save(Path.Combine(output,key+"_optics.png"),ImageFormat.Png);
                }
            }
            form.weaponIndex = 0; form.adsAmount = 1; form.reloadWeaponIndex = 0; form.reloadDuration = 2; form.reloadTimer = 1;
            form.weapons[0].Owned = form.weapons[0].RedDotEquipped = true;
            using (var target = new Bitmap(960,540,PixelFormat.Format32bppPArgb))
            using (var capture = new ShooterCanvas.Capture())
            {
                ShooterCanvas.Capture previous=ShooterCanvas.Active;
                try
                {
                    capture.Register(target); ShooterCanvas.Active=capture;
                    DrawRedDotWeaponTestFrame(form,target,Color.Transparent);
                    bool optic=false, weapon=false;
                    foreach(ShooterGpuCommand command in capture.Frames[target].Commands)
                    { optic |= ReferenceEquals(command.Image,form.assets["sighted"]) || ReferenceEquals(command.Image,form.assets[IntegratedHip.Key]); weapon |= command.Image != null && !ReferenceEquals(command.Image,form.assets["sighted"]); }
                    RedDotSightTests.Check(optic && weapon,"ADS-to-reload transition hid weapon or physical optic");
                }
                finally { ShooterCanvas.Active=previous; }
            }
            form.reloadTimer=0; form.adsAmount=0;
            TestOpticOwnerAndReplay(form);
            Console.WriteLine("Non-ADS mounted optic coverage/captures PASS: " + form.content.MapId);
        }

        private static void TestRenderedOpticPoses(GameForm form, string output, Weapon weapon, int width)
        {
            form.activeRenderWidth = width; form.activeRenderHeight = 540; form.splitScreenActive = width == 480;
            form.playerBob = form.weaponSprintPose = form.reloadTimer = form.adsAmount = 0;
            weapon.Recoil = weapon.KickX = weapon.KickY = weapon.Pump = 0;
            form.reloadWeaponIndex = form.weaponIndex; form.reloadDuration = 2;
            using (var contact = new Bitmap(width * 3 / 2, 810, PixelFormat.Format32bppPArgb))
            using (var g = Graphics.FromImage(contact))
            {
                for (int pose = 0; pose < 9; pose++)
                {
                    form.adsAmount = pose < 5 ? new[] { 0.0, .25, .49, .5, 1.0 }[pose] : 0;
                    form.reloadTimer = pose < 5 ? 0 : 2 * (1 - new[] { .2, .4, .7, .95 }[pose - 5]);
                    using (var frame = new Bitmap(width, 540, PixelFormat.Format32bppPArgb))
                    using (var capture = new ShooterCanvas.Capture())
                    {
                        ShooterCanvas.Capture previous = ShooterCanvas.Active;
                        try
                        {
                            capture.Register(frame); ShooterCanvas.Active = capture;
                            DrawRedDotWeaponTestFrame(form, frame, Color.FromArgb(62, 72, 82));
                            if (pose < 5)
                            {
                                int bodies = 0, mounts = 0; bool ads = false, illustrated=false;
                                foreach (ShooterGpuCommand command in capture.Frames[frame].Commands)
                                {
                                    if (command.Image == null) continue;
                                    if (ReferenceEquals(command.Image, form.illuminatedOptic)) { mounts++; continue; }
                                    bodies++;
                                    illustrated |= ReferenceEquals(command.Image, form.assets[IntegratedHip.Key]);
                                    ads |= ReferenceEquals(command.Image, form.assets[form.FindRedDotArtwork(weapon).AssetKey]);
                                    if (command.Colors != null) foreach (Color color in command.Colors)
                                        RedDotSightTests.Check(color.A == 255, "translucent ghost weapon: " + weapon.Id);
                                }
                                RedDotSightTests.Check(mounts == 0 && illustrated != ads && bodies == 1 && ads == RedDotSight.UseAdsPose(form.adsAmount),
                                    "ADS transition draws duplicate/missing gun: " + weapon.Id + " pose " + pose);
                            }
                        }
                        finally { ShooterCanvas.Active = previous; }
                        // Recording is not guaranteed to rasterize: draw the same production path for inspection.
                        DrawRedDotWeaponTestFrame(form, frame, Color.FromArgb(62, 72, 82));
                        g.DrawImage(frame, new Rectangle(pose%3*width/2,pose/3*270,width/2,270));
                        DrawRedDotWeaponTestFrame(form, frame, Color.Transparent);
                        int visible = 0;
                        for (int y = 270; y < 540; y += 2) for (int x = 0; x < width; x += 2)
                            if (frame.GetPixel(x,y).A > 180) visible++;
                        RedDotSightTests.Check(visible > 375 * width / 960, "weapon disappears below viewport: " + weapon.Id + " pose " + pose);
                        if (pose >= 5)
                        {
                            // A cropped muzzle alone used to satisfy the weapon visibility check.
                            bool lens = false;
                            for (int y=0; y<510 && !lens; y++) for (int x=0; x<width; x++)
                            {
                                Color c=frame.GetPixel(x,y);
                                if (c.A>180 && c.R>180 && c.R>c.G+100 && c.R>c.B+100) { lens=true; break; }
                            }
                            RedDotSightTests.Check(lens, "reload lens out of frame: " + weapon.Id + " pose " + pose + " width " + width);
                        }
                        if (pose == 1 || pose == 2)
                        {
                            int edge = 0;
                            for (int y = 537; y < 540; y++) for (int x = 0; x < width; x++)
                                if (frame.GetPixel(x,y).A > 30) edge++;
                            RedDotSightTests.Check(edge > 5, "aim transition exposes severed/floating forearm edge: " + weapon.Id);
                        }
                    }
                }
                contact.Save(Path.Combine(output,weapon.Id+"_live_poses_"+width+".png"),ImageFormat.Png);
            }
            form.reloadTimer = form.adsAmount = 0;
        }

        private static void CheckOpticContact(Bitmap image, Rectangle source, OpticMount mount, string label, int radius)
        {
            int x=(int)(mount.X*source.Width), y=(int)(mount.Y*source.Height);
            bool solid=false;
            for(int dy=-radius;dy<=radius;dy++) for(int dx=-radius;dx<=radius;dx++)
                if(x+dx>=0 && x+dx<source.Width && y+dy>=0 && y+dy<source.Height)
                    solid |= image.GetPixel(source.X+x+dx,source.Y+y+dy).A > 160;
            RedDotSightTests.Check(solid,"optic mount floats outside original firearm: "+label);
        }

        private static void TestOpticOwnerAndReplay(GameForm form)
        {
            string scope=form.online.StartNonce;
            form.online.StartNonce="optic-test";
            form.online.InLobby=false;
            var remote=new RemotePlayer { Id="optic-remote",WeaponIndex=0,Hp=100 };
            var data=new System.Collections.Generic.Dictionary<string,object> {
                {"weaponIndex",0},{"presentation",new System.Collections.Generic.Dictionary<string,object> {
                    {"scope","optic-test"},{"seq",1},{"redDot",true},{"ageMs",0} }} };
            ThirdPersonNetworkPacket.Attach(remote,data);
            RedDotSightTests.Check(form.GetRemoteThirdPersonDrawState(remote).RedDot,"valid remote optic missing");
            remote.WeaponIndex=1;
            RedDotSightTests.Check(!form.GetRemoteThirdPersonDrawState(remote).RedDot,"stale optic followed weapon switch");
            remote.WeaponIndex=0; remote.Hp=0;
            RedDotSightTests.Check(!form.GetRemoteThirdPersonDrawState(remote).RedDot,"dead remote optic retained");
            form.online.StartNonce=scope; form.ResetThirdPersonNetwork();
            var player=new SplitScreenPlayerState { Weapons=form.weapons,WeaponIndex=0,Hp=100 };
            form.weapons[0].RedDotEquipped=true;
            var history=new KillCamFrame();
            form.AddKillCamPlayer(history,player,"optic-player",1);
            RedDotSightTests.Check(history.Actors[0].RedDot,"killcam lost equipped optic");
            form.weapons[0].RedDotEquipped=false;
            form.killCamWeapons=Weapon.CreateLoadout(form.content);
            var replay=new SplitScreenPlayerState();
            form.SetKillCamRenderState(replay,history.Actors[0]);
            form.deathmatchKillCamRendering=true;
            try
            {
                RedDotSightTests.Check(form.ThirdPersonOpticEquipped(replay),"replay borrowed live unequipped inventory");
                replay.KillCamRedDot=false;
                RedDotSightTests.Check(!form.ThirdPersonOpticEquipped(replay),"replay actors share attachment flags");
                form.deathmatchRenderingKiller=new KillCamPose { RedDot=true };
                RedDotSightTests.Check(form.FindRedDotArtwork(form.weapons[0])!=null,"killer optic borrowed viewer's unequipped gun");
                form.deathmatchRenderingKiller=new KillCamPose { RedDot=false };
                form.weapons[0].RedDotEquipped=true;
                RedDotSightTests.Check(form.FindRedDotArtwork(form.weapons[0])==null,"viewer optic leaked into bare killer gun");
            }
            finally { form.deathmatchKillCamRendering=false; form.deathmatchRenderingKiller=new KillCamPose(); }
        }
    }
}
