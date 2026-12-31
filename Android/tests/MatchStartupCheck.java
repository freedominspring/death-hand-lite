package com.melodiumhouse.deathhandlite;

import android.app.Instrumentation;
import android.content.Intent;
import android.os.Bundle;
import android.os.SystemClock;
import android.view.KeyEvent;
import android.view.View;
import android.view.ViewGroup;
import android.widget.Button;
import java.lang.reflect.Field;
import java.util.concurrent.atomic.AtomicReference;

/** Boots the complete Activity, including its GL thread, JNI polling, and overlay. Disposable guest only. */
public final class MatchStartupCheck extends Instrumentation {
    private Bundle args;
    // Inspect the real Overlay.draw calls on the UI thread, not a second HUD implementation.
    private static final class HeaderCanvas extends android.graphics.Canvas {
        final java.util.ArrayList<String> labels=new java.util.ArrayList<>();
        final java.util.ArrayList<Float> anchors=new java.util.ArrayList<>();
        float bottom;
        HeaderCanvas(android.graphics.Bitmap bitmap){super(bitmap);bottom=bitmap.getHeight();}
        @Override public void drawText(String s,float x,float y,android.graphics.Paint paint){
            if(y<bottom){labels.add(s);anchors.add(x);}
            super.drawText(s,x,y,paint);
        }
        boolean contains(int seat,float width,String expected){
            for(int i=0;i<labels.size();i++){
                float x=anchors.get(i);
                if(x>=seat*width&&x<(seat+1)*width&&labels.get(i).equals(expected))return true;
            }
            return false;
        }
    }
    // Read the original publication, not the sorted buffer used to draw the labels.
    private void inspectFreeForAll(View v,HeaderCanvas c,float width,int humans,int[][] seats,int[] bots) throws Exception {
        int[] order=(int[])field(v,"boardOrder").get(v);
        if(order.length!=12)throw new AssertionError("Wrong FFA roster size");
        boolean[] seen=new boolean[order.length];
        boolean tied=false;
        int kills=0,deaths=0,score=0,topKills=0;
        for(int rank=0;rank<order.length;rank++){
            int id=order[rank],offset=(id-humans)*4;
            if(id<0||id>=seen.length||seen[id])throw new AssertionError("Invalid FFA slot "+id);
            seen[id]=true;
            int k=id<humans?seats[id][6]:bots[offset];
            int d=id<humans?seats[id][7]:bots[offset+1];
            int s=id<humans?seats[id][4]:bots[offset+2];
            if(rank==0)topKills=k;
            if(rank==1)tied=k==kills&&d==deaths&&s==score;
            if(rank>0&&(k>kills||k==kills&&(d<deaths||d==deaths&&s>score)))
                throw new AssertionError("Incorrect FFA rank "+rank+" for slot "+id);
            kills=k;deaths=d;score=s;
        }
        for(int i=0;i<humans;i++){
            if(!c.contains(i,width,tied?"TIED":"LEADER")||!c.contains(i,width,topKills+(topKills==1?" KILL":" KILLS")))
                throw new AssertionError("Wrong FFA leader in seat "+i+": "+c.labels);
        }
    }
    private void inspectBoards(MainActivity a,int count,Bundle result) throws Exception {
        View v=(View)field(a,"overlay").get(a);
        int[] panels=(int[])field(a,"mapOverlay").get(a);
        float width=(float)v.getWidth()/count;
        // Draw into a small strip; capture all submitted text without allocating a second full frame.
        var bitmap=android.graphics.Bitmap.createBitmap(v.getWidth(),1,android.graphics.Bitmap.Config.ARGB_8888);
        try{
            for(int i=0;i<count;i++){
                HeaderCanvas c=new HeaderCanvas(bitmap);
                c.bottom=v.getHeight();
                int original=panels[i];
                try{panels[i]=2;v.draw(c);}finally{panels[i]=original;}
                if(!c.contains(i,width,"MATCH LEADERBOARD")||count==2&&c.contains(1-i,width,"MATCH LEADERBOARD"))
                    throw new AssertionError("Board escaped seat "+i);
                int bots=0,peerRows=0;
                for(int j=0;j<c.labels.size();j++){
                    String label=c.labels.get(j);
                    float x=c.anchors.get(j)-i*width;
                    if(x>=width*.08f&&x<=width*.11f&&label.contains("[BOT]"))bots++;
                    if((x<0||x>=width)&&label.contains(" kills   ")&&label.endsWith(" pts"))peerRows++;
                }
                if(bots!=12-count||count==2&&peerRows!=2)
                    throw new AssertionError("Seat "+i+" shows "+bots+" bot labels and "+peerRows+" peer rows");
            }
            result.putString("boards","12 operators; local boards checked for "+count+" seat(s)");
        }finally{bitmap.recycle();}
    }
    private void inspectScore(MainActivity a,Object live,int rule,int count,Bundle result) throws Exception {
        View v=(View)field(a,"overlay").get(a);
        var bitmap=android.graphics.Bitmap.createBitmap(v.getWidth(),Math.round(v.getResources().getDisplayMetrics().density*(count==2?100:31)),android.graphics.Bitmap.Config.ARGB_8888);
        try{
            HeaderCanvas c=new HeaderCanvas(bitmap);
            v.draw(c);
            float width=(float)v.getWidth()/count;
            int[][] seats=(int[][])field(live,"seat").get(live);
            if(rule==0)inspectFreeForAll(v,c,width,count,seats,(int[])field(live,"bots").get(live));
            int[] totals=(int[])field(live,rule==2?"search":"teams").get(live);
            int red=totals[rule==2?2:0],blue=totals[rule==2?3:1];
            String lead=red>blue?"RED LEADS":blue>red?"BLUE LEADS":"TIED";
            for(int i=0;i<count;i++){
                if(rule!=0&&(!c.contains(i,width,"RED "+red)||!c.contains(i,width,"BLUE "+blue)||!c.contains(i,width,lead)))
                    throw new AssertionError("Wrong live team totals in seat "+i+": "+c.labels);
                if(count==2)for(int j=0;j<count;j++){
                    int[] s=seats[j];
                    String expected="P"+(j+1)+"   "+s[6]+" kills   "+s[4]+" score   "+s[5]+" pts";
                    if(!c.contains(i,width,expected))throw new AssertionError("Missing "+expected+" in seat "+i+": "+c.labels);
                }
            }
            result.putString("strip",c.labels.toString());
        }finally{bitmap.recycle();}
    }
    @Override public void onCreate(Bundle input){super.onCreate(input);args=input;start();}
    private static Field field(Object o,String name) throws Exception {
        Field f=o.getClass().getDeclaredField(name);f.setAccessible(true);return f;
    }
    private static boolean press(View v,String label){
        if(v instanceof Button b && b.getText().toString().startsWith(label))return b.performClick();
        if(v instanceof ViewGroup g)for(int i=0;i<g.getChildCount();i++)if(press(g.getChildAt(i),label))return true;
        return false;
    }
    private static void click(MainActivity a,String name){
        if(!press(a.getWindow().getDecorView(),name))throw new AssertionError("No menu button "+name);
    }
    private static void verifyFeedback(MainActivity a,Bundle result) throws Exception {
        String version=a.getPackageManager().getPackageInfo(a.getPackageName(),0).versionName;
        for(String page:new String[]{"Operations","Settings"}){
            if(page.equals("Settings"))click(a,"Settings");
            Button[] rows=(Button[])field(a,"menuButtons").get(a);
            for(boolean bug:new boolean[]{true,false}){
                String text=bug?"Report a bug":"Suggest an improvement";
                int found=0;
                for(Button b:rows)if(text.contentEquals(b.getText())&&b.isEnabled()
                    &&b.isFocusable()&&b.hasOnClickListeners())found++;
                if(found!=1)throw new AssertionError(page+": "+text);
            }
        }
        click(a,"Back");
        // Inspect the exact outgoing intent without invoking an external app.
        for(boolean bug:new boolean[]{true,false}){
            Intent draft=MainActivity.feedbackIntent(bug,version);
            String address="joseph@melodiumhouse.com";
            String subject="Death Hand Lite - "+(bug?"Bug report":"Suggestion")+" - Android "+version;
            String body=bug?"Map and mode:\r\n\r\nWhat happened:\r\n\r\nWhat I expected:\r\n\r\nSteps to reproduce:\r\n"
                :"My suggestion:\r\n\r\nHow it would improve the game:\r\n";
            String uri="mailto:"+address+"?subject="+android.net.Uri.encode(subject)+"&body="+android.net.Uri.encode(body);
            if(!Intent.ACTION_SENDTO.equals(draft.getAction())||!uri.equals(draft.getDataString())
                ||!java.util.Arrays.equals(new String[]{address},draft.getStringArrayExtra(Intent.EXTRA_EMAIL))
                ||!subject.equals(draft.getStringExtra(Intent.EXTRA_SUBJECT))
                ||!body.equals(draft.getStringExtra(Intent.EXTRA_TEXT))
                ||draft.getExtras().size()!=3||draft.getClipData()!=null)
                throw new AssertionError("Feedback draft: "+subject);
        }
        result.putString("feedback","two plain drafts");
    }
    private static void verifyControls(MainActivity a,long owner) throws Exception {
        var prefs=a.getSharedPreferences("lite_mobile_test_1",0);
        prefs.edit().putFloat("pad:"+owner+":sensitivity",1f).apply();
        click(a,"Settings");
        click(a,"Controller layout");
        Button[] rows=(Button[])field(a,"menuButtons").get(a);
        for(Button row:rows)if(row.getText().toString().startsWith("Look sensitivity"))row.requestFocusFromTouch();
        for(int key:new int[]{KeyEvent.KEYCODE_DPAD_LEFT,KeyEvent.KEYCODE_DPAD_RIGHT}){
            a.dispatchKeyEvent(new KeyEvent(KeyEvent.ACTION_DOWN,key));
            a.dispatchKeyEvent(new KeyEvent(KeyEvent.ACTION_UP,key));
            float gain=new PadLayout(prefs,owner).sensitivity;
            if(gain!=(key==KeyEvent.KEYCODE_DPAD_LEFT?.9f:1f))
                throw new AssertionError("Controls sensitivity adjustment failed: "+gain);
        }
        click(a,"Back");
        click(a,"Back");
    }
    private static void verifyPlans(MainActivity a,boolean survival) throws Exception {
        int active=field(a,"map").getInt(a);
        Object[] banks=(Object[])field(a,survival?"hordeMaps":"dmMaps").get(a);
        click(a,"Map  ");
        Button[] rows=(Button[])field(a,"menuButtons").get(a);
        if(rows.length!=banks.length+1)throw new AssertionError("Wrong map count");
        var view=(android.widget.ImageView)field(a,"mapPreview").get(a);
        for(int i=0;i<banks.length;i++){
            rows[i].requestFocusFromTouch();
            var drawable=(android.graphics.drawable.BitmapDrawable)view.getDrawable();
            if(drawable.getBitmap()!=field(banks[i],"layout").get(banks[i]) ||
                drawable.getPaint().isFilterBitmap() || field(a,"map").getInt(a)!=active)
                throw new AssertionError("Wrong or blurry floor plan at "+i);
        }
        click(a,"Back");
        if(field(a,"map").getInt(a)!=active)throw new AssertionError("Map changed on Back");
    }
    private static long fixtureProfile(Careers db,String name){
        long id=db.num("SELECT coalesce(max(id),0) FROM person WHERE bot=0 AND name=?",name);
        return id!=0?id:db.person(name,false);
    }
    @Override public void onStart(){
        Bundle result=new Bundle();int code=0;MainActivity activity=null;
        try{
            String hw=android.os.Build.HARDWARE;
            if(!hw.equals("goldfish")&&!hw.equals("ranchu"))throw new AssertionError("Emulator only");
            boolean two="2".equals(args.getString("seats")), survival="z".equals(args.getString("mode"));
            int map=Integer.parseInt(args.getString("map","0")), rule=Integer.parseInt(args.getString("rule","1"));
            getTargetContext().getSharedPreferences("lite_mobile_test_1",0).edit()
                .putInt("mode",2).putInt("competitiveRule",rule).putInt("dmBots",two?10:11).putInt("deathmatchMap",survival?3:map)
                .putInt("map",survival?1-map:Math.min(map,1)).putInt("zBots",survival?3:0).commit();
            final MainActivity a=activity=(MainActivity)startActivitySync(new Intent(getTargetContext(),MainActivity.class)
                .addFlags(Intent.FLAG_ACTIVITY_NEW_TASK));
            AtomicReference<Throwable> fault=new AtomicReference<>();
            runOnMainSync(()->{try{
                Careers db=(Careers)field(a,"career").get(a);
                long[] owners=(long[])field(a,"owners").get(a);
                owners[0]=fixtureProfile(db,"Startup QA One");
                if(two)owners[1]=fixtureProfile(db,"Startup QA Two");
                if(!survival){
                    var edit=getTargetContext().getSharedPreferences("lite_mobile_test_1",0).edit();
                    for(int i=0;i<(two?2:1);i++){
                        // The shared kit resolver now checks the real career gate, even for saved preferences.
                        boolean locked="yes".equals(args.getString("locked"));
                        db.getWritableDatabase().execSQL("UPDATE person SET xp=? WHERE id=? AND bot=0 AND name=?",
                            new Object[]{locked?0:100_000_000,owners[i],i==0?"Startup QA One":"Startup QA Two"});
                        String key="class:"+owners[i]+":"+map+":dm:";
                        edit.putInt(key+"active",1).putInt(key+"1:main",i==0?28:27).putInt(key+"1:side",i==0?26:22);
                    }
                    edit.commit();
                }
                var menu=MainActivity.class.getDeclaredMethod("showMenu",int.class);menu.setAccessible(true);menu.invoke(a,0);
                verifyFeedback(a,result);
                verifyControls(a,owners[0]);
                click(a,survival?"Horde Survival":"Deathmatch");
                verifyPlans(a,survival);
                result.putString("floorPlans",survival?"2 story layouts":"9 multiplayer layouts");
                click(a,"Bot Setup");
                for(int key:new int[]{android.view.KeyEvent.KEYCODE_DPAD_LEFT,android.view.KeyEvent.KEYCODE_DPAD_RIGHT}){
                    a.dispatchKeyEvent(new android.view.KeyEvent(android.view.KeyEvent.ACTION_DOWN,key));
                    a.dispatchKeyEvent(new android.view.KeyEvent(android.view.KeyEvent.ACTION_UP,key));
                    int count=getTargetContext().getSharedPreferences("lite_mobile_test_1",0).getInt("zBots",-1);
                    if(count!=Math.floorMod((survival?3:0)+(key==android.view.KeyEvent.KEYCODE_DPAD_LEFT?-1:0),4))
                        throw new AssertionError("Bot count adjustment failed: "+count);
                }
                click(a,"Back");
                int parent=field(a,"menuRow").getInt(a);
                if(!((Button[])field(a,"menuButtons").get(a))[parent].getText().toString().equals("Bot Setup"))
                    throw new AssertionError("Bot setup lost parent focus");
                if(survival){
                    String name=map==0?"Facility Bunker":"Colditz Castle";
                    if(field(a,"map").getInt(a)!=1-map)throw new AssertionError("Expected opposite initial survival map");
                    for(int press=0;press<2;press++){
                        click(a,"Map  ");
                        click(a,name);
                        if(field(a,"map").getInt(a)!=map || field(a,"survivalMap").getInt(a)!=map ||
                           field(a,"deathmatchMap").getInt(a)!=3 ||
                           getTargetContext().getSharedPreferences("lite_mobile_test_1",0).getInt("map",-1)!=map)
                            throw new AssertionError("Wrong or unsaved map: "+name);
                    }
                    result.putString("selection",name+" switch and repeat");
                }
                if(!survival&&!pressMatches(a.getWindow().getDecorView(),"Rules",new String[]{"Free for All","Team Deathmatch","Search and Destroy","Hardpoint"}[rule]))
                    throw new AssertionError("Saved match rule not shown");
                click(a,two?"Start split-screen":survival?"Start Horde with bots":"Start solo");
            }catch(Throwable t){fault.set(t);}});
            if(fault.get()!=null)throw new AssertionError(fault.get());
            var state=(AtomicReference<?>)field(a,"state").get(a);
            long deadline=SystemClock.uptimeMillis()+90000;int changes=0;Object previous=null;
            while(SystemClock.uptimeMillis()<deadline){
                Object snap=state.get();
                if(snap!=previous && field(a,"worldReady").getBoolean(a)){
                    previous=snap;changes++;
                    int[][] seats=(int[][])field(snap,"seat").get(snap);
                    if(changes>=6 && seats[0][10]>=2 && (!two||seats[1][10]>=2)){
                        Object game=field(a,"game").get(a);
                        if(field(game,"two").getBoolean(game)!=two || field(game,"rule").getInt(game)!=(survival?0:rule)
                            || field(game,"chosen").getInt(game)!=map || field(game,"chosenMode").getInt(game)!=(survival?0:2))
                            throw new AssertionError("Wrong live configuration");
                        if(survival){
                            int allies=0,hostiles=0;int[] radar=(int[])field(snap,"radar").get(snap);
                            Object data=((Object[])field(a,"maps").get(a))[map];
                            var scene=java.nio.ByteBuffer.wrap((byte[])field(data,"scene").get(data)).order(java.nio.ByteOrder.LITTLE_ENDIAN);
                            if(radar[0]==0 || radar[3]!=0 || Math.hypot(radar[1]*.001-scene.getDouble(12),radar[2]*.001-scene.getDouble(20))>0.3)
                                throw new AssertionError("Not at authored Horde spawn");
                            for(int i=0;i<radar[0];i++){int type=radar[3+i*4];if(type==2)allies++;if(type==3)hostiles++;}
                            if(allies!=3||hostiles==0){if(seats[0][10]>15)throw new AssertionError("Horde missing: allies="+allies+" hostiles="+hostiles);SystemClock.sleep(50);continue;}
                            result.putString("roster","allies="+allies+" hostiles="+hostiles);
                        }else{
                            runOnMainSync(()->{
                                try{
                                    // Snapshots are immutable after publication. Retry a frame if the renderer advances.
                                    for(int tries=0;tries<5;tries++){
                                        Object before=state.get();
                                        try{inspectScore(a,before,rule,two?2:1,result);break;}
                                        catch(AssertionError err){if(before==state.get()||tries==4)throw err;}
                                    }
                                    inspectBoards(a,two?2:1,result);
                                }catch(Throwable t){fault.set(t);}
                            });
                            if(fault.get()!=null)throw new AssertionError(fault.get());
                            int[][] kits=(int[][])field(a,"deployed").get(a);
                            for(int i=0;i<seats.length && i<(two?2:1);i++){
                                boolean locked="yes".equals(args.getString("locked"));
                                if(seats[i][3]!=(locked?1:i==0?28:27) || kits[i][1]!=(locked?0:i==0?26:22) || kits[i].length!=40)
                                    throw new AssertionError("Wrong live class for seat "+i+": "+seats[i][3]+" / "+kits[i][1]);
                            }
                            result.putString("armory","yes".equals(args.getString("locked"))?"locked P1 1/0":two?"P1 28/26 P2 27/22":"P1 28/26");
                        }
                        int[] teams=(int[])field(snap,"teams").get(snap);
                        result.putString("match","map="+map+" rule="+(survival?"z":rule)+" seats="+(two?2:1)
                            +" live HUD snapshots="+changes+" seconds="+seats[0][10]+" team score="+teams[0]+":"+teams[1]);
                        if(survival&&!two) {
                            View v=(View)field(a,"overlay").get(a);
                            View toggle=(View)field(a,"touchToggle").get(a);
                            var box=(android.widget.FrameLayout.LayoutParams)toggle.getLayoutParams();
                            if(box.rightMargin<Math.round(100*v.getResources().getDisplayMetrics().density))
                                throw new AssertionError("Touch toggle overlaps the map hit area");
                            if(!field(a,"touchVisible").getBoolean(a))
                                runOnMainSync(toggle::performClick);
                            float x=v.getWidth()*((float[])field(v,"bx").get(v))[0];
                            float y=v.getHeight()*((float[])field(v,"by").get(v))[0];
                            long down=SystemClock.uptimeMillis();
                            java.util.function.IntConsumer touch=action->runOnMainSync(()->{
                                android.view.MotionEvent e=android.view.MotionEvent.obtain(down,SystemClock.uptimeMillis(),action,x,y,0);
                                e.setSource(android.view.InputDevice.SOURCE_TOUCHSCREEN);
                                try{v.dispatchTouchEvent(e);}finally{e.recycle();}
                            });
                            int before=seats[0][1],after=before;
                            touch.accept(android.view.MotionEvent.ACTION_DOWN);
                            try {
                                while(SystemClock.uptimeMillis()-down<3000 && after>before-2){
                                    SystemClock.sleep(40);
                                    Object frame=state.get();
                                    after=((int[][])field(frame,"seat").get(frame))[0][1];
                                }
                            } finally {touch.accept(android.view.MotionEvent.ACTION_UP);}
                            SystemClock.sleep(180);
                            Object released=state.get();
                            int stop=((int[][])field(released,"seat").get(released))[0][1];
                            SystemClock.sleep(750);
                            Object next=state.get();
                            if(before-after<2 || next==released || ((int[][])field(next,"seat").get(next))[0][1]!=stop)
                                throw new AssertionError("Finger hold/release failed "+before+" -> "+after+" -> "+stop);
                            result.putString("touch","hold="+before+"->"+after+" released="+stop);
                        }
                        code=-1;break;
                    }
                }
                SystemClock.sleep(50);
            }
            if(code!=-1)throw new AssertionError("No advancing live match HUD; snapshots="+changes);
        }catch(Throwable t){result.putString("error",android.util.Log.getStackTraceString(t));}
        finally{if(activity!=null)runOnMainSync(activity::finish);finish(code,result);}
    }
    private static boolean pressMatches(View v,String prefix,String value){
        if(v instanceof Button b){String s=b.getText().toString();return s.startsWith(prefix)&&s.endsWith(value);}
        if(v instanceof ViewGroup g)for(int i=0;i<g.getChildCount();i++)if(pressMatches(g.getChildAt(i),prefix,value))return true;
        return false;
    }
}
