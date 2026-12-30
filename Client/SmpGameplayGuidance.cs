using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace DeadSignalNative
{
    internal enum SmpUseGestureAction { None, Use, Reload }

    internal sealed class SmpUseGesture
    {
        private bool armed, consumed;
        private double elapsed;
        internal void Reset() { armed=consumed=false; elapsed=0; }
        internal SmpUseGestureAction Advance(bool down, bool pressed, double dt)
        {
            if (pressed) { armed=true; consumed=false; elapsed=0; }
            if (!armed) return SmpUseGestureAction.None;
            if (down) {
                elapsed+=Math.Max(0,dt);
                if (elapsed>=.35 && !consumed) { consumed=true; return SmpUseGestureAction.Reload; }
                return SmpUseGestureAction.None;
            }
            bool tap=!consumed;
            Reset();
            return tap ? SmpUseGestureAction.Use : SmpUseGestureAction.None;
        }
        internal static void SelfTest()
        {
            var gesture=new SmpUseGesture();
            if (gesture.Advance(true,true,.1)!=SmpUseGestureAction.None || gesture.Advance(false,false,.1)!=SmpUseGestureAction.Use)
                throw new Exception("SMP controller tap did not use exactly on release.");
            if (gesture.Advance(true,true,.2)!=SmpUseGestureAction.None || gesture.Advance(true,false,.2)!=SmpUseGestureAction.Reload ||
                gesture.Advance(true,false,1)!=SmpUseGestureAction.None || gesture.Advance(false,false,.1)!=SmpUseGestureAction.None)
                throw new Exception("SMP controller hold repeated or also used an object.");
            gesture.Advance(true,true,.2); gesture.Reset();
            if (gesture.Advance(false,false,1)!=SmpUseGestureAction.None) throw new Exception("SMP overlay release triggered interaction.");
            Console.WriteLine("SMP controller: tap use, hold reload, no duplicate or overlay-release actions PASS");
        }
    }

    internal static class SmpInteractionTarget
    {
        internal static NativeSmpEntity Pick(IEnumerable<NativeSmpEntity> entities, Func<int,int,int,int> block,
            double x, double y, double z, double yaw, double pitch)
        {
            if (entities == null) return null;
            double vx = Math.Cos(yaw)*Math.Cos(pitch), vy = Math.Sin(pitch), vz = Math.Sin(yaw)*Math.Cos(pitch);
            NativeSmpEntity best = null;
            double bestScore = double.MaxValue;
            foreach (NativeSmpEntity e in entities)
            {
                if (e == null || e.IsEnemy || e.IsPlayer || !(e.IsNpc || e.IsStructure || e.IsQuestBoard ||
                    e.IsTownCivic || e.IsLootContainer || e.IsRelic || e.IsDepthGate || e.IsCraftingStation)) continue;
                double dx=e.WorldX-x, dy=e.WorldY+(e.IsNpc ? .85 : .35)-(y+.35), dz=e.WorldZ-z;
                double distance=Math.Sqrt(dx*dx+dy*dy+dz*dz), along=dx*vx+dy*vy+dz*vz;
                double radius=e.IsNpc ? .7 : .85, miss=Math.Max(0,distance*distance-along*along);
                if (along <= .05 || distance > (e.IsNpc ? 4 : 6) || miss > radius*radius) continue;
                double score=miss/(radius*radius)*2+distance*.1;
                if (score >= bestScore) continue;
                bool visible=true;
                // Stop at the target's envelope: a placed station's own voxel is not an intervening wall.
                for (double t=.2; t<along-radius; t+=.2)
                    if (block((int)Math.Floor(x+vx*t),(int)Math.Floor(y+.35+vy*t),(int)Math.Floor(z+vz*t)) != 0)
                    { visible=false; break; }
                if (visible) { best=e; bestScore=score; }
            }
            return best;
        }

        internal static void SelfTest()
        {
            var front=new NativeSmpEntity { Id="crate", Kind="loot_container", X=3,Y=1,Z=0 };
            var behind=new NativeSmpEntity { Id="npc", Kind="npc", X=-1,Y=0,Z=0 };
            Func<int,int,int,int> air=(x,y,z)=>0;
            if (Pick(new[] { behind,front },air,0,1,0,0,0)!=front) throw new Exception("SMP interaction preferred NPC behind player.");
            var farther=new NativeSmpEntity { Id="board",Kind="quest_board",X=9,Y=1,Z=0 };
            if (Pick(new[] { farther,front },air,0,1,0,0,0)!=front) throw new Exception("SMP interaction selected out-of-reach category.");
            if (Pick(new[] { front },(x,y,z)=>x==1?3:0,0,1,0,0,0)!=null) throw new Exception("SMP interaction crossed a solid wall.");
            if (Pick(new[] { front },air,0,1,0,Math.PI,0)!=null) throw new Exception("SMP interaction reached behind camera.");
            Console.WriteLine("SMP interactions: crosshair target, reach, occlusion and category independence PASS");
        }
    }

    internal sealed partial class GameForm
    {
        private NativeSmpEntity smpInteractionTarget;
        private readonly SmpUseGesture smpUseGesture=new SmpUseGesture();
        private void ResetSmpUseGesture() { smpUseGesture.Reset(); }

        private string SmpReloadHint() { return ControllerUsable() ? "Hold X" : KeyLabel(profile.BindingFor("reload")); }
        private string SmpMaintenanceHint() { return ControllerUsable() ? "Hold X" : "J"; }

        private void UseSmpFocusedInteraction()
        {
            UpdateExplorationSmpNearbyEntities();
            if (explorationSmpNearestNpc != null && explorationSmpNearestNpc.IsBlueprint) ReadExplorationSmpBlueprintCache();
            else if (explorationSmpNearestNpc != null) TalkExplorationSmpNpc();
            else if (explorationSmpNearestQuestBoard != null) UseExplorationSmpQuestBoard();
            else if (explorationSmpNearestTownCivic != null) UseExplorationSmpTownCivic();
            else if (explorationSmpNearestLootContainer != null) OpenExplorationSmpLootContainer();
            else if (explorationSmpNearestRelic != null) ClaimExplorationSmpRelic();
            else if (explorationSmpNearestDepthGate != null) UseExplorationSmpDepthGate();
            else if (explorationSmpNearestCraftingStation != null) UseExplorationSmpCraftingStation();
            else if (explorationSmpNearestStructure != null) InspectExplorationSmpStructure();
            else if (explorationSmpTargetHarvestNode != null) HarvestExplorationSmpTargetNode();
            else if (explorationSmpTargetProspectSample != null) StudyExplorationSmpProspectSample();
            else if (explorationSmpTargetAttributeShrine != null) StudyExplorationSmpAttributeShrine();
            else if (explorationSmpTargetSurveyMarker != null) StudyExplorationSmpSurveyMarker();
            else if (UseExplorationSmpPlacedUtility()) { }
            else if (explorationSmpCombatMode) ReloadSmpWeapon();
            else MaintainExplorationSmpKit();
        }

        private void UpdateSmpUseController(double dt)
        {
            SmpUseGestureAction action=smpUseGesture.Advance(ControllerButtonDown(NativeXInput.X),ControllerButtonPressed(NativeXInput.X),dt);
            if (action==SmpUseGestureAction.Use) UseSmpFocusedInteraction();
            if (action==SmpUseGestureAction.Reload) { if (explorationSmpCombatMode) ReloadSmpWeapon(); else MaintainExplorationSmpKit(); }
        }

        private string SmpAmmoRecipeId(string ammo)
        {
            switch(ammo) {
                case "ammo_pistol_rounds": return "craft_pistol_ammo";
                case "ammo_shotgun_shells": return "craft_shotgun_ammo";
                case "ammo_smg_rounds": return "craft_smg_ammo";
                case "ammo_rifle_rounds": return "craft_rifle_ammo";
                case "ammo_ak47_rounds": return "craft_ak47_ammo";
                case "ammo_plasma_cell": return "craft_plasma_cells";
                case "ammo_energy_cell": return "craft_energy_cells";
                case "ammo_battle_rifle_rounds": return "craft_battle_rifle_ammo";
                default: return "";
            }
        }

        private string SmpSurvivalHint()
        {
            NativeSmpInventoryItem item=SmpEquippedItem();
            string pack=ControllerUsable() ? "D-pad Up" : "I";
            if (explorationSmpHealth <= explorationSmpMaxHealth*.2)
                return (ControllerUsable() ? "D-pad Down" : "K")+" - Use a Field Dressing; "+pack+" - Inventory";
            if (!explorationSmpCombatMode || item==null || item.Weapon==null) return "";
            if (item.Jammed) return "Jammed: "+SmpMaintenanceHint()+" to clear. No materials required.";
            if (item.MaxDurability>0 && item.Durability <= item.MaxDurability*.15)
                return "Condition "+item.Durability+"/"+item.MaxDurability+": "+SmpMaintenanceHint()+" to repair. Need Tool Parts + Oil or Scrap.";
            SmpWeaponSnapshot w=item.Weapon;
            if (w.Capacity<=0 || w.Reserve>Math.Max(30,w.Capacity*2)) return "";
            NativeSmpCraftingRecipe recipe=explorationSmpCrafting==null ? null : explorationSmpCrafting.Recipes.Find(r=>r.RecipeId==SmpAmmoRecipeId(w.Ammo));
            string stationType=recipe==null ? "ammo_press" : recipe.StationType;
            NativeSmpEntity station=null;
            double nearest=double.MaxValue;
            if (explorationSmpEntities!=null) foreach (NativeSmpEntity e in explorationSmpEntities) {
                if (!e.IsCraftingStation || e.StationType!=stationType) continue;
                double d=Math.Sqrt(Math.Pow(e.WorldX-explorationSmpX,2)+Math.Pow(e.WorldZ-explorationSmpZ,2));
                if (d<nearest) { station=e; nearest=d; }
            }
            string materials=recipe==null ? "Raw Iron + Coal" : recipe.InputSummary;
            string source=station==null ? "Find the Field Camp press or a gunsmith" :
                station.Name+" "+(int)Math.Round(nearest)+"m "+ExplorationSmpCompassDirection(station.WorldX-explorationSmpX,station.WorldZ-explorationSmpZ);
            return "Low ammo: "+source+". "+pack+" - Recipes: "+materials+".";
        }

        private void DrawSmpContextPrompt(Graphics g)
        {
            if (paused || fullMapOpen || explorationSmpWorldMapOpen || explorationSmpCodexOpen || IsExplorationSmpDialogueVisible()) return;
            NativeSmpEntity target=smpInteractionTarget;
            string action=target==null ? "" : FirstNonEmpty(target.Prompt,target.IsNpc?"Talk to "+target.Name:target.Name);
            if (target==null && explorationSmpTargetHarvestNode!=null) action="Gather "+explorationSmpTargetHarvestNode.Label;
            if (target==null && action.Length==0 && explorationSmpHasTarget && SmpIsUtilityBlock(explorationSmpTargetBlockId)) action="Use placed station";
            string use=ControllerUsable() ? "Tap X" : KeyLabel(profile.BindingFor("interact"));
            if (action.Length>0) action=use+" - "+action;
            string hint=SmpSurvivalHint();
            int size=Math.Min(60,(RenderWidth-32)/9), y=RenderHeight-size-108;
            int width=Math.Min(RenderWidth-32,760), left=(RenderWidth-width)/2;
            if (action.Length>0 && smpMining.Progress<=0 && !smpEditPending) {
                g.FillRectangle(drawCache.Brush(Color.FromArgb(210,12,20,24)),left,y,width,22);
                DrawClippedText(g,action,drawCache.Font(9f,FontStyle.Bold),drawCache.Brush(HtmlText()),new RectangleF(left+8,y+2,width-16,18),StringAlignment.Center);
            }
            if (hint.Length>0) {
                int h=RenderWidth<800?42:34;
                g.FillRectangle(drawCache.Brush(Color.FromArgb(225,24,20,11)),left,y-h-3,width,h);
                using (var format=new StringFormat { Alignment=StringAlignment.Center, LineAlignment=StringAlignment.Center, Trimming=StringTrimming.EllipsisWord })
                    g.DrawString(hint,drawCache.Font(8f,FontStyle.Bold),drawCache.Brush(HtmlGold()),new RectangleF(left+8,y-h-2,width-16,h-2),format);
            }
        }

        private void RunSmpGuidanceVisualChecks(string output, string edition)
        {
            NativeSmpInventory savedInventory=explorationSmpInventory;
            NativeSmpEntity savedTarget=smpInteractionTarget;
            int oldWidth=activeRenderWidth,oldHeight=activeRenderHeight;
            bool combat=explorationSmpCombatMode;
            string equipped=smpEquippedWeapon;
            try {
                explorationSmpInventory=new NativeSmpInventory();
                var weapon=new NativeSmpInventoryItem { ItemId="weapon_ak47",Label="AK47",Quantity=1,Durability=700,MaxDurability=1200,
                    Weapon=new SmpWeaponSnapshot { Magazine=12,Capacity=30,Reserve=24,Ammo="ammo_ak47_rounds" } };
                explorationSmpInventory.Items.Add(weapon);
                smpEquippedWeapon=weapon.ItemId; explorationSmpCombatMode=true;
                smpInteractionTarget=new NativeSmpEntity { Kind="crafting_station",Name="Field Ammunition Press",Prompt="Use Field Ammunition Press" };
                foreach (int width in new[] { 640,1280 }) {
                    activeRenderWidth=width; activeRenderHeight=width==640?360:720;
                    foreach (string state in new[] { "low_ammo","jam","broken" }) {
                        weapon.Jammed=state=="jam"; weapon.Durability=state=="broken"?0:700;
                        string hint=SmpSurvivalHint();
                        if (hint.Length==0 || (state=="jam" && !hint.Contains("clear")) || (state=="broken" && !hint.Contains("repair")))
                            throw new Exception("SMP survival guidance omitted "+state);
                        using (var bitmap=new Bitmap(activeRenderWidth,activeRenderHeight)) {
                            using (var g=Graphics.FromImage(bitmap)) {
                                g.Clear(Color.FromArgb(38,49,43)); DrawSmpHotbar(g); DrawSmpContextPrompt(g);
                            }
                            bitmap.Save(System.IO.Path.Combine(output,"smp_guidance_"+edition+"_"+width+"_"+state+".png"));
                        }
                    }
                }
            } finally {
                explorationSmpInventory=savedInventory; smpInteractionTarget=savedTarget;
                activeRenderWidth=oldWidth;activeRenderHeight=oldHeight;
                explorationSmpCombatMode=combat; smpEquippedWeapon=equipped;
            }
            Console.WriteLine("SMP guidance: low-ammo/jammed/broken recovery states and 640/1280 HUD captures PASS");
        }
    }
}
