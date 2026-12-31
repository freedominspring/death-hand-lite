package com.melodiumhouse.deathhandlite;

import android.app.Instrumentation;
import android.os.Bundle;
import android.view.KeyEvent;
import java.util.Arrays;
import java.util.UUID;

public final class CareerCheck extends Instrumentation {
    private boolean seedEmulator,resultsUi,saveOnly;
    private void checkCombatMedia() throws Exception {
        check(Arrays.equals(Careers.COST,new int[]{2500,12000,45000,140000,420000}),"miner prices");
        check(Arrays.equals(Careers.POWER,new int[]{2,9,30,90,240}),"miner power");
        check(Arrays.equals(Careers.SUPPLY,new int[]{5,1000}),"card supply");
        check(Arrays.equals(Careers.PRICE,new int[]{1000,250}),"store prices");
        GameSounds.PlaybackHealth health=new GameSounds.PlaybackHealth();
        for(int i=0;i<100;i++)check(!health.failed(i),"short audio burst reset the pool");
        health.success();
        for(long i:new long[]{2000,2250,2500})check(!health.failed(i),"early audio reset");
        check(health.failed(2750),"sustained audio rejection was ignored");
        for(long i=2751;i<7750;i+=50)check(!health.failed(i),"audio recovery loop");
        check(health.failed(7750),"recovery stuck after cooldown");
        health.success();
        android.content.res.AssetManager assets=getTargetContext().getAssets();
        int count=0;
        for(String dir:new String[]{"sound","sound/_generated"})for(String file:assets.list(dir)){
            if(!file.matches(".*\\.(mp3|wav|ogg)"))continue;
            try(android.content.res.AssetFileDescriptor fd=assets.openFd(dir+"/"+file)){
                android.media.MediaExtractor extractor=new android.media.MediaExtractor();
                try{extractor.setDataSource(fd.getFileDescriptor(),fd.getStartOffset(),fd.getLength());
                    check(extractor.getTrackCount()>0 && extractor.getTrackFormat(0).getString("mime").startsWith("audio/"),file);
                }finally{extractor.release();}count++;
            }
        }
        check(count>=280,"Windows sound bank count "+count);
        MainActivity.Status frame=new MainActivity.Status();
        frame.frameFlags=3|(187<<8);
        check(frame.reticleAlpha(0)==187&&frame.reticleAlpha(1)==0,"shoulder / sight split");
        frame.frameFlags=1|(240<<16);
        check(frame.reticleAlpha(0)==0&&frame.reticleAlpha(1)==240,"sight / hip split");
        for(int k=1;k<=4;k++){
            android.graphics.Bitmap b=android.graphics.Bitmap.createBitmap(160,80,android.graphics.Bitmap.Config.ARGB_8888);
            try{
                android.graphics.Paint markerPaint=new android.graphics.Paint();
                markerPaint.setColor(0x9a123456);markerPaint.setStrokeWidth(1.5f);
                HitMarker.draw(new android.graphics.Canvas(b),markerPaint,120,40,1,k);
                check(markerPaint.getColor()==0x9a123456&&markerPaint.getStrokeWidth()==1.5f,"marker paint restored "+k);
                check(b.getPixel(128,48)==new int[]{0,-1,0xffff4838,0xffffde48,0xffff4838}[k],"marker color "+k);
                check(b.getPixel(120,40)==0&&b.getPixel(48,48)==0,"marker gap and other seat "+k);
                check((b.getPixel(120+(k==3?24:31),40)!=0)==(k>=3),"headshot ticks "+k);
            }finally{b.recycle();}
        }
        android.util.Log.i("DeathHandLite","Combat media verified: "+count+" audio files and 4 shooter-only hit markers");
    }
    @Override public void onCreate(Bundle b){super.onCreate(b);seedEmulator=b!=null&&"fresh".equals(b.getString("menuFixture"));resultsUi=b!=null&&"results".equals(b.getString("menuFixture"));saveOnly=b!=null&&"yes".equals(b.getString("saveTransfer"));start();}
    private static void check(boolean ok,String reason){if(!ok)throw new AssertionError(reason);}
    private static void denied(Runnable action){try{action.run();}catch(IllegalArgumentException expected){return;}throw new AssertionError("Expected refusal");}
    @Override public void onStart(){
        String file="qa-"+UUID.randomUUID()+".db";Bundle out=new Bundle();int code=0;
        try{
            if(resultsUi){testResultMenus();code=-1;out.putString("career","PASS What's New: controller open, scroll, jump, last entry, Back, reopen; awards: next, previous, standings, return and continue by gamepad");return;}
            testTransfer(file);
            if(saveOnly){code=-1;out.putString("career","PASS full and selective save restore, PIN and timestamp");return;}
            checkCombatMedia();
            android.content.SharedPreferences pref=getTargetContext().getSharedPreferences(file,0);
            try{
                PadLayout p=new PadLayout(pref,41);
                LookParityTest.run(pref);
                KeyboardLayout keys=new KeyboardLayout(pref,41);
                int w=android.view.KeyEvent.KEYCODE_W, s=android.view.KeyEvent.KEYCODE_S, k=android.view.KeyEvent.KEYCODE_K;
                check(keys.logical(w)==w,"default solo keyboard");
                keys.bind(0,s);check(keys.logical(s)==w && keys.logical(w)==s,"conflicting keyboard actions swap");
                keys.bind(0,k);keys=new KeyboardLayout(pref,41);
                check(keys.logical(k)==w&&keys.logical(s)==k&&new KeyboardLayout(pref,42).logical(w)==w,"persist and isolate keyboard mapping");
                denied(()->new KeyboardLayout(pref,41).bind(0,android.view.KeyEvent.KEYCODE_BACK));
                keys.reset();check(keys.logical(w)==w&&keys.logical(k)==k,"restore keyboard map");
                keys.bind(0,android.view.KeyEvent.KEYCODE_J);
                String profileMap=pref.getString("keyboard.v1.41","");
                pref.edit().putString("keyboard.v1.41",String.join(",",Arrays.copyOf(profileMap.split(","),32))).commit();
                keys=new KeyboardLayout(pref,41);
                check(keys.logical(android.view.KeyEvent.KEYCODE_J)==w&&keys.logical(keys.physical(32))==android.view.KeyEvent.KEYCODE_J,"dev26 bindings survive appended lean actions");
                keys.reset();
                check(PadLayout.lookAxis(true,true,true)==android.view.MotionEvent.AXIS_RZ &&
                    PadLayout.lookAxis(false,false,true)==android.view.MotionEvent.AXIS_RX &&
                    PadLayout.lookAxis(true,false,true)==android.view.MotionEvent.AXIS_RY,"controller hardware axis pairs");
                check(MainActivity.liveTeamLead(100,99).equals("RED LEADS")&&MainActivity.liveTeamLead(1,2).equals("BLUE LEADS")&&
                    MainActivity.liveTeamLead(4,4).equals("TIED"),"Live team leader and ties");
                MainActivity.Status scoreboard=new MainActivity.Status();
                scoreboard.teams[0]=15;scoreboard.teams[1]=5;scoreboard.search[2]=1;scoreboard.search[3]=3;
                check(scoreboard.teamTotal(1,0)==15&&scoreboard.teamTotal(3,1)==5&&scoreboard.teamTotal(2,0)==1&&
                    scoreboard.teamTotal(2,1)==3,"Search uses rounds even when trailing on eliminations");
                // Four score fields and one immutable name rank per slot.
                int[] live={5,3,700,75,2, 4,2,800,60,1, 5,1,700,900,0};
                int[] original=live.clone(),slots=new int[3];
                check(MainActivity.nativeBoardOrder(2,2,live,slots)==0&&Arrays.equals(slots,new int[]{2,0,1}),
                    "FFA kills before score, fewer deaths wins");
                check(MainActivity.nativeBoardOrder(1,2,live,slots)==0&&Arrays.equals(slots,new int[]{0,1,2}),
                    "Competitive survival uses points and ranks humans before bots");
                for(int rule:new int[]{0,3})check(MainActivity.nativeBoardOrder(rule,2,live,slots)==0&&Arrays.equals(slots,new int[]{1,2,0}),
                    "Team and survival score ties use kills then deaths");
                check(Arrays.equals(live,original),"Sort must not change match owners");
                live[11]=3;
                check(MainActivity.nativeBoardOrder(2,2,live,slots)==1&&Arrays.equals(slots,new int[]{2,0,1}),
                    "Exact tie uses callsigns for display, not victory");
                int[] full=new int[60],order=new int[12];full[55]=30;
                check(MainActivity.nativeBoardOrder(2,1,full,order)==0&&order[0]==11&&order[11]==10,"Full FFA bot leader");
                check(MainActivity.nativeBoardOrder(2,1,full,slots)<0&&MainActivity.nativeBoardOrder(2,1,new int[11],slots)<0,
                    "Reject short scoreboard buffers");
                check(MainActivity.marketMinerLabel(0,"rig-1").equals(Careers.MINERS[0]+" · rig-1"),"Short Windows miner ID");
                check(MainActivity.marketMinerLabel(1,"12345678-1234-1234-1234-1234567890ab").equals(Careers.MINERS[1]+" · 123456"),"Android miner label");
                check(MainActivity.acceptsMatchKey(true,false,-1,KeyEvent.KEYCODE_BACK),"System Back pauses split-screen");
                check(!MainActivity.acceptsMatchKey(true,false,-1,KeyEvent.KEYCODE_W)
                    &&!MainActivity.acceptsMatchKey(true,false,-1,KeyEvent.KEYCODE_P)
                    &&MainActivity.acceptsMatchKey(false,false,-1,KeyEvent.KEYCODE_W),"Keyboard controls are solo only");
                check(!MainActivity.acceptsMatchKey(true,true,-1,KeyEvent.KEYCODE_BACK)
                    &&!MainActivity.acceptsMatchKey(false,true,1,KeyEvent.KEYCODE_BUTTON_START)
                    &&MainActivity.acceptsMatchKey(true,true,1,KeyEvent.KEYCODE_BUTTON_START),"Only assigned pads can pause");
                int[] seats={-1,-1};MainActivity.assignPads(Arrays.asList(18,7),7,seats);
                check(seats[0]==7&&seats[1]==18,"Starting pad owns Player 1 despite reverse enumeration");
                MainActivity.assignPads(Arrays.asList(23,18,7),-1,seats);
                check(seats[0]==7&&seats[1]==18,"Touch-start preserves existing seats");
                MainActivity.assignPads(Arrays.asList(23,18),23,seats);
                check(seats[0]==23&&seats[1]==18,"Replacement pad respects surviving seat");
                java.util.Map<Integer,String> devices=new java.util.HashMap<>();
                devices.put(35,"right");devices.put(42,"left");
                String[] old={"left","right"};
                check(MainActivity.restoreSeats(Arrays.asList(35,42),devices,seats,old,35)
                    &&seats[0]==42&&seats[1]==35,"Reversed reconnect order retains both profile owners");
                devices.put(17,"new");
                check(MainActivity.restoreSeats(Arrays.asList(17,35),devices,seats,old,35)
                    &&seats[0]==17&&seats[1]==35,"Replacement cannot steal surviving seat");
                int[] lost={1,2};
                check(!MainActivity.restoreSeats(Arrays.asList(17,35),devices,lost,new String[]{"same","same"},-1)
                    &&lost[0]==1&&lost[1]==2,"Ambiguous pads require Player 1 confirmation");
                check(MainActivity.restoreSeats(Arrays.asList(17,35),devices,lost,new String[]{"same","same"},35)
                    &&lost[0]==35&&lost[1]==17,"Confirming pad claims Player 1 when both pads are indistinguishable");
                for(int hz:new int[]{30,60,90,120,144,0}){
                    FramePacer clock=new FramePacer();int count=0;
                    for(int t=0;t<1200;t++)if(clock.due(1_000_000_000L+t*1_000_000_000L/120,hz))count++;
                    check(Math.abs(count-10*(hz==0?120:Math.min(hz,120)))<=1,"Display-paced FPS "+hz+": "+count);
                    clock.reset();check(clock.due(3_000_000_000L,hz),"First frame after resume");
                }
                check(MainActivity.holidayWeek(java.time.LocalDate.of(2026,12,21))&&MainActivity.holidayWeek(java.time.LocalDate.of(2026,12,27))
                    &&!MainActivity.holidayWeek(java.time.LocalDate.of(2026,12,28))&&!MainActivity.holidayWeek(java.time.LocalDate.of(2026,12,20)),"Windows Monday to Sunday holiday window");
                check("Y+B".equals(p.healChord()),"Default chord");
                check(p.buttonFor(5)==4&&p.buttonFor(9)==5&&p.buttonFor(4)==9,"PC shoulders, sight and item cycle");
                p.bind(3,0);p.bind(1,4);p.cycleVertical();p.flipVertical();
                check(p.vertical==1.25f&&p.invert,"Active paused layout must change immediately");
                pref.edit().putString("pad:43:keys","31204567").apply();
                PadLayout legacy=new PadLayout(pref,43);
                check(legacy.buttonFor(4)==4 && legacy.buttonFor(5)==5 && legacy.buttonFor(0)==3 && legacy.buttonFor(9)==9,"Legacy custom assignments preserved");
                PadLayout onePad=new PadLayout(pref,41),twoPad=new PadLayout(pref,42);
                check("A+LB".equals(onePad.healChord())&&"Y+B".equals(twoPad.healChord()),"Seat-local chord");
                check(onePad.logicalKey(android.view.KeyEvent.KEYCODE_BUTTON_A)==android.view.KeyEvent.KEYCODE_BUTTON_Y
                    &&onePad.logicalKey(android.view.KeyEvent.KEYCODE_BUTTON_Y)==android.view.KeyEvent.KEYCODE_BUTTON_A,"Binding swap");
                check(onePad.logicalKey(android.view.KeyEvent.KEYCODE_BUTTON_SELECT)==android.view.KeyEvent.KEYCODE_BUTTON_SELECT,"Reserved map button");
                check(onePad.invert&&!twoPad.invert&&onePad.vertical==1.25f&&twoPad.vertical==1f,"Per-profile tuning");
                check(PadLayout.pitch(-1,1,1,false)>0&&PadLayout.pitch(-1,1,1,true)<0,"Pitch direction");
                check(PadLayout.lookRate(1f)<.69f&&PadLayout.lookRate(0f)==1,"ADS slowdown");
                check(PadLayout.axis(.22f,.3f)==0&&PadLayout.axis(1f,0)==1&&PadLayout.axis(-.5f,0)==-.5f,"Stick adapter before Rust curve");
                check(PadLayout.pixels(1280,75)==960&&PadLayout.pixels(720,75)==540&&PadLayout.scale(18)==100,"World resolution");
                pref.edit().putString("pad:41:keys","00000000").apply();
                check("Y+B".equals(new PadLayout(pref,41).healChord()),"Malformed binding fallback");
                onePad.reset();check(!new PadLayout(pref,41).invert,"Reset controls");
                String prefix="class:41:0:dm:";String key=prefix+"3:";
                ClassDraft draft=new ClassDraft(pref,prefix,3,11);
                draft.perks[0]=0;draft.weapons[0]=2;draft.dots[2]=true;
                check(!pref.contains(key+"perk0")&&!pref.contains(prefix+"active"),"Editing must not equip");
                draft.equip(pref);
                ClassDraft reopened=new ClassDraft(pref,prefix,3,11);
                check(pref.getInt(prefix+"active",0)==3&&reopened.weapons[0]==2&&reopened.dots[2]&&reopened.perks[0]==0,"Class save");
                for(String other:new String[]{"class:42:0:dm:","class:41:1:dm:","class:41:0:z:"})
                    check(new ClassDraft(pref,other,3,11).perks[0]==-1,"Separate class storage");
            }finally{getTargetContext().deleteSharedPreferences(file);}
            Careers c=new Careers(getTargetContext(),file);
            long one=c.person("Alpha",false),two=c.person("Beta",false),bot=c.person("Alpha",true);
            denied(()->c.person("ALPHA",false));
            c.setPin(one,"0123");check(c.locked(one)&&!c.locked(two),"Seat PIN isolation");
            check(c.verify(one,"0123",false)&&!c.verify(one,"9999",false),"PIN validation");
            check(MainActivity.nativeEarnedXp(101,7,3)==60 && MainActivity.nativeEarnedXp(103,7,3)==62,"Rust XP ties");
            int[] classGates={-1,1,12,-5,45};
            int[] locked={2,3,0,2},unlocked=locked.clone(),duplicate={1,0,1,1};
            check(MainActivity.nativePlayerKit(classGates,1,locked)&&Arrays.equals(locked,new int[]{-1,-1,0,-1}),"Locked kit");
            check(MainActivity.nativePlayerKit(classGates,12,unlocked)&&Arrays.equals(unlocked,new int[]{2,3,0,2}),"Earned kit");
            check(MainActivity.nativePlayerKit(classGates,20,duplicate)&&duplicate[3]==-1,"Duplicate perk");
            check(!MainActivity.nativePlayerKit(classGates,20,new int[3]),"Truncated kit");
            check(MainActivity.nativeClassLimit(4)==10&&MainActivity.nativeClassLimit(5)==300,"Shared class gates");
            for(int seed:new int[]{0,10,727,-1,Integer.MIN_VALUE})for(int slot=0;slot<Careers.BOT.length;slot++){
                int expected=(int)((Integer.toUnsignedLong(seed)+slot)%Careers.BOT.length);
                check(MainActivity.nativeBotIdentity(0,seed,slot)==expected&&MainActivity.nativeBotIdentity(1,seed,slot)==expected
                    &&MainActivity.nativeBotIdentity(2,seed,slot)==slot,"Match and career roster order");
            }
            check(MainActivity.nativeBotIdentity(0,0,Careers.BOT.length)==-1,"Reject unknown bot");
            check(MainActivity.nativeGate(2,0,false,5,105,0,false)==34&&MainActivity.nativeGate(2,0,false,6,105,0,false)==26,"Bunker and Colditz pacing");
            check(MainActivity.nativeAwards(0,25,1,2,11,true)==123 && MainActivity.nativeAwards(2,25,1,2,11,false)==14,"Rust award IDs");
            Careers.Result a=new Careers.Result(one,32,1,17000,300,1,2),b=new Careers.Result(two,3,5,3000,700,0,0),agent=new Careers.Result(bot,2,0,200,700,0,0);
            for(int i=0;i<2;i++)c.finish("same-match",0,1,11,Arrays.asList(a,b,agent),two);
            check(c.num("SELECT count(*) FROM run")==3 && c.num("SELECT xp FROM person WHERE id=?",one)==8500,"Exact-once results");
            check(c.num("SELECT count(*) FROM award WHERE p=? AND a=6",two)==1&&c.num("SELECT count(*) FROM award WHERE p=? AND a=6",one)==0,"Competitive points winner");
            long now=System.currentTimeMillis();
            try(android.database.Cursor ranks=c.rankings(true,false,Careers.Rank.SCORE,0,now)){check(ranks.getCount()==2&&ranks.moveToFirst()&&ranks.getLong(0)==one
                &&ranks.getLong(3)==17000&&ranks.getLong(4)==32&&ranks.getLong(6)==17000&&ranks.getLong(7)==1&&ranks.getLong(8)==8500,"Human cumulative standings and profile metrics");}
            try(android.database.Cursor ranks=c.rankings(false,true,Careers.Rank.SCORE,0,now+8L*86400000)){check(ranks.getCount()==0,"Weekly cutoff");}
            long firstEnd=c.num("SELECT min(ended) FROM run");
            check(firstEnd>0&&c.num("SELECT max(ended) FROM run")==firstEnd,"All seats and bots share the match end time");
            try(android.database.Cursor ranks=c.rankings(false,true,Careers.Rank.SCORE,0,firstEnd-1)){
                check(ranks.getCount()==0,"Future matches must not rank");
            }
            try(android.database.Cursor r=c.recordTotals(false,true,firstEnd-1)){
                check(r.moveToFirst()&&r.getLong(1)==0&&r.getLong(2)==0,"Future matches in weekly totals");
            }
            try(android.database.Cursor r=c.recordTotals(true,true,firstEnd+7L*86400000)){
                check(r.moveToFirst()&&r.getLong(1)==2&&r.getLong(2)==20000,"Seven-day boundary inclusive");
            }
            try(android.database.Cursor r=c.rankings(false,true,Careers.Rank.WAVE,0,firstEnd+7L*86400000)){
                check(r.getCount()==3&&r.moveToFirst()&&r.getLong(0)==one&&r.getLong(5)==11,"Wave tie ranks by score, including bots");
            }
            try(android.database.Cursor r=c.rankings(false,true,Careers.Rank.WAVE,0,firstEnd+7L*86400000+1)){
                check(r.getCount()==0,"All participants leave weekly rankings together");
            }
            try(android.database.Cursor r=c.recordTotals(true,false,now)){check(r.moveToFirst()&&r.getLong(0)==2&&r.getLong(1)==2&&r.getLong(2)==20000&&r.getLong(3)==35,"Filtered human career totals");}
            try(android.database.Cursor r=c.recordTotals(false,true,now+8L*86400000)){check(r.moveToFirst()&&r.getLong(0)==0&&r.getLong(1)==0,"Expired records overview");}
            check(Careers.Rank.WAVE.next(false)==Careers.Rank.MATCHES&&Careers.Rank.MATCHES.next(false)==Careers.Rank.XP
                &&Careers.Rank.XP.next(false)==Careers.Rank.SCORE&&Careers.Rank.MATCHES.next(true)==Careers.Rank.SCORE
                &&Careers.Rank.XP.forPeriod(true)==Careers.Rank.SCORE,"Career XP must never be a weekly metric");
            // Use contrary score, XP and match leaders without changing the rest of the fixture.
            android.database.sqlite.SQLiteDatabase ranksDb=c.getWritableDatabase();
            ranksDb.beginTransaction();
            try{
                ranksDb.execSQL("UPDATE person SET xp=12000 WHERE id=?",new Object[]{bot});
                ranksDb.execSQL("INSERT INTO prior_totals(p,kills,games) VALUES(?,0,4)",new Object[]{two});
                try(android.database.Cursor r=c.rankings(false,false,Careers.Rank.XP,0,now)){
                    check(r.moveToFirst()&&r.getLong(0)==bot&&r.getLong(Careers.Rank.XP.column)==12000,"Bot XP leader");
                }
                try(android.database.Cursor r=c.rankings(true,false,Careers.Rank.XP,0,now)){
                    check(r.moveToFirst()&&r.getLong(0)==one&&r.getLong(Careers.Rank.XP.column)==8500,"Human XP leader");
                }
                try(android.database.Cursor r=c.rankings(false,false,Careers.Rank.MATCHES,0,now)){
                    check(r.moveToFirst()&&r.getLong(0)==two&&r.getLong(Careers.Rank.MATCHES.column)==5,"Include undated career matches");
                }
                try(android.database.Cursor r=c.rankings(false,true,Careers.Rank.MATCHES,0,now)){
                    check(r.moveToFirst()&&r.getLong(0)==one&&r.getLong(Careers.Rank.MATCHES.column)==1,"Weekly match tie uses score");
                }
                try(android.database.Cursor r=c.summary(two)){
                    check(r.moveToFirst()&&r.getLong(3)==5&&r.getLong(4)==5&&r.getLong(5)==3000,"Profile matches, deaths and score");
                }
            }finally{ranksDb.endTransaction();}
            denied(()->c.miner(one,0));c.crew(one);c.crew(two);
            check(Careers.BLOCK==600000L,"Ten-minute shared clock");
            long idle=System.currentTimeMillis()-Careers.BLOCK/2;
            c.getWritableDatabase().execSQL("UPDATE chain SET last=?",new Object[]{idle});
            c.miner(one,1);
            long installed=c.num("SELECT last FROM chain");
            check(installed>=idle+Careers.BLOCK/2,"No idle credit on first rig");
            c.settle(installed+Careers.BLOCK-1);
            check(c.num("SELECT height FROM chain")==0,"First block requires a complete active interval");
            c.miner(two,0);
            check(c.num("SELECT last FROM chain")==installed,"Additional rig preserves active time");
            check(c.num("SELECT points FROM person WHERE id=?",one)==5000 && c.num("SELECT points FROM person WHERE id=?",two)==500,"Separate wallets");
            long t=c.num("SELECT last FROM chain")+100*Careers.BLOCK;
            try(android.database.Cursor f=c.farmOverview(one)){check(f.moveToFirst()&&f.getLong(2)==1&&f.getLong(4)==9&&f.getLong(5)==11,"Farm overview uses eligible hash power");}
            check(Careers.poolShare(Careers.CAP,60000,100000)==Careers.CAP/5*3&&Careers.poolShare(101,1,3)==33
                &&Careers.poolShare(101,0,0)==0,"Overflow-safe pool estimates, including empty farms");
            check(Careers.subsidy(210000,0)==25*Careers.UNIT&&Careers.subsidy(0,Careers.CAP)==0,"Displayed subsidy honors height and supply cap");
            c.settle(t);c.settle(t);
            check(c.num("SELECT height FROM chain")==100 && c.num("SELECT minted FROM chain")==5000*Careers.UNIT,"Block replay");
            check(c.num("SELECT sum(gold) FROM person")==5000*Careers.UNIT && c.num("SELECT gold FROM person WHERE id=?",one)>c.num("SELECT gold FROM person WHERE id=?",two),"Proportional payout");
            c.buyCard(one,0);c.buyCard(one,1);c.equip(one,0,1);c.equip(one,1,1);
            check(c.skin(one)==2&&c.skin(two)==0,"Exclusive per-profile equip");
            denied(()->c.equip(two,1,1));denied(()->c.buyCard(two,0));
            c.settle(t+Careers.BLOCK);
            check(c.num("SELECT sum(gold) FROM person")==5050*Careers.UNIT && c.num("SELECT pool FROM chain")==0,"Sale proceeds and fee restored to miners");
            c.list(one,Careers.cardKey(1,1),12*Careers.UNIT);
            try(android.database.Cursor f=c.farmOverview(one)){
                check(f.moveToFirst()&&f.getLong(9)==c.num("SELECT count(*) FROM ledger")&&f.getLong(10)==1&&f.getLong(11)==0,"Farm market and ledger counts");
            }
            denied(()->c.equip(one,1,1));denied(()->c.send(one,two,0,Careers.cardKey(1,1)));
            long lot=c.num("SELECT id FROM listing");long before=c.num("SELECT gold FROM person WHERE id=?",one);
            c.purchase(two,lot);denied(()->c.purchase(two,lot));
            check(c.num("SELECT gold FROM person WHERE id=?",one)==before+12*Careers.UNIT,"Seller proceeds");
            c.send(two,one,0,Careers.cardKey(1,1));c.equip(one,1,1);
            c.send(one,two,Careers.units("0.00000001"),null);
            denied(()->c.send(one,one,100,null));
            check("Match complete".equals(MainActivity.matchHighlight(0))&&"On the board".equals(MainActivity.matchHighlight(1))&&"Double digits".equals(MainActivity.matchHighlight(10))&&"25+ eliminations".equals(MainActivity.matchHighlight(25)),"PC match highlights");
            check(c.num("SELECT sum(gold) FROM person")+c.num("SELECT pool FROM chain")==c.num("SELECT minted FROM chain"),"Conservation across resale and gifts");
            for(int i=0;i<200;i++)c.settle(t+(i+2)*Careers.BLOCK);
            for(int i=1;i<5;i++)c.buyCard(one,0);
            denied(()->c.buyCard(one,0));check(c.num("SELECT max(serial) FROM card WHERE kind=0")==5,"Fixed supply");
            long snap=c.num("SELECT max(id) FROM ledger");c.settle(t+202*Careers.BLOCK);
            try(android.database.Cursor first=c.ledgerHistory(snap,0,10);android.database.Cursor second=c.ledgerHistory(snap,1,10)){
                check(first.getCount()==11&&second.getCount()==11&&first.moveToFirst()&&first.getLong(5)==snap&&first.moveToPosition(10)&&second.moveToFirst()&&first.getLong(5)==second.getLong(5),"History continuity during a new block");
            }
            c.getWritableDatabase().execSQL("INSERT INTO ledger(p,what,units) VALUES(NULL,'Adjustment',-1)");
            try(android.database.Cursor latest=c.ledgerHistory(Long.MAX_VALUE,0,10)){
                check(latest.moveToFirst()&&"System".equals(latest.getString(0))&&latest.getLong(2)==-1,"System receipts remain visible");
            }
            c.close();Careers reload=new Careers(getTargetContext(),file);
            check(reload.skin(one)==2&&reload.locked(one)&&reload.num("SELECT count(*) FROM run")==3,"Persistence");
            reload.close();
            if(seedEmulator){
                check("ranchu".equals(android.os.Build.HARDWARE)||"goldfish".equals(android.os.Build.HARDWARE),"Emulator-only fixture");
                try(Careers guest=new Careers(getTargetContext())){
                    check(guest.num("SELECT count(*) FROM person")==1&&guest.num("SELECT count(*) FROM run")==0,"Refuse non-fresh guest");
                    long id=guest.num("SELECT id FROM person WHERE name='Player 1' AND bot=0");check(id>0,"Expected guest profile");
                    guest.finish("qa-menu-fixture",0,0,1,Arrays.asList(new Careers.Result(id,1,0,5000,0,0,0)),0);
                    for(int i=0;i<12;i++){
                        guest.finish("qa-page-"+i,i%2,i%3,i+1,Arrays.asList(new Careers.Result(id,0,0,0,i,0,0)),0);
                        guest.getWritableDatabase().execSQL("INSERT INTO ledger(p,what,units) VALUES(?,'QA menu record',0)",new Object[]{id});
                    }
                    guest.getWritableDatabase().execSQL("INSERT INTO card(kind,serial,p,equipped) VALUES(0,1,?,0)",new Object[]{id});
                }
            }
            code=-1;out.putString("career","PASS classes, profiles, PIN, seat isolation, match replay, awards, mining, fees, supply, save/reload");
        }catch(Throwable ex){out.putString("career",android.util.Log.getStackTraceString(ex));}
        finally{getTargetContext().deleteDatabase(file);finish(code,out);}
    }
    private void testResultMenus() throws Exception {
        check("ranchu".equals(android.os.Build.HARDWARE)||"goldfish".equals(android.os.Build.HARDWARE),"Emulator only");
        MainActivity activity=(MainActivity)startActivitySync(new android.content.Intent(getTargetContext(),MainActivity.class).addFlags(android.content.Intent.FLAG_ACTIVITY_NEW_TASK));
        try(Careers guest=new Careers(getTargetContext())){
            long one=guest.num("SELECT id FROM person WHERE name='Player 1' AND bot=0"),bot=guest.num("SELECT id FROM person WHERE bot=1 ORDER BY id LIMIT 1");
            if(one<=0)one=guest.person("Player 1",false);
            if(bot<=0)bot=guest.person(Careers.BOT[0],true);
            check(one>0&&bot>0,"Expected disposable QA careers");
            testPatchHistory(activity);
            java.lang.reflect.Method show=MainActivity.class.getDeclaredMethod("resultPage",String.class,java.util.List.class,int.class);show.setAccessible(true);
            java.util.List<Careers.Result> fixture=Arrays.asList(new Careers.Result(one,25,1,2500,625,0,0),new Careers.Result(bot,10,4,1000,500,0,0));
            fixture.get(0).shots=43;fixture.get(0).team=0;fixture.get(0).outcome="Won";
            fixture.get(1).shots=29;fixture.get(1).team=1;fixture.get(1).outcome="Lost";
            runOnMainSync(()->{try{show.invoke(activity,"QA final",fixture,0);}catch(Exception ex){throw new IllegalStateException(ex);}});
            visible("25+ eliminations");visible("43 shots");visible("Red   /   Won");
            key(96);visible("Double digits");visible("[Bot]");visible("29 shots");visible("Blue   /   Lost");
            key(20);key(96);visible("25+ eliminations");key(20);key(20);key(96);
            visible("Find Player");key(97);visible("25+ eliminations");
            key(20);key(20);key(20);key(96);visible("Achievements");
            testDialogReading(activity);
        }finally{runOnMainSync(activity::finish);}
    }
    private void interruptedImport(String name) throws Exception {
        android.content.Context ctx=getTargetContext();
        android.content.SharedPreferences prefs=ctx.getSharedPreferences(name,0);
        try{
            for(int pass=0;pass<2;pass++){
                android.content.SharedPreferences.Editor edit=prefs.edit().clear();
                if(pass!=0)edit.putBoolean("toggleAds",true).putInt("volume",5).putFloat("sensitivity",1.7f)
                    .putString("label","one").putLong("stamp",9223372036854775806L);
                check(edit.commit(),"fixture settings");
                java.util.Map<String,?> before=prefs.getAll();
                try(Careers old=new Careers(ctx,name)){
                    if(pass==0)old.person("Original",false);
                    android.database.sqlite.SQLiteDatabase db=old.getWritableDatabase();
                    SaveTransfer.journalSettings(db,prefs);
                    db.beginTransaction();
                    try{
                        db.execSQL("UPDATE person SET name='Changed'");
                        check(prefs.edit().clear().putBoolean("toggleAds",false).putString("unexpected","discard").commit(),"new settings");
                        db.delete("import_undo",null,null);
                        // Rollback without running the recovery path, as on process death.
                    }finally{db.endTransaction();}
                }
                try(Careers reopened=new Careers(ctx,name)){
                    SaveTransfer.recoverSettings(reopened,prefs);
                    check(prefs.getAll().equals(before)&&reopened.num("SELECT count(*) FROM person WHERE name='Original'")==1,
                        "interrupted restore keeps the old settings and roster");
                    check(reopened.num("SELECT count(*) FROM import_undo")==0,"recovery acknowledged");
                    prefs.edit().putInt("volume",7).commit();
                    SaveTransfer.recoverSettings(reopened,prefs);
                    check(prefs.getInt("volume",0)==7,"recovery applies once");
                }
            }
        }finally{ctx.deleteDatabase(name);ctx.deleteSharedPreferences(name);}
    }
    private void testTransfer(String ids) throws Exception {
        interruptedImport("interrupted-"+ids);
        android.content.Context context=getTargetContext();
        String sourceName="src-"+ids,destName="dst-"+ids;
        android.content.SharedPreferences prefs=context.getSharedPreferences(sourceName,0);
        android.content.SharedPreferences restored=context.getSharedPreferences(destName,0);
        try(Careers source=new Careers(context,sourceName); Careers dest=new Careers(context,destName)){
            long first=source.person("Save Test First",false),second=source.person("Save Test Second",false);
            source.setPin(first,"1286");
            source.finish("qa-saved-match",0,0,2,Arrays.asList(new Careers.Result(first,3,1,600,650,1,0)),0);
            source.recordActions("qa-saved-match",new long[]{first,second},0,"0\t300\t100300\tshot\tbunker_pistol\n");
            prefs.edit().putInt("character:"+first,2).putFloat("sensitivity",1f).putBoolean("toggleAds",false)
                .putBoolean("mute",true).putInt("volume",4)
                .putFloat("pad:"+first+":mouseAccel",0f).putInt("fxVolume."+first,4)
                .putInt("voiceVolume."+first,5).putBoolean("reducedShake."+first,true).commit();
            org.json.JSONObject save=SaveTransfer.read(new java.io.ByteArrayInputStream(SaveTransfer.exportAll(source,prefs)));
            check(SaveTransfer.profiles(save).size()==2,"export includes all profiles");
            long own=dest.person("Keep this profile",false);
            restored.edit().putFloat("sensitivity",1.8f).putBoolean("toggleAds",true).commit();
            android.database.sqlite.SQLiteDatabase db=dest.getWritableDatabase();
            db.execSQL("CREATE TEMP TRIGGER reject_import BEFORE DELETE ON import_undo BEGIN SELECT RAISE(ABORT,'reject import'); END");
            try{
                SaveTransfer.restore(dest,restored,save,java.util.Collections.emptySet(),true);
                throw new AssertionError("Database fault expected after preference commit");
            }catch(android.database.SQLException expected){
                check(dest.num("SELECT count(*) FROM import_undo")>0,"recovery journal retained on second failure");
            }finally{db.execSQL("DROP TRIGGER reject_import");}
            SaveTransfer.recoverSettings(dest,restored);
            check(restored.getFloat("sensitivity",0)==1.8f&&restored.getBoolean("toggleAds",false)
                &&dest.num("SELECT count(*) FROM person WHERE name='Keep this profile'")==1
                &&dest.num("SELECT count(*) FROM run")==0,"failed restore keeps old roster, settings and history");
            SaveTransfer.restore(dest,restored,save,java.util.Collections.singleton(first),false);
            long added=dest.num("SELECT id FROM person WHERE name='Save Test First'");
            check(added!=own&&dest.verify(added,"1286",false),"selective restore PIN");
            PadLayout importedLook=new PadLayout(restored,added), keptLook=new PadLayout(restored,own);
            check(!importedLook.toggleAds&&importedLook.sensitivity==1f&&keptLook.toggleAds&&keptLook.sensitivity==1.8f,
                "older global ADS and look follow only the selected owner");
            check(SpeakerMix.muted(restored,added)&&!SpeakerMix.muted(restored,own)
                &&SpeakerMix.level(restored,added,SpeakerMix.MASTER)==400
                &&SpeakerMix.level(restored,own,SpeakerMix.MASTER)==1000,"legacy mobile mix follows only the imported owner");
            check(restored.getInt("character:"+added,-1)==2&&restored.getFloat("pad:"+added+":mouseAccel",-1)==0f
                &&restored.getInt("fxVolume."+added,-1)==4&&restored.getInt("voiceVolume."+added,-1)==5
                &&restored.getBoolean("reducedShake."+added,false),"selective restore settings remap");
            check(dest.num("SELECT utc FROM run_action WHERE p=?",added)==100300L,"restore per-shot timestamp");
            boolean refused=false;
            try{SaveTransfer.restore(dest,restored,save,new java.util.HashSet<>(Arrays.asList(first,second)),false);}
            catch(java.io.IOException expected){refused=true;}
            check(refused&&dest.num("SELECT count(*) FROM person")==2,"name conflict rolls back selection");
            org.json.JSONArray legacy=save.getJSONObject("tables").getJSONArray("run").getJSONArray(0);
            while(legacy.length()>10)legacy.remove(10);
            SaveTransfer.restore(dest,restored,save,java.util.Collections.emptySet(),true);
            check(restored.getFloat("sensitivity",0)==1f&&dest.num("SELECT count(*) FROM run WHERE rule IS NULL")==1,"legacy row unknown fields");
            java.io.File staged=java.io.File.createTempFile("restore-",".json",context.getCacheDir());
            try{
                byte[] json=SaveTransfer.exportAll(source,prefs);
                java.io.ByteArrayOutputStream archive=new java.io.ByteArrayOutputStream();
                PortableSave.write(new java.io.ByteArrayInputStream(json),json.length,archive);
                SaveTransfer.stage(new java.io.ByteArrayInputStream(archive.toByteArray()),staged);
                org.json.JSONObject roster=SaveTransfer.preview(staged);
                check(SaveTransfer.profiles(roster).size()==2,"streamed profiles");
                SaveTransfer.restore(dest,restored,roster,java.util.Collections.emptySet(),true,staged);
                check(dest.num("SELECT count(*) FROM import_undo")==0,"successful import retires undo");
                check(restored.getFloat("sensitivity",0)==1f&&dest.num("SELECT headshots FROM run")==1
                    &&dest.num("SELECT utc FROM run_action")==100300L,"streamed full history");
            }finally{staged.delete();}
            check(dest.num("SELECT count(*) FROM person")==2&&dest.num("SELECT count(*) FROM run")==1
                &&dest.num("SELECT count(*) FROM person WHERE name='Keep this profile'")==0,"restore all");
        }finally{context.deleteDatabase(sourceName);context.deleteDatabase(destName);}
    }
    private void testPatchHistory(MainActivity activity) throws Exception {
        int total=0;
        try(java.io.BufferedReader r=new java.io.BufferedReader(new java.io.InputStreamReader(
                getTargetContext().getAssets().open("PATCH_NOTES.md"), java.nio.charset.StandardCharsets.UTF_8))){
            for(String line;(line=r.readLine())!=null;)if(line.startsWith("# "))total++;
        }
        check(total>=56,"Missing history");
        java.lang.reflect.Field buttons=MainActivity.class.getDeclaredField("menuButtons");
        buttons.setAccessible(true);
        android.widget.Button[] rows=(android.widget.Button[])buttons.get(activity);
        int index=-1;
        for(int i=1;i<rows.length;i++)if(rows[i].getText().toString().equals("What's New"))index=i;
        check(index>0&&rows[index-1].getText().toString().equals("Credits"),"What's New must follow Credits");
        java.lang.reflect.Method select=MainActivity.class.getDeclaredMethod("selectMenuRow",int.class);
        select.setAccessible(true);
        final int prior=index-1;
        runOnMainSync(()->{try{select.invoke(activity,prior);}catch(Exception ex){throw new IllegalStateException(ex);}});
        key(20);key(96);
        visible("Entry 1 of "+total);
        visible(BuildInfo.VERSION);
        key(20);key(103);visible("Entry 2 of "+total);
        key(102);visible("Entry 1 of "+total);
        key(123);visible("Entry "+total+" of "+total);visible("0.1.0 (reference candidate)");
        key(97);visible("What's New");
        key(96);visible("Entry 1 of "+total);
        key(97);visible("Credits");
    }
    private void testDialogReading(MainActivity activity){
        // Actual Android modal with a long status message and a single action; focus must not move.
        android.app.AlertDialog[] dialog={null};
        runOnMainSync(()->dialog[0]=new PadDialog(activity).setTitle("Controller reading")
            .setMessage(android.text.TextUtils.join("\n",java.util.Collections.nCopies(60,"Operator record: kills, score and points.")))
            .setPositiveButton("Close",null).show());
        try{
            visible("Controller reading");waitForIdleSync();
            android.widget.ScrollView[] body={null};android.view.View[] focus={null};
            int[] before={0},after={0},stopped={0};
            runOnMainSync(()->{
                android.widget.TextView msg=dialog[0].findViewById(android.R.id.message);
                android.view.ViewParent par=msg.getParent();
                while(par!=null && !(par instanceof android.widget.ScrollView))par=par.getParent();
                body[0]=(android.widget.ScrollView)par;
                check(body[0]!=null&&body[0].canScrollVertically(1),"long status must overflow");
                dialog[0].getButton(-1).setFocusableInTouchMode(true);dialog[0].getButton(-1).requestFocus();
                focus[0]=dialog[0].getCurrentFocus();before[0]=body[0].getScrollY();
                rightStick(dialog[0],1f);
            });
            android.os.SystemClock.sleep(820);
            runOnMainSync(()->{rightStick(dialog[0],0);after[0]=body[0].getScrollY();
                check(focus[0]==dialog[0].getCurrentFocus(),"reading stole modal focus");});
            android.os.SystemClock.sleep(450);
            runOnMainSync(()->{stopped[0]=body[0].getScrollY();rightStick(dialog[0],-1f);rightStick(dialog[0],0);});
            check(after[0]-before[0]>100&&after[0]==stopped[0],"held or neutral right stick failed");
            runOnMainSync(()->check(body[0].getScrollY()<after[0],"reverse modal scroll"));
            key(96);
            runOnMainSync(()->check(!dialog[0].isShowing(),"A did not close the original focused action"));
        }finally{runOnMainSync(()->dialog[0].dismiss());}
    }
    private static void rightStick(android.app.AlertDialog dialog,float y){
        android.view.MotionEvent.PointerCoords coord=new android.view.MotionEvent.PointerCoords();
        coord.setAxisValue(android.view.MotionEvent.AXIS_RZ,y);
        android.view.MotionEvent.PointerProperties pointer=new android.view.MotionEvent.PointerProperties();pointer.id=0;
        long t=android.os.SystemClock.uptimeMillis();
        android.view.MotionEvent event=android.view.MotionEvent.obtain(t,t,android.view.MotionEvent.ACTION_MOVE,1,
            new android.view.MotionEvent.PointerProperties[]{pointer},new android.view.MotionEvent.PointerCoords[]{coord},
            0,0,1,1,77,0,android.view.InputDevice.SOURCE_JOYSTICK,0);
        try{dialog.getWindow().getCallback().dispatchGenericMotionEvent(event);}finally{event.recycle();}
    }
    private void key(int code){
        long time=android.os.SystemClock.uptimeMillis();
        for(int action:new int[]{0,1})getUiAutomation().injectInputEvent(new android.view.KeyEvent(time,android.os.SystemClock.uptimeMillis(),action,code,0,0,-1,0,0,android.view.InputDevice.SOURCE_GAMEPAD),true);
        waitForIdleSync();android.os.SystemClock.sleep(180);
    }
    private void visible(String text){
        long end=android.os.SystemClock.uptimeMillis()+5000;
        while(android.os.SystemClock.uptimeMillis()<end){
            android.view.accessibility.AccessibilityNodeInfo root=getUiAutomation().getRootInActiveWindow();
            if(root!=null&&!root.findAccessibilityNodeInfosByText(text).isEmpty())return;
            android.os.SystemClock.sleep(100);
        }
        throw new AssertionError("Menu not showing "+text);
    }
}
