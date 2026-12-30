using System;
using System.IO;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        internal static void RunLiteMenuCheck()
        {
            string old=Profile.TestDataDirectory;
            string output=Path.Combine(Path.GetTempPath(),"lite-menu-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(output);
            Profile.TestDataDirectory=output;
            try {
                using(var f=new GameForm(true,Profile.CreateNew("Marlowe",""), deferTestAssets:true,rustHosted:true))
                using(var pic=new System.Drawing.Bitmap(1280,720)) {
                    f.audio.Enabled=false;
                    f.profileActivationReady=true;f.running=false;f.menuPage=NativeMenuPage.Main;
                    f.arenaMapIndex=4;
                    Console.WriteLine("Menu frames: "+output);
                    Action<string> snap=delegate(string name) {
                        f.TestRenderMenu(pic);
                        pic.Save(Path.Combine(output,name+".png"));
                        foreach(var hit in f.menuHitTargets)
                            RequireShooter(hit.Rect.X>=0 && hit.Rect.Y>=0 && hit.Rect.Right<=f.RenderWidth &&
                                hit.Rect.Bottom<=f.RenderHeight,"invalid hit: "+hit.Kind);
                    };
                    foreach (var parent in new[] { NativeMenuPage.Main, NativeMenuPage.Profile, NativeMenuPage.Profiles,
                        NativeMenuPage.Settings, NativeMenuPage.Pause })
                    {
                        f.running=f.paused=parent==NativeMenuPage.Pause;
                        f.menuPage=parent;
                        int at=Array.IndexOf(f.MenuItems(),"What's New");
                        RequireShooter(at>0 && f.MenuItems()[at-1]=="Credits","Missing patch history: "+parent);
                        f.menuIndex=at;
                        f.HandleMenuKey(new System.Windows.Forms.KeyEventArgs(System.Windows.Forms.Keys.Enter));
                        f.TestRenderMenu(pic);
                        RequireShooter(f.menuPage==NativeMenuPage.PatchHistory && f.modernDetailsScroll==0 &&
                            f.patchBlocks[0].Text.Contains(LiteRelease) && f.patchStarts.Count>=56,"History: "+parent);
                        if (parent==NativeMenuPage.Main) {
                            snap("notes");
                            f.profile.ControllerEnabled=true;
                            f.previousControllerState=new NativeGamepadState { Connected=true };
                            f.controllerState=new NativeGamepadState { Connected=true,Buttons=NativeXInput.DPadDown };
                            f.UpdateControllerMenu(.3);
                            RequireShooter(f.modernDetailsScroll>0,"D-pad scroll");
                            f.controllerState=new NativeGamepadState { Connected=true,Buttons=NativeXInput.RightShoulder };
                            f.UpdateControllerMenu(.3);
                            RequireShooter(f.CurrentPatch()==1,"Jump to older");
                            f.ExecuteMenuHit(f.menuHitTargets.Find(h=>h.Kind=="releaseJump" && h.Data<0),System.Drawing.Point.Empty);
                            RequireShooter(f.CurrentPatch()==0,"Jump to newer");
                            f.HandleMenuKey(new System.Windows.Forms.KeyEventArgs(System.Windows.Forms.Keys.End));
                            snap("notes-oldest");
                            var viewport=f.modernDetailsViewport;
                            RequireShooter(f.CurrentPatch()==f.patchStarts.Count-1 &&
                                f.patchBlocks[f.patchBlocks.Count-1].Y+f.patchBlocks[f.patchBlocks.Count-1].Height<=
                                f.modernDetailsScroll+viewport.Height,"Oldest not reachable");
                            Console.WriteLine("Patch history: "+f.patchStarts.Count+" entries, "+f.patchBlocks.Count+" blocks");
                            f.controllerState=new NativeGamepadState { Connected=true,Buttons=NativeXInput.B };
                            f.UpdateControllerMenu(.3);
                        } else f.ExecuteMenuHit(f.menuHitTargets.Find(h=>h.Kind=="menuBack"),System.Drawing.Point.Empty);
                        RequireShooter(f.menuPage==parent && f.menuIndex==at && f.paused==(parent==NativeMenuPage.Pause),"Back: "+parent);
                    }
                    f.running=f.paused=false;f.menuPage=NativeMenuPage.Main;
                    f.menuIndex=0;snap("main");
                    f.HandleMenuKey(new System.Windows.Forms.KeyEventArgs(System.Windows.Forms.Keys.Enter));
                    f.menuIndex=Array.IndexOf(f.MenuItems(),"Select Colditz Castle");
                    RequireShooter(f.menuIndex>=0,"no map");
                    snap("maps");
                    f.profile.ControllerEnabled=true;
                    f.controllerState=new NativeGamepadState { Connected=true,Buttons=NativeXInput.A };
                    f.previousControllerState=new NativeGamepadState { Connected=true };
                    f.UpdateControllerMenu(.3);snap("pad");
                    RequireShooter(f.CurrentMap().Id=="colditz","pad did not select Colditz");
                    f.HandleMenuKey(new System.Windows.Forms.KeyEventArgs(System.Windows.Forms.Keys.Up));
                    f.HandleMenuKey(new System.Windows.Forms.KeyEventArgs(System.Windows.Forms.Keys.Enter));
                    RequireShooter(f.CurrentMap().Id=="bunker","keyboard did not select Bunker");
                    f.BackMenuAction();
                    f.menuIndex=Array.IndexOf(f.MenuItems(),"Bot Setup");f.ExecuteMenuAction();
                    f.menuIndex=1;snap("bots");
                    int prior=f.liteDeathmatchBots;
                    f.HandleMenuKey(new System.Windows.Forms.KeyEventArgs(System.Windows.Forms.Keys.Left));
                    RequireShooter(f.liteDeathmatchBots==prior-1,"Left did not subtract");
                    f.TestRenderMenu(pic);
                    var plus=f.menuHitTargets.Find(h=>h.Kind=="botStep" && h.Data==1);
                    f.ExecuteMenuHit(plus,System.Drawing.Point.Empty);
                    RequireShooter(f.liteDeathmatchBots==prior,"plus did not reverse Left");
                    f.BackMenuAction();
                    RequireShooter(f.MenuItems()[f.menuIndex]=="Bot Setup","back lost parent");
                    f.menuIndex=Array.IndexOf(f.MenuItems(),"Deathmatch");f.ExecuteMenuAction();
                    f.menuIndex=2;f.ExecuteMenuAction();snap("arena");
                    f.ExecuteMenuAction();
                    RequireShooter(f.menuPage==NativeMenuPage.Deathmatch && f.arenaMapIndex==4 && f.selectedMapIndex==0,
                        "arena changed survival selection");
                    f.menuIndex=4;f.MoveMenuSelection(-1,0);snap("rules");
                    f.ReleaseProfileLock();
                    Console.WriteLine("Menu input and viewport checks passed");
                }
            } finally {Profile.TestDataDirectory=old;}
        }

        internal static void RunLiteCrewTrial()
        {
            string old=Profile.TestDataDirectory;
            Profile.TestDataDirectory=Path.Combine(Path.GetTempPath(),"lite-crew-"+Guid.NewGuid().ToString("N"));
            try {
                foreach(int seed in new[]{17,83,162,417})
                foreach(int count in new[]{1,3})
                for(int map=0;map<2;map++)
                using(var f=new GameForm(true, Profile.CreateNew("Crew "+map+" "+count+" "+seed,""),
                    deferTestAssets:true,rustHosted:true,testSeed:seed)) {
                    f.audio.Enabled=false;
                    f.profileActivationReady=true;
                    f.performanceEconomyRunContinuation=true;
                    f.menuPage=NativeMenuPage.Main;f.selectedMapIndex=map;f.hordeBotCount=count;
                    foreach(string action in new[]{"Zombies","Start Horde with Bots"}) {
                        f.menuIndex=Array.IndexOf(f.MenuItems(),action);
                        RequireShooter(f.menuIndex>=0,"Missing "+action);f.ExecuteMenuAction();
                    }
                    RequireShooter(f.running && !f.IsDeathmatch() && f.hordeBots.Count==count,"invalid crew trial");
                    bool moving=Environment.GetEnvironmentVariable("LITE_TRIAL_MOVING")=="1";
                    bool trace=Environment.GetEnvironmentVariable("LITE_TRIAL_TRACE")=="1";
                    if (moving) f.keys.Add(System.Windows.Forms.Keys.W);
                    double first=0,seconds=0;
                    int kills=0,deaths=0;
                    for(int frame=0;frame<180*60 && !f.gameOver;frame++){
                        f.UpdateGame(1.0/60);
                        if (moving) f.playerAngle=WrapAngle(f.playerAngle+.021);
                        if (trace && frame%600==0)
                            foreach(var b in f.hordeBots)
                                Console.WriteLine("trace t={0} ({1:F1},{2:F1}) hp={3:F1} w={4} ammo={5}/{6} shots={7} hits={8} points={9} upgrade={10} focus={11}",
                                    frame/60,b.X,b.Y,b.Hp,b.WeaponIndex,b.MagazineAmmo,b.ReserveAmmo,b.ShotsFired,b.ShotsHit,b.Points,b.HordeLevel,b.HordeFocus!=null);
                        seconds+=1.0/60;
                        if(first==0 && f.hordeBots.Exists(b=>b.Deaths>0))first=seconds;
                    }
                    foreach(var b in f.hordeBots){kills+=b.Kills;deaths+=b.Deaths;}
                    Console.WriteLine("{0} seed {1} crew {2}: first loss {3:F1} elapsed {4:F1} wave {5} kills {6} downs {7}",
                        f.content.MapId,seed,count,first,seconds,f.wave,kills,deaths);
                    f.ReleaseProfileLock();
                }
            } finally {Profile.TestDataDirectory=old;}
        }

        internal static void RunObjectiveChecks()
        {
            string old=Profile.TestDataDirectory;
            Profile.TestDataDirectory=Path.Combine(Path.GetTempPath(),"lite-round-"+Guid.NewGuid().ToString("N"));
            try
            {
                for(int map=0;map<9;map++)
                using(var f=new GameForm(true, Profile.CreateNew("Objective "+map,""),deferTestAssets:true,rustHosted:true,testSeed:17))
                {
                    f.audio.Enabled=false;f.profileActivationReady=true;
                    f.activeGameMode=f.pendingGameMode=DeathmatchGameMode;f.deathmatchMode="bots";f.deathmatchActive=true;
                    f.liteDeathmatchBots=11;f.arenaMapIndex=map;f.liteMatchRule=2;
                    f.LoadContentForCurrentMap(); f.ResetRun();
                    f.running=true;f.paused=f.gameOver=false;
                    var round=f.liteSearch;
                    f.UpdateObjectiveDuty(round);
                    var courier=f.deathmatchBots[round.Courier-2];
                    var watch=f.SearchBotGoal(courier);
                    RequireShooter(Distance(watch.X,watch.Y,round.Bomb.X,round.Bomb.Y)>LiteSearchRound.Reach,"Courier blocked case "+map);
                    courier.X=round.Bomb.X;courier.Y=round.Bomb.Y;
                    round.Time=LiteSearchRound.RoundSeconds-7.99;f.UpdateObjectiveDuty(round);
                    RequireShooter(round.Loose,"Bot took first pick "+map);
                    round.Time=LiteSearchRound.RoundSeconds-8;f.UpdateObjectiveDuty(round);
                    RequireShooter(round.Carrier>=2,"Courier did not take over "+map);
                    round.Drop();round.Time=LiteSearchRound.RoundSeconds;
                    RequireShooter(f.CanTakeCase(0,f.playerX,f.playerY) && !f.CanTakeCase(1,f.playerX,f.playerY),"Case start "+map);
                    f.Interact();
                    RequireShooter(round.Carrier==0,"Actual Use didn't pick up case "+map);
                    var at=round.Sites[map%2];f.playerX=at.X;f.playerY=at.Y;
                    f.Interact();f.UpdateLiteSearch(1.1);
                    f.playerHp-=5;f.UpdateLiteSearch(.1);
                    RequireShooter(round.Actor<0 && round.ArmedSite<0,"Damage interruption "+map);
                    f.Interact();f.UpdateLiteSearch(2.1);
                    RequireShooter(round.ArmedSite==map%2 && round.Carrier<0,"Actual Use plant "+map);
                    f.playerHp=0;
                    var bot=f.LivingFeedBot(1);
                    RequireShooter(bot!=null && f.BotTeam(bot)==0,"No allied spectator "+map);
                    bot.Hp=0;
                    RequireShooter(f.LivingFeedBot(1)!=bot && f.BotTeam(f.LivingFeedBot(1))==0,"Spectator did not switch "+map);
                    f.playerHp=100;
                    f.ReportElimination(0,"Taylor","River",true);f.ReportElimination(-1,"Sage","Taylor",false);
                    RequireShooter(f.recentEliminations[0].Line=="[BOT] Sage killed Taylor" &&
                        f.killConfirmations[0].Victim=="[BOT] River" && f.killConfirmations[1].Line==null,"Feed isolation");
                    if(map==2)
                    {
                        if(Environment.GetEnvironmentVariable("LITE_OBJECTIVE_CAPTURE")=="1")
                        {
                            foreach(int width in new[]{BaseRenderWidth,SplitViewportWidth})
                            using(var image=new System.Drawing.Bitmap(width,BaseRenderHeight))
                            using(var g=ShooterCanvas.FromImage(image))
                            {
                                f.activeRenderWidth=width;
                                f.renderCameraX=at.X-4;f.renderCameraY=at.Y;f.playerAngle=0;
                                f.DrawObjectiveBeacon(g,at,0,SiteGold);
                                f.DrawObjectiveBeacon(g,at,-1,HtmlDanger());
                                image.Save(Path.Combine(Path.GetTempPath(),"terminal-"+width+".png"));
                                g.Clear(System.Drawing.Color.FromArgb(138,169,188));
                                f.pitch=BaseRenderHeight*.48;
                                f.liteSupport.Add(new LiteSupport{Kind=2,Owner=0,X=at.X,Y=at.Y,Z=2.85,Heading=1.19,Lock=1});
                                f.DrawLiteAircraft(g);
                                image.Save(Path.Combine(Path.GetTempPath(),"patrol-"+width+".png"));
                                f.liteSupport.Clear();f.pitch=0;
                            }
                        }
                        f.liteHardpoint=new LiteHardpoint{Sites=round.Sites};
                        f.liteSearch=null;
                        foreach(int width in new[]{BaseRenderWidth,SplitViewportWidth})
                        {
                            f.activeRenderWidth=width;
                            f.renderCameraX=at.X-4;f.renderCameraY=at.Y;f.playerAngle=0;
                            f.activeDepthRayCount=f.ActiveRayCount();f.PrepareWallRayCache(f.activeDepthRayCount,f.CurrentFov());
                            for(int i=0;i<f.depthBuffer.Length;i++) f.depthBuffer[i]=20;
                            for(int i=-1;i<=2;i++)
                            using(var image=new System.Drawing.Bitmap(width,BaseRenderHeight))
                            using(var g=ShooterCanvas.FromImage(image))
                            {
                                f.liteHardpoint.Tick(.01,i==0||i==2,i>0);
                                f.DrawObjectiveWorld(g);
                                var color=image.GetPixel(width/2,f.ViewCenterY()+70);
                                RequireShooter(color.A>60 && (i==0?color.R>color.B:i==1?color.B>color.R:i==2?color.R>color.G:color.G>color.R),"Wrong floor color "+i+"/"+width);
                                if(Environment.GetEnvironmentVariable("LITE_OBJECTIVE_CAPTURE")=="1")
                                {
                                    f.DrawMatchFeed(g,new System.Drawing.Rectangle(0,0,width,540),0);
                                    image.Save(Path.Combine(Path.GetTempPath(),"hill-"+width+"-"+i+".png"));
                                }
                            }
                        }
                    }
                    Console.WriteLine("{0}: pickup, interrupted plant, site {1}, observer swap and feed passed",f.content.MapId,map%2);
                    f.ReleaseProfileLock();
                }
            }
            finally {Profile.TestDataDirectory=old;}
        }

        internal static void RunLiteArenaPlayTest()
        {
            string old=Profile.TestDataDirectory;
            Profile.TestDataDirectory=Path.Combine(Path.GetTempPath(),"lite-lanes-"+Guid.NewGuid().ToString("N"));
            try {
                for(int n=0;n<LiteArenaPack.Added.Length;n++)
                using(var f=new GameForm(true, Profile.CreateNew("Arena Test "+n,""), deferTestAssets:true,rustHosted:true)) {
                    f.audio.Enabled=false;
                    f.profileActivationReady=true;
                    f.activeGameMode=f.pendingGameMode=DeathmatchGameMode;
                    f.deathmatchMode="bots";
                    f.deathmatchActive=true;
                    f.liteDeathmatchBots=11;
                    f.arenaMapIndex=n+2;
                    f.liteMatchRule=2;
                    f.LoadContentForCurrentMap();
                    f.ResetRun();
                    f.running=true;
                    f.paused=f.gameOver=false;
                    string map=LiteArenaPack.Added[n].Id;
                    RequireShooter(f.content.MapId==map && f.SearchInPlay && f.deathmatchBots.Count==11,
                        "wrong arena or roster: "+map);
                    RequireShooter(f.DeployAirSupport(0,null,f.playerX,f.playerY,f.playerAngle),"no airspace: "+map);
                    var aircraft=f.liteSupport[0];
                    for(int i=-1;i<=1;i++)for(int j=-1;j<=1;j++)
                        RequireShooter(aircraft.Z>2.7 && f.OpenSky((int)aircraft.X+i,(int)aircraft.Y+j),"blocked rotor: "+map);
                    f.liteSupport.Clear();
                    f.liteHardpoint=new LiteHardpoint{Sites=new[]{f.content.ArenaSites[0],f.content.ArenaSites[1]}};
                    for(int site=0;site<2;site++){
                        f.liteHardpoint.Site=site;
                        int runners=f.deathmatchBots.FindAll(b=>f.HillRunner(b)).Count;
                        RequireShooter(runners>=7 && runners<=8,"Hardpoint assignment: "+map);
                    }
                    f.liteHardpoint=null;
                    var zones=f.liteTeamZones;
                    RequireShooter(zones!=null && f.content.ArenaSites.Count==2,"missing deployment/sites: "+map);
                    foreach(var a in zones[0]) foreach(var b in zones[1])
                        RequireShooter(!f.HasShotLineOfSight(a.X,a.Y,b.X,b.Y,0.08),"exposed start: "+map);
                    int edges=0;
                    for(int y=1;y<f.content.MapH-1;y++) for(int x=1;x<f.content.MapW-1;x++) {
                        if(f.TileAt(x,y)!=0 || !f.exteriorCellCache[f.RenderCellIndex(x,y)])continue;
                        for(int i=0;i<4;i++) {
                            int dx=dmRouteDx[i],dy=dmRouteDy[i];
                            if(f.TileAt(x+dx,y+dy)!=0 || f.exteriorCellCache[f.RenderCellIndex(x+dx,y+dy)])continue;
                            var ray=f.CastRayFromDirection(dx,dy,x+.5,y+.5,true);
                            RequireShooter(ray.RoofEntry==.5 && ray.Distance>.5 &&
                                ray.Distance==f.CastRayFromDirection(dx,dy,x+.5,y+.5).Distance,"roof changed collision: "+map);
                            edges++;
                        }
                    }
                    RequireShooter(edges>0,"missing outdoor transitions: "+map);
                    double elapsed=0,first=-1;
                    int moved=0;
                    for(int t=0;t<60*105 && f.liteSearch.Break<=0;t++) {
                        f.combatTime+=1.0/60; elapsed+=1.0/60;
                        f.UpdateDeathmatch(1.0/60);
                        if(t==449)foreach(var bot in f.deathmatchBots)
                            if(Math.Min(Distance(bot.X,bot.Y,zones[0][0].X,zones[0][0].Y),
                                Distance(bot.X,bot.Y,zones[1][0].X,zones[1][0].Y))>3) moved++;
                        if(first<0 && f.deathmatchBots.Exists(bot=>bot.Hp<=0))first=elapsed;
                    }
                    RequireShooter(f.liteSearch.Break>0 && moved>=5,"route or round stalled: "+map+" moved="+moved);
                    Console.WriteLine("{0}: edges {1}, advanced {2}, first bot down {3:F2}, plant {4}, round {5:F2}s",
                        map, edges,moved,first,f.liteSearch.ArmedSite,elapsed);
                    f.ReleaseProfileLock();
                }
            } finally {Profile.TestDataDirectory=old;}
        }

        internal static void RunLiteHordeStartupTest()
        {
            string old = Profile.TestDataDirectory;
            Profile.TestDataDirectory = Path.Combine(Path.GetTempPath(), "lite-horde-" + Guid.NewGuid().ToString("N"));
            try
            {
                for (int map = 0; map < 2; map++)
                using (var form = new GameForm(true, Profile.CreateNew("Horde Test "+map, ""), deferTestAssets:true, rustHosted:true))
                {
                    form.audio.Enabled=false;
                    form.profileActivationReady=true;
                    form.performanceEconomyRunContinuation=true;
                    form.menuPage=NativeMenuPage.Main;
                    form.activeGameMode=form.pendingGameMode=DeathmatchGameMode;
                    form.deathmatchActive=true; form.liteMatchRule=1; form.arenaMapIndex=3;
                    form.running=false; form.selectedMapIndex=1-map; form.hordeBotCount=map==0?0:3;
                    form.menuIndex=Array.IndexOf(form.MenuItems(),"Zombies");
                    RequireShooter(form.menuIndex>=0,"Missing Zombies");
                    form.ExecuteMenuAction();
                    form.CheckZombieSelection(map);
                    form.menuIndex=Array.IndexOf(form.MenuItems(),"Start Horde with Bots");
                    RequireShooter(form.menuIndex>=0,"Missing Start Horde with Bots");
                    form.ExecuteMenuAction();
                    RequireShooter(form.running && !form.IsDeathmatch() && form.content.MapId==(map==0?"bunker":"colditz"),"Wrong mode/map: "+form.menuStatus);
                    RequireShooter(form.playerX==form.content.PlayerStartX && form.playerY==form.content.PlayerStartY,"Arena spawn inherited");
                    RequireShooter(form.hordeBots.Count==(map==0?1:3) && form.deathmatchBots.Count==0,"Wrong roster");
                    for(int frame=0;frame<600 && form.zombies.Count==0;frame++) form.UpdateSpawning(1.0/60.0);
                    RequireShooter(form.zombies.Count>0 && form.wave==1,"No first-wave hostile on "+form.content.MapId);
                    Console.WriteLine("Horde menu PASS: "+form.content.MapId+", allies="+form.hordeBots.Count+", wave 1 hostiles="+form.zombies.Count);
                    form.CheckAllyView();
                    form.CheckLiteSprintReload();
                    form.CheckBoxArmory();
                    form.CheckCrewPlan();
                    form.CheckArmoryFrames();
                    form.CheckCrewFairPlay();
                    form.ReleaseProfileLock();
                }
            }
            finally { Profile.TestDataDirectory=old; }
        }

        private void CheckZombieSelection(int map)
        {
            // Use actual row labels and both activation paths, not hard-coded menu indices.
            foreach(bool split in new[]{false,true}) {
                splitScreenActive=split;
                foreach(int target in new[]{map,1-map,map}) {
                    string[] items=MenuItems();
                    RequireShooter((Array.IndexOf(items,"Start Horde with Bots")>=0)!=split,"wrong zombie actions");
                    string label=(ActiveMapIndex==target?"Selected ":"Select ")+mapOptions[target].Name;
                    int row=Array.IndexOf(items,label);
                    RequireShooter(row>=0,"Missing row: "+label);
                    if(target==0) ExecuteMenuHit(new MenuHitTarget(System.Drawing.Rectangle.Empty,row,"menu",0),System.Drawing.Point.Empty);
                    else {menuIndex=row; ExecuteMenuAction();}
                    RequireShooter(CurrentMap().Id==mapOptions[target].Id && profile.SelectedMapId==CurrentMap().Id &&
                        arenaMapIndex==3 && menuPage==NativeMenuPage.Maps,
                        label+" picked "+CurrentMap().Id+" split="+split+" row="+row);
                    menuIndex=row;
                    ExecuteMenuAction();
                    RequireShooter(ActiveMapIndex==target,"selected row changed the map");
                }
            }
            splitScreenActive=false;
            Console.WriteLine("Zombies selection and repeat-confirm passed: "+CurrentMap().Id);
        }

        private void CheckAllyView()
        {
            var bot = hordeBots[0];
            double x=playerX,y=playerY;
            var inventory=weapons;
            playerHp=0;playerDownAnnounced=true;
            RequireShooter(LivingFeedBot(1)==bot,"no ally to watch");
            RequireShooter(GunfireVolumeAt(bot.X,bot.Y,771)==771,"spectator listener too far");
            double original=bot.Angle;
            FollowHeading(1,bot);combatTime+=.02;bot.Angle=WrapAngle(original+1);
            double turn=WrapAngle(FollowHeading(1,bot)-original);
            RequireShooter(turn>0 && turn<.5,"Crew camera jump");
            bot.Angle=original;
            using(var frameTest=new System.Drawing.Bitmap(BaseRenderWidth,BaseRenderHeight))
            using(var g=ShooterCanvas.FromImage(frameTest)){
                RequireShooter(TryWatchAlly(g,new System.Drawing.Rectangle(0,0,BaseRenderWidth,BaseRenderHeight),1),"live camera not drawn");
            }
            RequireShooter(playerHp==0 && playerX==x && playerY==y && weapons==inventory && watchingBot==null,
                "spectating mutated live seat");
            ReviveSplitScreenPlayersForNextWave();
            RequireShooter(playerHp>0 && !playerDownAnnounced,"surviving crew must restore downed human");
            playerX=x;playerY=y;playerHp=100;
            int ammoBefore=bot.ReserveAmmo;
            bot.Hp=0;
            UpdateHordeBots(10);
            RequireShooter(bot.Hp==0,"timed return in survival");
            ReviveSplitScreenPlayersForNextWave();
            RequireShooter(bot.Hp==70 && bot.ReserveAmmo==ammoBefore,"crew bypassed wave rules");
            deathmatchActive=true;liteMatchRule=2;
            liteSearch=new LiteSearchRound(new System.Drawing.PointF(1,1),new System.Drawing.PointF(2,2));
            deathmatchBots.Add(new DeathmatchBot{Hp=100});
            deathmatchBots.Add(new DeathmatchBot{Hp=100});
            RequireShooter(LivingFeedBot(1)==deathmatchBots[1],"watching opponent");
            playerHp=0;playerRespawnTimer=600;
            using(var frameTest=new System.Drawing.Bitmap(BaseRenderWidth,BaseRenderHeight))
            using(var g=ShooterCanvas.FromImage(frameTest))
                RequireShooter(TryWatchAlly(g,new System.Drawing.Rectangle(0,0,BaseRenderWidth,BaseRenderHeight),1),"Search camera not drawn");
            RequireShooter(playerHp==0 && weapons==inventory && watchingBot==null,"search camera changed dead seat");
            playerHp=100;playerRespawnTimer=0;
            deathmatchBots[1].Hp=0;
            RequireShooter(LivingFeedBot(1)==null,"enemy after ally wipe");
            deathmatchBots.Clear();deathmatchActive=false;liteSearch=null;liteMatchRule=0;
            Console.WriteLine(content.MapId+" observer isolation + wave recovery PASS");
        }

        private void CheckArmoryFrames()
        {
            thirdPerson=false;
            reloadTimer=meleeTimer=throwTimer=amuletHealTimer=weaponSprintPose=0;
            adsAmount=1;
            foreach(int width in new[]{BaseRenderWidth,SplitViewportWidth})
            using(var image=new System.Drawing.Bitmap(width,BaseRenderHeight))
            {
                activeRenderWidth=width;activeRenderHeight=BaseRenderHeight;
                for(int i=6;i<weapons.Length;i++)
                {
                    weaponIndex=i;
                    Weapon w=weapons[i];
                    w.Owned=true;
                    w.RedDotEquipped=CombatProgressionRules.CanMountRedDot(w.Id);
                    var art=ArmoryFrames.For(w.Id);
                    var sheet=assets[art.Key];
                    foreach(var cell in art.Cells)
                        RequireShooter(cell.Right<=sheet.Width && cell.Bottom<=sheet.Height,w.Id+" frame out of bounds");
                    DrawRedDotWeaponTestFrame(this,image,System.Drawing.Color.Transparent);
                    if(w.RedDotEquipped)
                    {
                        RedDotSightTests.CheckAperture(image,RedDotSightAimPoint(),RedDotSight.ScaleFor(width,BaseRenderHeight),1);
                        CheckRedDotWeaponBody(image,RedDotSightAimPoint(),width);
                    }
                    else RequireShooter(ScopeScale()>1.5,"no magnification "+w.Id);
                    if(Environment.GetEnvironmentVariable("DHLITE_FRAME_TEST")=="1" && width==BaseRenderWidth && i==7)
                        image.Save(Path.Combine(Path.GetTempPath(),content.MapId+"-ads.png"),System.Drawing.Imaging.ImageFormat.Png);
                    adsAmount=0;reloadWeaponIndex=i;reloadDuration=1;
                    foreach(double remaining in new[]{.72,.50,.28})
                    {
                        reloadTimer=remaining;
                        DrawRedDotWeaponTestFrame(this,image,System.Drawing.Color.Transparent);
                        int visible=0;
                        for(int y=BaseRenderHeight/2;y<BaseRenderHeight-60;y+=4)
                            for(int x=0;x<width;x+=4)
                                if(image.GetPixel(x,y).A>128)visible++;
                        RequireShooter(visible>300,w.Id+" reload offscreen at "+remaining+" width "+width);
                    }
                    reloadTimer=0;adsAmount=1;
                }
            }
            Console.WriteLine(content.MapId+" first-person frames, red-dot aperture and magnification PASS");
        }

        private void CheckCrewFairPlay()
        {
            // This disposable form is about to close. Insert a sealed test lane
            // into the loaded map so even a tiny final-cell obstruction is deterministic.
            var bot=hordeBots[0];
            var z=zombies[0];
            zombies.Clear(); zombies.Add(z);
            worldDoors.Clear(); worldProps.Clear();
            for (int y=2;y<=8;y++) for (int x=2;x<=11;x++)
                content.BaseMap[x,y]=(x==2 || x==11 || y==2 || y==8 || x==6 && y!=5) ? 1 : 0;
            var door=new WorldDoor(new DoorDef {X=6,Y=5, W=1,H=1}){Open=true};
            worldDoors.Add(door);
            InvalidateRoomUnlockCache(); BuildPathWalkableCache();
            z.X=8.5;z.Y=5.5;z.Hp=z.MaxHp=1000;z.DeathFallStarted=false;
            bot.X=4.5;bot.Y=5.5;bot.Hp=100;bot.Angle=0;bot.AwarenessRange=9;
            bot.WeaponIndex=0;bot.MagazineAmmo=5;bot.HordeTargetRefreshTimer=0;
            bot.HordeFocus=null;bot.CachedHordeZombieIndex=-1;
            double tx,ty,d;
            RequireShooter(GetHordeBotTarget(bot,out tx,out ty,out d)==0 && bot.ReactionTimer>0,"no open sight or reaction");
            bot.FireCooldown=bot.ReactionTimer=bot.ReloadTimer=0;
            int shots=bot.ShotsFired;
            door.Open=false;
            UpdateHordeBotCombat(bot,0,0,tx,ty,d,0);
            RequireShooter(bot.ShotsFired==shots && bot.MagazineAmmo==5 && z.Hp==1000,"shot through newly closed door");
            double seen=bot.CachedHordeTargetX;
            z.X=9.5;
            RequireShooter(GetHordeBotTarget(bot,out tx,out ty,out d)<0 && bot.CachedHordeTargetX==seen,"tracked behind door");
            InvalidateRoomUnlockCache(); BuildPathWalkableCache();
            z.Hp=0;
            for(int i=1;i<hordeBots.Count;i++) hordeBots[i].Hp=0;
            RequireShooter(SelectCrewRescuer(7.5,5.5,null)==null,"unreachable rescue");
            if (hordeBots.Count>1)
            {
                var ally=hordeBots[1];
                ally.X=10.5;ally.Y=3.5;ally.Hp=100;ally.RespawnTimer=0;
                bot.X=5.5;
                RequireShooter(SelectCrewRescuer(7.5,5.5,null)==ally,"reachable rescuer ignored");
            }
            door.Open=true;
            content.BaseMap[7,4]=1;
            InvalidateRoomUnlockCache();BuildPathWalkableCache();
            RequireShooter(!CrewClear(6.5,4.5,7.5,5.5),"diagonal grazed wall");
            z.X=8.5;z.Hp=1000;bot.X=4.5;
            content.PropVisuals["test_cover"]=new PropVisualDef{SolidRadius=.30};
            var cover=new WorldProp(new PropDef {X=8.18,Y=5.5,Key="test_cover"},100);
            worldProps.Add(cover);
            InvalidateRoomUnlockCache(); BuildPathWalkableCache();
            RequireShooter(!CrewClear(bot.X,bot.Y,z.X,z.Y),"target-edge cover ignored");
            cover.Destroyed=true;
            bot.Angle=Math.PI;
            RequireShooter(FindHordeBotTarget(bot,out tx,out ty,out d)<0,"rear lock");
            bot.Angle=0;bot.HordeTargetRefreshTimer=0;
            RequireShooter(GetHordeBotTarget(bot,out tx,out ty,out d)==0,"clear reacquisition");
            bot.ReactionTimer=0;
            UpdateHordeBotCombat(bot,0,0,tx,ty,d,0);
            RequireShooter(bot.MagazineAmmo==4 && bot.ShotsFired==shots+1 && bot.FireCooldown>=weapons[0].FireRate,"clear shot or cadence");
            Console.WriteLine(content.MapId+" crew: closed-door final shot, memory, rescue, corner, prop, rear and cadence PASS");
        }

        private void CheckCrewPlan()
        {
            var bot = hordeBots[0];
            BuildPathWalkableCache();
            var buy = content.WallBuys.Find(b => b.Weapon > 0 && b.Weapon < 6 &&
                WalkableCell((int)b.X,(int)b.Y) && HasLineOfSight(b.X,b.Y,b.X,b.Y));
            RequireShooter(buy!=null, "no accessible supply point: "+content.MapId);
            Weapon w=weapons[buy.Weapon];
            bot.WeaponIndex=buy.Weapon;bot.MagazineAmmo=w.MagSize;bot.ReserveAmmo=w.MagSize*2;
            bot.Points=UpgradePriceAtLevel(w,0)+w.AmmoCost;
            bool lane=false;
            for(int i=0;i<16;i++){
                double a=i*Math.PI/8;
                double x=buy.X+2.6*Math.Cos(a),y=buy.Y+2.6*Math.Sin(a);
                if(!WalkableCell((int)x,(int)y) || IsBlocked(x,y,PlayerBodyRadius,true) ||
                   !HasLineOfSight(x,y,buy.X,buy.Y))continue;
                bot.X=x;bot.Y=y;lane=true;break;
            }
            RequireShooter(lane,"no approach lane");
            for(int i=0;i<480 && bot.HordeLevel==0;i++){
                combatTime+=1.0/60;
                UpdateHordeBotPlan(bot,0,1.0/60);
            }
            RequireShooter(bot.HordeLevel==1 && bot.Points==w.AmmoCost,"bot did not navigate to supply point "+content.MapId);
            bot.HordeLevel=0;
            bot.X=buy.X;bot.Y=buy.Y;bot.WeaponIndex=buy.Weapon;
            bot.MagazineAmmo=w.MagSize;bot.ReserveAmmo=w.MagSize*2;
            bot.ReloadTimer=0;bot.Score=1234;bot.Points=1000000;
            int before=points,level=w.DamageUpgradeLevel;
            for(int i=0;i<10;i++)
            {
                int expected=bot.Points-UpgradePriceAtLevel(w,i);
                PlanHordeMove(bot,0,w);
                RequireShooter(bot.HordeLevel==i+1 && bot.Points==expected,"bot upgrade cost "+i);
            }
            int balance=bot.Points;
            PlanHordeMove(bot,0,w);
            RequireShooter(bot.HordeLevel==10 && balance==bot.Points,"bot exceeded cap");
            bot.ReserveAmmo=0;
            PlanHordeMove(bot,0,w);
            RequireShooter(bot.ReserveAmmo==2*w.MagSize && bot.Points==balance-w.AmmoCost,"bot refill");
            RequireShooter(bot.Score==1234 && points==before && w.DamageUpgradeLevel==level,"shared progression leak");
            bot.Points=0;
            PlanHordeMove(bot,0,w);
            double gx=bot.HordeGoalX,gy=bot.HordeGoalY;
            playerX+=5;playerY-=4;playerAngle+=1;
            PlanHordeMove(bot,0,w);
            RequireShooter(bot.HordeGoalX==gx && bot.HordeGoalY==gy,"horde patrol follows human");
            Console.WriteLine(content.MapId+" horde patrol, upgrade cap, resupply and isolation PASS");
        }

        private void CheckBoxArmory()
        {
            RequireShooter(weapons.Length == 23, "unexpected mystery pool");
            foreach (var buy in content.WallBuys) RequireShooter(buy.Weapon >= 0 && buy.Weapon < 6, "box-only wall buy");
            playerX = content.MysteryBox.X; playerY = content.MysteryBox.Y;
            points = content.MysteryBox.Cost;
            Interact();
            RequireShooter(mysteryBoxCooldown > 0 && points == 0, "box interact/cost");
            int previous = weaponIndex;
            points = content.MysteryBox.Cost;
            Interact();
            RequireShooter(points == content.MysteryBox.Cost && weaponIndex == previous, "box cooldown");
            for (int i = 6; i < weapons.Length; ++i)
            {
                var entry = MultiplayerArmory.Entries[i-6];
                AwardBoxWeapon(i);
                RequireShooter(weaponIndex == i && weapons[i].Owned && weapons[i].Id == entry.Id &&
                    ammo == entry.Magazine && reserve >= entry.Reserve, "wrong mystery result " + entry.Id);
                weapons[i].Reserve += 40;
                SwitchOwnedWeapon(1);
                RequireShooter(weaponIndex != i, "cannot cycle box item");
                AwardBoxWeapon(i);
                RequireShooter(reserve >= entry.Reserve + 40, "duplicate reduced reserve");
            }
            Console.WriteLine(content.MapId + " mystery box: cost, cooldown, 17 additions, duplicates and weapon cycling PASS");
        }

        private void CheckLiteSprintReload()
        {
            Weapon w=weapons[weaponIndex];w.Ammo=1;w.Reserve=18;
            adsHeld=true;adsAmount=1; StartReload();
            keys.Add(profile.BindingFor("sprint"));keys.Add(profile.BindingFor("moveForward"));
            UpdatePlayer(1.0/60);
            RequireShooter(playerSprinting && !adsHeld && adsAmount<1 && reloadTimer==0 && w.Ammo==1 && w.Reserve==18,"Sprint did not cancel cleanly");
            keys.Clear();UpdatePlayer(1.0/60);
            StartReload();FireWeapon(false);
            RequireShooter(reloadTimer>0 && w.Ammo==1,"Held fire cancelled reload");
            fireCooldown=0;FireWeapon();
            RequireShooter(reloadTimer==0 && w.Ammo==0 && w.Reserve==18,"Fire interrupt changed reserve");
            StartReload();FireWeapon();
            RequireShooter(reloadTimer>0 && w.Ammo==0,"Empty fire cancelled reload");
            AdvanceReload(reloadDuration*(ReloadAmmoCommitProgress(weaponIndex)+0.01));
            int loaded=w.Ammo;
            keys.Add(profile.BindingFor("sprint"));keys.Add(profile.BindingFor("moveForward"));
            UpdatePlayer(1.0/60);AdvanceReload(5);
            RequireShooter(loaded>0 && w.Ammo==loaded && w.Reserve==18-loaded && reloadTimer==0,"Late cancel changed committed rounds");
            keys.Clear();
            stamina=1.9;
            keys.Add(profile.BindingFor("sprint"));keys.Add(profile.BindingFor("moveForward"));
            for(int i=0;i<40;i++){UpdatePlayer(1.0/60);RequireShooter(!playerSprinting,"sprint pulsed while exhausted");}
            for(int i=0;i<22;i++) UpdatePlayer(1.0/60);
            RequireShooter(playerSprinting,"sprint failed to resume after recovery");
            keys.Clear();stamina=100;
            UpdatePlayer(1.0/60);
            Console.WriteLine("Sprint ADS / early and late reload cancellation PASS: "+content.MapId);
        }
    }
}
