package com.melodiumhouse.deathhandlite;

import android.app.Instrumentation;
import android.content.Intent;
import android.graphics.Bitmap;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.os.SystemClock;
import android.view.PixelCopy;
import android.view.SurfaceView;
import android.view.accessibility.AccessibilityNodeInfo;
import java.io.File;
import java.io.FileOutputStream;
import java.lang.reflect.Field;
import java.lang.reflect.Method;
import java.util.concurrent.CountDownLatch;
import java.util.concurrent.TimeUnit;
import java.util.concurrent.atomic.AtomicReference;

/** Start a real game with its complete texture set and walk from the authored spawn. */
public final class WallBuyActivityCheck extends Instrumentation {
    private MainActivity activity;
    private boolean historyOnly;
    private Object game, controls;
    private AtomicReference<?> state;
    private Method move, look, button;
    private Field radar, prompt;

    @Override public void onCreate(Bundle args) { super.onCreate(args); historyOnly=args!=null&&"yes".equals(args.getString("history"));start(); }

    @Override public void onStart() {
        Bundle result = new Bundle();
        int code = 0;
        try {
            if (!"ranchu".equals(android.os.Build.HARDWARE) && !"goldfish".equals(android.os.Build.HARDWARE))
                throw new AssertionError("Disposable emulator only");
            getTargetContext().getSharedPreferences("lite_mobile_test_1",0).edit()
                .putInt("map",0).putInt("mode",0).putInt("zBots",0).commit();
            activity = (MainActivity)startActivitySync(new Intent(getTargetContext(), MainActivity.class)
                .addFlags(Intent.FLAG_ACTIVITY_NEW_TASK));
            long[] owners=(long[])field(activity.getClass(),"owners").get(activity);
            if(owners[0]==0){
                try(Careers db=new Careers(getTargetContext())){
                    owners[0]=db.num("SELECT id FROM person WHERE bot=0 AND name='Wall QA'");
                    if(owners[0]<=0)owners[0]=db.person("Wall QA",false);
                }
                Method menu=method(activity,"showMenu",int.class);
                runOnMainSync(()->{try{menu.invoke(activity,0);}catch(Exception e){throw new IllegalStateException(e);}});
            }
            select("Horde Survival");
            select("Start solo");
            Field currentGame = field(activity.getClass(), "game");
            long deadline = SystemClock.uptimeMillis() + 15_000;
            do { game = currentGame.get(activity); SystemClock.sleep(100); }
            while (game == null && SystemClock.uptimeMillis() < deadline);
            if (game == null) throw new AssertionError("Game surface was not created");
            controls = field(activity.getClass(), "input").get(activity);
            state = (AtomicReference<?>)field(activity.getClass(), "state").get(activity);
            radar = field(state.get().getClass(), "radar");
            prompt = field(state.get().getClass(), "prompt");
            move = method(controls, "move", float.class, float.class);
            look = method(controls, "look", float.class, float.class);
            button = method(controls, "button", int.class, int.class, boolean.class, boolean.class);
            waitUntilSpawn();
            if(historyOnly){
                checkFinalAction();
                result.putString("history","PASS: real shot after pause saved at UTC before immediate leave, then exported and restored");
                code=-1;
                return;
            }
            // The authored Armory entrance costs 800. Earn the difference in ordinary combat.
            Field vitals = field(state.get().getClass(), "seat");
            long end = SystemClock.uptimeMillis() + 150_000;
            while (((int[][])vitals.get(state.get()))[0][5] < 800) {
                if (SystemClock.uptimeMillis() >= end) throw new AssertionError("Did not earn Armory entry");
                int[] positions = positions();
                double best = 99, aim = Double.NaN;
                for (int i = 1; i < positions[0]; i++) {
                    int j = 1 + i * 4;
                    if (positions[j+2] != 3) continue;
                    double dx = (positions[j] - positions[1]) * .001;
                    double dy = (positions[j+1] - positions[2]) * .001;
                    double d = Math.hypot(dx, dy);
                    if (d < best) { best = d; aim = Math.atan2(dy, dx); }
                }
                if (Double.isFinite(aim)) {
                    face(aim, .20);
                    if (best < 1.05) press(64, 110);
                    if (best < 17) press(1, 125);
                }
                int[] owner = ((int[][])vitals.get(state.get()))[0];
                if (owner[0] <= 0) throw new AssertionError("Player died before reaching the sign");
                if (owner[1] == 0) press(4, 250);
                SystemClock.sleep(100);
            }
            // Approach the west passage along row 18, avoiding the core pillars.
            go(24.5,19.55);
            go(22.6,19.55);
            go(19.2,19.50);
            go(18.4,19.48);
            face(Math.PI,.04);
            press(8,130);
            go(11.0,19.46);
            go(10.95,19.71);
            go(8.4,19.66);
            go(7.4,19.10);
            go(4.35,18.66);
            go(4.35,21.50);
            face(0.,.035);
            long promptDeadline = SystemClock.uptimeMillis() + 3500;
            String label;
            do {
                label = ((String[])prompt.get(state.get()))[0];
                if (label.contains("AK-47") && label.contains("2400")) break;
                SystemClock.sleep(100);
            } while (SystemClock.uptimeMillis() < promptDeadline);
            if (!label.contains("AK-47") || !label.contains("2400")) throw new AssertionError("AK-47 prompt: "+label);
            File output = new File(getTargetContext().getExternalFilesDir(null), "lite-wallbuy-activity.png");
            String version=getTargetContext().getPackageManager().getPackageInfo(getTargetContext().getPackageName(),0).versionName;
            boolean updated = !version.endsWith("dev33");
            capture((SurfaceView)game, output, updated);
            if (version.endsWith("dev37") || version.endsWith("dev38")) checkPause(vitals);
            result.putString("wallBuy", label + " after walking there in the normal activity");
            code = -1;
        } catch (Throwable t) {
            result.putString("wallBuyError", android.util.Log.getStackTraceString(t));
        } finally {
            if (activity != null) runOnMainSync(activity::finish);
            finish(code, result);
        }
    }

    private void select(String label) {
        long end = SystemClock.uptimeMillis() + 12_000;
        do {
            AccessibilityNodeInfo root = getUiAutomation().getRootInActiveWindow();
            if (root != null) {
                for (AccessibilityNodeInfo node : root.findAccessibilityNodeInfosByText("GOT IT")) {
                    if (node.isClickable()) node.performAction(AccessibilityNodeInfo.ACTION_CLICK);
                }
                for (AccessibilityNodeInfo node : root.findAccessibilityNodeInfosByText(label)) {
                    if (node.getText()!=null && label.equalsIgnoreCase(node.getText().toString()) && node.isClickable()
                        && node.performAction(AccessibilityNodeInfo.ACTION_CLICK)) return;
                }
            }
            SystemClock.sleep(130);
        } while (SystemClock.uptimeMillis() < end);
        AccessibilityNodeInfo root=getUiAutomation().getRootInActiveWindow();
        throw new AssertionError("Menu entry not available: "+label+"; active window "+(root==null?"none":root.getPackageName()));
    }

    private void waitUntilSpawn() throws Exception {
        long end = SystemClock.uptimeMillis() + 22_000;
        do {
            if (positions()[0] >= 1) return;
            SystemClock.sleep(100);
        } while (SystemClock.uptimeMillis() < end);
        throw new AssertionError("Game did not load");
    }

    private void face(double target, double tolerance) throws Exception {
        for (int i = 0; i < 10; i++) {
            double delta = wrap(target - positions()[4] * .001);
            if (Math.abs(delta) < tolerance) return;
            look.invoke(controls, (float)Math.max(-.7,Math.min(.7,delta)), 0f);
            SystemClock.sleep(100);
        }
    }

    private void go(double x, double y) throws Exception {
        long end = SystemClock.uptimeMillis() + 22_000;
        try {
            do {
                int[] p = positions();
                double dx = x-p[1]*.001, dy = y-p[2]*.001, yaw = p[4]*.001;
                if (Math.hypot(dx,dy) < .16) return;
                double c=Math.cos(yaw), s=Math.sin(yaw);
                move.invoke(controls, bounded(dx*c+dy*s), bounded(dy*c-dx*s));
                SystemClock.sleep(75);
            } while (SystemClock.uptimeMillis() < end);
        } finally { move.invoke(controls,0f,0f); }
        int[] p=positions();
        throw new AssertionError("Walk to "+x+","+y+" stalled at "+p[1]+","+p[2]);
    }

    private void press(int bit,int duration) throws Exception {
        button.invoke(controls,0,bit,true,false);
        try { SystemClock.sleep(duration); }
        finally { button.invoke(controls,0,bit,false,false); }
    }

    private void checkPause(Field vitals) throws Exception {
        Method pause=method(activity,"pauseGame",boolean.class);
        runOnMainSync(()->{try{pause.invoke(activity,false);}catch(Exception ex){throw new IllegalStateException(ex);}});
        long down=SystemClock.uptimeMillis();
        controller(down,android.view.KeyEvent.ACTION_UP,0);
        SystemClock.sleep(350);
        Field paused=field(activity.getClass(),"paused");
        if(!paused.getBoolean(activity))throw new AssertionError("The Start release resumed the opening pause");
        int clock=((int[][])vitals.get(state.get()))[0][10];
        SystemClock.sleep(1250);
        if(!paused.getBoolean(activity)||clock!=((int[][])vitals.get(state.get()))[0][10])
            throw new AssertionError("Paused match did not stay paused");
        down=SystemClock.uptimeMillis();
        controller(down,android.view.KeyEvent.ACTION_DOWN,0);
        controller(down,android.view.KeyEvent.ACTION_DOWN,1);
        controller(down,android.view.KeyEvent.ACTION_UP,0);
        SystemClock.sleep(350);
        if(paused.getBoolean(activity))throw new AssertionError("A fresh Start press did not resume");
    }

    private void checkFinalAction() throws Exception {
        String match=(String)field(activity.getClass(),"matchId").get(activity);
        Careers career=(Careers)field(activity.getClass(),"career").get(activity);
        String fixture="history-check-"+java.util.UUID.randomUUID()+".db";
        String snapshotName=fixture+".preferences";
        Field vitals=field(state.get().getClass(),"seat"), next=field(game.getClass(),"nextActionBatch");
        Method pause=method(activity,"pauseGame",boolean.class);
        runOnMainSync(()->{try{pause.invoke(activity,false);}catch(Exception ex){throw new IllegalStateException(ex);}});
        SystemClock.sleep(2300);
        waitForIdleSync();
        long down=SystemClock.uptimeMillis();
        controller(down,android.view.KeyEvent.ACTION_DOWN,0);
        controller(down,android.view.KeyEvent.ACTION_UP,0);
        SystemClock.sleep(200);
        if(field(activity.getClass(),"paused").getBoolean(activity))throw new AssertionError("Resume failed");
        // Disable the routine one-second flush, not the real input or simulation path.
        CountDownLatch armed=new CountDownLatch(1);
        ((android.opengl.GLSurfaceView)game).queueEvent(()->{
            try{next.setLong(game,Long.MAX_VALUE);}catch(IllegalAccessException e){throw new IllegalStateException(e);}
            finally{armed.countDown();}
        });
        if(!armed.await(5,TimeUnit.SECONDS))throw new AssertionError("Could not hold background batching");
        int ammo=((int[][])vitals.get(state.get()))[0][1];
        long start=System.currentTimeMillis();
        press(1,110);
        long deadline=SystemClock.uptimeMillis()+3500;
        while(((int[][])vitals.get(state.get()))[0][1]>=ammo&&SystemClock.uptimeMillis()<deadline)SystemClock.sleep(20);
        if(((int[][])vitals.get(state.get()))[0][1]>=ammo)throw new AssertionError("Real trigger did not fire");
        if(career.num("SELECT count(*) FROM run_action WHERE match=? AND kind='shot'",match)!=0)
            throw new AssertionError("Non-final batch saved the shot prematurely");
        runOnMainSync(()->{try{pause.invoke(activity,false);}catch(Exception ex){throw new IllegalStateException(ex);}});
        select("Main menu");
        deadline=SystemClock.uptimeMillis()+5000;
        while(career.num("SELECT count(*) FROM run WHERE id=?",match)==0&&SystemClock.uptimeMillis()<deadline)SystemClock.sleep(50);
        long utc=career.num("SELECT MAX(utc) FROM run_action WHERE match=? AND kind='shot'",match);
        if(career.num("SELECT count(*) FROM run_detail WHERE id=? AND dealt100 IS NOT NULL AND taken100 IS NOT NULL AND healed100 IS NOT NULL",match)
                !=career.num("SELECT count(*) FROM run WHERE id=?",match))
            throw new AssertionError("Terminal combat statistics missing");
        if(utc<start||utc>System.currentTimeMillis()||career.num("SELECT count(*) FROM run WHERE id=?",match)==0)
            throw new AssertionError("Last shot or actual UTC missing after leave: "+utc+"; expected at least "+start);
        android.content.Context context=getTargetContext();
        android.content.SharedPreferences prefs=(android.content.SharedPreferences)field(activity.getClass(),"settings").get(activity);
        android.content.SharedPreferences restoredPrefs=context.getSharedPreferences(snapshotName,0);
        try(Careers restored=new Careers(context,fixture)){
            org.json.JSONObject file=SaveTransfer.read(new java.io.ByteArrayInputStream(SaveTransfer.exportAll(career,prefs)));
            SaveTransfer.restore(restored,restoredPrefs,file,java.util.Collections.emptySet(),true);
            if(restored.num("SELECT MAX(utc) FROM run_action WHERE match=? AND kind='shot'",match)!=utc)
                throw new AssertionError("Last shot was not restored");
        }finally{context.deleteDatabase(fixture);context.deleteSharedPreferences(snapshotName);}
    }

    private void controller(long down,int action,int repeat) {
        if(!getUiAutomation().injectInputEvent(new android.view.KeyEvent(down,SystemClock.uptimeMillis(),action,
            android.view.KeyEvent.KEYCODE_BUTTON_START,repeat,0,-1,0,0,android.view.InputDevice.SOURCE_GAMEPAD),true))
            throw new AssertionError("Could not send Start to pause window");
    }

    private int[] positions() throws Exception { return (int[])radar.get(state.get()); }
    private static float bounded(double d) { return (float)Math.max(-1.,Math.min(1.,d*1.8)); }
    private static double wrap(double a) { return Math.atan2(Math.sin(a),Math.cos(a)); }
    private static Field field(Class<?> type,String name) throws Exception {
        Field f=type.getDeclaredField(name); f.setAccessible(true); return f;
    }
    private static Method method(Object owner,String name,Class<?>... params) throws Exception {
        Method m=owner.getClass().getDeclaredMethod(name,params); m.setAccessible(true);return m;
    }
    private void capture(SurfaceView view,File path,boolean verify) throws Exception {
        Bitmap b=Bitmap.createBitmap(view.getWidth(),view.getHeight(),Bitmap.Config.ARGB_8888);
        try {
            CountDownLatch ready=new CountDownLatch(1);
            int[] result={-1};
            PixelCopy.request(view,b,status->{result[0]=status;ready.countDown();},new Handler(Looper.getMainLooper()));
            if(!ready.await(5,TimeUnit.SECONDS)||result[0]!=PixelCopy.SUCCESS)throw new AssertionError("PixelCopy failed");
            try(FileOutputStream stream=new FileOutputStream(path)) {
                if(!b.compress(Bitmap.CompressFormat.PNG,100,stream))throw new AssertionError("PNG write failed");
            }
            if (verify) {
                try (java.io.InputStream stream=getTargetContext().getAssets().open("bunker/panel-bunker_ak47.png")) {
                    Bitmap source=android.graphics.BitmapFactory.decodeStream(stream);
                    try { verifySign(b,source,positions()); } finally {source.recycle();}
                }
            }
        }finally{b.recycle();}
    }

    private static void verifySign(Bitmap frame, Bitmap art, int[] pose) {
        final double cx=frame.getWidth()*.5, cy=frame.getHeight()*.5, yaw=pose[4]*.001;
        final double lens=1/Math.tan(Math.PI/6), depth=4.99-pose[1]*.001;
        final double halfH=cy*.46/depth, halfW=halfH*art.getWidth()/art.getHeight();
        final double centerX=cx+(21.5-pose[2]*.001-depth*Math.tan(yaw))*cx*lens/depth;
        final double centerY=cy+cy*.04/depth;
        double top=-1;
        for(int ox=-12;ox<=12;ox+=4)for(int oy=-9;oy<=9;oy+=3){
            double xy=0,xx=0,yy=0;
            for(int sy=0;sy<21;sy++)for(int sx=0;sx<13;sx++){
                double u=.08+.84*sx/12.,v=.08+.84*sy/20.;
                int x=(int)(centerX+(2*u-1)*halfW+ox), y=(int)(centerY+(2*v-1)*halfH+oy);
                if(x<0||x>=frame.getWidth()||y<0||y>=frame.getHeight())continue;
                int a=art.getPixel((int)(u*art.getWidth()),(int)(v*art.getHeight())),b=frame.getPixel(x,y);
                // Compare the warm lamp/lettering pattern, independent of overall brightness.
                double wa=Math.max(0,((a>>>16)&255)-(a&255)-16),wb=Math.max(0,((b>>>16)&255)-(b&255)-16);
                xy+=wa*wb;xx+=wa*wa;yy+=wb*wb;
            }
            if(xx>1&&yy>1)top=Math.max(top,xy/Math.sqrt(xx*yy));
        }
        if(top<.35)throw new AssertionError("AK-47 sign did not match its art; score="+top);
    }
}
