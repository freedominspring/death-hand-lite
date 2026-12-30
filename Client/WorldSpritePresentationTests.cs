using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        private static void CheckWorldSprite(bool condition,string message)
        { if(!condition) throw new InvalidOperationException("World sprites: "+message); }

        internal static void RunWorldSpriteSelfTest()
        {
            string previous=Profile.TestDataDirectory;
            string output=Path.Combine(Environment.CurrentDirectory,"outputs","diagnostics","world_sprite_checks");
            Directory.CreateDirectory(output);
            Profile.TestDataDirectory=Path.Combine(output,"isolated_profiles");
            int views=0,frames=0,enemyPoses=0;
            try
            {
                using(var assets=new NativeAssets())
                {
                    var sheet=new Bitmap(40,20,PixelFormat.Format32bppPArgb);
                    using(var g=Graphics.FromImage(sheet)) {
                        g.FillRectangle(Brushes.Red,4,3,12,14);
                        g.FillRectangle(Brushes.Lime,20,0,20,20);
                    }
                    assets.SetImage("smpSpriteBoundaryFixture",sheet);
                    Rectangle source=assets.FrameSource("smpSpriteBoundaryFixture",0,2,1);
                    Rectangle opaque=assets.WorldFrameBounds(sheet,source);
                    CheckWorldSprite(opaque==new Rectangle(4,3,12,14),"Transparent padding was not removed");
                    using(var body=new Bitmap(40,50,PixelFormat.Format32bppPArgb))
                    {
                        using(var g=Graphics.FromImage(body)) {
                            g.FillRectangle(Brushes.Lime,0,0,40,2);
                            g.FillRectangle(Brushes.Red,8,10,24,35);
                            g.CompositingMode=System.Drawing.Drawing2D.CompositingMode.SourceCopy;
                            g.FillRectangle(Brushes.Transparent,8,26,24,1);
                        }
                        Rectangle bounds=assets.EnemyFrameBounds(body,new Rectangle(0,0,40,50));
                        CheckWorldSprite(bounds==new Rectangle(8,10,24,35),"Detached preceding-pose fragment remained");
                        CheckWorldSprite(assets.EnemyFrameBounds(body,new Rectangle(0,0,40,50))==bounds,"Enemy bounds cache changed");
                    }
                    var dest=assets.GroundedFrameDestination("smpSpriteBoundaryFixture",0,2,1,40,75,35);
                    CheckWorldSprite(Math.Abs(dest.Bottom-75)<.01 && Math.Abs(dest.Width/dest.Height-12f/14)<.001,"Ground/aspect distorted");
                    using(var image=new Bitmap(100,100))
                    {
                        using(var g=Graphics.FromImage(image)) {
                            g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
                            assets.DrawGroundedFrame(g,"smpSpriteBoundaryFixture",0,2,1,40,75,35,1);
                        }
                        for(int y=0;y<100;y++)for(int x=0;x<100;x++)
                            CheckWorldSprite(image.GetPixel(x,y).G<20,"Neighboring atlas frame leaked");
                    }
                }
                foreach(string map in new[]{"bunker","colditz"})
                using(var form=new GameForm(true,new Profile{Username="SpriteCheck",ProfileId="sprite-check"},false))
                {
                    form.selectedMapIndex=map=="bunker"?0:1;
                    form.LoadContentForCurrentMap();form.ResetRun();
                    form.activeRenderWidth=640;form.activeRenderHeight=360;
                    var p=new SpriteProjection{Depth=10,ForwardDepth=5,ScreenX=320};
                    CheckWorldSprite(form.WorldSpriteSize(p,1)==72,"Sizing uses radial rather than forward depth");
                    p.ForwardDepth=10;
                    CheckWorldSprite(form.WorldSpriteSize(p,1)==36,"Inverse-distance scaling failed");
                    p.ForwardDepth=100;
                    CheckWorldSprite(form.WorldSpriteSize(p,1)==3,"Distant sprite has an oversized pixel floor");
                    foreach(string key in new[]{"environmentSheet","smpEnemySheet","smpEnemyActionSheet","smpStructureSheet","smpCraftingStationSheet","smpLootContainerSheet"})
                    {
                        if(!form.assets.Has(key))continue;
                        int columns=key=="environmentSheet"?48:4,rows=key=="environmentSheet"?1:key=="smpEnemyActionSheet"||key=="smpStructureSheet"?4:2;
                        for(int frame=0;frame<columns*rows;frame++) {
                            Rectangle cell=form.assets.FrameSource(key,frame,columns,rows);
                            Rectangle bounds=form.assets.WorldFrameBounds(form.assets[key],cell);
                            CheckWorldSprite(bounds.IsEmpty || cell.Contains(bounds),"Crop escaped its frame");
                            var dst=form.assets.GroundedFrameDestination(key,frame,columns,rows,80,170,90);
                            CheckWorldSprite(dst.IsEmpty || Math.Abs(dst.Bottom-170)<.01,"Foot anchor moved");
                            frames++;
                        }
                    }
                    form.zombieSpriteSheetCacheSerial=int.MinValue;
                    form.RefreshZombieSpriteSheetCache();
                    using(var poses=new Bitmap(960,((form.content.Zombies.Count*3+7)/8)*240))
                    using(var pg=Graphics.FromImage(poses))
                    {
                        pg.Clear(Color.FromArgb(25,29,30));
                        int pose=0;
                        foreach(var category in form.content.Zombies)
                        {
                            int rows=form.ZombieVariantRowCount(category.Frame);
                            CheckWorldSprite(rows==(map=="bunker" && category.Key!="red_eye_stalker"?2:3),
                                "Variant rows do not match authored full-body poses");
                            for(int row=0;row<rows;row++)
                            {
                                int frame=category.Frame+row*form.cachedZombieSpriteColumns;
                                Rectangle cell=form.assets.FrameSource("zombieVariantSheet",frame,form.cachedZombieSpriteColumns,rows);
                                Rectangle bounds=form.assets.EnemyFrameBounds(form.cachedZombieVariantSheet,cell);
                                CheckWorldSprite(!bounds.IsEmpty && cell.Contains(bounds) && bounds.Height>cell.Height*.25,
                                    "Variant pose was empty or cut off");
                                float x=pose%8*120+60,y=pose/8*240+205;
                                float width=180f*bounds.Width/bounds.Height;
                                pg.DrawImage(form.cachedZombieVariantSheet,new RectangleF(x-width/2,y-180,width,180),
                                    (RectangleF)bounds,GraphicsUnit.Pixel);
                                pg.DrawString(category.Key.Replace('_',' ')+"\npose "+row,SystemFonts.DefaultFont,
                                    Brushes.White,new RectangleF(x-57,y+3,114,30));
                                pose++;enemyPoses++;
                            }
                        }
                        poses.Save(Path.Combine(output,map+"-enemy-poses.png"),ImageFormat.Png);
                    }
                    using(var contact=new Bitmap(960,480))
                    using(var g=Graphics.FromImage(contact))
                    {
                        g.Clear(Color.FromArgb(25,29,30));
                        for(int a=0;a<8;a++)
                        {
                            double angle=a*Math.PI/4;
                            form.renderCameraX=4*Math.Cos(angle);form.renderCameraY=4*Math.Sin(angle);
                            form.playerAngle=angle+Math.PI;
                            var prop=new WorldProp(new PropDef{X=0,Y=0,Key="chair",Scale=1,Angle=.35},100);
                            var visual=new PropVisualDef{Key="chair",Height=.7,FootprintW=.65,FootprintL=.6};
                            p=new SpriteProjection{Visible=true,Depth=4,ForwardDepth=4,ScreenX=320,Prop=prop};
                            using(var frame=new Bitmap(640,360))
                            using(var fg=Graphics.FromImage(frame))
                            {
                                fg.Clear(Color.FromArgb(43,45,47));
                                CheckWorldSprite(form.DrawGroundedFurniture(fg,p,prop,visual),"Furniture geometry not used");
                                CheckWorldSprite(form.furnitureFaces.Count>0 && form.furnitureFaces.Count<=18,"Invisible/unbounded furniture faces");
                                g.DrawImage(frame,new Rectangle(a%4*240,a/4*240+25,240,180));
                                g.DrawString(map+" chair "+a*45+" deg",SystemFonts.DefaultFont,Brushes.White,a%4*240+8,a/4*240+8);
                            }
                            views++;
                        }
                        contact.Save(Path.Combine(output,map+"-furniture-angles.png"),ImageFormat.Png);
                    }
                    form.RunSmpActorDrawChecks();
                    foreach(string key in new[]{"chair","stool","table","bench","desk","crate","chest","trunk","pallet"})
                    foreach(double distance in new[]{.8,2.0,8})
                    for(int a=0;a<12;a++)
                    {
                        double angle=a*Math.PI/6;
                        form.renderCameraX=distance*Math.Cos(angle);form.renderCameraY=distance*Math.Sin(angle);
                        form.playerAngle=angle+Math.PI;
                        var prop=new WorldProp(new PropDef{X=0,Y=0,Key=key,Scale=1,Angle=.35},100);
                        var visual=new PropVisualDef{Key=key,Height=.7,FootprintW=.65,FootprintL=.6};
                        p=new SpriteProjection{Visible=true,Depth=distance,ForwardDepth=distance,ScreenX=320,Prop=prop};
                        using(var frame=new Bitmap(640,360))
                        using(var fg=Graphics.FromImage(frame))
                            CheckWorldSprite(form.DrawGroundedFurniture(fg,p,prop,visual) && form.furnitureFaces.Count>0 &&
                                form.furnitureFaces.Count<=18,"Furniture lost its near/side geometry: "+key+
                                " distance="+distance+" angle="+a+" faces="+form.furnitureFaces.Count);
                        views++;
                    }
                }
                foreach(double pitch in new[]{-.4,0,.4})foreach(double distance in new[]{6.0,12,24})
                for(int a=0;a<12;a++)
                {
                    double yaw=a*Math.PI/6;
                    var camera=new SmpCamera(0,2.35,0,yaw,pitch,400,640,360);
                    double x=distance*Math.Cos(yaw),z=distance*Math.Sin(yaw);
                    RectangleF bounds;double depth,near,far;
                    CheckWorldSprite(SmpActorPresentation.TryProject(camera,x,1,z,1.8,out bounds,out depth,out near,out far),"Ordinary angled actor disappeared");
                    SmpVector foot=camera.Transform(x,1,z);
                    double feet=180-foot.Y*400/foot.Z;
                    CheckWorldSprite(Math.Abs(bounds.Bottom-feet)<.02,"Pitched sprite detached from ground");
                    views++;
                }
                SmpActorPresentation.SelfTest();
                using(var form=new GameForm(new ThirdPersonTestWorld{Content=ThirdPersonOpenTestMap()}))
                {
                    foreach(bool third in new[]{false,true})
                    foreach(double depth in new[]{3.0,6,12,24})
                    foreach(double size in new[]{.6,.9,1.2})
                    {
                        form.thirdPerson=third;form.playerAngle=0;
                        if(third) form.TryUpdateThirdPersonCamera();
                        else {form.renderCameraX=form.playerX;form.renderCameraY=form.playerY;}
                        var enemy=new Zombie{X=form.renderCameraX+depth,Y=form.renderCameraY,Size=size,Hp=100};
                        form.zombies.Clear();form.zombies.Add(enemy);
                        double visual=BaseRenderHeight*size/depth;
                        double visualFloor=BaseRenderHeight*.52/depth-visual*.42;
                        form.pitch=Math.Round(visual*.34-visualFloor);
                        ThirdPersonShot shot=form.CaptureThirdPersonShot();
                        double hitDepth=enemy.X-form.playerX;
                        double hitSize=form.ProjectedZombieSize(enemy,hitDepth);
                        double hitFloor=BaseRenderHeight*.52/hitDepth-hitSize*.42;
                        double expected=(form.pitch+visualFloor)/visual;
                        CheckWorldSprite(Math.Abs((shot.Pitch+hitFloor)/hitSize-expected)<.000001,
                            "Headshot ray no longer matches grounded enemy in "+(third?"third":"first")+" person");
                        CheckWorldSprite(Math.Abs(expected-.34)<.5/visual+.000001,"Rounded reticle misses visible head center");
                    }
                }
                CheckWorldSprite(Math.Abs(ZombieSideScale(.82-1e-5)-ZombieSideScale(.82+1e-5))<.0001,"Side pose has a width discontinuity");
                Console.WriteLine("World sprites PASS: "+views+" angle/distance views, "+frames+" real atlas cells; floor anchoring, aspect, isolation, furniture, occlusion.");
                Console.WriteLine("Enemy layout PASS: "+enemyPoses+" complete authored variant poses; mixed two-/three-row columns.");
                Console.WriteLine("Visual captures: "+output);
            }
            finally {Profile.TestDataDirectory=previous;}
        }
    }
}

