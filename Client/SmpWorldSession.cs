using System;

namespace DeadSignalNative
{
    internal sealed class SmpSurvivalFeedback
    {
        internal string Cursor="";
        private string epoch="";
        private long sequence=-1,total;
        internal int Apply(string cursor,long damageTotal,int legacyDamage)
        {
            if(string.IsNullOrEmpty(cursor))return legacyDamage;
            int split=cursor.LastIndexOf(':');long next;
            if(split<1||!long.TryParse(cursor.Substring(split+1),out next)||next<0||damageTotal<0)return 0;
            string incoming=cursor.Substring(0,split);
            if(incoming!=epoch){epoch=incoming;sequence=-1;total=0;}
            if(next<=sequence)return 0;
            int damage=(int)Math.Min(int.MaxValue,Math.Max(0,damageTotal-total));
            sequence=next;total=Math.Max(total,damageTotal);Cursor=cursor;
            return damage;
        }
        internal static void SelfTest()
        {
            var f=new SmpSurvivalFeedback();
            if(f.Apply("a:1",8,0)!=8||f.Apply("a:1",8,0)!=0||f.Apply("a:0",0,0)!=0||
                f.Apply("a:3",24,0)!=16||f.Apply("a:2",16,0)!=0||f.Cursor!="a:3"||
                f.Apply("b:0",0,0)!=0||f.Apply("b:1",9,0)!=9)
                throw new Exception("SMP survival feedback duplicated or lost damage.");
            Console.WriteLine("SMP clock feedback: cumulative damage, duplicate/late receipts, restart and acknowledgement PASS");
        }
    }

    internal sealed partial class GameForm
    {
        private readonly SmpSurvivalFeedback smpSurvivalFeedback=new SmpSurvivalFeedback();
        private int smpPositionResponses;
        private void RunSmpClockLiveCheck()
        {
            paused=true;menuPage=NativeMenuPage.Pause;explorationSmpSyncTimer=0;
            int previous=smpPositionResponses;
            UpdateSmpPausedSession(running && !paused && !gameOver, 1.0 / 60.0);
            DateTime deadline=DateTime.UtcNow.AddSeconds(10);
            while(smpPositionResponses==previous&&DateTime.UtcNow<deadline) {
                explorationSmpRequests.Drain();System.Threading.Thread.Sleep(10);
            }
            if(smpPositionResponses==previous||!paused||smpSurvivalFeedback.Cursor.Length==0)
                throw new Exception("Paused SMP stopped its authoritative world heartbeat.");
            ReturnToMainMenuFromRun();
            deadline=DateTime.UtcNow.AddSeconds(10);
            while(explorationSmpRequests.Count>0&&DateTime.UtcNow<deadline) {
                explorationSmpRequests.Drain();System.Threading.Thread.Sleep(10);
            }
            if(explorationSmpRequests.Count>0||explorationSmpActive)throw new Exception("SMP menu exit failed to detach.");
            // Info is a join operation. Observe without re-registering the player.
            var request=(System.Net.HttpWebRequest)System.Net.WebRequest.Create(profile.ServerUrl.TrimEnd('/')+"/api/native/exploration-smp/shards");
            request.Timeout=10000;request.ReadWriteTimeout=10000;
            System.Collections.Generic.Dictionary<string,object> result;
            using(var response=request.GetResponse())
            using(var reader=new System.IO.StreamReader(response.GetResponseStream()))
                result=new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<System.Collections.Generic.Dictionary<string,object>>(reader.ReadToEnd());
            if(!Convert.ToBoolean(result["ok"]))throw new Exception("SMP read-only status query failed.");
            var world=(System.Collections.Generic.Dictionary<string,object>)result["world"];
            var simulation=(System.Collections.Generic.Dictionary<string,object>)world["simulation"];
            if(Convert.ToInt32(simulation["activePlayers"])!=0)throw new Exception("SMP menu exit left a server actor active.");
            Console.WriteLine("SMP actual client: pause heartbeat/receipt and serialized menu exit detach PASS");
        }
        private void UpdateSmpPausedSession(bool active, double dt)
        {
            if (explorationSmpActive && !active) SyncExplorationSmpPosition(dt);
        }
        private void EndSmpWorldSession()
        {
            bool active=explorationSmpActive;
            smpNpcMotion.Clear();
            explorationSmpRequests.Cancel();
            if(active&&serverClient!=null&&onlineReady)
                QueueExplorationSmpRequest("leave", client=>client.ExplorationSmpLeave(), delegate(NativeServerResult result) {
                    if(!result.Ok) menuStatus="World disconnect pending; the server will expire your session shortly.";
                });
        }
    }
}
