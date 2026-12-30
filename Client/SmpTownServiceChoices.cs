using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;

namespace DeadSignalNative
{
    internal sealed class SmpAmmoServiceChoice
    {
        internal string Id,Label,Ammo,Output;
        internal int Cost;
        internal static List<SmpAmmoServiceChoice> Parse(Dictionary<string,object> service)
        {
            var result=new List<SmpAmmoServiceChoice>();
            object raw;
            if(service==null || !service.TryGetValue("variants",out raw) || !(raw is IEnumerable)) return result;
            foreach(object value in (IEnumerable)raw) {
                var item=value as Dictionary<string,object>;
                if(item==null || !item.ContainsKey("serviceId") || result.Count>=16) continue;
                Func<string,string> str=key=>item.ContainsKey(key)?Convert.ToString(item[key]):"";
                int cost=0;
                if(item.ContainsKey("scorePointCost")) int.TryParse(Convert.ToString(item["scorePointCost"]),out cost);
                result.Add(new SmpAmmoServiceChoice { Id=str("serviceId"),Label=str("label"),Ammo=str("ammoItemId"),
                    Output=str("outputSummary"),Cost=Math.Max(0,cost) });
            }
            return result;
        }
    }

    internal sealed partial class GameForm
    {
        private readonly List<SmpAmmoServiceChoice> smpServiceChoices=new List<SmpAmmoServiceChoice>();
        private int smpServiceChoiceIndex;
        private SmpAmmoServiceChoice SelectedSmpServiceChoice()
        { return smpServiceChoices.Count==0?null:smpServiceChoices[Math.Max(0,Math.Min(smpServiceChoices.Count-1,smpServiceChoiceIndex))]; }
        private void PrepareSmpServiceDialogue(NativeSmpDialogue dialogue)
        {
            smpServiceChoices.Clear(); smpServiceChoiceIndex=0;
            if(dialogue==null || explorationSmpEntities==null) return;
            NativeSmpEntity entity=explorationSmpEntities.Find(e=>e.Id==dialogue.EntityId);
            if(entity==null) return;
            smpServiceChoices.AddRange(entity.ServiceChoices);
            NativeSmpInventoryItem equipped=SmpEquippedItem();
            string ammo=equipped==null || equipped.Weapon==null?"":equipped.Weapon.Ammo;
            int match=smpServiceChoices.FindIndex(c=>c.Ammo==ammo);
            if(match>=0) smpServiceChoiceIndex=match;
            SelectSmpServiceChoice(0);
        }
        private void SelectSmpServiceChoice(int delta)
        {
            if(explorationSmpDialogue==null || smpServiceChoices.Count==0) return;
            smpServiceChoiceIndex=(smpServiceChoiceIndex+delta+smpServiceChoices.Count)%smpServiceChoices.Count;
            SmpAmmoServiceChoice choice=SelectedSmpServiceChoice();
            explorationSmpDialogue.ServiceId=choice.Id; explorationSmpDialogue.ServiceLabel=choice.Label;
            explorationSmpDialogueTimer=60;
        }
        private string SmpMatchingServiceId(NativeSmpEntity entity)
        {
            NativeSmpInventoryItem equipped=SmpEquippedItem();
            string ammo=equipped==null || equipped.Weapon==null?"":equipped.Weapon.Ammo;
            SmpAmmoServiceChoice choice=entity.ServiceChoices.Find(c=>c.Ammo==ammo);
            return choice==null?entity.ServiceId:choice.Id;
        }
        private Rectangle SmpDialoguePanelBounds()
        {
            int w=Math.Min(620,RenderWidth-32),h=smpServiceChoices.Count>0?224:164;
            return new Rectangle((RenderWidth-w)/2,Math.Max(8,RenderHeight-h-92),w,h);
        }
        private Rectangle SmpServiceChoiceButton(Rectangle panel,int button)
        {
            int left=panel.Left+18,y=panel.Top+156,width=panel.Width-36;
            return button==0?new Rectangle(left,y,34,28):button==2?new Rectangle(left+width-34,y,34,28):
                new Rectangle(left+42,y,width-84,28);
        }
        private void DrawSmpServiceChoices(Graphics g,Rectangle panel)
        {
            SmpAmmoServiceChoice choice=SelectedSmpServiceChoice();
            if(choice==null) return;
            DrawClippedText(g,choice.Label+" ("+(smpServiceChoiceIndex+1)+" / "+smpServiceChoices.Count+")",drawCache.Font(9f,System.Drawing.FontStyle.Bold),
                drawCache.Brush(HtmlText()),new RectangleF(panel.Left+18,panel.Top+132,panel.Width-36,18),StringAlignment.Center);
            for(int button=0;button<3;button++) {
                Rectangle box=SmpServiceChoiceButton(panel,button);
                g.FillRectangle(drawCache.Brush(button==1?Color.FromArgb(55,83,70):Color.FromArgb(34,42,43)),box);
                g.DrawRectangle(drawCache.Pen(HtmlGold(),1),box);
                string label=button==0?"<":button==2?">":explorationSmpTownServicePending?"Buying...":choice.Cost+" Score Points - "+choice.Output;
                DrawClippedText(g,label,drawCache.Font(8f,System.Drawing.FontStyle.Bold),drawCache.Brush(HtmlText()),box,StringAlignment.Center);
            }
        }
        private bool HandleSmpServiceDialogueClick(Point location)
        {
            if(smpServiceChoices.Count==0) return false;
            Point point;
            if(!TryRenderPoint(location,out point)) return false;
            Rectangle panel=SmpDialoguePanelBounds();
            for(int button=0;button<3;button++) if(SmpServiceChoiceButton(panel,button).Contains(point)) {
                if(button==1) UseExplorationSmpTownService(); else SelectSmpServiceChoice(button==0?-1:1);
                return true;
            }
            return panel.Contains(point);
        }
        private void RunSmpServiceChoiceChecks(string output,string edition)
        {
            var entities=explorationSmpEntities;
            var dialogue=explorationSmpDialogue;
            var choices=new List<SmpAmmoServiceChoice>(smpServiceChoices);
            int selected=smpServiceChoiceIndex,width=activeRenderWidth,height=activeRenderHeight;
            double timer=explorationSmpDialogueTimer;
            double health=playerHp;
            NativeSmpInventory inventory=explorationSmpInventory;
            string weapon=smpEquippedWeapon;
            try {
                playerHp=100;
                var service=new Dictionary<string,object> { { "variants",new object[] {
                    new Dictionary<string,object> { {"serviceId","gunsmith_ammo_pack"},{"label","AK47 Ammunition Pack"},{"ammoItemId","ammo_ak47_rounds"},{"scorePointCost",120},{"outputSummary","90 AK47 Rounds, 1 Tool Parts"} },
                    new Dictionary<string,object> { {"serviceId","gunsmith_smg_pack"},{"label","SMG Ammunition Pack"},{"ammoItemId","ammo_smg_rounds"},{"scorePointCost",120},{"outputSummary","120 SMG Rounds, 1 Tool Parts"} }
                } } };
                var entity=new NativeSmpEntity { Id="fixture_gunsmith",Kind="npc",Role="gunsmith",ServiceId="gunsmith_ammo_pack",
                    ServiceChoices=SmpAmmoServiceChoice.Parse(service) };
                explorationSmpEntities=new List<NativeSmpEntity> { entity };
                explorationSmpInventory=new NativeSmpInventory();
                explorationSmpInventory.Items.Add(new NativeSmpInventoryItem { ItemId="weapon_smg",Quantity=1,Weapon=new SmpWeaponSnapshot { Ammo="ammo_smg_rounds" } });
                smpEquippedWeapon="weapon_smg";
                explorationSmpDialogue=new NativeSmpDialogue { EntityId=entity.Id,Name="Village Gunsmith",Role="gunsmith",Line="Choose ammunition for your weapon.",TimeLabel="12:00",Schedule="working",ServiceId=entity.ServiceId };
                PrepareSmpServiceDialogue(explorationSmpDialogue);
                if(SmpMatchingServiceId(entity)!="gunsmith_smg_pack" || explorationSmpDialogue.ServiceId!="gunsmith_smg_pack")
                    throw new Exception("SMP gunsmith did not select the equipped caliber.");
                keys.Remove(System.Windows.Forms.Keys.Left);
                OnKeyDown(this,new System.Windows.Forms.KeyEventArgs(System.Windows.Forms.Keys.Left));
                OnKeyUp(this,new System.Windows.Forms.KeyEventArgs(System.Windows.Forms.Keys.Left));
                if(explorationSmpDialogue.ServiceId!="gunsmith_ammo_pack") throw new Exception("SMP dialogue keyboard caliber selection failed.");
                SelectSmpServiceChoice(-1);
                if(explorationSmpDialogue.ServiceId!="gunsmith_smg_pack") throw new Exception("SMP caliber selection did not wrap.");
                foreach(int w in new[] {640,1280}) {
                    activeRenderWidth=w; activeRenderHeight=w==640?360:720;
                    Rectangle panel=SmpDialoguePanelBounds();
                    for(int i=0;i<3;i++) if(!panel.Contains(SmpServiceChoiceButton(panel,i))) throw new Exception("SMP caliber mouse targets left the panel.");
                    using(var bitmap=new Bitmap(activeRenderWidth,activeRenderHeight)) {
                        using(var g=Graphics.FromImage(bitmap)) { g.Clear(Color.FromArgb(38,49,43)); DrawExplorationSmpDialoguePanel(g); }
                        bitmap.Save(System.IO.Path.Combine(output,"smp_gunsmith_"+edition+"_"+w+".png"));
                    }
                }
            } finally {
                explorationSmpEntities=entities; explorationSmpDialogue=dialogue; explorationSmpDialogueTimer=timer;
                smpServiceChoices.Clear(); smpServiceChoices.AddRange(choices); smpServiceChoiceIndex=selected;
                activeRenderWidth=width;activeRenderHeight=height; explorationSmpInventory=inventory;smpEquippedWeapon=weapon;
                playerHp=health;
            }
            Console.WriteLine("SMP gunsmith: parsed prices/calibers, equipped default, actual keyboard cycling, wrap and 640/1280 mouse-target layouts PASS");
        }
    }
}
