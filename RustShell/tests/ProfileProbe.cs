// Test-only .NET Framework adapter. Load the unmodified Windows game twice in
// separate processes, binding its test directory before touching a profile.
using System;
using System.IO;
using System.Reflection;

class ProfileProbe
{
    static int Main(string[] args)
    {
        try
        {
            bool create = args[0] == "create";
            if (!create && args[0] != "check") return 2;
            string root = Path.GetFullPath(args[2]);
            if (!Path.GetFileName(root).StartsWith("lite-rust-profile-") ||
                File.ReadAllText(Path.Combine(root, "DISPOSABLE")) != "Lite.Profile.Test.1") return 3;
            string dir = create ? root : Path.Combine(root, "restart");
            const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
            Type type = Assembly.LoadFrom(args[1]).GetType("DeadSignalNative.Profile", true);
            type.GetField("TestDataDirectory", flags).SetValue(null, dir);
            if ((string)type.GetProperty("DataRoot", flags).GetValue(null, null) != dir) return 4;
            int[] levels = Array.ConvertAll(File.ReadAllLines(args[3]), int.Parse);
            type.GetMethod("ConfigureLeveling").Invoke(null, new object[] { levels.Length, levels });
            for (int seat = 0; seat < 2; seat++)
            {
                string id = seat == 0 ? "rust_one" : "rust_two";
                object p = create ? type.GetMethod("CreateNew").Invoke(null, new object[] { id, "" })
                    : type.GetMethod("LoadById").Invoke(null, new object[] { id });
                if (p == null || (string)type.GetField("ProfileId").GetValue(p) != id) return 5;
                if (create)
                {
                    type.GetField("TotalXp").SetValue(p, levels[1] - 61);
                    type.GetField("BestWave").SetValue(p, 5);
                    type.GetField("GamesPlayed").SetValue(p, 9);
                    type.GetField("CareerKills").SetValue(p, 12);
                    type.GetField("AimMode").SetValue(p, "hold");
                    type.GetField("ReduceMotion").SetValue(p, seat == 0);
                    type.GetField("ReduceScreenShake").SetValue(p, seat == 1);
                    type.GetField("PersistentCorpses").SetValue(p, seat == 0);
                    type.GetField("MobileGameplayHud").SetValue(p, seat == 1);
                    type.GetField("RenderScale").SetValue(p, seat == 0 ? "75" : "67");
                    type.GetField("TextureFiltering").SetValue(p, seat == 0 ? "linear" : "nearest");
                    object progress=type.GetMethod("GetCombatProgress").Invoke(p,new object[]{true});
                    progress.GetType().GetMethod("AddWeaponXp").Invoke(progress,new object[]{"bunker_shotgun",300+seat});
                    progress.GetType().GetMethod("AddPerkXp").Invoke(progress,new object[]{"quick_hands",30+seat});
                    type.GetMethod("Save").Invoke(p, null);
                    if(seat==0) {
                        Type pinType=type.Assembly.GetType("DeadSignalNative.LiteProfilePin",true);
                        string encoded=(string)pinType.GetMethod("Encode",flags).Invoke(null,new object[]{"0428"});
                        File.WriteAllText(Path.Combine(dir,"profiles",id+".pin"),encoded);
                        Type achievements=type.Assembly.GetType("DeadSignalNative.LiteAchievements",true);
                        achievements.GetMethod("Save",flags).Invoke(null,new object[]{id,new[]{"first-bite","lights-out"}});
                    }
                    continue;
                }
                Func<string,int> field = key => (int)type.GetField(key).GetValue(p);
                if (field("TotalXp") != levels[1]-1+seat*2 || field("Level") != 1+seat ||
                    field("CareerKills") != 13+seat || field("BestScore") != 101+2*seat ||
                    field("BestWave") != 5 || field("GamesPlayed") != 10 ||
                    (string)type.GetField("AimMode").GetValue(p) != "hold") return 6;
                if ((bool)type.GetField("ReduceMotion").GetValue(p) != (seat == 0) ||
                    (bool)type.GetField("ReduceScreenShake").GetValue(p) != (seat == 1) ||
                    (bool)type.GetField("PersistentCorpses").GetValue(p) != (seat == 0)) return 7;
                if ((bool)type.GetField("MobileGameplayHud").GetValue(p) != (seat == 1)) return 9;
                if ((string)type.GetField("RenderScale").GetValue(p) != (seat == 0 ? "75" : "67") ||
                    (string)type.GetField("TextureFiltering").GetValue(p) != (seat == 0 ? "linear" : "nearest")) return 8;
                Console.WriteLine("Seat {0} XP {1}, level {2}, kills {3}, games {4}", seat+1,
                    field("TotalXp"), field("Level"), field("CareerKills"), field("GamesPlayed"));
            }
            if(create) {
                Type transfer=type.Assembly.GetType("DeadSignalNative.LiteSaveTransfer",true);
                object save=transfer.GetMethod("Snapshot",flags).Invoke(null,null);
                transfer.GetMethod("Write",flags).Invoke(null,new object[]{Path.Combine(dir,"import.dhlsave"),save});
                // Generate a separate economy case with the real old store, not
                // a Rust reconstruction of what the save is expected to contain.
                Type store=type.Assembly.GetType("DeadSignalNative.LocalJsonStore",true);
                object player=type.GetMethod("LoadById").Invoke(null,new object[]{"rust_one"});
                object classBook=type.GetMethod("GetCombatProgress").Invoke(player,new object[]{true});
                Type klass=type.Assembly.GetType("DeadSignalNative.CombatClass",true);
                var slots=(System.Collections.IList)classBook.GetType().GetField("Classes").GetValue(classBook);
                for (int i=1;i<=5;i++){
                    object kit=Activator.CreateInstance(klass,true);
                    klass.GetField("Id").SetValue(kit,i.ToString());
                    klass.GetField("Name").SetValue(kit,"Loadout "+i);
                    klass.GetField("Mode").SetValue(kit,"deathmatch");
                    klass.GetField("MapId").SetValue(kit,"bunker");
                    klass.GetField("PrimaryId").SetValue(kit,"bunker_shotgun");
                    klass.GetField("SidearmId").SetValue(kit,"bunker_pistol");
                    klass.GetField("PerkIds").SetValue(kit,new[]{"quick_hands"});
                    if(i==4)klass.GetField("RedDotWeaponIds").SetValue(kit,new[]{"bunker_shotgun"});
                    slots.Add(kit);
                }
                var selected=(System.Collections.IDictionary)classBook.GetType().GetField("Selected").GetValue(classBook);
                selected["deathmatch:bunker"]="4";
                type.GetMethod("Save").Invoke(player,null);
                object run=store.GetMethod("StartRun").Invoke(null,new object[]{player,"bunker","horde_survival",null});
                var stats=new System.Collections.Generic.Dictionary<string,object>{
                    {"damageDealt",84.75},{"damageTaken",12.25},{"healAmount",11.5},
                    {"downs",2},{"heals",1},{"revives",1},{"wavesSurvived",1}};
                store.GetMethod("FinishRun").Invoke(null,new object[]{player,run,2521,1,1,30.25,"","bunker","horde_survival",stats});
                store.GetMethod("ActivateLiteFarmCrew").Invoke(null,new object[]{player});
                store.GetMethod("BuyMiner").Invoke(null,new object[]{player,"hand_crank_miner"});
                var state=(System.Collections.Generic.Dictionary<string,object>)store.GetMethod("LoadRoot",flags).Invoke(null,null);
                state["lastMiningAt"]=DateTime.UtcNow.AddMinutes(-61).ToString("o",System.Globalization.CultureInfo.InvariantCulture);
                store.GetMethod("SaveRoot",flags).Invoke(null,new object[]{state,null});
                store.GetMethod("EconomyState").Invoke(null,new object[]{player});
                store.GetMethod("BuyOfficialCard").Invoke(null,new object[]{player,"red_pistol"});
                Type botType=type.Assembly.GetType("DeadSignalNative.DeathmatchBot",true);
                object bot=Activator.CreateInstance(botType,true);
                botType.GetField("Username").SetValue(bot,"Morgan Blake");
                botType.GetField("MatchCareerXp").SetValue(bot,1500);
                botType.GetField("Kills").SetValue(bot,6);
                botType.GetField("Deaths").SetValue(bot,3);
                botType.GetField("OfflineMastery").SetValue(bot,type.GetMethod("GetCombatProgress").Invoke(player,new object[]{true}));
                Array bots=Array.CreateInstance(botType,1);
                bots.SetValue(bot,0);
                store.GetMethod("RecordLiteBotResults",flags).Invoke(null,new object[]{run,"bunker","deathmatch",1,bots});
                object world=transfer.GetMethod("Snapshot",flags).Invoke(null,null);
                transfer.GetMethod("Write",flags).Invoke(null,new object[]{Path.Combine(dir,"farm.dhlsave"),world});
            }
            return 0;
        }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }
}
