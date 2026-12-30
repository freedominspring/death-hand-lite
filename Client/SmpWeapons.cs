using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace DeadSignalNative
{
    internal sealed class SmpWeaponSnapshot
    {
        internal int Magazine, Capacity, Reserve, ReloadMs, IntervalMs;
        internal long Sequence, Received;
        internal double ReloadRemaining;
        internal string Ammo = "";
        internal bool Reloading;
        internal double Remaining { get { return Math.Max(0, ReloadRemaining - (Stopwatch.GetTimestamp()-Received)/(double)Stopwatch.Frequency); } }
        internal static SmpWeaponSnapshot Parse(Dictionary<string, object> item)
        {
            object value;
            if (!item.TryGetValue("weaponState", out value)) return null;
            var data = value as Dictionary<string, object>;
            if (data == null) return null;
            Func<string,long> number = key => data.ContainsKey(key) && data[key] != null ? Convert.ToInt64(data[key], CultureInfo.InvariantCulture) : 0;
            return new SmpWeaponSnapshot { Magazine=(int)number("magazine"), Capacity=(int)number("capacity"), Reserve=(int)number("reserve"),
                ReloadMs=(int)number("reloadMs"), IntervalMs=(int)number("intervalMs"), Sequence=number("sequence"),
                Reloading=number("reloadUntil")>0, ReloadRemaining=number("reloadRemainingMs")/1000.0, Received=Stopwatch.GetTimestamp(),
                Ammo=data.ContainsKey("ammoItemId") ? Convert.ToString(data["ammoItemId"]) : "" };
        }
    }

    internal sealed partial class GameForm
    {
        private string smpEquippedWeapon = "weapon_ak47";
        private bool smpWeaponPending, smpAimHeld, smpAimMouseHeld;
        private string smpReloadRequestedWeapon = "";
        private double smpAds, smpWeaponRetry, smpMuzzle;
        private static bool SmpIsWeapon(string id)
        {
            return SmpFirearmSpriteColumn(id)>=0 || id=="weapon_sword" || id=="weapon_energy_sword" ||
                id=="weapon_frontier_battle_rifle" || id=="weapon_plasma_rifle";
        }
        private static int SmpFirearmSpriteColumn(string id)
        {
            switch(id) {
                case "weapon_pistol": return 0;
                case "weapon_shotgun": return 1;
                case "weapon_smg": return 2;
                case "weapon_rifle": return 3;
                case "weapon_ak47": return 4;
                default: return -1;
            }
        }
        private string SmpWeaponFireSound()
        {
            switch(smpEquippedWeapon) {
                case "weapon_pistol": return "pistol";
                case "weapon_shotgun": return "shotgun";
                case "weapon_smg": return "smg";
                case "weapon_sword":
                case "weapon_energy_sword": return "melee";
                case "weapon_plasma_rifle": return "zap";
                default: return "rifle";
            }
        }
        private NativeSmpInventoryItem SmpEquippedItem()
        {
            return explorationSmpInventory==null ? null : explorationSmpInventory.Find(smpEquippedWeapon);
        }
        private void EquipSmpWeapon(string id)
        {
            if(!SmpIsWeapon(id) || !SmpInventoryHasUsableItem(id)) { SetMessage("Weapon unavailable or broken.",1); return; }
            smpFireInputs.DiscardPending();
            smpReloadRequestedWeapon="";
            smpEquippedWeapon=id; smpAimHeld=false; smpAimMouseHeld=false; smpAds=0;
            SelectSmpHotbar(0); CloseExplorationSmpCodex();
            messageTimer=0;
        }
        private void SmpAimPressed()
        {
            if(!explorationSmpCombatMode) { PlaceExplorationSmpTargetBlock(); return; }
            smpAimHeld=profile.AimMode=="hold" || !smpAimHeld;
        }
        private void ResetSmpWeapons()
        {
            smpFireInputs.Reset(); smpActionBatchEnabled=false; smpWeaponPredictionStopped=false; smpPendingWeaponAction="";
            smpWeaponRequestGeneration=explorationSmpRequests.Generation;
            smpEquippedWeapon="weapon_ak47"; smpWeaponPending=false;
            smpReloadRequestedWeapon="";
            explorationSmpTownServicePending=false;
            smpAimHeld=false; smpAimMouseHeld=false; smpAds=0; smpWeaponRetry=0; smpMuzzle=0;
        }
        private void UpdateSmpWeapons(double dt, bool acceptsInput)
        {
            UpdateSmpNetworkActions(acceptsInput);
            smpWeaponRetry=Math.Max(0,smpWeaponRetry-dt); smpMuzzle=Math.Max(0,smpMuzzle-dt);
            NativeSmpInventoryItem item=SmpEquippedItem();
            SmpWeaponSnapshot w=item==null ? null : item.Weapon;
            if(!acceptsInput || !explorationSmpCombatMode) { smpAimHeld=false; smpAimMouseHeld=false; smpReloadRequestedWeapon=""; }
            else if(profile.AimMode=="hold") smpAimHeld=smpAimMouseHeld || KeyboardActionDown("aim") || (ControllerUsable() && controllerState.LeftTrigger>0.18);
            double target=acceptsInput && explorationSmpCombatMode && smpAimHeld && !SmpQuickMeleeActive && w!=null && w.Capacity>0 && !w.Reloading ? 1 : 0;
            smpAds+=(target-smpAds)*Math.Min(1,dt*14);
            if(!string.IsNullOrEmpty(smpReloadRequestedWeapon)) {
                if(item==null || item.ItemId!=smpReloadRequestedWeapon || w==null || w.Reloading || item.Jammed ||
                    item.Quantity<=0 || item.Durability<=0 || explorationSmpHealth<=0 || w.Reserve<=0 ||
                    (w.Magazine==w.Capacity && !smpWeaponPending))
                    smpReloadRequestedWeapon="";
                else if(!smpWeaponPending && smpWeaponRetry<=0) SubmitSmpWeapon("reload");
            }
            if(acceptsInput && w!=null && w.Reloading && w.Remaining<=0 && smpWeaponRetry<=0)
                SubmitSmpWeapon("complete");
        }
        private void ReloadSmpWeapon()
        {
            if(!IsExplorationSmp() || paused || gameOver || !explorationSmpCombatMode || explorationSmpHealth<=0) return;
            SyncSmpWeaponRequestGeneration();
            NativeSmpInventoryItem item=SmpEquippedItem();
            if(item!=null && (item.Jammed || item.Durability<=0)) { MaintainExplorationSmpKit(); return; }
            SmpWeaponSnapshot w=item==null ? null : item.Weapon;
            if(w==null || item.Quantity<=0 || w.Capacity<=0 || w.Reloading || w.Reserve<=0 || SmpPredictedMagazine(item)==w.Capacity) return;
            // Keep the button press across the current shot's cooldown/acknowledgement.
            smpReloadRequestedWeapon=item.ItemId;
            smpFireInputs.DiscardPending();
            SubmitSmpWeapon("reload");
        }
        private void SubmitSmpWeapon(string action)
        {
            SyncSmpWeaponRequestGeneration();
            if(!IsExplorationSmp() || paused || gameOver || (smpWeaponPending && action!="fire") || smpWeaponRetry>0 || explorationSmpHealth<=0) return;
            NativeSmpInventoryItem item=SmpEquippedItem();
            SmpWeaponSnapshot w=item==null ? null : item.Weapon;
            if(w==null || item.Quantity<1 || (action!="melee" && item.Durability<=0)) { SetMessage("Equip a usable weapon in Inventory.",1); return; }
            if(action=="fire" && (SmpQuickMeleeActive || !string.IsNullOrEmpty(smpReloadRequestedWeapon))) return;
            if(action=="fire" && (w.Reloading || item.Jammed || (w.Capacity>0 && SmpPredictedMagazine(item)==0))) {
                smpWeaponRetry=0.2;
                return;
            }
            if(action=="reload" && (w.Capacity==0 || w.Reloading || w.Reserve==0 || w.Magazine==w.Capacity)) return;
            string id=item.ItemId, kind=ExplorationSmpCombatActionKind();
            long sequence=w.Sequence+1;
            double yaw=explorationSmpYaw, pitch=ExplorationSmpPitchRadians();
            if(action=="fire") {
                if(!BufferSmpFire(item,yaw,pitch)) { smpWeaponRetry=0.1; return; }
                smpWeaponRetry=Math.Max(0.001,w.IntervalMs/1000.0);
                smpMuzzle=0.07;
                TriggerExplorationSmpHeldAction(kind,0.18);
                if(audio!=null) audio.Play(SmpWeaponFireSound());
                return;
            }
            smpFireInputs.DiscardPending();
            bool queued=QueueExplorationSmpRequest("weapon", delegate(NativeServerClient client) {
                return client.ExplorationSmpAttack("",yaw,pitch,id,action,sequence);
            }, delegate(NativeServerResult result) {
                smpWeaponPending=false; smpPendingWeaponAction="";
                if(result.Ok) {
                    ApplyOnlineResult(result); ApplyExplorationSmpResult(result);
                    if(action=="reload") { smpAimHeld=false; if(audio!=null) audio.Play("reload"); }
                    if((action=="fire" || action=="melee") && !string.IsNullOrWhiteSpace(result.QuickplayMessage) && result.QuickplayMessage!="Miss.")
                        SetMessage(result.QuickplayMessage,1);
                } else {
                    StopSmpWeaponPredictions(); smpWeaponRetry=0.5;
                    SetMessage(result.Error,1.5);
                    explorationSmpFullSyncTimer=0; explorationSmpSyncTimer=0;
                }
            });
            smpWeaponPending=queued;
            smpPendingWeaponAction=queued ? action : "";
            if(queued && action=="reload") smpReloadRequestedWeapon="";
            smpWeaponRetry=queued && action=="melee" ? 0.615 : 0.1;
            if(queued && action=="melee") {
                smpAimHeld=false; smpAimMouseHeld=false; smpAds=0; smpMuzzle=0;
                CancelSmpMining(); TriggerExplorationSmpHeldAction("knife",0.6);
                if(audio!=null) audio.Play("melee");
            }
        }
        private string SmpWeaponLabel(string name)
        {
            NativeSmpInventoryItem item=SmpEquippedItem();
            if(!explorationSmpCombatMode || item==null || item.Weapon==null) return name;
            SmpWeaponSnapshot w=item.Weapon;
            if(item.Durability<=0) return name+" | Broken "+Math.Max(0,item.Durability)+" / "+item.MaxDurability+" | "+SmpMaintenanceHint()+" Repair";
            if(w.Reloading) return name+" | Reloading "+w.Remaining.ToString("F1",CultureInfo.InvariantCulture)+"s";
            if(item.Jammed) return name+" | "+SmpMaintenanceHint()+" Clear jam";
            if(smpReloadRequestedWeapon==item.ItemId) return name+" | Reload queued";
            if(w.Capacity==0) return name;
            int magazine=SmpPredictedMagazine(item);
            if(magazine==0) return name+" | "+(w.Reserve>0 ? SmpReloadHint()+" Reload" : "Out of ammunition");
            return name+" | "+magazine+" / "+w.Reserve;
        }
        private void RunSmpWeaponsLiveCheck()
        {
            EquipSmpWeapon("weapon_ak47");
            NativeSmpInventoryItem item=SmpEquippedItem();
            if(item==null || item.Weapon==null) throw new Exception("Weapon state missing from client inventory");
            int total=explorationSmpInventory.QuantityOf("ammo_ak47_rounds");
            ReloadSmpWeapon();
            var watch=Stopwatch.StartNew();
            while(watch.Elapsed.TotalSeconds<10) {
                explorationSmpRequests.Drain(); UpdateSmpWeapons(0.017,true);
                item=SmpEquippedItem();
                if(item.Weapon.Magazine==30 && !smpWeaponPending) break;
                System.Threading.Thread.Sleep(17);
            }
            if(item.Weapon.Magazine!=30 || explorationSmpInventory.QuantityOf("ammo_ak47_rounds")!=total) throw new Exception("Client reload did not conserve ammo: "+message);
            smpWeaponRetry=0; explorationSmpYaw+=Math.PI; SubmitSmpWeapon("fire");
            watch.Restart();
            while(smpWeaponPending && watch.Elapsed.TotalSeconds<8) { explorationSmpRequests.Drain(); System.Threading.Thread.Sleep(10); }
            if(SmpEquippedItem().Weapon.Magazine!=29 || explorationSmpInventory.QuantityOf("ammo_ak47_rounds")!=total-1)
                throw new Exception("Client gunfire did not consume one round: "+message);
            if(explorationSmpHealth<=0) throw new Exception("Partial weapon reply reset player health");
            long previousSequence=SmpEquippedItem().Weapon.Sequence;
            System.Threading.Thread.Sleep(200); smpWeaponRetry=0; QuickSmpMelee();
            watch.Restart();
            while(smpWeaponPending && watch.Elapsed.TotalSeconds<8) { explorationSmpRequests.Drain(); System.Threading.Thread.Sleep(10); }
            if(SmpEquippedItem().Weapon.Sequence!=previousSequence+1 || SmpEquippedItem().Weapon.Magazine!=29 ||
                explorationSmpInventory.QuantityOf("ammo_ak47_rounds")!=total-1)
                throw new Exception("Quick melee did not preserve ammunition and advance sequence: "+message);
            explorationSmpHeldActionTimer=0;
            Console.WriteLine("SMP actual client: reload/fire/quick knife, server sequence and ammo conservation PASS");
        }

        private void RunSmpWeaponsVisualCheck(string output,string edition)
        {
            SmpHeldWeaponLayout.SelfTest();
            string oldAim=profile.AimMode;
            try {
                foreach(string id in new[]{"weapon_pistol","weapon_shotgun","weapon_smg","weapon_rifle","weapon_ak47","weapon_sword","weapon_energy_sword","weapon_plasma_rifle","weapon_frontier_battle_rifle"}) {
                    NativeSmpInventoryItem item=explorationSmpInventory.Find(id);
                    if(item==null) {item=new NativeSmpInventoryItem{ItemId=id,Label=id,Quantity=1,Durability=100,MaxDurability=100};explorationSmpInventory.Items.Add(item);}
                    item.Weapon=new SmpWeaponSnapshot{Magazine=20,Capacity=id.Contains("sword")?0:30,Reserve=100,ReloadMs=2400,IntervalMs=120,Received=Stopwatch.GetTimestamp()};
                    EquipSmpWeapon(id);
                    if(SmpCombatItemId()!=id) throw new Exception("Weapon selection overridden by inventory ranking");
                }
                EquipSmpWeapon("weapon_ak47"); smpWeaponPending=false;
                profile.AimMode="toggle"; SmpAimPressed(); UpdateSmpWeapons(0.1,true);
                if(smpAds<0.9) throw new Exception("Toggle aim did not engage");
                SmpAimPressed(); UpdateSmpWeapons(0.1,true);
                if(smpAds>0.1) throw new Exception("Toggle aim did not release");
                profile.AimMode="hold"; smpAimMouseHeld=true; UpdateSmpWeapons(0.1,true);
                if(smpAds<0.9) throw new Exception("Hold aim did not engage");
                smpAimMouseHeld=false; UpdateSmpWeapons(0.1,true);
                if(smpAds>0.1) throw new Exception("Hold aim did not release");
                foreach(int w in new[]{640,960}) {
                    activeRenderWidth=w; activeRenderHeight=w*9/16;
                    explorationSmpPitch=-0.45;
                    smpAds=0; double aim=ExplorationSmpPitchRadians();
                    smpAds=1;
                    if(Math.Abs(ExplorationSmpPitchRadians()-aim)>0.005) throw new Exception("ADS moved shot ray away from crosshair");
                    using(Bitmap idle=new Bitmap(w,RenderHeight))
                    using(Bitmap firing=new Bitmap(w,RenderHeight)) {
                        SmpEquippedItem().Weapon.Reloading=false;
                        smpMuzzle=0;
                        using(Graphics g=Graphics.FromImage(idle)) DrawSmpGunPose(g);
                        smpMuzzle=0.07;
                        using(Graphics g=Graphics.FromImage(firing)) DrawSmpGunPose(g);
                        bool visible=false;
                        for(int y=0;y<RenderHeight;y++) for(int x=0;x<w;x++) {
                            Color a=idle.GetPixel(x,y),b=firing.GetPixel(x,y);
                            visible|=a.A>0;
                            if(a.ToArgb()!=b.ToArgb()) throw new Exception("ADS sight shifted under firing recoil");
                        }
                        if(!visible) throw new Exception("ADS weapon invisible");
                        smpMuzzle=0;
                    }
                    for(int pose=0;pose<3;pose++) {
                        smpAds=pose==1?1:0;
                        SmpEquippedItem().Weapon.Reloading=pose==2;
                        SmpEquippedItem().Weapon.ReloadRemaining=pose==2?1.2:0;
                        SmpEquippedItem().Weapon.Received=Stopwatch.GetTimestamp();
                        using(Graphics g=Graphics.FromImage(frame)) {
                            DrawExplorationSmpWorld(g); DrawExplorationSmpHeldItem(g); DrawExplorationSmpHud(g);
                        }
                        using(Bitmap screen=frame.Clone(new Rectangle(0,0,RenderWidth,RenderHeight),frame.PixelFormat))
                            screen.Save(System.IO.Path.Combine(output,"smp_weapon_"+edition+"_"+w+"_"+pose+".png"),System.Drawing.Imaging.ImageFormat.Png);
                    }
                }
                RunSmpHeldWeaponChecks(output, edition);
                Console.WriteLine("SMP weapons: all nine explicit selections, ADS toggle/hold/ray/recoil invariance, hip/aim/reload frames at 640/960 PASS");
            } finally {profile.AimMode=oldAim;activeRenderWidth=BaseRenderWidth;activeRenderHeight=BaseRenderHeight;smpAds=0;}
        }

        private static RectangleF SmpSightRectangle(PointF anchor, Size source, float width, int viewportWidth, int viewportHeight)
        {
            float scale=width/source.Width;
            return new RectangleF(viewportWidth*0.5f-anchor.X*scale,viewportHeight*0.5f-anchor.Y*scale,width,source.Height*scale);
        }

        private bool DrawSmpGunPose(Graphics g)
        {
            if(!explorationSmpCombatMode) return false;
            NativeSmpInventoryItem item=SmpEquippedItem(); if(item==null || item.Weapon==null) return false;
            SmpWeaponSnapshot w=item.Weapon;
            if(w.Capacity==0) return false;
            if(explorationSmpHeldActionTimer>0 && explorationSmpHeldActionKind!="ak" && explorationSmpHeldActionKind!="plasma" && explorationSmpHeldActionKind!="frontier") return false;
            double reload=w.Reloading ? Math.Max(0,Math.Min(1,1-w.Remaining/Math.Max(0.1,w.ReloadMs/1000.0))) : 0;
            float dip=(float)Math.Sin(reload*Math.PI);
            var saved=g.Save();
            try {
                // ADS keeps the sight anchor on the authoritative shot ray during recoil.
                int column=SmpFirearmSpriteColumn(smpEquippedWeapon);
                if(column>=0 && assets.Has("weaponSheet") && content.MapId!="colditz") {
                    Bitmap sheet=assets["weaponSheet"]; int rows=sheet.Height>=1800?6:3;
                    int row=w.Reloading ? (rows==6 ? 2+Math.Min(3,(int)(reload*4)) : 2) : smpMuzzle>0 ? 1 : 0;
                    if(!w.Reloading && smpAds>0.75 && assets.Has("weaponAdsSheet")) {
                        Bitmap ads=assets["weaponAdsSheet"]; int cell=ads.Width/5;
                        WeaponSpriteDef def=content.WeaponSpriteFor(column);
                        Rectangle src=new Rectangle(column*cell+8,(int)def.AdsCrop,cell-16,ads.Height-(int)def.AdsCrop-2);
                        PointF anchor=AdsSightAnchor(ads,src); float size=Math.Min(320,RenderWidth*0.34f);
                        RectangleF destination=SmpSightRectangle(anchor,src.Size,size,RenderWidth,RenderHeight);
                        assets.DrawSmpHeldImage(g,"weaponAdsSheet",src,destination,new Size(RenderWidth,RenderHeight));
                    } else {
                        Rectangle src=assets.FrameSource("weaponSheet",row*5+column,5,rows);
                        RectangleF destination;
                        if(w.Reloading) {
                            // Reload artwork shifts within its cell. Fit the visible pose,
                            // rather than burying it with the ready-frame muzzle anchor.
                            Rectangle visible=assets.WorldFrameBounds(sheet,src);
                            if(!visible.IsEmpty) src=visible;
                            destination=SmpHeldWeaponLayout.Reload(smpEquippedWeapon,src.Size,RenderWidth,RenderHeight);
                        } else destination=SmpHeldWeaponLayout.Hip(smpEquippedWeapon,src.Size,RenderWidth,RenderHeight,
                            1f+(float)Math.Min(.04,smpMuzzle*.5));
                        assets.DrawSmpHeldImage(g,"weaponSheet",src,destination,new Size(RenderWidth,RenderHeight));
                    }
                } else {
                    int frame=smpEquippedWeapon=="weapon_plasma_rifle" ? (smpMuzzle>0?5:4) : (smpMuzzle>0?7:6);
                    Rectangle src=assets.FrameSource("smpAdvancedHeldSheet",frame,4,4);
                    RectangleF destination=SmpHeldWeaponLayout.Hip(smpEquippedWeapon,src.Size,RenderWidth,RenderHeight,1f-dip*.09f);
                    assets.DrawSmpHeldImage(g,"smpAdvancedHeldSheet",src,destination,new Size(RenderWidth,RenderHeight));
                }
            } finally { g.Restore(saved); }
            return true;
        }
    }
}
