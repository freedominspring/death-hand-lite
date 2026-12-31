package com.melodiumhouse.deathhandlite;

import android.content.Intent;

import android.app.Activity;
import android.app.AlertDialog;
import android.content.Context;
import android.content.SharedPreferences;
import android.database.Cursor;
import android.graphics.Bitmap;
import android.graphics.BitmapFactory;
import android.graphics.Canvas;
import android.graphics.Color;
import android.graphics.Paint;
import android.graphics.Typeface;
import android.hardware.input.InputManager;
import android.media.AudioAttributes;
import android.media.SoundPool;
import android.opengl.GLES30;
import android.opengl.GLSurfaceView;
import android.opengl.GLUtils;
import android.os.Bundle;
import android.view.Gravity;
import android.view.InputDevice;
import android.view.KeyEvent;
import android.view.MotionEvent;
import android.view.View;
import android.view.WindowManager;
import android.widget.Button;
import android.widget.EditText;
import android.widget.ImageView;
import android.widget.FrameLayout;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.TextView;
import java.io.ByteArrayOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.HashMap;
import java.util.HashSet;
import java.util.List;
import java.util.Locale;
import java.util.Map;
import java.util.Set;
import java.util.concurrent.ConcurrentLinkedQueue;
import java.util.concurrent.atomic.AtomicReference;
import javax.microedition.khronos.egl.EGLConfig;
import javax.microedition.khronos.opengles.GL10;

public final class MainActivity extends Activity implements InputManager.InputDeviceListener {
    static { System.loadLibrary("death_hand_lite"); }
    static native byte[] nativeRules(byte[] authored,byte[] bunker,byte[] colditz,byte[] extras,boolean dm);
    static native byte[] nativeTexturePlan(int map,byte[] files);
    static native int[] nativeHitMarkers();
    static native int[] nativeMinimap(byte[] scene);
    private static native boolean nativeLoad(byte[] scene, byte[] rules, int mode, boolean split, int bots, int primary,int seed,boolean holiday);
    static boolean holidayWeek(java.time.LocalDate day){
        java.time.LocalDate christmas=java.time.LocalDate.of(day.getYear(),12,25);
        java.time.LocalDate monday=christmas.minusDays(christmas.getDayOfWeek().getValue()-1);
        return !day.isBefore(monday)&&day.isBefore(monday.plusDays(7));
    }
    private static native boolean nativeInit();
    private static native void nativeTexture(int slot, int id, int width, int height);
    static final int WALL_ART_SLOT=483;
    private static final String BEACON="bunker_beacon70";
    private static native void nativeInput(int seat, float forward, float strafe, float yaw, float pitch, int buttons,
        float stickX,float stickUp,float seconds,float sensitivity,float vertical,boolean invert,boolean toggle,boolean reset,
        float moveForward,float moveSide);
    private static native int nativeInventory(int seat,int[] inventory,int previous,int turn,float x,float y);
    private static native int nativeDraw(int width, int height, float seconds, boolean paused,int comfort);
    private static native void nativeStatus(int seat, int[] status);
    private static native void nativeObservedHud(int seat, int[] status);
    private static native String nativeAudioNames();
    private static final String[] AUDIO_NAMES=nativeAudioNames().split("\n");
    private static native String nativePrompt(int seat);
    private static native int nativeDrainActions(byte[] target);
    static native long nativeEarnedXp(int score,int healed,int contact);
    static native int nativeLevels(byte[] data);
    static native long nativeProgress(long xp);
    static native int nativeGate(int index,int authored,boolean beacon,int legacy,int levels,int kind,boolean side);
    static native int nativeClassLimit(int index);
    static native boolean nativePlayerKit(int[] gates,int level,int[] kit);
    static native int nativeBotIdentity(int mode,int seed,int slot);
    static native boolean nativeSelectBot(int[] gates,int level,int slot,int rotation,int[] kit);
    static native long nativeEconomy(int op,long x,long y,long z);
    static native boolean nativeDistribute(long height,long minted,long pool,long due,long[] shares);
    static native int nativeAwards(int mode,int kills,int heads,int buys,int wave,boolean winner);
    static native boolean nativeStandings(int contest,int humans,boolean abandoned,int red,int blue,int[] rows);
    static native int nativeBoardOrder(int contest,int humans,int[] statsAndNameRanks,int[] slots);
    private static native void nativeCareer(int skin1,int skin2,int[] botResults);
    private static native boolean nativeCombatDetails(int[] details);
    private static native void nativeRadar(int[] data);
    private static native void nativeLoadout(int seat,int[] data);
    private static native void nativeBotLoadout(int slot,int[] data);
    private static native void nativeBotMastery(int slot,int[] data);
    private static native void nativeTeamRules(int rule);
    private static native void nativeTeamScore(int[] data);
    private static native void nativeSearchHud(int[] data);
    private static native void nativeMatchFeed(int[] data);
    private static native void nativeSupport(int seat,int[] data);
    private static native void nativeMapTarget(int seat,float x,float y);
    private static native void nativeMastery(int seat,int[] data);

    private static final int TOUCH_REPEAT=1<<29;
    private static final int FIRE=1, ADS=2, RELOAD=4, USE=8, SWITCH=16, RUN=32, MELEE=64, HEAL=128;
    private static final int SMART_USE=1<<14,CROUCH=1<<15,PRONE=1<<16,CYCLE_ITEM=1<<17,VIEW=1<<18;
    private static final int SUPPORT=1<<28;
    private static final String[] SUPPORT_NAMES={"","UAV","Airstrike","Helicopter"};
    private static final String[] ITEM_NAMES={"Grenade","Molotov","Decoy"};
    private static final String[] BOARD_COLUMNS={"Kills","Deaths","Score","Pts"};
    private static final int[] BOARD_SEAT_FIELDS={6,7,4,5};
    private final int[] hatMask=new int[2];
    private final boolean[] supportLeft=new boolean[2],supportChord=new boolean[2];
    private static final String[] MAPS={"bunker","colditz","dry_dock","lantern_row","alpine_switch","ochre_court","midway","painted_steps","brass_arcade"};
    private static final String[] MAP_NAMES={"Facility Bunker","Colditz Castle","Dry Dock","Lantern Row","Alpine Switch","Ochre Court","Midway","Painted Steps","Brass Arcade"};
    private static final String[] MODES={"Zombies","Competitive Zombies","Deathmatch"};
    private static final int GOLD=0xffeac278, INK=0xffeff2f4, MUTED=0xffa5afb5, MENU_FOCUS=0xff76e8c7, MENU_HEADER=0xff171b1e, MENU_BG=0xff101315;
    private final Bitmap[] promptArt=new Bitmap[6];
    private ImageView mapPreview;
    private TextView mapMarker;
    private int operationRow,botParentRow;
    private FrameLayout root;
    private GameView game;
    private Overlay overlay;
    private volatile boolean playing, paused, split, mute, worldReady;
    private final InputState input=new InputState();
    private final AtomicReference<Status> state=new AtomicReference<>(new Status());
    private final List<Integer> controllers=new ArrayList<>();
    private volatile GameSounds audio;
    private InputManager manager;
    private SharedPreferences settings;
    private int padEditor,renderScaleIndex;
    private final PadLayout[] matchPads=new PadLayout[2];
    private KeyboardLayout matchKeys;
    private MapData[] maps=new MapData[2];
    private MapData[] hordeMaps=new MapData[2];
    private MapData[] dmMaps=new MapData[MAPS.length];
    // JNI transfer layout: kit prefix, mastery by stable ID order, then seat options.
    private static final int WEAPONS=29, PLAYER_OPTIONS=7+WEAPONS;
    private final int[][] deployed=new int[2][PLAYER_OPTIONS+4];
    private final int[][] botClasses=new int[11][6+WEAPONS];
    private final long[] botOwners=new long[11];
    private final long[] botStartXp=new long[11];
    private final int[] botRoster=new int[11];
    private final String[] perkNames={"Quick Hands","Steady Aim","Endurance","Blast Shield"};
    private final int[] perkLevel={nativeClassLimit(0),nativeClassLimit(1),nativeClassLimit(2),nativeClassLimit(3)};
    private final int secondPerk=nativeClassLimit(4),dotXp=nativeClassLimit(5);
    private int editSeat;
    private final int[] matchAwards=new int[2];
    private static final int MAP_HIT_DP=100, TOUCH_TOGGLE_WIDTH_DP=135;
    private boolean touchVisible=true;
    private volatile boolean resultRecorded, resultPending;
    private int map, survivalMap, deathmatchMap, mode, bots, primary, menuRow=0;
    private Button touchToggle;
    private Button[] menuButtons={};
    private int menuPage;
    private boolean classDm;
    private ClassDraft draft;
    private ScrollView actionScroll,detailScroll;
    private TextView detailAction,detailCopy;
    private final Bitmap[] previewHeads=new Bitmap[3];
    private static final String[] OPERATORS={"Bunker Guard","Field Medic","Scavenger"};
    private int setupPage=13, classParent=0, settingsParent=0, mapParent=13, mapParentRow;
    private static final int MAP_PICKER=21;
    private final PauseKeyPress gamePausePress=new PauseKeyPress();
    private final PauseKeyPress menuConfirmPress=new PauseKeyPress();
    private static final int[] SECTIONS={0,14,5,3,4,1};
    private static final String[] SECTION_NAMES={"Play","Split Screen","Farm","Records","Profiles","Settings"};
    private static final String[] TITLES={"Death Hand Lite","Settings","Credits","Leaderboard","Profiles","Mining Farm","Card Shop","Career Record","Card Collection","Farm Ledger","Player Market","Create a Class","Controls","Zombies","Split Screen","Competitive Zombies","Deathmatch","Bot Setup","Achievements","Class Editor","My Miners","Choose Map"};
    private int section(int page){return switch(page){case 11,19->classParent==14?1:0;case 17->setupPage==14?1:0;case MAP_PICKER->mapParent==14?1:0;case 14->1;case 5,6,8,9,10,20->2;case 3,7,18->3;case 4->4;case 1,2,12->5;default->0;};}
    private void sectionJump(int n){
        int page=SECTIONS[Math.floorMod(n,SECTIONS.length)];
        if(owners[0]==0 && page!=4 && page!=1){open(4);return;}
        if(page==14){if(section(menuPage)!=1)setup(14);else open(14);return;}
        if(page==1)settingsParent=owners[0]==0?4:0;
        open(page);
    }
    private void chooseMode(int m){
        mode=m;map=m==2?deathmatchMap:survivalMap;
        bots=configuredBots(m);
        primary=0;
    }
    private int configuredBots(int m){
        // Older saves stored only the last roster; never use an arena roster as allies.
        int legacy=(settings.getInt("mode",0)==2)==(m==2)?settings.getInt("bots",0):0;
        return Math.max(0,Math.min(m==2?11:3,settings.getInt(m==2?"dmBots":"zBots",legacy)));
    }
    private void chooseMap(int page){
        mapParent=page;mapParentRow=menuRow;menuRow=map;showMenu(MAP_PICKER);
    }
    private void closeMapPicker(){
        menuRow=mapParentRow;showMenu(mapParent);
    }
    private void equipMap(int choice){
        if(map!=choice)primary=0;
        map=choice;
        if(mode==2){deathmatchMap=choice;settings.edit().putInt("deathmatchMap",choice).apply();}
        else{survivalMap=choice;settings.edit().putInt("map",choice).apply();}
        closeMapPicker();
    }
    private void setup(int page){
        setupPage=page;chooseMode(page==16?2:page==15?1:0);open(page);
    }
    private final PadRepeat menuRepeat=new PadRepeat(key->{
        if(!playing&&hasWindowFocus()){
            if(key==19||key==20)moveMenu(key==20?1:-1);else horizontal(key==22?1:-1);
        }
    });
    private final android.util.SparseIntArray menuTriggers=new android.util.SparseIntArray();
    private final PadRepeat detailsRepeat=new PadRepeat(direction->{
        ScrollView body=detailScroll!=null?detailScroll:actionScroll;
        if(!playing&&hasWindowFocus()&&body!=null)body.scrollBy(0,dp(direction*58));
    });
    private void triggerTab(int device,int bit,boolean down){
        int old=menuTriggers.get(device,0);
        menuTriggers.put(device,down?old|bit:old&~bit);
        if(down&&(old&bit)==0)sectionJump(section(menuPage)+(bit==2?1:-1));
    }
    private Runnable updateEntryPad;
    private Careers career;
    private final long[] owners=new long[2], baseXp=new long[2];
    private final int[] skins=new int[2], seenFlags=new int[2];
    private final String[] handles={"Player 1","Player 2"}, toast={"",""};
    private final long[] toastUntil=new long[2];
    private int levelCount;
    private String matchId;
    private long publicId;
    private final int[] mapOverlay=new int[2];
    private final MapPress[] mapPress={new MapPress(),new MapPress()};
    private final int[] assigned={-1,-1};
    private final String[] seatDevices={"",""};
    private int menuPad=-1,creditsParent,creditsRow;
    private int controlsParent=1,controlsRow;
    private String lastNotice="";
    private boolean humansOnly;
    private boolean weekly,linearTextures,windowsGameplayHud;
    private int rankPage;
    private int runPage,ledgerPage;
    private long ledgerSnapshot;
    private Runnable returnToAwards;
    private static final int HISTORY_PAGE=10;
    private volatile int volume;
    private static final String[] GUARD_CAPTION={"[Guard warning]","[Guard orders a halt]","[Guard calls for cover]"};
    private Careers.Rank rankSort=Careers.Rank.SCORE;
    private final android.os.Handler clock=new android.os.Handler(android.os.Looper.getMainLooper());
    private TextView farmClock;
    private void loadDeviceSettings(){
        renderScaleIndex=settings.getInt("renderScale",0);
        if(renderScaleIndex<0||renderScaleIndex>=PadLayout.SCALE.length)renderScaleIndex=0;
        survivalMap=Math.max(0,Math.min(1,settings.getInt("map",0)));
        deathmatchMap=Math.max(0,Math.min(MAPS.length-1,settings.getInt("deathmatchMap",survivalMap)));
        mode=Math.max(0,Math.min(2,settings.getInt("mode",0)));
        map=mode==2?deathmatchMap:survivalMap;
        bots=Math.max(0,Math.min(11,settings.getInt("bots",0)));
        loadSpeakerMix();
        linearTextures=settings.getBoolean("linearTextures",true);
        windowsGameplayHud=settings.getBoolean("windowsGameplayHud",false);
    }

    @Override public void onCreate(Bundle saved) {
        super.onCreate(saved);
        getWindow().addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
        getWindow().getDecorView().setSystemUiVisibility(5894);
        settings=getSharedPreferences("lite_mobile_test_1",MODE_PRIVATE);
        career=new Careers(this);
        try{
            SaveTransfer.recoverSettings(career,settings);
        }catch(IOException | RuntimeException error){
            android.util.Log.e("DeathHandLite","Career recovery incomplete",error);
            fatal("Cannot open the saved career safely. Check storage and reopen Lite. No profile was reset.");
            return;
        }
        loadDeviceSettings();
        if(career.num("SELECT count(*) FROM person WHERE bot=0")==0)career.person("Player 1",false);
        if(career.num("SELECT count(*) FROM person WHERE bot=0")==1){
            long id=career.num("SELECT id FROM person WHERE bot=0");
            if(!career.locked(id))owners[0]=id;
        }
        try {
            for(int i=0;i<2;i++){
                byte[] scene=read(MAPS[i]+"/scene.dhs");
                maps[i]=new MapData(scene,read(MAPS[i]+"/rules.tsv"),floorPlan(scene));
            }
            byte[] extras=read("armory.tsv");
            for(int i=0;i<MAPS.length;i++){
                byte[] scene=i<2?maps[i].scene:read(MAPS[i]+"/scene.dhs");
                byte[] authored=i<2?maps[i].rules:read(MAPS[i]+"/rules.tsv");
                if(i<2){
                    byte[] rules=nativeRules(authored,maps[0].rules,maps[1].rules,extras,false);
                    if(rules==null)throw new IOException("Invalid survival armory");
                    hordeMaps[i]=new MapData(scene,rules,maps[i].layout);
                }
                byte[] rules=nativeRules(authored,maps[0].rules,maps[1].rules,extras,true);
                if(rules==null)throw new IOException("Invalid multiplayer armory");
                dmMaps[i]=new MapData(scene,rules,i<2?maps[i].layout:floorPlan(scene));
                if(dmMaps[i].ids.size()!=WEAPONS)throw new IOException("Multiplayer armory count mismatch");
            }
            levelCount=nativeLevels(read("levels.txt"));
            if(levelCount==0)throw new IOException("Invalid level thresholds");
        } catch(IOException | RuntimeException e) {
            fatal("The bundled map data could not be read.");
            return;
        }
        try { audio=new GameSounds(getAssets()); }
        catch(IOException e){android.util.Log.e("DeathHandLite","Cannot index bundled sound bank",e);}
        manager=(InputManager)getSystemService(INPUT_SERVICE);
        manager.registerInputDeviceListener(this,null);
        scanPads();
        showMenu(owners[0]==0?4:0);
    }

    private void fatal(String message) {
        new PadDialog(this).setTitle("Death Hand Lite").setMessage(message)
            .setPositiveButton("Close",(dialog,which)->finish()).setCancelable(false).show();
    }

    private byte[] read(String asset) throws IOException {
        try(InputStream stream=getAssets().open(asset); ByteArrayOutputStream out=new ByteArrayOutputStream()) {
            byte[] buffer=new byte[16384];
            for(int n;(n=stream.read(buffer))>=0;) out.write(buffer,0,n);
            return out.toByteArray();
        }
    }

    private static Bitmap floorPlan(byte[] scene)throws IOException {
        int[] pixels=nativeMinimap(scene);
        if(pixels==null||pixels.length<3||pixels[0]<=0||pixels[1]<=0
                ||(long)pixels[0]*pixels[1]!=pixels.length-2)throw new IOException("Invalid map layout");
        return Bitmap.createBitmap(pixels,2,pixels[0],pixels[0],pixels[1],Bitmap.Config.ARGB_8888);
    }

    private final class MapData {
        final byte[] scene,rules;
        final List<String> ids=new ArrayList<>(),names=new ArrayList<>();
        final List<Integer> primaries=new ArrayList<>();
        final List<Integer> gates=new ArrayList<>();
        final List<Boolean> hasOptic=new ArrayList<>();
        final Bitmap layout;
        MapData(byte[] scene, byte[] rules, Bitmap layout) {
            this.scene=scene; this.rules=rules; this.layout=layout;
            for(String row:new String(rules,StandardCharsets.UTF_8).split("\\r?\\n")) {
                String[] col=row.split("\\t");
                if(col[0].equals("weapon")&&col.length>=5) {
                    if(ids.contains(col[1]))throw new IllegalArgumentException("Duplicate weapon");
                    gates.add(col.length==56?Integer.parseInt(col[55]):0);
                    hasOptic.add(col.length>49&&!col[49].equals("-"));
                    if(!col[3].equals("pistol")) primaries.add(names.size());
                    names.add(col[2]);
                    ids.add(col[1]);
                }
            }
            if(names.isEmpty()) throw new IllegalArgumentException();
        }
        String weapon(int id) { return id>=0&&id<names.size()?names.get(id):"Weapon"; }
    }

    private void detachGame() {
        if(game!=null) { game.onPause(); game=null; }
        overlay=null; touchToggle=null; input.clear();
    }

    private int menuScale(){return Math.max(100,Math.min(135,settings.getInt("menuScale."+owners[0],100)));}
    private boolean padHints(){return settings.getBoolean("padHints."+owners[0],true);}
    private boolean preference(String key){return settings.getBoolean(key+"."+owners[0],"guardSubtitles".equals(key)||"persistentCorpses".equals(key));}
    private void prefToggle(LinearLayout group,List<Button> buttons,String label,String key){
        adjustable(group,buttons,label+"   ·   "+(preference(key)?"On":"Off"),dir->{settings.edit().putBoolean(key+"."+owners[0],!preference(key)).apply();showMenu(1);});
    }
    private static final String[] SPLIT_QUALITY={"Balanced","Quality","Performance"};
    private int splitQuality(){return Math.max(0,Math.min(2,settings.getInt("splitQuality."+owners[0],0)));}
    private void loadSpeakerMix(){
        volume=mix(SpeakerMix.MASTER);
        mute=SpeakerMix.muted(settings,owners[0]);
    }
    private void toggleMute(){
        mute=!mute;
        SpeakerMix.setMuted(settings,owners[0],mute);
    }
    private int mix(String key){return SpeakerMix.level(settings,owners[0],key);}
    private void mixer(LinearLayout group,List<Button> buttons,String label,String key){
        adjustable(group,buttons,label+"   ·   "+mix(key)/10+"%",dir->{SpeakerMix.adjust(settings,owners[0],key,dir);showMenu(1);});
    }
    private int fpsCap(){return settings.getInt("fps."+owners[0],60);}
    private String fpsLabel(){return fpsCap()==0?"Display refresh":fpsCap()+" FPS";}
    private void showMenu(int page) {
        if(playing) { playing=false; detachGame(); }
        loadSpeakerMix();
        paused=false;
        menuPage=page;
        clock.removeCallbacks(tickFarm);farmClock=null;
        detailsRepeat.stop();
        ScrollView scroll=new ScrollView(this);actionScroll=scroll;detailScroll=null;detailAction=null;detailCopy=null;mapPreview=null;mapMarker=null;
        scroll.setFillViewport(true);
        scroll.setBackgroundColor(MENU_BG);
        LinearLayout content=new LinearLayout(this);
        content.setOrientation(LinearLayout.VERTICAL);
        content.setGravity(Gravity.CENTER_HORIZONTAL);
        content.setPadding(dp(26),dp(16),dp(26),dp(20));
        scroll.addView(content,new ScrollView.LayoutParams(-1,-2));
        LinearLayout shell=new LinearLayout(this);shell.setOrientation(LinearLayout.VERTICAL);shell.setBackgroundColor(MENU_BG);
        LinearLayout heading=new LinearLayout(this);heading.setBackgroundColor(MENU_HEADER);heading.setPadding(dp(15),0,dp(15),0);
        TextView brand=new TextView(this);brand.setText("DEATH HAND LITE");brand.setGravity(Gravity.START|Gravity.CENTER_VERTICAL);
        brand.setTextColor(INK);brand.setTypeface(Typeface.DEFAULT,Typeface.BOLD);brand.setTextSize(18);
        heading.addView(brand,new LinearLayout.LayoutParams(0,-1,1));
        TextView identity=new TextView(this);identity.setTextColor(INK);identity.setTypeface(Typeface.DEFAULT,Typeface.BOLD);
        identity.setSingleLine(true);identity.setEllipsize(android.text.TextUtils.TruncateAt.END);identity.setGravity(Gravity.END|Gravity.CENTER_VERTICAL);
        identity.setTextSize(13);identity.setTextColor(MUTED);identity.setText(owners[0]==0?"Choose a profile":
            career.name(owners[0])+"   /   LV "+level(career.num("SELECT xp FROM person WHERE id=?",owners[0])));
        heading.addView(identity,new LinearLayout.LayoutParams(0,-1,1));shell.addView(heading,new LinearLayout.LayoutParams(-1,dp(32)));
        LinearLayout bar=new LinearLayout(this);bar.setBackgroundColor(MENU_HEADER);bar.setPadding(dp(6),0,dp(6),0);shell.addView(bar,new LinearLayout.LayoutParams(-1,dp(44)));
        for(int i=0;i<SECTIONS.length;i++){
            final int dest=i;Button tab=new Button(this);tab.setText(SECTION_NAMES[i]);tab.setAllCaps(false);
            tab.setTextSize(13);tab.setPadding(0,0,0,0);tab.setMinWidth(0);tab.setMinimumWidth(0);
            tab.setTextColor(section(page)==i?INK:MUTED);tab.setTypeface(Typeface.DEFAULT,Typeface.BOLD);
            tab.setBackground(section(page)==i?menuStripe(MENU_HEADER,true):new android.graphics.drawable.ColorDrawable(MENU_HEADER));
            tab.setFocusable(false);tab.setOnClickListener(v->sectionJump(dest));bar.addView(tab,new LinearLayout.LayoutParams(0,-1,1f));
        }
        LinearLayout panes=new LinearLayout(this);shell.addView(panes,new LinearLayout.LayoutParams(-1,0,1));
        panes.addView(scroll,new LinearLayout.LayoutParams(0,-1,1));
        boolean wide=getResources().getDisplayMetrics().widthPixels>=dp(620);
        LinearLayout detail=new LinearLayout(this);detail.setPadding(dp(20),dp(18),dp(20),dp(14));detail.setOrientation(LinearLayout.VERTICAL);
        if(wide){
            content.setPadding(dp(14),dp(6),dp(12),dp(10));
            detailScroll=new ScrollView(this);detailScroll.setBackgroundColor(MENU_BG);detailScroll.addView(detail);
            panes.addView(detailScroll,new LinearLayout.LayoutParams(0,-1,1.45f));
            detailAction=new TextView(this);detailAction.setTextColor(INK);detailAction.setTypeface(Typeface.DEFAULT,Typeface.BOLD);detailAction.setTextSize(23*menuScale()/100f);detail.addView(detailAction);
        }
        TextView title=new TextView(this);
        title.setText(page==0?"Operations":TITLES[page]);
        title.setTextSize(28*menuScale()/100f); title.setGravity(wide?Gravity.START|Gravity.CENTER_VERTICAL:Gravity.CENTER); title.setTextColor(INK);
        title.setTypeface(Typeface.DEFAULT,Typeface.BOLD);
        title.setMinimumHeight(dp(48));content.addView(title,new LinearLayout.LayoutParams(-1,-2));
        List<Button> buttons=new ArrayList<>();
        if(page==0) {
            for(int i=13;i<=17;i++){final int dest=i;add(content,buttons,i==13?"Horde Survival":TITLES[i],()->{operationRow=menuRow;if(dest==17){setupPage=0;botParentRow=menuRow;open(17);}else setup(dest);});}
            add(content,buttons,"Mining farm",()->open(5));
            add(content,buttons,"Leaderboard",()->open(3));
            add(content,buttons,"Achievements",()->open(18));
            add(content,buttons,"Settings",()->{settingsParent=0;open(1);});
            add(content,buttons,"Switch Profile",()->open(4));
            add(content,buttons,"Credits",this::credits);
            add(content,buttons,"What's New",()->showPatchHistory(null));
            feedbackRows(content,buttons);
            add(content,buttons,"Exit Game",()->new PadDialog(this).setTitle("Exit Death Hand Lite?").setNegativeButton("Cancel",null).setPositiveButton("Exit",(d,w)->finish()).show());
        } else if(page>=13 && page<=16){
            add(content,buttons,"Map  ·  "+MAP_NAMES[map],()->chooseMap(page));
            if(page==14)add(content,buttons,"Mode  ·  "+MODES[mode],()->{chooseMode((mode+1)%3);showMenu(page);});
            if(page==14){
                add(content,buttons,"Player 2 profile  ·  "+(owners[1]==0?"Choose or create":career.name(owners[1])),()->pick(1,()->showMenu(14)));
                if(owners[1]!=0)add(content,buttons,career.locked(owners[1])?"Remove Player 2 PIN":"Set Player 2 PIN",()->editPin(owners[1],14));
            }
            add(content,buttons,"Create a class",()->{editSeat=0;classParent=page;classDm=mode==2;open(11);});
            if(mode==2)add(content,buttons,"Rules  ·  "+MATCH_RULES[matchRule()],()->{
                new PadDialog(this).setTitle("Deathmatch rules").setItems(MATCH_RULES,(d,at)->{
                    settings.edit().putInt("competitiveRule",at).apply();showMenu(page);
                }).setNegativeButton("Back",null).show();
            });
            if(mode==2&&owners[0]!=0){quickWeapon(content,buttons,false,page);quickWeapon(content,buttons,true,page);}
            if(mode!=2)for(int seat=0;seat<(page==14?2:1);seat++){
                long id=owners[seat];if(id==0)continue;
                String prefix=classPrefix(id,false);
                int slot=settings.getInt(prefix+"active",0);
                String key=prefix+slot+":";
                MapData set=maps[survivalMap];
                int[] kit=ClassDraft.requested(settings,key,slot,false);
                int[] guns=kit[0]<0?new int[]{0}:new int[]{kit[0],kit[1]};
                for(int index:guns){
                    if(index<0||index>=set.ids.size()||!set.hasOptic.get(index))continue;
                    String optic=key+"optic"+index;
                    boolean on=(slot!=0&&settings.getBoolean(key+"allUnlockedSights",false))||settings.getBoolean(optic,false),ready=skill(id,set.ids.get(index))>=dotXp;
                    add(content,buttons,"P"+(seat+1)+"  "+set.weapon(index)+" red dot  ·  "+(!ready?"Weapon Lv 3":on?"On":"Off"),()->{
                        if(!ready){msg("Requires "+dotXp+" weapon XP.");return;}
                        SharedPreferences.Editor edit=settings.edit();
                        if(settings.getBoolean(key+"allUnlockedSights",false)){
                            edit.putBoolean(key+"allUnlockedSights",false);
                            for(int gun:guns)edit.putBoolean(key+"optic"+gun,true);
                        }
                        edit.putBoolean(optic,!on).apply();showMenu(page);
                    });
                }
            }
            add(content,buttons,"Bot Setup",()->{setupPage=page;botParentRow=menuRow;open(17);});
            if(page!=14&&mode!=1)add(content,buttons,"Start solo",()->startSetup(page,false,false));
            if(page==13)add(content,buttons,"Start Horde with bots",()->startSetup(page,false,true));
            add(content,buttons,"Start split-screen  ·  "+Math.min(2,controllers.size())+"/2 controllers",()->startSetup(page,true,false));
            add(content,buttons,"Back",this::backMenu);
        } else if(page==MAP_PICKER){
            int count=mode==2?MAP_NAMES.length:2;
            for(int i=0;i<count;i++){
                final int choice=i;
                add(content,buttons,MAP_NAMES[i]+(i==map?"  ·  Selected":""),()->equipMap(choice));
            }
            add(content,buttons,"Back",this::closeMapPicker);
        } else if(page==17){
            for(int k=0;k<2;k++){final boolean dm=k==1;String key=dm?"dmBots":"zBots";
                int count=configuredBots(dm?2:0);
                adjustable(content,buttons,(dm?"Deathmatch Bots":"Survival Bots")+"  ·  "+count,step->{int n=Math.floorMod(count+step,dm?12:4);
                    settings.edit().putInt(key,n).apply();if(dm==(mode==2))bots=n;showMenu(17);});}
            String[] skills={"Mixed","Beginner","Average","Strong"};int sk=settings.getInt("skill",0);
            adjustable(content,buttons,"Bot Skill  ·  "+skills[sk],step->{settings.edit().putInt("skill",Math.floorMod(sk+step,4)).apply();showMenu(17);});
            for(String key:new String[]{"Survival revives","Survival loot"}){boolean on=settings.getBoolean(key,true);
                add(content,buttons,key+"  ·  "+(on?"On":"Off"),()->{settings.edit().putBoolean(key,!on).apply();showMenu(17);});}
            add(content,buttons,"Back",this::backMenu);
        } else if(page==18){
            for(int i=0;i<Careers.AWARDS.length;i++)info(content,Careers.AWARDS[i]+"   ·   "+(career.num("SELECT count(*) FROM award WHERE p=? AND a=?",owners[0],i)>0?"Earned":"Locked"));
            add(content,buttons,"Back",()->open(0));
        } else if(page==1) {
            PadLayout look=new PadLayout(settings,owners[0]);
            add(content,buttons,"Controller layout",this::openControls);
            adjustable(content,buttons,"Menu text size  ·  "+menuScale()+"%",dir->{
                settings.edit().putInt("menuScale."+owners[0],100+Math.floorMod(menuScale()-100+5*dir,40)).apply();showMenu(1);
            });
            adjustable(content,buttons,"Controller hints  ·  "+(padHints()?"On":"Off"),dir->{
                settings.edit().putBoolean("padHints."+owners[0],!padHints()).apply();showMenu(1);
            });
            adjustable(content,buttons,"World resolution  ·  "+PadLayout.scale(renderScaleIndex)+"%",dir->{
                renderScaleIndex=Math.floorMod(renderScaleIndex+dir,PadLayout.SCALE.length);
                settings.edit().putInt("renderScale",renderScaleIndex).apply();showMenu(1);
            });
            adjustable(content,buttons,"Aim down sights  ·  "+(look.toggleAds?"Toggle":"Hold"),dir->{
                look.flipAim();showMenu(1);
            });
            adjustable(content,buttons,String.format(Locale.US,"Look sensitivity  ·  %.2f",look.sensitivity),dir->{
                look.adjustSensitivity(dir);showMenu(1);
            });
            adjustable(content,buttons,String.format(Locale.US,"Mouse acceleration  ·  %.2f",look.mouseAccel),dir->{look.adjustAccel(dir);showMenu(1);});
            adjustable(content,buttons,"Touch sprint  ·  "+(look.touchAutoSprint?"Hold stick forward":"Run button"),dir->{look.flipSprint();showMenu(1);});
            adjustable(content,buttons,"Drag Fire to aim  ·  "+(look.fireDrag?"On":"Off"),dir->{look.flipFireDrag();showMenu(1);});
            adjustable(content,buttons,mute?"Sound  ·  Off":"Sound  ·  On",dir->{
                toggleMute();showMenu(1);
            });
            adjustable(content,buttons,"Volume up  ·  "+volume/10+"%",this::changeVolume);
            add(content,buttons,"Volume down  ·  "+volume/10+"%",()->changeVolume(-1));
            buttons.get(buttons.size()-1).setTag((java.util.function.IntConsumer)this::changeVolume);
            adjustable(content,buttons,"FPS cap  ·  "+fpsLabel(),dir->{settings.edit().putInt("fps."+owners[0],FramePacer.advance(fpsCap(),dir)).apply();showMenu(1);});
            add(content,buttons,"How to Play",()->helpTopics(null));
            add(content,buttons,"Support / Known Issues",()->helpTopic(5,null));
            adjustable(content,buttons,"Filtering  ·  "+(linearTextures?"Linear":"Nearest"),dir->{
                linearTextures=!linearTextures;settings.edit().putBoolean("linearTextures",linearTextures).apply();showMenu(1);
            });
            adjustable(content,buttons,"Gameplay HUD  ·  "+(windowsGameplayHud?"Windows":"Android"),dir->{
                windowsGameplayHud=!windowsGameplayHud;settings.edit().putBoolean("windowsGameplayHud",windowsGameplayHud).apply();showMenu(1);
            });
            String[] skills={"Mixed","Beginner","Average","Strong"};int sk=settings.getInt("skill",0);
            adjustable(content,buttons,"Bot skill  ·  "+skills[sk],dir->{settings.edit().putInt("skill",Math.floorMod(sk+dir,4)).apply();showMenu(1);});
            for(String key:new String[]{"Survival revives","Survival loot"}){boolean on=settings.getBoolean(key,true);
                adjustable(content,buttons,key+"  ·  "+(on?"On":"Off"),dir->{settings.edit().putBoolean(key,!on).apply();showMenu(1);});}
            adjustable(content,buttons,"Split quality   ·   "+SPLIT_QUALITY[splitQuality()],dir->{settings.edit().putInt("splitQuality."+owners[0],Math.floorMod(splitQuality()+dir,3)).apply();showMenu(1);});
            prefToggle(content,buttons,"Reduce motion","reducedMotion");prefToggle(content,buttons,"Reduce screen shake","reducedShake");
            prefToggle(content,buttons,"Persistent corpses","persistentCorpses");
            prefToggle(content,buttons,"Diagnostics","diagnostics");
            mixer(content,buttons,"Effects volume",SpeakerMix.FX);mixer(content,buttons,"Voice volume",SpeakerMix.VOICE);
            prefToggle(content,buttons,"Guard subtitles","guardSubtitles");
            add(content,buttons,"Credits",this::credits);
            add(content,buttons,"What's New",()->showPatchHistory(null));
            feedbackRows(content,buttons);
            add(content,buttons,"Back",this::backMenu);
        } else if(page==2) {
            TextView body=new TextView(this);
            body.setTextColor(INK); body.setTextSize(16); body.setGravity(Gravity.CENTER);
            body.setText(CREDITS);
            content.addView(body,new LinearLayout.LayoutParams(-1,dp(125)));
            add(content,buttons,"Back",this::backMenu);
        } else if(page==12)padPage(content,buttons);else if(page==11||page==19)classPage(content,buttons);else careerPage(page,content,buttons);
        if(wide){
            // Keep every interactive row in one predictable focus rail, just like Windows.
            for(int i=1;i<content.getChildCount();){
                View child=content.getChildAt(i);
                if(child instanceof Button){i++;continue;}
                content.removeViewAt(i);detail.addView(child);
            }
        }
        {
            // Single-column phones keep the same information below the focus rail.
            LinearLayout panel=wide?detail:content;
            if(page==MAP_PICKER){
                mapMarker=info(panel,"");
                mapPreview=addFloorPlan(panel);
            }else if(page==0){
                caption(panel,"READY FOR DEPLOYMENT");detailCopy=info(panel,"");
                panel.addView(portrait(character(owners[0])),new LinearLayout.LayoutParams(-1,dp(145)));
                caption(panel,MAP_NAMES[map]);
                info(panel,"Level "+playerLevel(owners[0])+"    /    Career kills "+career.lifetimeKills(owners[0]));
            }else if(page==1){
                caption(panel,"PREFERENCES");detailCopy=info(panel,"");
                info(panel,(mute?"Audio off":"Audio on")+"    /    Volume "+volume/10+"%    /    ADS "+(new PadLayout(settings,owners[0]).toggleAds?"toggle":"hold"));
            }else if(page==14){
                caption(panel,MAP_NAMES[map]);
                showFloorPlan(addFloorPlan(panel),map);
                for(int seat=0;seat<2;seat++){
                    caption(panel,"PLAYER "+(seat+1));
                    info(panel,owners[seat]==0?"Choose a second profile":career.name(owners[seat])+"    /    Level "+playerLevel(owners[seat]));
                }
                caption(panel,Math.min(2,controllers.size())+" / 2 controllers");
            }else if(page==4&&owners[0]!=0){
                profileSummary(panel,owners[0]);
            }else if(page>=13&&page<=16){
                showFloorPlan(addFloorPlan(panel),map);
                info(panel,MAP_NAMES[map]+"   /   "+MODES[mode]);
                if(mode==2)info(panel,matchTarget());
                info(panel,career.name(owners[0])+"   ·   "+bots+" AI players   ·   "+controllers.size()+" controllers");
            } else if(wide&&detail.getChildCount()==1)info(detail,TITLES[page]+"   /   "+career.name(owners[0]));
        }
        if(!controllers.isEmpty()&&padHints())menuFooter(shell,true);
        else if(controllers.isEmpty()&&hasMenuKeyboard)menuFooter(shell,false);
        TextView footer=new TextView(this);
        footer.setText("Death Hand Lite "+BuildInfo.VERSION+" by Melodium House");
        footer.setTextSize(12);footer.setTextColor(MUTED);footer.setPadding(dp(16),0,0,0);shell.addView(footer);
        // Android may grant initial focus during setContentView, before our preferred row is restored.
        int requestedRow=menuRow;
        setContentView(shell);
        menuButtons=buttons.toArray(new Button[0]);
        if(menuButtons.length>0) {
            menuRow=Math.max(0,Math.min(menuButtons.length-1,requestedRow));
            detailTitle(menuButtons[menuRow].getText());
            if(!controllers.isEmpty()||hasMenuKeyboard) selectMenuRow(menuRow);
        }
    }

    private android.graphics.drawable.Drawable menuStripe(int fill,boolean bottom){
        android.graphics.drawable.LayerDrawable d=new android.graphics.drawable.LayerDrawable(new android.graphics.drawable.Drawable[]{
            new android.graphics.drawable.ColorDrawable(MENU_FOCUS),new android.graphics.drawable.ColorDrawable(fill)});
        d.setLayerInset(1,bottom?0:dp(3),0,0,bottom?dp(2):0);return d;
    }
    private boolean hasMenuKeyboard;
    private boolean physicalKeyboard(){
        for(int id:InputDevice.getDeviceIds()){
            InputDevice d=InputDevice.getDevice(id);
            if(d!=null&&!d.isVirtual()&&!d.supportsSource(InputDevice.SOURCE_GAMEPAD)&&d.getKeyboardType()==InputDevice.KEYBOARD_TYPE_ALPHABETIC)return true;
        }
        return false;
    }
    private boolean padArt(LinearLayout cell,int index,String name,int size){
        if(promptArt[index]==null)try(InputStream in=getAssets().open("prompt-"+name+".png")){
            promptArt[index]=BitmapFactory.decodeStream(in);
        }catch(IOException ex){return false;}
        if(promptArt[index]==null)return false;
        ImageView image=new ImageView(this);
        image.setImageBitmap(promptArt[index]);
        cell.addView(image,new LinearLayout.LayoutParams(dp(size),dp(size)));
        return true;
    }
    private void menuFooter(LinearLayout shell,boolean pad){
        LinearLayout row=new LinearLayout(this);row.setGravity(Gravity.CENTER_VERTICAL);row.setPadding(dp(6),0,dp(6),0);
        row.setBackgroundColor(MENU_HEADER);shell.addView(row,new LinearLayout.LayoutParams(-1,dp(33)));
        String[] keys=pad?new String[]{"A","B","LT/RT","RS","Y","X"}:new String[]{"Enter","Esc","Q/E","Wheel","Y","F1"};
        String[] labels={"Select","Back","Sections","Details","Controls","Status"};
        int[] icons=pad?new int[]{0,1,-1,-1,3,2}:new int[]{-1,-1,-1,-1,-1,-1};
        boolean compact=getResources().getDisplayMetrics().widthPixels<dp(620);
        for(int i=0;i<keys.length;i++){
            LinearLayout cell=new LinearLayout(this);cell.setGravity(Gravity.CENTER);cell.setContentDescription(keys[i]+": "+labels[i]);
            row.addView(cell,new LinearLayout.LayoutParams(0,-1,1));
            int icon=icons[i];
            boolean drawn=icon>=0&&padArt(cell,icon,keys[i].toLowerCase(Locale.ROOT),compact?20:28);
            if(pad&&i==2&&!compact){
                drawn=padArt(cell,4,"lt",20)&&padArt(cell,5,"rt",20);
                if(!drawn)cell.removeAllViews();
            }
            if(!drawn){
                TextView key=new TextView(this);key.setText(keys[i]);key.setTextSize(compact?10:12);key.setTextColor(INK);key.setTypeface(Typeface.DEFAULT,Typeface.BOLD);cell.addView(key);
            }
            TextView label=new TextView(this);label.setPadding(dp(3),0,0,0);label.setSingleLine(true);label.setTextSize(compact?10:12);label.setAutoSizeTextTypeUniformWithConfiguration(8,compact?10:12,1,android.util.TypedValue.COMPLEX_UNIT_SP);label.setTextColor(INK);label.setText(labels[i]);cell.addView(label);
            final int k=i;
            if(k==0||k==1||k==4||k==5){cell.setFocusable(false);cell.setOnClickListener(v->{
                if(k==0&&menuButtons.length>0)menuButtons[menuRow].performClick();
                else if(k==1){if(menuPage!=0)backMenu();else menuButtons[menuButtons.length-1].performClick();}
                else if(k==4)openControls();else if(k==5)showStatus();
            });}
        }
    }

    private static final String CREDITS="Developed by Joseph Leo Hickey III (JLH3)\nPublished by Melodium House\nMelodiumHouse.com";
    private void credits(){creditsParent=menuPage;creditsRow=menuRow;open(2);}
    private static final String CONTACT="joseph@melodiumhouse.com";
    private static final String REPORT="Report a bug", SUGGEST="Suggest an improvement";
    private void feedbackRows(LinearLayout panel,List<Button> buttons){
        add(panel,buttons,REPORT,()->composeFeedback(true));
        add(panel,buttons,SUGGEST,()->composeFeedback(false));
    }
    static Intent feedbackIntent(boolean bug,String version){
        String subject="Death Hand Lite - "+(bug?"Bug report":"Suggestion")+" - Android "+version;
        String body=bug?"Map and mode:\r\n\r\nWhat happened:\r\n\r\nWhat I expected:\r\n\r\nSteps to reproduce:\r\n"
                :"My suggestion:\r\n\r\nHow it would improve the game:\r\n";
        android.net.Uri uri=android.net.Uri.parse("mailto:"+CONTACT+"?subject="+android.net.Uri.encode(subject)
                +"&body="+android.net.Uri.encode(body));
        return new Intent(Intent.ACTION_SENDTO,uri)
                .putExtra(Intent.EXTRA_EMAIL,new String[]{CONTACT})
                .putExtra(Intent.EXTRA_SUBJECT,subject).putExtra(Intent.EXTRA_TEXT,body);
    }
    private void composeFeedback(boolean bug){
        String version="";
        try { version=getPackageManager().getPackageInfo(getPackageName(),0).versionName; }
        catch(android.content.pm.PackageManager.NameNotFoundException ignored){}
        Intent draft=feedbackIntent(bug,version);
        try { startActivity(draft); }
        catch(android.content.ActivityNotFoundException | SecurityException e){
            new PadDialog(this).setTitle(bug?REPORT:SUGGEST)
                .setMessage("Could not open your email app. No message was sent.\n\nTo: "+CONTACT+
                    "\n"+draft.getStringExtra(Intent.EXTRA_SUBJECT)+"\n\nPlease do not include a PIN or save file.")
                .setPositiveButton("Back",null).show();
        }
    }
    private void showPatchHistory(Runnable onReturn){
        PatchHistory dialog=new PatchHistory(this,menuScale()/100f);
        dialog.setOnDismissListener(d->{
            if(isFinishing()||isDestroyed())return;
            if(onReturn!=null)onReturn.run();
            else if(!controllers.isEmpty()||hasMenuKeyboard)selectMenuRow(menuRow);
        });
        dialog.show();
    }
    private void openControls(){
        if(menuPage==12)return;
        controlsParent=menuPage;controlsRow=menuRow;padEditor=0;open(12);
    }
    private void showStatus(){
        String message=lastNotice.isEmpty()?"No new notices.":lastNotice;
        new PadDialog(this).setTitle("Status").setMessage(message)
            .setPositiveButton("Close",null).setOnKeyListener((d,k,e)->{
                if(k!=KeyEvent.KEYCODE_BUTTON_X)return false;
                if(e.getAction()==KeyEvent.ACTION_DOWN&&e.getRepeatCount()==0)d.dismiss();
                return true;
            }).show();
    }
    private void open(int page){
        if(page==7&&menuPage!=7)runPage=0;
        if(page==9&&menuPage!=9){ledgerPage=0;ledgerSnapshot=career.num("SELECT coalesce(max(id),0) FROM ledger");}
        if(page!=3&&page!=7)returnToAwards=null;
        menuRow=0;showMenu(page);
    }
    private void backMenu(){if(menuPage==4&&owners[0]==0){finish();return;}
        if(menuPage==MAP_PICKER){closeMapPicker();return;}
        if(menuPage==17){menuRow=botParentRow;showMenu(setupPage);return;}
        if(menuPage>=13&&menuPage<=16){menuRow=operationRow;showMenu(0);return;}
        if(menuPage==12){menuRow=controlsRow;showMenu(controlsParent);return;}
        if(menuPage==2){menuRow=creditsRow;showMenu(creditsParent);return;}
        if(menuPage==3&&returnToAwards!=null){Runnable back=returnToAwards;open(0);back.run();return;}
        open(switch(menuPage){case 1->settingsParent;case 17->setupPage;case 11->classParent;case 19->11;case 12->1;case 7->3;case 6,8,9,10,20->5;default->owners[0]==0?4:0;});}
    private void keyboardBindings(long owner,int selected){
        KeyboardLayout layout=new KeyboardLayout(settings,owner);
        String[] rows=new String[KeyboardLayout.LABELS.length];
        for(int i=0;i<rows.length;i++)rows[i]=KeyboardLayout.LABELS[i]+"  ·  "+KeyboardLayout.label(layout.physical(i));
        AlertDialog dialog=new PadDialog(this).setTitle("Keyboard bindings").setSingleChoiceItems(rows,selected,(parent,index)->{
            parent.dismiss();chooseKeyboardKey(owner,index);
        }).setNegativeButton("Back",null).setNeutralButton("Restore defaults",(dlg,w)->new PadDialog(this)
            .setTitle("Restore keyboard defaults?").setNegativeButton("Cancel",(d,v)->keyboardBindings(owner,selected))
            .setPositiveButton("Restore",(d,v)->{layout.reset();keyboardBindings(owner,selected);})
            .setOnCancelListener(d->keyboardBindings(owner,selected)).show()).show();
        focusBinding(dialog,selected);
    }
    private void focusBinding(AlertDialog dialog,int selected){
        if(controllers.isEmpty())return;
        android.widget.ListView list=dialog.getListView();
        list.setFocusableInTouchMode(true);list.requestFocusFromTouch();list.setSelection(selected);
    }
    private void chooseKeyboardKey(long owner,int action){
        KeyboardLayout layout=new KeyboardLayout(settings,owner);
        String[] names=new String[KeyboardLayout.CHOICES.length];int selected=0;
        for(int i=0;i<names.length;i++){
            int key=KeyboardLayout.CHOICES[i];names[i]=KeyboardLayout.label(key);
            if(key==layout.physical(action))selected=i;
        }
        AlertDialog dialog=new PadDialog(this).setTitle(KeyboardLayout.LABELS[action]+": choose a key").setSingleChoiceItems(names,selected,(d,i)->{
            layout.bind(action,KeyboardLayout.CHOICES[i]);d.dismiss();keyboardBindings(owner,action);
        }).setNegativeButton("Back",(d,w)->keyboardBindings(owner,action)).setOnCancelListener(d->keyboardBindings(owner,action)).show();
        focusBinding(dialog,selected);
    }
    private void padPage(LinearLayout content,List<Button> buttons){
        if(owners[padEditor]==0)padEditor=0;
        long owner=owners[padEditor];
        if(owner==0){add(content,buttons,"Choose profile",()->pick(0,()->open(12)));add(content,buttons,"Back",this::backMenu);return;}
        PadLayout layout=new PadLayout(settings,owner);
        add(content,buttons,"Player "+(padEditor+1)+"  ·  "+career.name(owner),()->{
            int next=1-padEditor;if(owners[next]!=0){padEditor=next;open(12);}
            else pick(next,()->{padEditor=next;open(12);});
        });
        add(content,buttons,"Vertical sensitivity  ·  "+Math.round(layout.vertical*100)+"%",()->{layout.cycleVertical();showMenu(12);});
        add(content,buttons,"Invert right stick Y  ·  "+(layout.invert?"On":"Off"),()->{layout.flipVertical();showMenu(12);});
        adjustable(content,buttons,"Aim down sights  ·  "+(layout.toggleAds?"Toggle":"Hold"),dir->{layout.flipAim();showMenu(12);});
        adjustable(content,buttons,String.format(Locale.US,"Look sensitivity  ·  %.2f",layout.sensitivity),dir->{layout.adjustSensitivity(dir);showMenu(12);});
        for(int i=0;i<PadLayout.ACTIONS.length;i++){
            final int action=i;
            add(content,buttons,PadLayout.ACTIONS[i]+"  ·  "+PadLayout.BUTTONS[layout.buttonFor(i)],()->
                new PadDialog(this).setTitle(PadLayout.ACTIONS[action])
                    .setSingleChoiceItems(PadLayout.BUTTONS,layout.buttonFor(action),(d,index)->{
                        layout.bind(action,index);d.dismiss();showMenu(12);
                    }).setNegativeButton("Cancel",null).show());
        }
        info(content,"Colditz heal  ·  "+layout.healChord());
        add(content,buttons,"Keyboard bindings",()->keyboardBindings(owner,0));
        add(content,buttons,"Restore controller defaults",()->new PadDialog(this).setTitle("Restore controls for "+career.name(owner)+"?")
            .setNegativeButton("Cancel",null).setPositiveButton("Restore",(d,w)->{layout.reset();showMenu(12);}).show());
        add(content,buttons,"Back",this::backMenu);
    }
    private MapData arsenal(){return mode==2?dmMaps[map]:hordeMaps[map];}
    private ImageView addFloorPlan(LinearLayout panel){
        ImageView view=new ImageView(this);
        view.setScaleType(ImageView.ScaleType.FIT_CENTER);
        view.setBackgroundColor(0xff202930);
        panel.addView(view,new LinearLayout.LayoutParams(-1,dp(150)));
        return view;
    }
    private void showFloorPlan(ImageView view,int choice){
        // Use the exact one-pixel-per-tile radar bitmap. Filtering would blur narrow lanes.
        Bitmap plan=(mode==2?dmMaps:hordeMaps)[choice].layout;
        android.graphics.drawable.BitmapDrawable image=new android.graphics.drawable.BitmapDrawable(getResources(),plan);
        image.setFilterBitmap(false);
        view.setImageDrawable(image);
        view.setContentDescription(MAP_NAMES[choice]+" floor plan");
    }
    private String classPrefix(long id,boolean dm){return "class:"+id+":"+(dm?deathmatchMap:survivalMap)+":"+(dm?"dm":"z")+":";}
    private int legacyCount(MapData data){
        int count=0;
        for(int i=0;i<data.ids.size();i++)if(data.gates.get(i)==0&&!BEACON.equals(data.ids.get(i)))count++;
        return count;
    }
    private int unlock(int i,MapData data){
        if(i<0||i>=data.ids.size())return Integer.MAX_VALUE;
        int legacy=legacyCount(data);
        return nativeGate(i,data.gates.get(i),BEACON.equals(data.ids.get(i)),legacy,levelCount,0,false);
    }
    private List<Integer> classChoices(MapData data,boolean side){
        List<Integer> list=new ArrayList<>();
        for(int i=0;i<data.ids.size();i++)if(side!=data.primaries.contains(i))list.add(i);
        list.sort((a,b)->Integer.compare(unlock(a,data),unlock(b,data)));
        return list;
    }
    private long skill(long id,String key){return career.num("SELECT xp FROM mastery WHERE p=? AND skill=?",id,key);}
    private void quickWeapon(LinearLayout p,List<Button> buttons,boolean side,int page){
        MapData data=dmMaps[map];long id=owners[0];String prefix=classPrefix(id,true);
        int slot=settings.getInt(prefix+"active",0);
        String key=prefix+slot+":",field=key+(side?"side":"main"),label=side?"Choose Sidearm":"Choose Primary";
        int lv=level(career.num("SELECT xp FROM person WHERE id=?",id));
        add(p,buttons,label+"  ·  "+data.weapon(settings.getInt(field,side?0:1)),()->{
            List<String> names=new ArrayList<>();List<Integer> indices=classChoices(data,side);
            for(int i:indices){
                names.add(data.weapon(i)+(lv<unlock(i,data)?"   ·   Lv "+unlock(i,data):""));
            }
            new PadDialog(this).setTitle(label).setItems(names.toArray(new String[0]),(d,j)->{
                int w=indices.get(j);if(lv<unlock(w,data)){msg("Unlocks at level "+unlock(w,data));return;}
                ClassDraft.quickWeapon(settings,key,side,w);showMenu(page);
            }).setNegativeButton("Back",null).show();
        });
    }
    private void classPage(LinearLayout p,List<Button> buttons){
        long id=owners[editSeat];if(id==0){add(p,buttons,"Choose profile",()->pick(editSeat,()->open(11)));add(p,buttons,"Back",this::backMenu);return;}
        int lv=level(career.num("SELECT xp FROM person WHERE id=?",id));
        String prefix=classPrefix(id,classDm);int activeSlot=settings.getInt(prefix+"active",0);
        MapData data=classDm?dmMaps[deathmatchMap]:maps[survivalMap];
        if(menuPage==11){
            draft=null;
            add(p,buttons,"Mode  ·  "+(classDm?"Deathmatch":"Zombies"),()->{classDm=!classDm;showMenu(11);});
            add(p,buttons,"Player "+(editSeat+1)+"  ·  "+career.name(id),()->{
                int next=1-editSeat;if(owners[next]==0){pick(next,()->{editSeat=next;showMenu(11);});return;}editSeat=next;showMenu(11);
            });
            for(int i=1;i<=5;i++){final int slot=i;
                add(p,buttons,(activeSlot==slot?"Active Class ":"Edit Class ")+slot,()->{draft=new ClassDraft(settings,prefix,slot,data.ids.size());open(19);});
            }
            if(activeSlot>0)add(p,buttons,"Equip default loadout",()->{settings.edit().putInt(prefix+"active",0).apply();showMenu(11);});
        }else if(draft!=null){
            info(p,"Class "+draft.slot+"   /   "+career.name(id)+"   /   "+(classDm?"Deathmatch":"Zombies"));
            for(int group=0;group<2;group++){final int pos=group;final boolean side=group==1;String key=side?"Sidearm":"Primary";
                boolean empty=!classDm&&!side&&draft.mapStarters;
                add(p,buttons,key+"  ·  "+(empty?"Map starters":data.weapon(draft.weapons[pos])),()->{
                    List<String> labels=new ArrayList<>();List<Integer> idx=new ArrayList<>();
                    for(int i:classChoices(data,side)){labels.add(data.weapon(i)+(lv<unlock(i,data)?"   ·   Lv "+unlock(i,data):""));idx.add(i);}
                    if(!classDm&&!side){labels.add("Map starters (pistol first)");idx.add(-1);}
                    new PadDialog(this).setTitle(key).setItems(labels.toArray(new String[0]),(d,j)->{
                        int index=idx.get(j);
                        if(index<0)draft.useMapStarters();
                        else{
                            if(lv<unlock(index,data)){msg("Unlocks at level "+unlock(index,data));return;}
                            draft.changeWeapon(pos,index);
                        }
                        showMenu(19);
                    }).show();
                });
                if(empty)continue;
                int w=draft.weapons[pos];boolean on=draft.allUnlockedSights||draft.dots[w];
                if(data.hasOptic.get(w))add(p,buttons,data.weapon(w)+" red dot  ·  "+(skill(id,data.ids.get(w))<dotXp?"Weapon Lv 3":on?"On":"Off"),()->{
                    if(skill(id,data.ids.get(w))<dotXp){msg("Requires "+dotXp+" weapon XP.");return;}
                    if(draft.allUnlockedSights){
                        draft.allUnlockedSights=false;
                        for(int slot=0;slot<2;slot++){
                            int gun=draft.weapons[slot];
                            draft.dots[gun]=(!draft.mapStarters||slot==1)&&data.hasOptic.get(gun)
                                &&skill(id,data.ids.get(gun))>=dotXp;
                        }
                    }
                    draft.dots[w]=!on;showMenu(19);
                });
            }
            for(int s=0;s<2;s++){
                final int pos=s;int active=draft.perks[s];
                if(pos==1&&lv<secondPerk){add(p,buttons,"Perk 2  ·  Locked Lv "+secondPerk,()->msg("Unlocks at player level "+secondPerk+"."));continue;}
                add(p,buttons,"Perk "+(s+1)+"  ·  "+(active<0?"None":perkNames[active]),()->{
                    String[] opts=new String[perkNames.length+1];opts[0]="None";
                    for(int k=0;k<perkNames.length;k++)opts[k+1]=perkNames[k]+"  ·  Lv "+perkLevel[k];
                    new PadDialog(this).setTitle("Perk").setItems(opts,(d,j)->{
                        int k=j-1;if(k>=0&&(lv<perkLevel[k]||draft.perks[1-pos]==k)){msg("Perk locked or already in use.");return;}
                        draft.perks[pos]=k;showMenu(19);
                    }).show();
                });
            }
            add(p,buttons,"Red dots  ·  "+(draft.allUnlockedSights?"All unlocked":"Per weapon"),()->{
                draft.allUnlockedSights=!draft.allUnlockedSights;showMenu(19);
            });
            add(p,buttons,"Save & Equip Class",()->{draft.equip(settings);open(11);});
        }
        add(p,buttons,"Back",this::backMenu);
    }
    private void prepareClass(int seat){
        int[] data=deployed[seat];Arrays.fill(data,0);Arrays.fill(data,0,6,-1);
        long id=owners[seat];String prefix=classPrefix(id,mode==2);int slot=settings.getInt(prefix+"active",0);
        if(slot<0||slot>5)slot=0;
        String c=prefix+slot+":";MapData ar=arsenal();
        boolean allDots=slot!=0&&settings.getBoolean(c+"allUnlockedSights",false);
        int[] gates=new int[ar.ids.size()];
        for(int i=0;i<ar.ids.size();i++){
            gates[i]=mode!=2&&ar.gates.get(i)>0?0:(ar.primaries.contains(i)?1:-1)*unlock(i,ar);
            data[7+i]=(int)Math.min(1_000_000_000L,Math.max(0L,skill(id,ar.ids.get(i))));
            if((slot>0||mode!=2)&&ar.hasOptic.get(i)&&data[7+i]>=dotXp&&(allDots||settings.getBoolean(c+"optic"+i,false)))data[6]|=1<<i;
        }
        data[PLAYER_OPTIONS]=settings.getInt("character:"+id,0);
        data[PLAYER_OPTIONS+1]=settings.getInt("skill",0);
        data[PLAYER_OPTIONS+2]=settings.getBoolean("Survival revives",true)?1:0;
        data[PLAYER_OPTIONS+3]=settings.getBoolean("Survival loot",true)?1:0;
        if(slot==0&&(mode!=2||(!settings.contains(c+"main")&&!settings.contains(c+"side")))){
            data[6]=ClassDraft.deployedSights(data[6],mode==2?1:-1,0);
            return;
        }
        int[] kit=ClassDraft.requested(settings,c,slot,mode==2);
        if(!nativePlayerKit(gates,level(baseXp[seat]),kit))throw new IllegalStateException("Invalid class roster");
        data[0]=kit[0];data[1]=kit[1]<0?0:kit[1];
        if(!allDots)data[6]=ClassDraft.deployedSights(data[6],data[0],data[1]);
        for(int i=2;i<4;i++){
            int k=kit[i];
            if(k>=0)data[2+k]=(int)Math.min(1_000_000_000L,Math.max(0L,skill(id,"perk:"+k)));
        }
    }
    private final Bitmap[] farmSheets=new Bitmap[2];
    private View farmView(boolean active){
        if(farmSheets[0]==null)for(int i=0;i<2;i++)try(InputStream in=getAssets().open(i==0?"miningRigSheet.png":"miningBlockSheet.png")){
            farmSheets[i]=BitmapFactory.decodeStream(in);
        }catch(IOException ex){android.util.Log.w("DeathHandLite","Farm artwork unavailable",ex);}
        return new View(this){
            final Paint paint=new Paint(Paint.ANTI_ALIAS_FLAG|Paint.FILTER_BITMAP_FLAG);
            final android.graphics.Rect src=new android.graphics.Rect(),dst=new android.graphics.Rect();
            protected void onDraw(Canvas c){
                boolean still=preference("reducedMotion");
                long t=still?0:android.os.SystemClock.uptimeMillis();
                for(int i=0;i<2;i++){
                    Bitmap sheet=farmSheets[i];if(sheet==null)continue;
                    int w=sheet.getWidth()/4, h=sheet.getHeight(),f=(int)(t/(i==1?250:active?143:500)%4);
                    int box=i==0?getWidth()*2/3:getWidth()/3;
                    float scale=Math.min(box/(float)w,getHeight()/(float)h);
                    int x=(i==0?0:getWidth()*2/3)+(box-(int)(w*scale))/2,y=(getHeight()-(int)(h*scale))/2;
                    src.set(w*f,0,w*(f+1),h);dst.set(x,y,x+(int)(w*scale),y+(int)(h*scale));c.drawBitmap(sheet,src,dst,paint);
                }
                if(!still&&isShown()&&hasWindowFocus())postInvalidateDelayed(active?140:250);
            }
            public void onWindowFocusChanged(boolean focus){super.onWindowFocusChanged(focus);if(focus)invalidate();}
        };
    }
    private void msg(String s){lastNotice=s;android.widget.Toast.makeText(this,s,android.widget.Toast.LENGTH_LONG).show();}
    private int level(long xp){return (int)(nativeProgress(xp)>>>32);}
    private static Careers.Result result(long id,int[] s){Careers.Result r=new Careers.Result(id,s[6],s[7],s[4],s[5],s[18],s[19]);r.healed=s[21];r.contactXp=s[32];return r;}
    private static String awardNames(int mask){
        ArrayList<String> items=new ArrayList<>();for(int i=0;i<8;i++)if((mask&(1<<i))!=0)items.add(Careers.AWARDS[i]);return String.join(" / ",items);
    }
    static String matchHighlight(int kills){return kills>=25?"25+ eliminations":kills>=10?"Double digits":kills>0?"On the board":"Match complete";}
    private void resultPage(String title,List<Careers.Result> list,int i){
        Careers.Result r=list.get(i);
        String name;boolean bot;long progress;
        try(Cursor profile=career.rows("SELECT name,bot,xp FROM person WHERE id=?",r.id)){
            if(!profile.moveToFirst()){open(0);return;}
            name=profile.getString(0);bot=profile.getInt(1)!=0;progress=nativeProgress(profile.getLong(2));
        }
        LinearLayout summary=new LinearLayout(this);summary.setOrientation(LinearLayout.VERTICAL);
        summary.setPadding(dp(18),dp(4),dp(18),dp(4));
        String team=r.team==null?"":r.team==0?"Red   /   ":"Blue   /   ";
        info(summary,title+"   ·   "+team+(r.outcome==null?"":r.outcome+"   ·   ")+(i+1)+"/"+list.size()).setTextColor(GOLD);
        info(summary,name+(bot?" [Bot]":"")+"   ·   "+matchHighlight(r.kills));
        info(summary,r.kills+" kills   "+r.deaths+" deaths   "+r.score+" score   "+r.points+" points left"+
                "\n"+r.shots+" shots   "+r.headshots+" headshots"+(r.revives==null?"":"   "+r.revives+" revives"));
        info(summary,"Level "+(progress>>>32)+"   /   +"+r.earnedXp+" XP"+(r.bonus>0?"   /   +"+r.bonus+" podium":"")).setTextColor(GOLD);
        android.widget.ProgressBar bar=new android.widget.ProgressBar(this,null,android.R.attr.progressBarStyleHorizontal);
        bar.setMax(1_000_000);bar.setProgress((int)progress);
        bar.setProgressTintList(android.content.res.ColorStateList.valueOf(GOLD));
        summary.addView(bar,new LinearLayout.LayoutParams(-1,dp(6)));
        if(r.newAwards!=0)info(summary,"New: "+awardNames(r.newAwards));
        // Reserve space for controller navigation on short landscape screens.
        ScrollView header=new ScrollView(this){
            @Override protected void onMeasure(int w,int h){
                int cap=getResources().getDisplayMetrics().heightPixels/2;
                if(MeasureSpec.getMode(h)!=MeasureSpec.UNSPECIFIED)cap=Math.min(cap,MeasureSpec.getSize(h));
                super.onMeasure(w,MeasureSpec.makeMeasureSpec(cap,MeasureSpec.AT_MOST));
            }
        };
        header.addView(summary);
        AlertDialog dialog=new PadDialog(this).setCustomTitle(header)
            .setItems(new String[]{"Next player","Previous player","Leaderboard","Continue","Play again"},(d,k)->{
                if(k<2)resultPage(title,list,Math.floorMod(i+(k==0?1:-1),list.size()));
                else if(k==2){returnToAwards=()->resultPage(title,list,i);rankPage=0;open(3);}
                else{boolean two=split;open(0);if(k==4)start(two);}
            }).setOnCancelListener(d->open(0)).create();
        dialog.setOnShowListener(d->{
            android.widget.ListView actions=dialog.getListView();actions.setFocusableInTouchMode(true);actions.requestFocusFromTouch();actions.setSelection(0);
        });
        dialog.show();
    }
    private static final String[] HELP={"Quick Start","Movement & View","Fight & Survive","Local Progress","Comfort & Privacy","Support & Known Issues"};
    private void helpTopics(Runnable back){
        new PadDialog(this).setTitle("How to Play").setItems(HELP,(d,i)->helpTopic(i,()->helpTopics(back)))
            .setNegativeButton("Back",(d,w)->{if(back!=null)back.run();}).setOnCancelListener(d->{if(back!=null)back.run();}).show();
    }
    private void helpTopic(int i,Runnable back){
        PadLayout layout=new PadLayout(settings,owners[0]);
        String[] copy={"Choose your profile, map and class. Zombies can be played solo. For split-screen, connect two controllers and choose a different profile for each player.",
            "On touch, hold the stick forward to sprint. Hold Fire to repeat at normal speed or drag it to track a target. Change either gesture in Settings. On controller, move with the left stick and look with the right. D-pad Up changes camera. Tap Select for the map or hold it for the scoreboard. Start pauses both seats.",
            PadLayout.BUTTONS[layout.buttonFor(2)]+" uses a nearby object or reloads. Hold it at a weapon wall to upgrade. "+PadLayout.BUTTONS[layout.buttonFor(4)]+" fits an optic. In Colditz, "+layout.healChord()+" activates the amulet.",
            "Competitive Zombies ranks the points you have left, not lifetime score. Your profile keeps its own XP, class, awards and farm. Farm trades take place on this device.",
            "Settings lets you change menu text size, controller hints and render scale. Choose Controls to rebind a profile. A profile PIN is optional; this offline game has no remote account recovery.",
            "Reconnect both assigned controllers to resume a split match. On a slow device try a lower world resolution. Include your app version, map, mode and steps in a report, never a PIN or a save file."};
        new PadDialog(this).setTitle(HELP[i]).setMessage(copy[i]).setPositiveButton("Back",(d,w)->{if(back!=null)back.run();})
            .setOnCancelListener(d->{if(back!=null)back.run();}).show();
    }
    private void enter(String title,boolean pin,java.util.function.Consumer<String> action){
        enter(title,pin,false,action);
    }
    private void enter(String title,boolean pin,boolean amount,java.util.function.Consumer<String> action){
        EditText field=new EditText(this);field.setSingleLine(true);
        field.setInputType(pin?18:amount?(android.text.InputType.TYPE_CLASS_NUMBER|android.text.InputType.TYPE_NUMBER_FLAG_DECIMAL):android.text.InputType.TYPE_CLASS_TEXT);
        field.setFilters(new android.text.InputFilter[]{new android.text.InputFilter.LengthFilter(pin?8:24)});
        LinearLayout panel=new LinearLayout(this);panel.setOrientation(LinearLayout.VERTICAL);panel.addView(field);
        LinearLayout keypad=new LinearLayout(this);keypad.setOrientation(LinearLayout.VERTICAL);panel.addView(keypad);
        Button first=null;
        {
            String[] rows=pin?new String[]{"12345","67890"}:amount?new String[]{"123","456","789","0."}:new String[]{"abcdefghij","klmnopqrst","uvwxyz0123","456789.-_ "};
            boolean[] caps={false};List<Button> letters=new ArrayList<>();
            List<Button> above=null;
            for(String row:rows){
                List<Button> current=new ArrayList<>();
                LinearLayout line=new LinearLayout(this);keypad.addView(line);
                for(char ch:row.toCharArray()){
                    Button key=new Button(this);key.setMinWidth(0);key.setMinimumWidth(0);key.setPadding(0,0,0,0);key.setAllCaps(false);
                    key.setFocusableInTouchMode(true);
                    key.setId(View.generateViewId());
                    if(!current.isEmpty()){Button left=current.get(current.size()-1);left.setNextFocusRightId(key.getId());key.setNextFocusLeftId(left.getId());}
                    if(above!=null&&current.size()<above.size()){Button up=above.get(current.size());up.setNextFocusDownId(key.getId());key.setNextFocusUpId(up.getId());}
                    current.add(key);
                    key.setText(ch==' '?"Space":String.valueOf(ch));if(Character.isLetter(ch))letters.add(key);
                    key.setOnClickListener(v->field.append(String.valueOf(caps[0]?Character.toUpperCase(ch):ch)));
                    line.addView(key,new LinearLayout.LayoutParams(0,dp(36),1));if(first==null)first=key;
                }
                above=current;
            }
            LinearLayout edit=new LinearLayout(this);keypad.addView(edit);
            if(!pin&&!amount){Button shift=new Button(this);shift.setText("Shift");shift.setOnClickListener(v->{caps[0]=!caps[0];
                for(Button b:letters){String name=b.getText().toString();b.setText(caps[0]?name.toUpperCase(Locale.ROOT):name.toLowerCase(Locale.ROOT));}});
                edit.addView(shift,new LinearLayout.LayoutParams(0,dp(38),1));}
            Button del=new Button(this);del.setText("Delete");del.setOnClickListener(v->{int end=field.length();if(end>0)field.getText().delete(end-1,end);});
            edit.addView(del,new LinearLayout.LayoutParams(0,dp(38),1));
        }
        ScrollView body=new ScrollView(this);body.addView(panel);
        AlertDialog dlg=new PadDialog(this).setTitle(title).setView(body).setNegativeButton("Cancel",null)
            .setPositiveButton("OK",(d,w)->{try{action.accept(field.getText().toString());}catch(IllegalArgumentException e){msg(e.getMessage());}}).create();
        TextView hint=new TextView(this);hint.setText("A: Type     B: Cancel     Start: OK");keypad.addView(hint);
        dlg.setOnKeyListener((d,k,ev)->{if(k!=KeyEvent.KEYCODE_BUTTON_START||controllers.isEmpty())return false;
            if(ev.getAction()==KeyEvent.ACTION_UP)dlg.getButton(AlertDialog.BUTTON_POSITIVE).performClick();return true;});
        Button initial=first;
        Runnable refresh=()->{
            boolean pad=!controllers.isEmpty();
            field.setShowSoftInputOnFocus(!pad);
            if(keypad.getVisibility()==(pad?View.VISIBLE:View.GONE))return;
            keypad.setVisibility(pad?View.VISIBLE:View.GONE);
            if(pad){
                android.view.inputmethod.InputMethodManager ime=(android.view.inputmethod.InputMethodManager)getSystemService(INPUT_METHOD_SERVICE);
                if(ime!=null)ime.hideSoftInputFromWindow(field.getWindowToken(),0);
                initial.requestFocusFromTouch();
            }else field.requestFocusFromTouch();
        };
        keypad.setVisibility(controllers.isEmpty()?View.VISIBLE:View.GONE);
        if(!controllers.isEmpty())dlg.getWindow().setSoftInputMode(WindowManager.LayoutParams.SOFT_INPUT_STATE_ALWAYS_HIDDEN);
        updateEntryPad=refresh;
        dlg.setOnDismissListener(d->{if(updateEntryPad==refresh)updateEntryPad=null;});
        dlg.show();refresh.run();
    }
    private void pick(int seat,Runnable done){
        List<String> names=new ArrayList<>();List<Long> ids=new ArrayList<>();
        try(Cursor c=career.rows("SELECT id,name FROM person WHERE bot=0 ORDER BY name")){
            while(c.moveToNext()){if(seat==1&&c.getLong(0)==owners[0])continue;ids.add(c.getLong(0));names.add(c.getString(1));}
        }
        names.add("Create new profile...");
        new PadDialog(this).setTitle("Choose player "+(seat+1)).setItems(names.toArray(new String[0]),(d,i)->{
            java.util.function.LongConsumer choose=id->{owners[seat]=id;if(owners[1-seat]==id)owners[1-seat]=0;done.run();};
            if(i>=ids.size())enter("Profile name",false,n->choose.accept(career.person(n,false)));
            else {long id=ids.get(i);
                if(career.locked(id))enter("Access PIN for "+names.get(i),true,v->{if(career.verify(id,v,false))choose.accept(id);else msg("Incorrect PIN or retry too soon.");});
                else choose.accept(id);
            }
        }).setNegativeButton("Cancel",null).show();
    }
    private TextView info(LinearLayout p,String text){
        TextView v=new TextView(this);v.setTextColor(INK);v.setTextSize(15*menuScale()/100f);v.setGravity(Gravity.CENTER);
        v.setText(text);v.setPadding(dp(8),dp(5),dp(8),dp(7));p.addView(v);return v;
    }
    private void detailTitle(CharSequence text){
        if(detailAction!=null)detailAction.setText(text);
        if(menuPage==MAP_PICKER && mapPreview!=null){
            int choice=menuRow>=0&&menuRow<(mode==2?MAP_NAMES.length:2)?menuRow:map;
            mapMarker.setText((choice==map?"ACTIVE":"PREVIEW")+"   /   "+MAP_NAMES[choice]);
            mapMarker.setTextColor(choice==map?GOLD:MENU_FOCUS);
            showFloorPlan(mapPreview,choice);
        }
        if(detailCopy==null)return;
        String action=text.toString().split(" *· *",2)[0];
        String desc=action.equals(REPORT)||action.equals(SUGGEST)?"Email draft to "+CONTACT:menuPage==0?switch(action){
            case "Horde Survival"->"Survive waves in Facility Bunker or Colditz Castle, alone, with bots or in split-screen.";
            case "Deathmatch"->MATCH_RULES[matchRule()]+"   /   "+matchTarget();
            case "Competitive Zombies"->"Survive together. The player with the most unspent points wins.";
            case "Split Screen"->"Choose a profile and controller for each player.";
            case "Mining farm"->"Spend Score Points on miners. Share block rewards and trade cards using GOLD.";
            case "Leaderboard"->"Cumulative standings and player run history.";
            case "Bot Setup"->"Set the number, skill and support behavior of AI players.";
            default->"";
        }:switch(action){
            case "Aim down sights"->"Toggle keeps sights raised until pressed again. Hold aims only while the button is held.";
            case "Split quality"->"Changes split-screen rendering resolution without changing single-player settings.";
            case "Controller layout"->"Choose a seat to change its button bindings and vertical look settings.";
            case "World resolution"->"Scales the 3D scene. Menus and HUD stay at display resolution.";
            case "Persistent corpses"->"Show fallen enemies on the floor in survival modes.";
            case "FPS cap"->"Limit frame delivery or follow the display refresh rate.";
            case "Filtering"->"Choose smooth or sharp texture sampling for the next match.";
            case "Controller hints"->"Show the menu controls along the bottom of the screen.";
            default->"";
        };
        detailCopy.setText(desc);detailCopy.setVisibility(desc.isEmpty()?View.GONE:View.VISIBLE);
    }
    private void caption(LinearLayout panel,String label){
        TextView v=info(panel,label);v.setGravity(Gravity.START);v.setTextColor(0xff9ce36b);v.setTypeface(Typeface.DEFAULT,Typeface.BOLD);
    }
    private int character(long owner){return Math.max(0,Math.min(2,settings.getInt("character:"+owner,0)));}
    private int playerLevel(long owner){return level(career.num("SELECT xp FROM person WHERE id=?",owner));}
    private ImageView portrait(int character){
        if(previewHeads[character]==null){
            try(InputStream in=getAssets().open("actor-"+character*8+".png")){
                Bitmap sheet=BitmapFactory.decodeStream(in);
                if(sheet!=null&&sheet.getWidth()>=8){previewHeads[character]=Bitmap.createBitmap(sheet,0,0,sheet.getWidth()/8,sheet.getHeight());sheet.recycle();}
            }catch(IOException e){android.util.Log.w("DeathHandLite","Operator preview unavailable",e);}
        }
        ImageView image=new ImageView(this);image.setScaleType(ImageView.ScaleType.FIT_CENTER);
        image.setContentDescription(OPERATORS[character]);image.setImageBitmap(previewHeads[character]);return image;
    }
    private void profileSummary(LinearLayout detail,long owner){
        caption(detail,career.name(owner));
        long xp=career.num("SELECT xp FROM person WHERE id=?",owner);
        try(Cursor c=career.summary(owner)){
            if(c.moveToFirst()){
                info(detail,"Level "+level(xp)+"    /    "+xp+" XP    /    "+c.getLong(0)+" career kills");
                info(detail,c.getLong(1)+" best score    /    Wave "+c.getLong(2)+" best    /    "+c.getLong(3)+" runs");
            }
        }
        LinearLayout row=new LinearLayout(this);detail.addView(row);
        for(int i=0;i<OPERATORS.length;i++){
            LinearLayout cell=new LinearLayout(this);cell.setOrientation(LinearLayout.VERTICAL);
            if(i==character(owner))cell.setBackgroundColor(0xff28352d);
            cell.addView(portrait(i),new LinearLayout.LayoutParams(-1,dp(85)));
            info(cell,OPERATORS[i]);
            final int choice=i;cell.setFocusable(false);cell.setOnClickListener(v->chooseCharacter(owner,choice));
            row.addView(cell,new LinearLayout.LayoutParams(0,-2,1));
        }
    }
    private void chooseCharacter(long owner,int index){
        settings.edit().putInt("character:"+owner,index).apply();showMenu(4);
    }
    private final Runnable tickFarm=new Runnable(){public void run(){
        if(playing||menuPage!=5||farmClock==null||isFinishing())return;
        long now=System.currentTimeMillis(),end=career.num("SELECT last FROM chain")+Careers.BLOCK;
        if(now>=end){career.settle(now);showMenu(5);return;}
        long s=Math.max(0,(end-now+999)/1000);
        farmClock.setText(String.format(Locale.US,"Block %,d   ·   Next block %02d:%02d",career.num("SELECT height FROM chain"),s/60,s%60));
        clock.postDelayed(this,1000);
    }};
    private void careerPage(int page,LinearLayout p,List<Button> buttons){
        long id=owners[0];
        if(page==4){
            add(p,buttons,"Settings",()->{settingsParent=4;open(1);});
            add(p,buttons,"Credits",this::credits);
            add(p,buttons,"What's New",()->showPatchHistory(null));
            add(p,buttons,"Export all profiles",()->savePicker(true));
            add(p,buttons,"Import save",()->savePicker(false));
            add(p,buttons,"Player 1  ·  "+career.name(id),()->pick(0,()->open(4)));
            add(p,buttons,"Player 2  ·  "+(owners[1]==0?"Choose profile":career.name(owners[1])),()->pick(1,()->open(4)));
            if(id!=0){boolean locked=career.locked(id);
                for(int n=0;n<OPERATORS.length;n++){final int choice=n;
                    add(p,buttons,"Character: "+OPERATORS[n]+(n==character(id)?"  ·  Selected":""),()->chooseCharacter(id,choice));}
                add(p,buttons,locked?"Remove access PIN":"Set optional PIN",()->editPin(id,4));
            }
        }else if(page==3){
            long asOf=System.currentTimeMillis();
            caption(p,"LOCAL LEADERBOARD");
            try(Cursor totals=career.recordTotals(humansOnly,weekly,asOf)){
                if(totals.moveToFirst()){
                    info(p,(weekly?"Last 7 days":"All time")+"    /    "+(humansOnly?"Humans only":"Humans and bots"));
                    info(p,totals.getLong(0)+" players    /    "+totals.getLong(1)+" runs");
                    info(p,totals.getLong(2)+" total score    /    "+totals.getLong(3)+" kills");
                }
            }
            add(p,buttons,"Find Player",()->enter("Find player by name",false,q->{
                List<String> names=new ArrayList<>();List<Long> ids=new ArrayList<>();
                try(Cursor c=career.rows("SELECT id,name,bot FROM person WHERE instr(lower(name),lower(?))>0 "+(humansOnly?"AND bot=0 ":"")+"ORDER BY name",q.trim())){
                    while(c.moveToNext()){ids.add(c.getLong(0));names.add(c.getString(1)+(c.getInt(2)!=0?" [Bot]":""));}}
                if(ids.isEmpty()){msg("No matching profiles.");return;}
                new PadDialog(this).setTitle("Find Player").setItems(names.toArray(new String[0]),(d,i)->{publicId=ids.get(i);open(7);}).setNegativeButton("Cancel",null).show();
            }));
            add(p,buttons,humansOnly?"Filter  ·  Humans only":"Filter  ·  Everyone",()->{humansOnly=!humansOnly;rankPage=0;showMenu(3);});
            add(p,buttons,"Period  ·  "+(weekly?"Last 7 days":"All time"),()->{
                weekly=!weekly;rankSort=rankSort.forPeriod(weekly);rankPage=0;showMenu(3);});
            add(p,buttons,"Rank by  ·  "+rankSort.label,()->{rankSort=rankSort.next(weekly);rankPage=0;showMenu(3);});
            if(rankPage>0)add(p,buttons,"Previous players",()->{rankPage--;open(3);});
            try(Cursor c=career.rankings(humansOnly,weekly,rankSort,rankPage,asOf)){int place=rankPage*10;
                if(c.getCount()==0)info(p,"No matching runs.");
                while(c.moveToNext()&&c.getPosition()<10){
                long viewed=c.getLong(0);
                String handle=(++place)+".  "+c.getString(1)+(c.getInt(2)==1?" [Bot]":"");
                add(p,buttons,handle+"   ·   "+c.getLong(rankSort.column),()->{publicId=viewed;open(7);});
                // Same filtered row as the action. No per-profile lookups, even on a full page.
                TextView record=info(p,handle+"    /    LV "+level(c.getLong(8))+"\nTotal "+c.getLong(3)+"    /    Best "+c.getLong(6)
                    +"    /    Kills "+c.getLong(4)+"    /    Runs "+c.getLong(7));
                record.setGravity(Gravity.START);record.setFocusable(false);
                record.setOnClickListener(v->{publicId=viewed;open(7);});
                }
                if(c.getCount()>10)add(p,buttons,"Next players",()->{rankPage++;open(3);});
            }
            if(settings.getInt("runs",0)>0)info(p,"Prior device-wide record (unassigned): "+settings.getInt("runs",0)+" matches, "+settings.getInt("kills",0)+" kills, best "+settings.getInt("best",0));
        }else if(page==7){
            try(Cursor profile=career.rows("SELECT name,bot,xp,gold,points FROM person WHERE id=?",publicId)){
                if(!profile.moveToFirst()){info(p,"Profile unavailable.");return;}
                long xp=profile.getLong(2);
                info(p,profile.getString(0)+(profile.getInt(1)==1?" [Bot]":"")+"   ·   Level "+level(xp)+"   ·   "+xp+" XP");
                info(p,Careers.gold(profile.getLong(3))+" GOLD   ·   "+profile.getLong(4)+" Score Points");
            }
            try(Cursor totals=career.summary(publicId)){
                if(totals.moveToFirst()){
                    info(p,"Career   /   "+totals.getLong(3)+" matches   ·   "+totals.getLong(0)+" kills   ·   "+totals.getLong(4)+" deaths");
                    info(p,"Score "+totals.getLong(5)+"   ·   Best "+totals.getLong(1)+"   ·   Best wave "+totals.getLong(2));
                }
            }
            int flags=0;try(Cursor c=career.rows("SELECT a FROM award WHERE p=? ORDER BY a",publicId)){while(c.moveToNext())flags|=1<<c.getInt(0);}
            info(p,flags==0?"No achievements yet":awardNames(flags));
            info(p,"Run history   ·   Page "+(runPage+1));
            if(runPage>0)add(p,buttons,"Newer runs",()->{runPage--;open(7);});
            try(Cursor c=career.history(publicId,runPage,HISTORY_PAGE)){
                if(c.getCount()==0)info(p,"No recorded runs.");
                while(c.moveToNext()&&c.getPosition()<HISTORY_PAGE){
                    String modeTitle=c.isNull(8)?MODES[c.getInt(1)]:MATCH_RULES[c.getInt(8)];
                    String label=MAP_NAMES[c.getInt(0)]+"   ·   "+modeTitle;
                    String when=c.getLong(6)>0?java.text.DateFormat.getDateTimeInstance().format(new java.util.Date(c.getLong(6))):"Date not recorded";
                    String detail=when+"\n"+c.getInt(2)+" kills   "+c.getInt(3)+" deaths\n"+historyScore(c)+(c.getInt(1)==2?"":"   ·   Wave "+c.getInt(5));
                    String result=detail+(c.isNull(10)?"":"\n"+c.getString(10))+(c.isNull(9)?"":c.getInt(9)==0?"   /   Red":"   /   Blue")
                        +(c.isNull(15)?"":"\n"+c.getLong(15)+" shots logged")
                        +(c.isNull(11)?"":"\n"+c.getInt(11)+" headshots")
                        +(c.isNull(12)?"":"   "+c.getInt(12)+" purchases")
                        +historyDetails(c);
                    add(p,buttons,"Run "+(runPage*HISTORY_PAGE+c.getPosition()+1)+"   ·   "+label+"   ·   "+c.getInt(4)+" score",
                        ()->new PadDialog(this).setTitle(label).setMessage(result).setPositiveButton("Back",null).show());
                }
                if(c.getCount()>HISTORY_PAGE)add(p,buttons,"Older runs",()->{runPage++;open(7);});
            }
        }else if(id==0){add(p,buttons,"Choose a profile",()->pick(0,()->open(page)));}
        else if(page==5){
            career.settle(System.currentTimeMillis());caption(p,"FARM OVERVIEW");farmClock=info(p,"");
            try(Cursor f=career.farmOverview(id)){
                if(f.moveToFirst()){
                    info(p,Careers.gold(f.getLong(1))+" GOLD    /    "+f.getLong(0)+" Score Points");
                    p.addView(farmView(f.getLong(4)>0),new LinearLayout.LayoutParams(-1,dp(115)));
                    info(p,f.getLong(2)+" miners    /    "+f.getLong(3)+" cards    /    "+(f.getLong(4)*.5)+" active power");
                    info(p,String.format(Locale.US,"Network power %.1f    /    Your share %.1f%%",f.getLong(5)*.5,
                        f.getLong(5)>0?100.*f.getLong(4)/f.getLong(5):0.));
                    info(p,"Next block reward: "+Careers.gold(f.getLong(5)>0?Careers.subsidy(f.getLong(6),f.getLong(7))+f.getLong(8):0)+" GOLD");
                    info(p,"Mined: "+Careers.gold(f.getLong(7))+" / 21,000,000 GOLD");
                    info(p,"Pending miner pool: "+Careers.gold(f.getLong(8))+" GOLD");
                    info(p,"Your estimated next fee share: "+Careers.gold(Careers.poolShare(f.getLong(8),f.getLong(4),f.getLong(5)))+" GOLD");
                    info(p,"Catch-up: "+Math.max(0L,(System.currentTimeMillis()-f.getLong(12))/Careers.BLOCK)+" blocks due");
                    info(p,"Ledger entries: "+f.getLong(9)+"    /    Card listings: "+f.getLong(10)+"    /    Miner listings: "+f.getLong(11));
                }
            }
            clock.post(tickFarm);
            if(career.num("SELECT crew FROM person WHERE id=?",id)==0)add(p,buttons,"Activate bot farm crew",()->{career.crew(id);open(5);});
            else {
                String[] opts=new String[Careers.MINERS.length];for(int i=0;i<opts.length;i++)opts[i]=Careers.MINERS[i]+"   ·   "+Careers.COST[i]+" pts   ·   "+(Careers.POWER[i]*.5)+" power";
                add(p,buttons,"Buy miners",()->new PadDialog(this).setTitle("Buy a miner with Score Points").setItems(opts,(d,k)->{
                    try{career.miner(id,k);open(5);}catch(IllegalArgumentException e){msg(e.getMessage());}
                }).setNegativeButton("Cancel",null).show());
            }
            add(p,buttons,"Card shop",()->open(6));add(p,buttons,"My cards",()->open(8));add(p,buttons,"Farm ledger",()->open(9));
            add(p,buttons,"My Miners",()->open(20));
            add(p,buttons,"Player market",()->open(10));
            add(p,buttons,"Send GOLD",()->recipient(id,to->enter("GOLD to "+career.name(to),false,true,amount->{
                long n=Careers.units(amount);confirm("Send "+Careers.gold(n)+" GOLD?","Fee: "+Careers.gold(Careers.sendFee(n))+" GOLD",()->career.send(id,to,n,null),5);
            })));
        }else if(page==6){
            for(int k=0;k<2;k++){final int kind=k;
                ImageView image=new ImageView(this);
                try(InputStream art=getAssets().open(k==0?"pink-card.png":"red-card.png")){image.setImageBitmap(BitmapFactory.decodeStream(art));}
                catch(IOException e){android.util.Log.w("DeathHandLite","Card art unavailable",e);}
                p.addView(image,new LinearLayout.LayoutParams(dp(145),dp(150)));
                long left=Careers.SUPPLY[k]-career.num("SELECT count(*) FROM card WHERE kind=?",k);
                add(p,buttons,Careers.CARD[k]+"   ·   "+left+"/"+Careers.SUPPLY[k]+" left",()->{
                    career.settle(System.currentTimeMillis());
                    new PadDialog(this).setTitle(Careers.CARD[kind]).setMessage(Careers.PRICE[kind]+" GOLD + "+Careers.gold(career.fee(kind))+" fee")
                    .setPositiveButton("Buy",(d,w)->{try{career.buyCard(id,kind);open(8);}catch(IllegalArgumentException e){msg(e.getMessage());}}).setNegativeButton("Cancel",null).show();
                });
            }
        }else if(page==8){
            if(career.num("SELECT count(*) FROM card WHERE p=?",id)==0)info(p,"No cards owned yet.");
            try(Cursor c=career.rows("SELECT kind,count(*) FROM card WHERE p=? GROUP BY kind ORDER BY kind",id)){while(c.moveToNext()){
                int k=c.getInt(0);
                ImageView art=new ImageView(this);try(InputStream in=getAssets().open(k==0?"pink-card.png":"red-card.png")){art.setImageBitmap(BitmapFactory.decodeStream(in));}catch(IOException ex){android.util.Log.w("DeathHandLite","Card art unavailable",ex);}
                p.addView(art,new LinearLayout.LayoutParams(dp(145),dp(150)));
                add(p,buttons,Careers.CARD[k]+"   ·   "+c.getInt(1)+" owned",()->{
                    List<String> labels=new ArrayList<>();List<Long> serials=new ArrayList<>();
                    try(Cursor s=career.rows("SELECT serial,equipped,listing.id FROM card LEFT JOIN listing ON asset='card:'||kind||':'||serial WHERE card.p=? AND kind=? ORDER BY serial",id,k)){while(s.moveToNext()){
                        serials.add(s.getLong(0));labels.add(s.getLong(0)+"/"+Careers.SUPPLY[k]+(!s.isNull(2)?"   ·   Listed":s.getInt(1)==1?"   ·   Equipped":""));}}
                    new PadDialog(this).setTitle(Careers.CARD[k]).setItems(labels.toArray(new String[0]),(d,j)->{
                        cardActions(id,k,serials.get(j));
                    }).setNegativeButton("Back",null).show();
                });
            }}
        }else if(page==20){
            try(Cursor c=career.rows("SELECT miner.id,kind,power,listing.id,price FROM miner LEFT JOIN listing ON asset=miner.id WHERE miner.p=? ORDER BY kind,miner.id",id)){
                if(c.getCount()==0)info(p,"No miners owned yet.");
                while(c.moveToNext()){
                    String key=c.getString(0),label=Careers.MINERS[c.getInt(1)]+" #"+key.substring(0,Math.min(8,key.length()));
                    boolean listed=!c.isNull(3);long lot=c.getLong(3);
                    add(p,buttons,label+"  ·  "+(listed?"Listed: "+Careers.gold(c.getLong(4))+" GOLD":(c.getInt(2)*.5)+" power"),()->{
                        if(listed)confirm("Withdraw listing?",label,()->career.cancel(id,lot),20);
                        else assetActions(id,key,label,20);
                    });
                }
            }
        }else if(page==10){
            add(p,buttons,"List or send an item",()->{
                List<String> k=new ArrayList<>(),names=new ArrayList<>();
                try(Cursor c=career.rows("SELECT kind,serial FROM card WHERE p=? ORDER BY kind,serial",id)){while(c.moveToNext()){k.add(Careers.cardKey(c.getInt(0),c.getLong(1)));names.add(Careers.CARD[c.getInt(0)]+" #"+c.getLong(1));}}
                try(Cursor c=career.rows("SELECT kind,id FROM miner WHERE p=? ORDER BY kind,id",id)){
                    while(c.moveToNext()){
                        String key=c.getString(1);
                        k.add(key);
                        names.add(marketMinerLabel(c.getInt(0),key));
                    }
                }
                if(k.isEmpty()){msg("No cards or miners owned.");return;}
                new PadDialog(this).setTitle("Choose item").setItems(names.toArray(new String[0]),(d,i)->{
                    assetActions(id,k.get(i),names.get(i),10);
                }).show();
            });
            try(Cursor c=career.rows("SELECT listing.id,listing.p,name,asset,price,miner.kind FROM listing JOIN person ON person.id=listing.p LEFT JOIN miner ON miner.id=asset ORDER BY listing.id")){
                while(c.moveToNext()){long lot=c.getLong(0),seller=c.getLong(1),price=c.getLong(4);
                    String key=c.getString(3),label;if(key.startsWith("card:")){String[] parts=key.split(":");label=Careers.CARD[Integer.parseInt(parts[1])]+" #"+parts[2];}else label=Careers.MINERS[c.getInt(5)];
                    long fee=key.startsWith("card:")?Careers.pricedFee(career.getReadableDatabase(),price):0;
                    add(p,buttons,label+"  ·  "+Careers.gold(price)+" GOLD  ·  "+c.getString(2),()->{
                        if(seller==id)confirm("Withdraw listing?",label,()->career.cancel(id,lot),10);
                        else confirm("Buy "+label+"?",Careers.gold(price)+" GOLD + "+Careers.gold(fee)+" fee",()->career.purchase(id,lot),10);
                    });
                }
            }
        }else if(page==9){
            info(p,"Transactions   ·   Page "+(ledgerPage+1));
            if(ledgerPage>0)add(p,buttons,"Newer transactions",()->{ledgerPage--;open(9);});
            try(Cursor c=career.ledgerHistory(ledgerSnapshot,ledgerPage,HISTORY_PAGE)){
                if(c.getCount()==0)info(p,"No GOLD transactions yet.");
                while(c.moveToNext()&&c.getPosition()<HISTORY_PAGE){
                    String label="Transaction #"+c.getLong(5),detail=c.getString(0)+"   ·   "+c.getString(1)+"\n"+Careers.gold(c.getLong(2))+" GOLD"+(c.isNull(3)?"":"   ·   Blocks "+c.getLong(3)+"–"+(c.getLong(3)+c.getLong(4)-1));
                    add(p,buttons,label+"   ·   "+c.getString(1),()->new PadDialog(this).setTitle(label).setMessage(detail).setPositiveButton("Back",null).show());
                }
                if(c.getCount()>HISTORY_PAGE)add(p,buttons,"Older transactions",()->{ledgerPage++;open(9);});
            }
        }
        if(page!=4||id!=0)add(p,buttons,page==4?"Continue":"Back",()->backMenu());
    }

    private void cardActions(long id,int kind,long serial){
        String key=Careers.cardKey(kind,serial),label=Careers.CARD[kind]+" "+serial+"/"+Careers.SUPPLY[kind];
        long lot=career.num("SELECT id FROM listing WHERE asset=? AND p=?",key,id);
        if(lot!=0){confirm("Withdraw listing?",label,()->career.cancel(id,lot),8);return;}
        boolean on=career.num("SELECT equipped FROM card WHERE p=? AND kind=? AND serial=?",id,kind,serial)!=0;
        new PadDialog(this).setTitle(label).setItems(new String[]{on?"Unequip":"Equip","List for GOLD","Send to profile"},(d,i)->{
            if(i==0){try{career.equip(id,kind,serial);open(8);}catch(IllegalArgumentException ex){msg(ex.getMessage());}}
            else tradeAction(id,key,label,8,i-1);
        }).setNegativeButton("Back",null).show();
    }
    static String marketMinerLabel(int kind,String key){
        // Windows saves can use short IDs such as rig-1.
        return Careers.MINERS[kind]+" · "+key.substring(0,Math.min(6,key.length()));
    }
    private void assetActions(long id,String key,String label,int page){
        new PadDialog(this).setTitle(label).setItems(new String[]{"List for GOLD","Send to profile"},(dlg,option)->{
            tradeAction(id,key,label,page,option);
        }).setNegativeButton("Back",null).show();
    }
    private void tradeAction(long id,String key,String label,int page,int option){
        if(option==0)enter("Asking price in GOLD",false,true,v->{career.list(id,key,Careers.units(v));open(page);});
        else recipient(id,to->confirm("Send "+label+" to "+career.name(to)+"?","Fee: "+(key.startsWith("card:")?Careers.gold(career.fee(Integer.parseInt(key.split(":")[1]))):"0")+" GOLD",()->career.send(id,to,0,key),page));
    }
    private void editPin(long id,int page){
        boolean locked=career.locked(id);
        enter(locked?"Current access PIN":"Choose 4 to 8 digits",true,v->{
            if(locked){if(!career.verify(id,v,true)){msg("PIN not accepted.");return;}}
            else career.setPin(id,v);open(page);
        });
    }
    private void confirm(String title,String detail,Runnable action,int page){
        new PadDialog(this).setTitle(title).setMessage(detail).setPositiveButton("Confirm",(d,w)->{
            try{action.run();open(page);}catch(IllegalArgumentException e){msg(e.getMessage());}
        }).setNegativeButton("Cancel",null).show();
    }
    private void recipient(long from,java.util.function.LongConsumer choose){
        List<String> labels=new ArrayList<>();List<Long> ids=new ArrayList<>();
        try(Cursor c=career.rows("SELECT id,name FROM person WHERE bot=0 AND id!=? ORDER BY name",from)){while(c.moveToNext()){ids.add(c.getLong(0));labels.add(c.getString(1));}}
        if(ids.isEmpty()){msg("Create another local profile first.");return;}
        new PadDialog(this).setTitle("Recipient").setItems(labels.toArray(new String[0]),(d,i)->choose.accept(ids.get(i))).setNegativeButton("Cancel",null).show();
    }

    private void adjustable(LinearLayout page,List<Button> list,String label,java.util.function.IntConsumer change){
        add(page,list,label,()->change.accept(1));
        list.get(list.size()-1).setTag(change);
    }
    private void horizontal(int direction){
        if(menuPage==MAP_PICKER){
            int count=menuButtons.length-1;
            if(count>0)selectMenuRow(menuRow==count&&direction>0?0:Math.floorMod(menuRow+direction,count));
            return;
        }
        if((menuPage!=1&&menuPage!=12&&menuPage!=17)||menuRow<0||menuRow>=menuButtons.length)return;
        Object action=menuButtons[menuRow].getTag();
        if(action instanceof java.util.function.IntConsumer)((java.util.function.IntConsumer)action).accept(direction);
    }
    private void add(LinearLayout page,List<Button> list,String text,Runnable action) {
        Button b=new Button(this);
        b.setText(text); b.setAllCaps(false); b.setTextSize(16*menuScale()/100f);
        b.setOnClickListener(v->{menuRow=list.indexOf(b);action.run();});
        b.setFocusable(true);
        b.setOnFocusChangeListener((v,focused)->{if(focused&&list.contains(b)){
            menuRow=list.indexOf(b);detailTitle(b.getText());}});
        b.setGravity(Gravity.CENTER_VERTICAL|Gravity.START);b.setPadding(dp(18),0,dp(12),0);
        android.graphics.drawable.StateListDrawable bg=new android.graphics.drawable.StateListDrawable();
        bg.addState(new int[]{android.R.attr.state_pressed},new android.graphics.drawable.ColorDrawable(0xffeac278));
        bg.addState(new int[]{android.R.attr.state_focused},new android.graphics.drawable.ColorDrawable(MENU_FOCUS));
        bg.addState(new int[]{},new android.graphics.drawable.ColorDrawable(0xff1a1e22));
        b.setBackgroundTintList(null);b.setBackground(bg);
        b.setTextColor(new android.content.res.ColorStateList(new int[][]{{android.R.attr.state_pressed},{android.R.attr.state_focused},{}},new int[]{0xff171b1e,0xff0a1d1a,INK}));
        b.setMinHeight(dp(48));LinearLayout.LayoutParams lp=new LinearLayout.LayoutParams(-1,-2);
        lp.bottomMargin=dp(5);
        page.addView(b,lp); list.add(b);
    }

    private void prepareBotClasses(int count) {
        MapData data=arsenal();
        int seed=matchId.hashCode();
        int[] gates=new int[data.ids.size()];
        int legacy=legacyCount(data);
        for(int i=0;i<gates.length;i++) gates[i]=nativeGate(i,data.gates.get(i),BEACON.equals(data.ids.get(i)),
                legacy,levelCount,mode==2?2:1,!data.primaries.contains(i));
        for(int i=0;i<count;i++){
            int slot=nativeBotIdentity(mode,seed,i);
            if(slot<0||slot>=Careers.BOT.length)throw new IllegalStateException("Invalid bot identity");
            botRoster[i]=slot;
            long id=botOwners[i]=career.person(Careers.BOT[slot],true);
            botStartXp[i]=career.num("SELECT xp FROM person WHERE id=?",id);
            int lv=level(botStartXp[i]);
            int[] kit=botClasses[i];
            Arrays.fill(kit,-1);
            int rotation=mode==2?(int)(career.lifetimeKills(id)%WEAPONS):0;
            if(!nativeSelectBot(gates,lv,slot,rotation,kit))throw new IllegalStateException("Invalid bot roster");
            for(int w=0;w<gates.length;w++)kit[6+w]=(int)skill(id,data.ids.get(w));
            for(int k=0;k<4;k++)if(kit[2+k]>=0)kit[2+k]=(int)skill(id,"perk:"+k);
        }
    }
    private void startSetup(int page,boolean two,boolean allies) {
        int requested=switch(page){case 13->0;case 15->1;case 16->2;case 14->mode;default->throw new IllegalArgumentException("Not a match setup");};
        if(mode!=requested)chooseMode(requested);
        int count=configuredBots(requested);
        bots=requested==2?Math.max(0,Math.min(11,count)):Math.min(3,Math.max(allies?1:0,count));
        if(page==13&&!two&&!allies)bots=0;
        map=requested==2?deathmatchMap:survivalMap;
        start(two);
    }
    private void start(boolean two) {
        if(two&&controllers.size()<2) {
            new PadDialog(this).setTitle("Two controllers required")
                .setMessage("Connect an Xbox-compatible controller for each player.").setPositiveButton("OK",null).show();
            return;
        }
        if(owners[0]==0){open(4);return;}
        if(!two && mode==2 && bots==0){msg("Solo Deathmatch requires at least one bot.");return;}
        if(two && owners[1]==0){pick(1,()->start(true));return;}
        matchId=java.util.UUID.randomUUID().toString();
        for(int s=0;s<(two?2:1);s++){
            matchPads[s]=new PadLayout(settings,owners[s]);
            handles[s]=career.name(owners[s]);skins[s]=career.skin(owners[s]);
            baseXp[s]=career.num("SELECT xp FROM person WHERE id=?",owners[s]);seenFlags[s]=0;matchAwards[s]=0;toastUntil[s]=0;
            prepareClass(s);
        }
        matchKeys=two?null:new KeyboardLayout(settings,owners[0]);
        split=two; paused=false; playing=true; resultRecorded=resultPending=false; worldReady=false; input.clear();
        Arrays.fill(mapOverlay,0);
        assignPads(controllers,menuPad,assigned);
        rememberSeatDevices();
        menuRepeat.stop();detailsRepeat.stop();
        if(two)android.util.Log.i("DeathHandLite","Seat assignment: P1="+padName(assigned[0])+"; P2="+padName(assigned[1]));
        settings.edit().putInt("map",survivalMap).putInt("deathmatchMap",deathmatchMap)
            .putInt("mode",mode).putInt("bots",bots).putBoolean("lastSplit",two).apply();
        state.set(new Status());
        root=new FrameLayout(this);
        int activeBots=Math.min(bots,mode==2?(two?10:11):3);
        prepareBotClasses(activeBots);
        loadSpeakerMix();
        game=new GameView(this,map,mode,two,activeBots,primary);
        overlay=new Overlay(this);
        root.addView(game,new FrameLayout.LayoutParams(-1,-1));
        root.addView(overlay,new FrameLayout.LayoutParams(-1,-1));
        touchToggle=new Button(this);
        touchToggle.setAllCaps(false); touchToggle.setTextSize(12); touchToggle.setFocusable(false);
        touchToggle.setTextColor(INK); touchToggle.setBackgroundTintList(android.content.res.ColorStateList.valueOf(0xc42d3843));
        touchToggle.setOnClickListener(v->{touchVisible=!touchVisible; input.clearTouch(); overlay.clear(); updateToggle();});
        // Keep the toggle clear of the map and pause hit areas on the physical right.
        FrameLayout.LayoutParams box=new FrameLayout.LayoutParams(dp(TOUCH_TOGGLE_WIDTH_DP),dp(42),Gravity.TOP|Gravity.RIGHT);
        box.topMargin=dp(4);box.rightMargin=dp(MAP_HIT_DP+4);
        root.addView(touchToggle,box);
        setContentView(root);
        updateToggle();
    }
    private static final String[] MATCH_RULES={"Free for All","Team Deathmatch","Search and Destroy","Hardpoint"};
    private String matchTarget(){
        return switch(matchRule()){
            case 1->"100 eliminations / 10 min";
            case 2->"First to 4 rounds";
            case 3->"120 points / 10 min";
            default->"30 eliminations / 10 min";
        };
    }
    private int matchRule(){return Math.max(0,Math.min(MATCH_RULES.length-1,settings.getInt("competitiveRule",settings.getBoolean("teamDeathmatch",false)?1:0)));}

    private void updateToggle() {
        if(touchToggle!=null) {
            touchToggle.setVisibility(!split&&!controllers.isEmpty()?View.VISIBLE:View.GONE);
            touchToggle.setText(touchVisible?"Hide touch":"Show touch");
        }
        if(overlay!=null) overlay.invalidate();
    }

    private void scanPads() {
        int before=controllers.size();
        boolean keyboard=physicalKeyboard(),keyboardChanged=keyboard!=hasMenuKeyboard;
        hasMenuKeyboard=keyboard;
        Set<Integer> found=new HashSet<>();
        for(int id:InputDevice.getDeviceIds()) {
            InputDevice device=InputDevice.getDevice(id);
            if(device!=null&&!device.isVirtual()&&(device.supportsSource(InputDevice.SOURCE_GAMEPAD)
                || device.supportsSource(InputDevice.SOURCE_JOYSTICK))) found.add(id);
        }
        boolean changed=controllers.removeIf(id->!found.contains(id));
        for(int id:InputDevice.getDeviceIds()) if(found.contains(id)&&!controllers.contains(id)) {controllers.add(id);changed=true;}
        if(before==0&&!controllers.isEmpty()) touchVisible=false;
        if(controllers.isEmpty()) touchVisible=true;
        if(changed) {
            menuRepeat.stop();detailsRepeat.stop();menuTriggers.clear();
            if(updateEntryPad!=null)updateEntryPad.run();
            input.clear();
            if(overlay!=null) overlay.clear();
            if(playing&&split&&(!controllers.contains(assigned[0])||!controllers.contains(assigned[1]))&&!paused) pauseGame(true);
            if(!playing&&menuButtons.length>0&&hasWindowFocus()) showMenu(menuPage);
        }
        if(keyboardChanged&&!changed&&!playing&&menuButtons.length>0&&hasWindowFocus())showMenu(menuPage);
        updateToggle();
    }
    @Override public void onInputDeviceAdded(int id){scanPads();}
    @Override public void onInputDeviceRemoved(int id){scanPads();}
    @Override public void onInputDeviceChanged(int id){scanPads();}

    private boolean isPad(KeyEvent ev) {
        return controllers.contains(ev.getDeviceId()) || (ev.getSource()&InputDevice.SOURCE_GAMEPAD)==InputDevice.SOURCE_GAMEPAD;
    }

    static void assignPads(List<Integer> available,int initiator,int[] seats){
        int one=available.contains(initiator)?initiator:available.contains(seats[0])?seats[0]:available.isEmpty()?-1:available.get(0);
        int two=seats[1]!=one&&available.contains(seats[1])?seats[1]:-1;
        if(two<0)for(int id:available)if(id!=one){two=id;break;}
        seats[0]=one;seats[1]=two;
    }
    private String padName(int id){InputDevice dev=InputDevice.getDevice(id);return dev==null?"None":dev.getName();}
    private static String descriptor(int id){
        InputDevice dev=InputDevice.getDevice(id);
        return dev==null||dev.getDescriptor()==null?"":dev.getDescriptor();
    }
    private void rememberSeatDevices(){for(int i=0;i<2;i++)seatDevices[i]=descriptor(assigned[i]);}
    static boolean restoreSeats(List<Integer> pads,Map<Integer,String> descriptors,int[] seats,String[] previous,int confirming){
        if(pads.size()<2)return false;
        int[] result={-1,-1};
        for(int i=0;i<2;i++)
            if(pads.contains(seats[i])&&(previous[i].isEmpty()||previous[i].equals(descriptors.get(seats[i]))))result[i]=seats[i];
        for(int i=0;i<2;i++){
            if(result[i]>=0||previous[i].isEmpty()||previous[i].equals(previous[1-i]))continue;
            int match=-1;
            for(int pad:pads)if(pad!=result[1-i]&&previous[i].equals(descriptors.get(pad))){
                if(match>=0){match=-1;break;}match=pad;
            }
            result[i]=match;
        }
        if(result[0]<0&&result[1]<0){
            if(!pads.contains(confirming))return false;
            result[0]=confirming;
        }
        for(int i=0;i<2;i++)if(result[i]<0){
            if(pads.contains(confirming)&&confirming!=result[1-i])result[i]=confirming;
            else for(int pad:pads)if(pad!=result[1-i]){result[i]=pad;break;}
        }
        System.arraycopy(result,0,seats,0,2);return true;
    }
    private int inputSeat(int device){
        if(!playing)return controllers.indexOf(device);
        if(!split&&!controllers.contains(assigned[0])&&controllers.contains(device))assigned[0]=device;
        return assigned[0]==device&&device>=0?0:split&&assigned[1]==device&&device>=0?1:-1;
    }

    static boolean acceptsMatchKey(boolean split,boolean pad,int seat,int key){
        if(pad)return seat>=0&&seat<(split?2:1);
        // System Back can pause split-screen without giving the keyboard a seat.
        return !split||key==KeyEvent.KEYCODE_BACK;
    }

    @Override public boolean dispatchKeyEvent(KeyEvent event) {
        int key=event.getKeyCode(), seat=inputSeat(event.getDeviceId());
        boolean pad=isPad(event), pressed=event.getAction()==KeyEvent.ACTION_DOWN;
        boolean first=pressed&&event.getRepeatCount()==0;
        if(!playing || paused) {
            if(!playing&&!pad&&!event.isAltPressed()&&!event.isMetaPressed()&&event.getAction()!=KeyEvent.ACTION_MULTIPLE){
                if(event.isCtrlPressed()&&(key==KeyEvent.KEYCODE_PAGE_UP||key==KeyEvent.KEYCODE_PAGE_DOWN)){
                    ScrollView panel=detailScroll!=null?detailScroll:actionScroll;
                    if(pressed&&panel!=null)panel.scrollBy(0,dp(key==KeyEvent.KEYCODE_PAGE_DOWN?150:-150));
                    return true;
                }
                if(!event.isCtrlPressed()){
                switch(key){
                    case KeyEvent.KEYCODE_Q:case KeyEvent.KEYCODE_E:case KeyEvent.KEYCODE_TAB:
                        if(first)sectionJump(section(menuPage)+(key==KeyEvent.KEYCODE_Q||event.isShiftPressed()?-1:1));return true;
                    case KeyEvent.KEYCODE_W:case KeyEvent.KEYCODE_DPAD_UP:
                        if(pressed)selectMenuRow(menuRow-1);return true;
                    case KeyEvent.KEYCODE_S:case KeyEvent.KEYCODE_DPAD_DOWN:
                        if(pressed)selectMenuRow(menuRow+1);return true;
                    case KeyEvent.KEYCODE_A:case KeyEvent.KEYCODE_DPAD_LEFT:case KeyEvent.KEYCODE_D:case KeyEvent.KEYCODE_DPAD_RIGHT:
                        if(pressed)horizontal(key==KeyEvent.KEYCODE_A||key==KeyEvent.KEYCODE_DPAD_LEFT?-1:1);return true;
                    case KeyEvent.KEYCODE_MOVE_HOME:case KeyEvent.KEYCODE_MOVE_END:
                        if(first)selectMenuRow(key==KeyEvent.KEYCODE_MOVE_HOME?0:menuButtons.length-1);return true;
                    case KeyEvent.KEYCODE_PAGE_UP:case KeyEvent.KEYCODE_PAGE_DOWN:
                        int step=menuPage==12?8:Math.min(6,Math.max(3,menuButtons.length/2));
                        if(pressed)selectMenuRow(menuRow+(key==KeyEvent.KEYCODE_PAGE_DOWN?step:-step));return true;
                    case KeyEvent.KEYCODE_ENTER:case KeyEvent.KEYCODE_NUMPAD_ENTER:case KeyEvent.KEYCODE_SPACE:
                        if(first&&menuButtons.length>0)menuButtons[menuRow].performClick();return true;
                    case KeyEvent.KEYCODE_Y:if(first)openControls();return true;
                    case KeyEvent.KEYCODE_F1:if(first)showStatus();return true;
                    case KeyEvent.KEYCODE_ESCAPE:if(first){if(menuPage!=0)backMenu();else menuButtons[menuButtons.length-1].performClick();}return true;
                }
                }
            }
            if(!playing&&pad) {
                if(key==KeyEvent.KEYCODE_BUTTON_Y){if(first)openControls();return true;}
                if(key==KeyEvent.KEYCODE_BUTTON_X){if(first)showStatus();return true;}
                if(key==KeyEvent.KEYCODE_BUTTON_L2||key==KeyEvent.KEYCODE_BUTTON_R2){
                    triggerTab(event.getDeviceId(),key==KeyEvent.KEYCODE_BUTTON_R2?2:1,pressed);return true;}
                if(first&&(key==KeyEvent.KEYCODE_BUTTON_L1||key==KeyEvent.KEYCODE_BUTTON_R1)){
                    sectionJump(section(menuPage)+(key==KeyEvent.KEYCODE_BUTTON_R1?1:-1));return true;}
                if(first&&key==KeyEvent.KEYCODE_DPAD_DOWN){moveMenu(1);return true;}
                if(first&&key==KeyEvent.KEYCODE_DPAD_UP){moveMenu(-1);return true;}
                if(key==KeyEvent.KEYCODE_DPAD_LEFT||key==KeyEvent.KEYCODE_DPAD_RIGHT){
                    if(pressed)horizontal(key==KeyEvent.KEYCODE_DPAD_RIGHT?1:-1);return true;
                }
                if(key==KeyEvent.KEYCODE_BUTTON_A){
                    if(menuConfirmPress.released(event)&&menuRow>=0&&menuRow<menuButtons.length){
                        if(controllers.contains(event.getDeviceId()))menuPad=event.getDeviceId();
                        menuButtons[menuRow].performClick();
                    }
                    return true;
                }
                if(first&&key==KeyEvent.KEYCODE_BUTTON_B){if(menuPage!=0)backMenu();else menuButtons[menuButtons.length-1].performClick();return true;}
            }
            return super.dispatchKeyEvent(event);
        }
        if(!acceptsMatchKey(split,pad,seat,key))return true;
        if(!pad&&key!=KeyEvent.KEYCODE_BACK&&key!=KeyEvent.KEYCODE_ESCAPE){
            key=matchKeys==null?KeyEvent.KEYCODE_UNKNOWN:matchKeys.logical(key);
        }
        if(key==KeyEvent.KEYCODE_BUTTON_START||key==KeyEvent.KEYCODE_ESCAPE||key==KeyEvent.KEYCODE_BACK||key==KeyEvent.KEYCODE_P) {
            if(gamePausePress.released(event))pauseGame(false);
            return true;
        }
        if(pad){
            if(key==KeyEvent.KEYCODE_DPAD_LEFT) supportLeft[seat]=pressed;
            if(mode==2&&key==KeyEvent.KEYCODE_BUTTON_R1){
                if(first&&supportLeft[seat])supportChord[seat]=true;
                if(supportChord[seat]){
                    if(first)input.button(seat,SUPPORT,true,true);
                    if(!pressed){supportChord[seat]=false;input.button(seat,SUPPORT,false,true);}
                    return true;
                }
            }
            if((key==KeyEvent.KEYCODE_DPAD_LEFT||key==KeyEvent.KEYCODE_DPAD_RIGHT)&&event.getRepeatCount()==0)
                input.button(seat,key==KeyEvent.KEYCODE_DPAD_LEFT?1<<26:1<<27,pressed);
            key=matchPads[seat].logicalKey(key);
        }
        if(split&&pad&&first&&(key==KeyEvent.KEYCODE_BUTTON_SELECT||key==KeyEvent.KEYCODE_DPAD_UP||key==KeyEvent.KEYCODE_BUTTON_R1))
            android.util.Log.d("DeathHandLite","Split input P"+(seat+1)+" "+KeyEvent.keyCodeToString(key));
        if(key==KeyEvent.KEYCODE_BUTTON_SELECT||key==KeyEvent.KEYCODE_TAB){
            int i=pad?seat:0;
            if(first){
                input.cancelWheel(i);
                mapPress[i].press(android.os.SystemClock.uptimeMillis());
            }else if(!pressed)mapOverlay[i]=mapPress[i].release(android.os.SystemClock.uptimeMillis(),mapOverlay[i]);
            return true;
        }
        int bit=switch(key) {
            case KeyEvent.KEYCODE_BUTTON_R2,KeyEvent.KEYCODE_F -> FIRE;
            case KeyEvent.KEYCODE_BUTTON_L2,KeyEvent.KEYCODE_Q -> ADS;
            case KeyEvent.KEYCODE_R -> RELOAD;
            case KeyEvent.KEYCODE_BUTTON_X -> SMART_USE;
            case KeyEvent.KEYCODE_E -> USE;
            case KeyEvent.KEYCODE_BUTTON_A -> state.get().seat[Math.max(0,seat)][0]<=0?USE:2048;
            case KeyEvent.KEYCODE_SPACE -> 2048;
            case KeyEvent.KEYCODE_C -> CROUCH;
            case KeyEvent.KEYCODE_Z -> PRONE;
            case KeyEvent.KEYCODE_BUTTON_Y,KeyEvent.KEYCODE_GRAVE -> SWITCH;
            case KeyEvent.KEYCODE_1,KeyEvent.KEYCODE_2,KeyEvent.KEYCODE_3,KeyEvent.KEYCODE_4,KeyEvent.KEYCODE_5,KeyEvent.KEYCODE_6 -> 1<<(20+key-KeyEvent.KEYCODE_1);
            case KeyEvent.KEYCODE_BUTTON_THUMBL -> RUN | (1<<19);
            case KeyEvent.KEYCODE_CTRL_LEFT -> 1<<19;
            case KeyEvent.KEYCODE_J -> 1<<26;
            case KeyEvent.KEYCODE_K -> SUPPORT;
            case KeyEvent.KEYCODE_L -> 1<<27;
            case KeyEvent.KEYCODE_SHIFT_LEFT -> RUN;
            case KeyEvent.KEYCODE_BUTTON_THUMBR,KeyEvent.KEYCODE_V -> MELEE;
            case KeyEvent.KEYCODE_T -> HEAL;
            case KeyEvent.KEYCODE_BUTTON_L1,KeyEvent.KEYCODE_O -> 512;
            case KeyEvent.KEYCODE_BUTTON_R1,KeyEvent.KEYCODE_G -> 1024;
            case KeyEvent.KEYCODE_DPAD_DOWN -> pad?PRONE:0;
            case KeyEvent.KEYCODE_DPAD_UP -> pad?VIEW:0;
            case KeyEvent.KEYCODE_F5 -> VIEW;
            case KeyEvent.KEYCODE_DPAD_RIGHT -> pad?CYCLE_ITEM:0;
            case KeyEvent.KEYCODE_H -> CYCLE_ITEM;
            case KeyEvent.KEYCODE_BUTTON_B -> 256;
            default -> 0;
        };
        if(bit!=0) {
            if(pad&&key==KeyEvent.KEYCODE_BUTTON_A&&!pressed){input.button(seat,USE,false);input.button(seat,2048,false);return true;}
            if(event.getRepeatCount()==0) input.button(pad?seat:0,bit,pressed,pad);
            return true;
        }
        if(!pad) switch(key) {
            case KeyEvent.KEYCODE_W:case KeyEvent.KEYCODE_S:case KeyEvent.KEYCODE_A:case KeyEvent.KEYCODE_D:
            case KeyEvent.KEYCODE_DPAD_LEFT:case KeyEvent.KEYCODE_DPAD_RIGHT:
            case KeyEvent.KEYCODE_DPAD_UP:case KeyEvent.KEYCODE_DPAD_DOWN:
                input.key(key,pressed);return true;
            default: break;
        }
        return super.dispatchKeyEvent(event);
    }

    private void moveMenu(int delta) {
        selectMenuRow(menuRow+delta);
    }
    private void selectMenuRow(int index) {
        if(menuButtons.length>0) {
            menuRow=Math.max(0,Math.min(index,menuButtons.length-1));
            menuButtons[menuRow].requestFocusFromTouch();
            menuButtons[menuRow].requestRectangleOnScreen(new android.graphics.Rect(0,0,menuButtons[menuRow].getWidth(),menuButtons[menuRow].getHeight()));
        }
    }

    private float axis(MotionEvent e,int axis) {
        InputDevice device=e.getDevice();
        InputDevice.MotionRange range=device==null?null:device.getMotionRange(axis,e.getSource());
        if(range==null) return 0;
        return PadLayout.axis(e.getAxisValue(axis),range.getFlat());
    }
    private void gameHat(MotionEvent e,int seat){
        for(int i=0;i<=e.getHistorySize();i++){
            boolean latest=i==e.getHistorySize();
            float x=latest?e.getAxisValue(MotionEvent.AXIS_HAT_X):e.getHistoricalAxisValue(MotionEvent.AXIS_HAT_X,i);
            float y=latest?e.getAxisValue(MotionEvent.AXIS_HAT_Y):e.getHistoricalAxisValue(MotionEvent.AXIS_HAT_Y,i);
            int now=(y>.5f?1:0)|(x>.5f?2:0)|(y<-.5f?4:0)|(x<-.5f?8:0),changed=now^hatMask[seat];
            hatMask[seat]=now;
            for(int bit=1;bit<=8;bit*=2)if((changed&bit)!=0){
                long t=latest?e.getEventTime():e.getHistoricalEventTime(i);
                dispatchKeyEvent(new KeyEvent(t,t,(now&bit)!=0?KeyEvent.ACTION_DOWN:KeyEvent.ACTION_UP,
                    bit==1?KeyEvent.KEYCODE_DPAD_DOWN:bit==2?KeyEvent.KEYCODE_DPAD_RIGHT:bit==4?KeyEvent.KEYCODE_DPAD_UP:KeyEvent.KEYCODE_DPAD_LEFT,0,0,e.getDeviceId(),0,0,InputDevice.SOURCE_GAMEPAD));
            }
        }
    }

    @Override public boolean dispatchGenericMotionEvent(MotionEvent e) {
        int seat=inputSeat(e.getDeviceId());
        if(seat>=0&&e.isFromSource(InputDevice.SOURCE_JOYSTICK)&&e.getDevice()!=null&&e.getAction()==MotionEvent.ACTION_MOVE) {
            if(!playing) {
                if(e.getDevice().getMotionRange(MotionEvent.AXIS_LTRIGGER)!=null||e.getDevice().getMotionRange(MotionEvent.AXIS_BRAKE)!=null)
                    triggerTab(e.getDeviceId(),1,Math.max(e.getAxisValue(MotionEvent.AXIS_LTRIGGER),e.getAxisValue(MotionEvent.AXIS_BRAKE))>.45f);
                if(e.getDevice().getMotionRange(MotionEvent.AXIS_RTRIGGER)!=null||e.getDevice().getMotionRange(MotionEvent.AXIS_GAS)!=null)
                    triggerTab(e.getDeviceId(),2,Math.max(e.getAxisValue(MotionEvent.AXIS_RTRIGGER),e.getAxisValue(MotionEvent.AXIS_GAS))>.45f);
                menuRepeat.sample(e.getDeviceId(),PadDialog.direction(e));
                float details=e.getAxisValue(PadLayout.lookAxis(e,true));
                detailsRepeat.sample(e.getDeviceId(),Math.abs(details)>.35f?(details>0?1:-1):0);
                return true;
            }
            if(!paused&&seat<(split?2:1)) {
                gameHat(e,seat);
                input.pad(seat,-axis(e,MotionEvent.AXIS_Y),axis(e,MotionEvent.AXIS_X),
                    axis(e,PadLayout.lookAxis(e,false)),axis(e,PadLayout.lookAxis(e,true)),
                    PadLayout.trigger(e.getAxisValue(MotionEvent.AXIS_RTRIGGER),e.getAxisValue(MotionEvent.AXIS_GAS)),
                    PadLayout.trigger(e.getAxisValue(MotionEvent.AXIS_LTRIGGER),e.getAxisValue(MotionEvent.AXIS_BRAKE)));
                return true;
            }
        }
        if(playing&&!split&&!paused&&e.getSource()==InputDevice.SOURCE_MOUSE_RELATIVE) {
            if(e.getActionMasked()==MotionEvent.ACTION_MOVE)relativeMouse(e);
            return true;
        }
        return super.dispatchGenericMotionEvent(e);
    }

    private void pauseGame(boolean disconnected) {
        if(!playing||paused)return;
        paused=true; gamePausePress.clear(); input.clear();
        if(overlay!=null) overlay.clear();
        pauseChoices(disconnected);
    }
    private void pauseChoices(boolean disconnected){
        final int[] confirmed={-1};
        AlertDialog box=new PadDialog(this).setTitle(disconnected?"Controller disconnected":"Paused")
            .setItems(new String[]{"Controls","Settings","How to Play","Credits","What's New",REPORT,SUGGEST,"Exit Game"},(d,i)->{
                if(i==0)pauseControls(0,true);
                else if(i==1)pauseSettings();
                else if(i==2)helpTopics(()->pauseChoices(false));
                else if(i==3)new PadDialog(this).setTitle("Credits").setMessage(CREDITS).setPositiveButton("Back",(b,w)->pauseChoices(false)).setOnCancelListener(b->pauseChoices(false)).show();
                else if(i==4)showPatchHistory(()->pauseChoices(false));
                else if(i==5||i==6){
                    pauseChoices(disconnected);
                    composeFeedback(i==5);
                }
                else confirmExit(()->pauseChoices(false));
            })
            .setPositiveButton("Resume",null)
            .setNegativeButton("Main menu",(d,w)->leaveMatch(()->showMenu(0))).setCancelable(false).create();
        box.setOnShowListener(d->{
            if(disconnected)box.getButton(AlertDialog.BUTTON_POSITIVE).setText("Reconnect, then P1 Start");
            box.getListView().setFocusableInTouchMode(true);
            box.getListView().requestFocusFromTouch();box.getListView().setSelection(0);
            box.getButton(AlertDialog.BUTTON_POSITIVE).setOnClickListener(v->{
            if(split&&controllers.size()<2) return;
            if(split){
                Map<Integer,String> devices=new HashMap<>();
                for(int id:controllers)devices.put(id,descriptor(id));
                if(!restoreSeats(controllers,devices,assigned,seatDevices,confirmed[0]))return;
                rememberSeatDevices();
                if(disconnected)android.util.Log.i("DeathHandLite","Seats restored: P1="+padName(assigned[0])+"; P2="+padName(assigned[1]));
            }
            paused=false; gamePausePress.clear(); input.clear(); box.dismiss();
        });});
        PauseKeyPress resumeKey=new PauseKeyPress();
        box.setOnKeyListener((d,key,event)->{
            if(key!=KeyEvent.KEYCODE_BACK&&key!=KeyEvent.KEYCODE_BUTTON_START&&key!=KeyEvent.KEYCODE_ESCAPE)return false;
            if(resumeKey.released(event)){confirmed[0]=event.getDeviceId();box.getButton(AlertDialog.BUTTON_POSITIVE).performClick();}
            return true;
        });
        box.show();
    }
    private void relativeMouse(MotionEvent e){
        float dx=e.getAxisValue(MotionEvent.AXIS_RELATIVE_X),dy=e.getAxisValue(MotionEvent.AXIS_RELATIVE_Y);
        if(dx==0&&dy==0){dx=e.getX();dy=e.getY();}
        input.mouse(dx,dy);
    }
    private void pauseSettings(){
        PadLayout look=matchPads[0];
        String[] choices={"Controls","Aim down sights: "+(look.toggleAds?"Toggle":"Hold"),"Sound: "+(mute?"Off":"On"),"Exit Game"};
        new PadDialog(this).setTitle("Settings").setItems(choices,(d,i)->{
            if(i==0){pauseControls(0,false);return;}
            if(i==3){confirmExit(this::pauseSettings);return;}
            if(i==1){look.flipAim();}
            if(i==2)toggleMute();
            pauseSettings();
        }).setNegativeButton("Back",(d,w)->pauseChoices(false)).setOnCancelListener(d->pauseChoices(false)).show();
    }
    private void confirmExit(Runnable back){
        new PadDialog(this).setTitle("Exit this match and close the game?").setPositiveButton("Exit",(b,w)->{
            leaveMatch(this::finish);
        }).setNegativeButton("Cancel",(b,w)->back.run()).setOnCancelListener(d->back.run()).show();
    }
    private void pauseControls(int seat,boolean direct){
        PadLayout layout=matchPads[seat];
        List<String> choices=new ArrayList<>();
        for(int i=0;i<PadLayout.ACTIONS.length;i++)choices.add(PadLayout.ACTIONS[i]+": "+PadLayout.BUTTONS[layout.buttonFor(i)]);
        choices.add("Vertical sensitivity: "+Math.round(layout.vertical*100)+"%");choices.add("Invert Y: "+(layout.invert?"On":"Off"));
        choices.add("Aim down sights: "+(layout.toggleAds?"Toggle":"Hold"));
        choices.add(String.format(Locale.US,"Look sensitivity: %.2f",layout.sensitivity));
        if(split)choices.add("Switch player");
        new PadDialog(this).setTitle("Controls: "+handles[seat]).setItems(choices.toArray(new String[0]),(d,i)->{
            if(i<PadLayout.ACTIONS.length)new PadDialog(this).setTitle(PadLayout.ACTIONS[i]).setSingleChoiceItems(PadLayout.BUTTONS,layout.buttonFor(i),(box,k)->{
                layout.bind(i,k);box.dismiss();pauseControls(seat,direct);}).setOnCancelListener(b->pauseControls(seat,direct)).setNegativeButton("Cancel",(b,w)->pauseControls(seat,direct)).show();
            else if(i==PadLayout.ACTIONS.length){layout.cycleVertical();pauseControls(seat,direct);}
            else if(i==PadLayout.ACTIONS.length+1){layout.flipVertical();pauseControls(seat,direct);}
            else if(i==PadLayout.ACTIONS.length+2){layout.flipAim();pauseControls(seat,direct);}
            else if(i==PadLayout.ACTIONS.length+3)new PadDialog(this).setTitle("Look sensitivity").setItems(new String[]{"Decrease","Increase"},(b,j)->{layout.adjustSensitivity(j==0?-1:1);pauseControls(seat,direct);}).setNegativeButton("Back",(b,w)->pauseControls(seat,direct)).setOnCancelListener(b->pauseControls(seat,direct)).show();
            else pauseControls(1-seat,direct);
        }).setNegativeButton("Back",(d,w)->{if(direct)pauseChoices(false);else pauseSettings();})
            .setOnCancelListener(d->{if(direct)pauseChoices(false);else pauseSettings();}).show();
    }

    static String historyScore(Cursor c){
        // Older Windows saves recorded score, but not the unspent balance.
        return c.getInt(4)+" score"+(c.isNull(7)?"":"   "+c.getLong(7)+" points left");
    }
    private static String historyDetails(Cursor c){
        StringBuilder info=new StringBuilder();
        if(!c.isNull(16))info.append("\n+").append(c.getLong(16)).append(" XP");
        if(!c.isNull(17)){
            long seconds=c.getLong(17)/1000;
            info.append(String.format(java.util.Locale.US,"\nTime %d:%02d",seconds/60,seconds%60));
        }
        String[] labels={"Damage dealt","Damage taken","Downs","Revives","Heals","HP restored","Waves survived"};
        for(int i=0;i<labels.length;i++){
            if(c.isNull(18+i))continue;
            long n=c.getLong(18+i);
            info.append('\n').append(labels[i]).append(": ");
            if(i==0||i==1||i==5)info.append(java.math.BigDecimal.valueOf(n,2).stripTrailingZeros().toPlainString());
            else info.append(n);
        }
        return info.toString();
    }
    private Runnable recordResults(Status status,boolean abandoned,Runnable after) {
        int[] a=status.seat[0];
        long winner=0;
        List<Careers.Result> all=new ArrayList<>();
        for(int i=0;i<(split?2:1);i++){Careers.Result r=result(owners[i],status.seat[i]);r.newAwards=matchAwards[i];
            for(int w=0;w<arsenal().ids.size();w++)r.gains.put(arsenal().ids.get(w),status.gain[i][w]);
            for(int k=0;k<4;k++)if(deployed[i][2+k]>=0)r.gains.put("perk:"+k,status.gain[i][WEAPONS]);all.add(r);}
        for(int i=0;i<game.bots;i++){
            Careers.Result bot=Careers.Result.bot(botOwners[i],status.bots,i,status.details,all.size());
            for(int w=0;w<arsenal().ids.size();w++)bot.gains.put(arsenal().ids.get(w),status.botGain[i][w]);
            for(int k=0;k<4;k++)if(botClasses[i][2+k]>=0)bot.gains.put("perk:"+k,status.botGain[i][WEAPONS]);
            all.add(bot);
        }
        int[] rows=new int[all.size()*4];
        for(int i=0;i<all.size();i++){
            Careers.Result r=all.get(i);
            rows[i*4]=r.kills; rows[i*4+1]=r.deaths;
            rows[i*4+2]=r.score; rows[i*4+3]=r.points;
        }
        int contest=mode==2 && game.team ? 3 : mode;
        if(!nativeStandings(contest,split?2:1,abandoned,status.teamTotal(game.rule,0),
                status.teamTotal(game.rule,1),rows))throw new IllegalStateException("Invalid match roster");
        String[] outcomes={"Left match","Survival complete","Draw","Won","Lost"};
        String placementTitle="Draw";
        for(int i=0;i<all.size();i++){
            Careers.Result row=all.get(i);
            row.elapsedMs=a[10]*1000L;
            row.combat(status.details,i);
            if(mode==2)row.rule=game.rule;
            if(game.team)row.team=i&1;
            row.outcome=outcomes[rows[i*4]];
            int bonus=row.bonus=rows[i*4+1];
            row.score+=bonus; row.points+=bonus;
            if(rows[i*4]==3){
                if(mode==1)winner=row.id;
                if(mode==2)placementTitle=game.team?(row.team==0?"Red team wins":"Blue team wins"):career.name(row.id)+" wins";
            }
        }
        career.finish(matchId,map,mode,a[8],all,winner);
        if(abandoned)return after;
        String title=mode==2?placementTitle:mode==1?(winner==0?"Tie":career.name(winner)+" wins"):"After action";
        return ()->resultPage(title,all,0);
    }

    private void leaveMatch(Runnable after){
        if(!worldReady||resultRecorded){after.run();return;}
        finishMatch(true,after);
    }

    private void finishMatch(boolean abandoned,Runnable after){
        GameView view=game;
        if(view==null||!playing||resultRecorded||resultPending)return;
        resultPending=true;paused=true;input.clear();
        view.queueEvent(()->{
            // This runs after any in-flight simulation step, while its GL thread still owns the match.
            view.collectActions();
            Status terminal=view.finalStatus();
            runOnUiThread(()->commitResults(view,terminal,abandoned,after));
        });
    }

    private void commitResults(GameView view,Status terminal,boolean abandoned,Runnable after){
        if(view!=game||isDestroyed()||!playing||resultRecorded)return;
        Runnable next=null;
        boolean saved=false;
        try{
            if(view.persistActions()&&terminal!=null){
                next=recordResults(terminal,abandoned,after);
                saved=true;
            }
        }catch(android.database.SQLException e){
            android.util.Log.e("DeathHandLite","Match result transaction failed",e);
        }
        if(!saved){
            // Keep the match frozen and block the end-of-frame callback from
            // queuing duplicates. Retry the same snapshot, never a new match.
            new PadDialog(this).setTitle("Match not saved")
                .setMessage("Check available storage, then retry to keep this match and its rewards.")
                .setCancelable(false).setPositiveButton("Retry",(d,w)->{
                    if(terminal!=null)commitResults(view,terminal,abandoned,after);
                    else if(view==game){resultPending=false;finishMatch(abandoned,after);}
                }).show();
            return;
        }
        resultRecorded=true;
        resultPending=false;
        if(next!=null)next.run();
    }

    private static final int EXPORT_SAVE=5201, IMPORT_SAVE=5202;
    static Intent saveIntent(boolean export){
        Intent intent=new Intent(export?Intent.ACTION_CREATE_DOCUMENT:Intent.ACTION_OPEN_DOCUMENT);
        intent.addCategory(Intent.CATEGORY_OPENABLE);
        intent.setType(export?"application/octet-stream":"*/*");
        intent.putExtra(android.provider.DocumentsContract.EXTRA_INITIAL_URI,android.net.Uri.parse(
            "content://com.android.externalstorage.documents/document/primary%3ADownload"));
        if(export)intent.putExtra(Intent.EXTRA_TITLE,"Death-Hand-Lite-"+
            java.time.LocalDate.now()+".dhlsave");
        return intent;
    }
    private void savePicker(boolean export){
        try{startActivityForResult(saveIntent(export),export?EXPORT_SAVE:IMPORT_SAVE);}
        catch(android.content.ActivityNotFoundException e){msg("No file picker is available.");}
    }

    @Override protected void onActivityResult(int request,int result,Intent data){
        super.onActivityResult(request,result,data);
        if((request!=IMPORT_SAVE&&request!=EXPORT_SAVE)||result!=RESULT_OK||data==null||data.getData()==null)return;
        android.net.Uri chosen=data.getData();
        transfer(request==EXPORT_SAVE?"Packing profiles and history...":"Reading profiles...",()->{
            java.io.File file=java.io.File.createTempFile("lite-transfer-",".tmp",getCacheDir());
            boolean keep=false;
            try{
                if(request==EXPORT_SAVE){
                    try(Careers db=new Careers(getApplicationContext());
                        java.io.OutputStream temp=new java.io.BufferedOutputStream(new java.io.FileOutputStream(file))){
                        SaveTransfer.write(db,settings,temp);
                    }
                    try(InputStream in=new java.io.FileInputStream(file);
                        java.io.OutputStream out=getContentResolver().openOutputStream(chosen,"wt")){
                        if(out==null)throw new IOException("Cannot write the selected file.");
                        PortableSave.write(in,file.length(),out);
                    }
                    return ()->msg("All profiles exported.");
                }
                try(InputStream in=getContentResolver().openInputStream(chosen)){
                    if(in==null)throw new IOException("Cannot read the selected file.");
                    SaveTransfer.stage(in,file);
                }
                org.json.JSONObject save=SaveTransfer.preview(file);
                keep=true;
                return ()->{
                    if(isDestroyed()||isFinishing()){file.delete();return;}
                    try{chooseSaveProfiles(save,file);}
                    catch(Exception e){file.delete();msg("Save transfer failed: "+e.getMessage());}
                };
            }finally{if(!keep)file.delete();}
        });
    }

    private void transfer(String label,java.util.concurrent.Callable<Runnable> job){
        android.app.AlertDialog wait=new android.app.AlertDialog.Builder(this).setMessage(label).setCancelable(false).show();
        new Thread(()->{
            Runnable done;
            try{done=job.call();}
            catch(Exception error){done=()->{if(!isDestroyed())msg("Save transfer failed: "+error.getMessage());};}
            Runnable notify=done;
            runOnUiThread(()->{if(!isDestroyed())wait.dismiss();notify.run();});
        },"LiteSaveTransfer").start();
    }

    private void chooseSaveProfiles(org.json.JSONObject save,java.io.File file) throws Exception {
        java.util.List<org.json.JSONArray> rows=SaveTransfer.profiles(save);
        String[] names=new String[rows.size()];
        long[] ids=new long[rows.size()];
        for(int i=0;i<rows.size();i++){ids[i]=rows.get(i).getLong(0);names[i]=rows.get(i).getString(1);}
        new PadDialog(this).setTitle("Import Lite save")
            .setMessage("Choose profiles from Windows or Android to add here without the shared economy. Restore all replaces every profile and the shared farm on this device. Export your current save first.")
            .setOnCancelListener(dialog->file.delete()).setNegativeButton("Cancel",(cancel,which)->file.delete())
            .setNeutralButton("Select profiles",(d,w)->{
                boolean[] enabled=new boolean[ids.length];
                new PadDialog(this).setTitle("Choose profiles").setMultiChoiceItems(names,enabled,(box,i,checked)->enabled[i]=checked)
                    .setOnCancelListener(dialog->file.delete()).setNegativeButton("Cancel",(cancel,which)->file.delete()).setPositiveButton("Import selected",(box,i)->{
                        java.util.Set<Long> keep=new java.util.HashSet<>();
                        for(int j=0;j<ids.length;j++)if(enabled[j])keep.add(ids[j]);
                        if(keep.isEmpty()){file.delete();msg("Choose at least one profile.");return;}
                        restoreSave(file,save,keep,false);
                    }).show();
            })
            .setPositiveButton("Restore all",(d,w)->new PadDialog(this).setTitle("Replace this device's save?")
                .setMessage("This replaces all profiles, records and the shared farm on this device. Export your current save first to keep a copy.")
                .setOnCancelListener(dialog->file.delete()).setNegativeButton("Cancel",(cancel,which)->file.delete()).setPositiveButton("Replace",(box,i)->restoreSave(file,save,java.util.Collections.emptySet(),true)).show()).show();
    }

    private void restoreSave(java.io.File file,org.json.JSONObject save,java.util.Set<Long> ids,boolean all){
        transfer("Restoring profiles and match history...",()->{
            try(Careers db=new Careers(getApplicationContext())){
                try{
                    SaveTransfer.restore(db,settings,save,ids,all,file);
                }catch(Exception failed){
                    try{
                        SaveTransfer.recoverSettings(db,settings);
                    }catch(IOException | RuntimeException blocked){
                        android.util.Log.e("DeathHandLite","Restore still requires recovery",blocked);
                        return ()->{
                            if(!isDestroyed()&&!isFinishing())
                                fatal("Save recovery is pending. Check storage and reopen Lite before playing.");
                        };
                    }
                    throw failed;
                }
            }finally{file.delete();}
            return ()->{
                if(isDestroyed()||isFinishing())return;
                if(all){owners[0]=owners[1]=0;loadDeviceSettings();open(4);}
                msg(all?"Complete save restored. Choose your profile.":"Selected profiles imported.");
            };
        });
    }

    @Override public void onBackPressed(){if(playing)pauseGame(false);else if(menuPage!=0)backMenu();else super.onBackPressed();}
    @Override public void onWindowFocusChanged(boolean focused) {
        super.onWindowFocusChanged(focused);
        if(!focused){menuRepeat.stop();detailsRepeat.stop();menuTriggers.clear();menuConfirmPress.clear();gamePausePress.clear();}
        if(focused) getWindow().getDecorView().setSystemUiVisibility(5894);
    }
    @Override protected void onPause() {
        super.onPause();
        menuRepeat.stop();detailsRepeat.stop();
        input.clear();
        if(game!=null) {
            game.onPause();
            if(overlay!=null) overlay.clear();
        }
        if(audio!=null) audio.autoPause();
    }
    @Override protected void onResume() {
        super.onResume();
        if(manager!=null) scanPads();
        if(game!=null) game.onResume();
        if(audio!=null) audio.autoResume();
    }
    @Override protected void onDestroy() {
        if(manager!=null) manager.unregisterInputDeviceListener(this);
        if(audio!=null) {audio.release();audio=null;}
        clock.removeCallbacksAndMessages(null);
        if(career!=null)career.close();
        super.onDestroy();
    }

    private int dp(float value){return Math.round(value*getResources().getDisplayMetrics().density);}

    private final class GameView extends GLSurfaceView implements GLSurfaceView.Renderer {
        final FramePacer pacer=new FramePacer();
        final int cap=fpsCap();
        final int comfort=(preference("reducedMotion")?1:0)|(preference("reducedShake")?2:0)|(preference("persistentCorpses")?0:4);
        final boolean diagnostic=preference("diagnostics");
        final boolean captions=preference("guardSubtitles");
        final float effectsGain=mix(SpeakerMix.FX)*.001f,voiceGain=mix(SpeakerMix.VOICE)*.001f;
        int captionIndex;long captionUntil;
        volatile int measuredFps;
        private long sampleStart;private int sampleFrames;
        private boolean framesActive;
        private final android.view.Choreographer.FrameCallback vsync=new android.view.Choreographer.FrameCallback(){
            public void doFrame(long when){
                if(!framesActive)return;
                if(pacer.due(when,cap))requestRender();
                android.view.Choreographer.getInstance().postFrameCallback(this);
            }
        };
        private void startFrames(){if(!framesActive){framesActive=true;pacer.reset();android.view.Choreographer.getInstance().postFrameCallback(vsync);}}
        private void stopFrames(){framesActive=false;android.view.Choreographer.getInstance().removeFrameCallback(vsync);}
        @Override protected void onAttachedToWindow(){super.onAttachedToWindow();startFrames();}
        @Override protected void onDetachedFromWindow(){stopFrames();super.onDetachedFromWindow();}
        @Override public void onPause(){
            stopFrames();
            queueEvent(this::collectActions);
            super.onPause();
            persistActions();
        }
        @Override public void onResume(){super.onResume();if(isAttachedToWindow())startFrames();}
        final int chosen,chosenMode,bots,chosenPrimary;
        final boolean two,team;
        final int rule;
        private long last, lastHud;
        private boolean loaded,errorPosted;
        private int width,height;
        private final int[] statusScratch=new int[Status.SEAT_FIELDS+1+34*4];
        private final int[] textureIds=new int[1];
        private final int[] textureLimit=new int[1];
        private byte[] textureFiles;
        private byte[] actions=new byte[24*1024];
        private volatile boolean actionReadFailed;
        private final ConcurrentLinkedQueue<String> pendingActions=new ConcurrentLinkedQueue<>();
        private final String actionMatch=matchId;
        private final long[] actionProfiles;
        private long actionSequence, nextActionBatch;
        GameView(Context context,int map,int mode,boolean split,int bots,int primary) {
            super(context);
            int seats=split?2:1;
            actionProfiles=Arrays.copyOf(owners,seats+bots);
            System.arraycopy(botOwners,0,actionProfiles,seats,bots);
            chosen=map;chosenMode=mode;two=split;this.bots=bots;chosenPrimary=primary;rule=mode==2?matchRule():0;team=rule>0;
            setEGLContextClientVersion(3);
            setEGLConfigChooser(8,8,8,8,24,0);
            setPreserveEGLContextOnPause(true);
            setRenderer(this);
            setRenderMode(GLSurfaceView.RENDERMODE_WHEN_DIRTY);
        }
        @Override public void onSurfaceCreated(GL10 ignored,EGLConfig config) {
            last=0;
            worldReady=false;
            try {
                MapData data=chosenMode==2?dmMaps[chosen]:hordeMaps[chosen];
                List<Integer> loadout=data.primaries;
                int choice=loadout.isEmpty()?0:loadout.get(chosenPrimary%loadout.size());
                if(!nativeInit() || !loaded&&!nativeLoad(data.scene,data.rules,chosenMode,two,bots,choice,matchId.hashCode(),holidayWeek(java.time.LocalDate.now())))
                    throw new IOException("Could not initialize mobile renderer");
                if(!loaded && chosenMode==2)nativeTeamRules(rule);
                if(!loaded)for(int i=0;i<(two?2:1);i++)nativeLoadout(i,deployed[i]);
                if(textureFiles==null){
                    StringBuilder index=new StringBuilder();
                    for(int bank=0;bank<2;bank++)if(chosenMode==2||chosen==bank){
                        String[] names=getAssets().list(MAPS[bank]);
                        if(names==null)throw new IOException("Missing texture bank "+MAPS[bank]);
                        for(String name:names)index.append(MAPS[bank]).append('/').append(name).append('\n');
                    }
                    textureFiles=index.toString().getBytes(StandardCharsets.UTF_8);
                }
                byte[] plan=nativeTexturePlan(chosen,textureFiles);
                if(plan==null)throw new IOException("Invalid scene artwork: "+MAPS[chosen]);
                GLES30.glGetIntegerv(GLES30.GL_MAX_TEXTURE_SIZE,textureLimit,0);
                if(textureLimit[0]<=0)throw new IOException("No OpenGL texture capacity");
                for(String line:new String(plan,StandardCharsets.UTF_8).split("\n")){
                    int tab=line.indexOf('\t');
                    upload(Integer.parseInt(line.substring(0,tab)),line.substring(tab+1));
                }
                if(!loaded)for(int i=0;i<bots;i++)nativeBotLoadout(i,botClasses[i]);
                nativeCareer(skins[0],skins[1],null);
                loaded=true;
                android.util.Log.i("DeathHandLite","Map ready: "+MAPS[chosen]+" mode="+chosenMode+" seats="+(two?2:1));
            } catch(IOException e) {
                loaded=false;
                if(!errorPosted){errorPosted=true;runOnUiThread(()->fatal(e.getMessage()));}
            }
        }
        private void upload(int slot,String path) throws IOException {
            try(InputStream stream=getAssets().open(path)) {
                BitmapFactory.Options opt=new BitmapFactory.Options();opt.inScaled=false;opt.inPremultiplied=false;
                Bitmap raw=BitmapFactory.decodeStream(stream,null,opt);
                if(raw==null) throw new IOException("Unreadable texture: "+path);
                boolean directional=(slot>=270 && slot<324) || (slot>=384 && slot<408);
                if(directional && (raw.getWidth()!=2048 || raw.getHeight()!=320 || textureLimit[0]<2048)){
                    raw.recycle();
                    throw new IOException("Invalid eight-view sheet: "+path);
                }
                Bitmap image=raw;
                if(Math.max(raw.getWidth(),raw.getHeight())>textureLimit[0]) {
                    float f=(float)textureLimit[0]/Math.max(raw.getWidth(),raw.getHeight());
                    image=Bitmap.createScaledBitmap(raw,Math.max(1,(int)(raw.getWidth()*f)),Math.max(1,(int)(raw.getHeight()*f)),true);
                }
                GLES30.glGenTextures(1,textureIds,0);
                GLES30.glBindTexture(GLES30.GL_TEXTURE_2D,textureIds[0]);
                int filter=linearTextures?GLES30.GL_LINEAR:GLES30.GL_NEAREST;
                GLES30.glTexParameteri(GLES30.GL_TEXTURE_2D,GLES30.GL_TEXTURE_MIN_FILTER,filter);
                GLES30.glTexParameteri(GLES30.GL_TEXTURE_2D,GLES30.GL_TEXTURE_MAG_FILTER,filter);
                GLES30.glTexParameteri(GLES30.GL_TEXTURE_2D,GLES30.GL_TEXTURE_WRAP_S,GLES30.GL_CLAMP_TO_EDGE);
                GLES30.glTexParameteri(GLES30.GL_TEXTURE_2D,GLES30.GL_TEXTURE_WRAP_T,GLES30.GL_CLAMP_TO_EDGE);
                GLUtils.texImage2D(GLES30.GL_TEXTURE_2D,0,image,0);
                if(slot==0){
                    GLES30.glTexParameteri(GLES30.GL_TEXTURE_2D,GLES30.GL_TEXTURE_MAX_LEVEL,3);
                    GLES30.glGenerateMipmap(GLES30.GL_TEXTURE_2D);
                    GLES30.glTexParameteri(GLES30.GL_TEXTURE_2D,GLES30.GL_TEXTURE_MIN_FILTER,GLES30.GL_LINEAR_MIPMAP_LINEAR);
                }
                nativeTexture(slot,textureIds[0],image.getWidth(),image.getHeight());
                if(raw!=image)image.recycle();
                raw.recycle();
                if(GLES30.glGetError()!=GLES30.GL_NO_ERROR)throw new IOException("OpenGL texture upload failed: "+path);
            }
        }
        @Override public void onSurfaceChanged(GL10 ignored,int width,int height){
            this.width=width;this.height=height;last=0;
            android.util.Log.i("DeathHandLite","World buffer: "+width+"x"+height+" scale="+worldScale());
        }
        private int worldScale(){int normal=PadLayout.scale(renderScaleIndex);return !two?normal:switch(splitQuality()){case 1->100;case 2->Math.min(67,normal);default->normal;};}
        @Override protected void onSizeChanged(int w,int h,int oldW,int oldH){
            super.onSizeChanged(w,h,oldW,oldH);
            int pct=worldScale();
            if(w>0&&h>0&&pct!=100)getHolder().setFixedSize(PadLayout.pixels(w,pct),PadLayout.pixels(h,pct));
        }
        private void collectActions(){
            if(!loaded)return;
            while(true){
                int count=nativeDrainActions(actions);
                if(count==0){actionReadFailed=false;return;}
                if(count<0){
                    if(actions.length>=1024*1024){actionReadFailed=true;return;}
                    actions=new byte[Math.min(1024*1024,actions.length*2)];
                    continue;
                }
                pendingActions.add(new String(actions,0,count,StandardCharsets.UTF_8));
            }
        }
        private boolean persistActions(){
            if(isDestroyed()||career==null)return false;
            if(actionReadFailed){
                msg("Match history exceeds the transfer limit. Results have not been saved.");
                return false;
            }
            try{
                for(String batch;(batch=pendingActions.peek())!=null;){
                    actionSequence=career.recordActions(actionMatch,actionProfiles,actionSequence,batch);
                    pendingActions.remove();
                }
                return true;
            }catch(RuntimeException e){
                android.util.Log.e("DeathHandLite","Could not write run actions",e);
                msg("Match history could not be saved. Check available storage.");
                return false;
            }
        }
        private void fillResults(Status snapshot){
            for(int i=0;i<(two?2:1);i++)nativeMastery(i,snapshot.gain[i]);
            nativeCareer(skins[0],skins[1],snapshot.bots);
            if(team)nativeTeamScore(snapshot.teams);
            if(rule>=2)nativeSearchHud(snapshot.search);
            for(int i=0;i<bots;i++)nativeBotMastery(i,snapshot.botGain[i]);
        }
        // Called on the simulation thread after the last action drain. HUD
        // frames are throttled and may predate a last shot, revive or purchase.
        private Status finalStatus(){
            if(!loaded)return null;
            Status terminal=new Status();
            terminal.details=new int[actionProfiles.length*Careers.Result.COMBAT_FIELDS];
            if(!nativeCombatDetails(terminal.details))return null;
            for(int i=0;i<(two?2:1);i++)nativeStatus(i,terminal.seat[i]);
            fillResults(terminal);
            return terminal;
        }
        @Override public void onDrawFrame(GL10 ignored){
            if(!loaded||!playing)return;
            long time=System.nanoTime();
            float dt=last==0?0.017f:Math.min(0.05f,(time-last)*0.000000001f);
            last=time;
            input.send(dt,two?2:1);
            int frameFlags=nativeDraw(width,height,dt,paused,comfort);
            if(time>=nextActionBatch){
                nextActionBatch=time+1_000_000_000L;
                collectActions();
                if(!pendingActions.isEmpty())runOnUiThread(this::persistActions);
            }
            if(diagnostic){
                if(sampleStart==0||time-sampleStart>2_000_000_000L){sampleStart=time;sampleFrames=0;}
                if(++sampleFrames>=8&&time-sampleStart>=500_000_000L){measuredFps=Math.round(sampleFrames*1e9f/(time-sampleStart));sampleStart=time;sampleFrames=0;}
            }
            boolean frameHud=time-lastHud>45_000_000;
            Status snapshot=frameHud?new Status():null;
            if(snapshot!=null)snapshot.frameFlags=frameFlags;
            for(int i=0;i<(two?2:1);i++){
                int[] frameStatus=statusScratch;
                nativeStatus(i,frameStatus);
                int voice=(frameStatus[14]>>9)&7;
                if(voice!=0){
                    int call=Integer.numberOfTrailingZeros(voice);
                    if(captions)runOnUiThread(()->{if(game==this){captionIndex=call;captionUntil=android.os.SystemClock.uptimeMillis()+2250;}});
                }
                GameSounds pool=audio;
                if(!paused&&!mute&&pool!=null&&frameStatus[Status.SEAT_FIELDS]>0){
                    pool.playFrame(AUDIO_NAMES,frameStatus,Status.SEAT_FIELDS,.00062f*volume,effectsGain,voiceGain);
                }
                if(snapshot!=null) {
                    System.arraycopy(frameStatus,0,snapshot.seat[i],0,Status.SEAT_FIELDS);
                    if(frameStatus[35]>0)nativeObservedHud(i,snapshot.observed[i]);
                    snapshot.prompt[i]=nativePrompt(i);
                }
            }
            if(snapshot!=null) {
                nativeRadar(snapshot.radar);
                fillResults(snapshot);
                if(chosenMode==2)nativeMatchFeed(snapshot.feed);
                if(chosenMode==2)for(int i=0;i<(two?2:1);i++)nativeSupport(i,snapshot.support[i]);
                lastHud=time;
                state.set(snapshot);
                worldReady=true;
                final int[] observed={0,0};boolean changed=false;
                for(int i=0;i<(two?2:1);i++){
                    int flags=Careers.flags(chosenMode,result(owners[i],snapshot.seat[i]),snapshot.seat[i][8],false);
                    observed[i]=flags&~seenFlags[i];changed|=observed[i]!=0;seenFlags[i]|=flags;
                }
                if(changed)runOnUiThread(()->{if(game!=this||!playing)return;for(int i=0;i<(two?2:1);i++)if(observed[i]!=0){
                    int fresh=career.award(owners[i],observed[i]);if(fresh!=0){matchAwards[i]|=fresh;toast[i]=awardNames(fresh);toastUntil[i]=android.os.SystemClock.uptimeMillis()+3600;}
                }});
                if(overlay!=null)overlay.postInvalidateOnAnimation();
                if(snapshot.seat[0][11]!=0&&!resultRecorded&&!resultPending){
                    runOnUiThread(()->{if(game==this)finishMatch(false,null);});
                }
            }
        }
    }

    private void changeVolume(int delta){
        volume=SpeakerMix.adjust(settings,owners[0],SpeakerMix.MASTER,delta);
        if(!mute)play("powerup");showMenu(1);
    }
    private void play(String sound) {
        play(sound,1f);
    }
    private void play(String sound,float distanceGain) {
        GameSounds pool=audio;
        GameView current=game;
        float gain=.00062f*volume*(current==null?1:sound.startsWith("voice_")?current.voiceGain:current.effectsGain);
        if(pool!=null&&gain>0)pool.play(sound,gain*distanceGain);
    }

    static final class Status {
        static final int SEAT_FIELDS=36;
        // Never use the watched operator for controller routing, awards or saved results.
        final int[][] observed=new int[2][SEAT_FIELDS+3];
        int[] view(int i){return observed[i][35]>0?observed[i]:seat[i];}
        int frameFlags;
        int reticleAlpha(int seat){return (frameFlags>>>(8+seat*8))&255;}
        int[] details;
        final int[][] seat=new int[2][SEAT_FIELDS],gain=new int[2][WEAPONS+1];final int[] bots=new int[44],radar=new int[161];
        final int[][] botGain=new int[11][WEAPONS+1];
        final int[] teams=new int[2];
        final int[] search=new int[15],feed=new int[18];
        final int[][] support={new int[33],new int[33]};
        final String[] prompt={"",""};
        int teamTotal(int rule,int side){return rule==2?search[2+side]:teams[side];}
    }
    static String liveTeamLead(int red,int blue){
        return red==blue?"TIED":red>blue?"RED LEADS":"BLUE LEADS";
    }

    private final class InputState {
        final float[][] pads={new float[4],new float[4]};
        final int[] keyBits=new int[2], analog=new int[2], pulse=new int[2];
        final Set<Integer> keyboard=new HashSet<>();
        float fx,sx,lx,ly,mx,my;
        int touch;
        private boolean fingerFire;
        private boolean resetAim=true;
        final boolean[] chord=new boolean[2];
        final WeaponWheel[] wheels={new WeaponWheel(),new WeaponWheel()};
        synchronized void cancelWheel(int seat){wheels[seat].clear();}
        final TouchSprint sprint=new TouchSprint();
        volatile float sprintProgress;
        synchronized void key(int key,boolean down){if(down)keyboard.add(key);else keyboard.remove(key);}
        synchronized void button(int seat,int bit,boolean down){
            button(seat,bit,down,true);
        }
        synchronized void button(int seat,int bit,boolean down,boolean pad){
            boolean castle=map==1&&mode!=2;
            WeaponWheel wheel=wheels[seat];
            if(pad&&wheel.open&&down){
                if(bit==256){wheel.clear();chord[seat]=true;return;}
                if(bit==1024||bit==CYCLE_ITEM){wheel.page(bit==1024?-1:1);return;}
            }
            if(pad&&(bit==SWITCH||bit==256&&castle)){
                long now=android.os.SystemClock.uptimeMillis();
                if(down){
                    keyBits[seat]|=bit;
                    if(castle&&(keyBits[seat]&(256|SWITCH))==(256|SWITCH)){
                        chord[seat]=true;wheel.clear();pulse[seat]|=HEAL;
                    }else if(bit==SWITCH&&!chord[seat]&&state.get().seat[seat][0]>0)wheel.press(now);
                }else{
                    keyBits[seat]&=~bit;
                    if(!chord[seat])pulse[seat]|=bit==256?CROUCH:wheel.release(now,8192);
                    if((keyBits[seat]&(256|SWITCH))==0)chord[seat]=false;
                }
                return;
            }
            if(bit==256)bit=CROUCH;
            if(!pad&&bit==SWITCH)bit=8192;
            if(down){keyBits[seat]|=bit;pulse[seat]|=bit;}else keyBits[seat]&=~bit;
        }
        synchronized void pad(int seat,float forward,float side,float yaw,float pitch,boolean fire,boolean ads) {
            float[] p=pads[seat];p[0]=forward;p[1]=side;p[2]=yaw;p[3]=pitch;
            int value=(fire?FIRE:0)|(ads?ADS:0);
            pulse[seat]|=value&~analog[seat];analog[seat]=value;
        }
        synchronized void finger(int bits,boolean down){
            if(bits!=FIRE){touch(bits,down);return;}
            fingerFire=down;
            if(down) pulse[0]|=FIRE;
        }
        synchronized void touch(int bits,boolean add){
            if(add){touch|=bits;pulse[0]|=bits;}else touch&=~bits;
        }
        synchronized void move(float f,float s){fx=f;sx=s;if(f==0&&s==0){sprint.reset();sprintProgress=0;}}
        synchronized void look(float x,float y){lx+=x;ly+=y;}
        synchronized void mouse(float dx,float dy){
            PadLayout layout=matchPads[0];if(layout==null)return;
            float gain=layout.mouseGain(dx,dy,state.get().seat[0][24]*.001f);if(gain==0)return;
            mx+=Math.max(-.62f,Math.min(.62f,dx*.0042f*gain));my+=Math.max(-72f,Math.min(72f,dy*.84f*gain))/540f;
        }
        synchronized void clearTouch(){fx=sx=lx=ly=mx=my=0;touch=0;fingerFire=false;pulse[0]=0;sprint.reset();sprintProgress=0;}
        synchronized void clear(){
            clearTouch();keyboard.clear();Arrays.fill(keyBits,0);Arrays.fill(analog,0);Arrays.fill(pulse,0);
            resetAim=true;
            for(MapPress press:mapPress)press.cancel();
            Arrays.fill(chord,false);
            for(WeaponWheel wheel:wheels)wheel.clear();
            Arrays.fill(hatMask,0);
            Arrays.fill(supportLeft,false);Arrays.fill(supportChord,false);
            for(float[] slot:pads)Arrays.fill(slot,0);
        }
        synchronized void send(float step,int seats) {
            for(int i=0;i<seats;i++) {
                float[] p=pads[i];
                PadLayout profile=matchPads[i];
                float f=0,s=0,x=0,y=0;
                int bits=keyBits[i]|analog[i]|pulse[i];
                bits&=~(256|SWITCH);
                if((bits&8192)!=0)bits|=SWITCH;
                bits&=~8192;
                WeaponWheel wheel=wheels[i];
                if(state.get().seat[i][0]<=0 || (mode==2&&state.get().support[i][29]!=0))wheel.clear();
                if(wheel.ready(android.os.SystemClock.uptimeMillis())){
                    boolean right=p[2]*p[2]+p[3]*p[3]>=.28f*.28f;
                    wheel.accept(nativeInventory(i,wheel.inventory,wheel.state(),wheel.turn(),right?p[2]:p[1],right?p[3]:-p[0]));
                }
                if(i==0&&seats==1) {
                    f+=fx+(keyboard.contains(KeyEvent.KEYCODE_W)?1:0)-(keyboard.contains(KeyEvent.KEYCODE_S)?1:0);
                    s+=sx+(keyboard.contains(KeyEvent.KEYCODE_D)?1:0)-(keyboard.contains(KeyEvent.KEYCODE_A)?1:0);
                    x+=lx+step*2.2f*((keyboard.contains(KeyEvent.KEYCODE_DPAD_RIGHT)?1:0)-(keyboard.contains(KeyEvent.KEYCODE_DPAD_LEFT)?1:0));
                    y-=ly+step*0.85f*((keyboard.contains(KeyEvent.KEYCODE_DPAD_DOWN)?1:0)-(keyboard.contains(KeyEvent.KEYCODE_DPAD_UP)?1:0));
                    bits|=touch;
                    // Keep real mouse events and controller triggers edge-triggered.
                    if(fingerFire)bits|=FIRE|TOUCH_REPEAT;
                }
                boolean mouse=i==0&&seats==1;
                if(mouse){
                    if(sprint.tick(fx,sx,step,!profile.touchAutoSprint||(bits&(FIRE|HEAL|CROUCH))!=0))bits|=RUN;
                    sprintProgress=sprint.progress();
                }
                boolean selecting=wheel.open||(bits&WeaponWheel.DIRECT)!=0;
                if(selecting)bits&=wheel.open?ADS:(WeaponWheel.DIRECT|(63<<20));
                nativeInput(i,selecting?0:f,selecting?0:s,selecting?0:x*profile.sensitivity+(mouse?mx:0),
                    selecting?0:y*profile.sensitivity-(mouse?my:0),bits,selecting?0:p[2],selecting?0:-p[3],step,
                    profile.sensitivity,profile.vertical,profile.invert,profile.toggleAds,resetAim,selecting?0:p[0],selecting?0:p[1]);
                pulse[i]=0;
            }
            resetAim=false;
            lx=ly=mx=my=0;
        }
    }

    private final class Overlay extends View {
        // Windows' four bands below 72 HP. Reuse geometry across seats and frames.
        private final android.graphics.Path[] glass=new android.graphics.Path[4];
        private final Paint fracture=new Paint(Paint.ANTI_ALIAS_FLAG);
        private float glassWidth,glassHeight;
        private void damageGlass(Canvas c,float left,float width,float height,int hp){
            if(hp<=0||hp>=72)return;
            int band=(71-hp)/18;
            if(glassWidth!=width||glassHeight!=height){
                java.util.Arrays.fill(glass,null);glassWidth=width;glassHeight=height;
            }
            if(glass[band]==null){
                android.graphics.Path cracks=new android.graphics.Path();
                java.util.Random rng=new java.util.Random(1763);
                for(int i=0;i<4*(band+1);i++){
                    boolean vertical=(i&1)==0;
                    float side=(i&2)==0?1:-1;
                    float x=vertical?rng.nextFloat()*width:side>0?0:width;
                    float y=vertical?(side>0?0:height):rng.nextFloat()*height;
                    float step=Math.min(width,height)*(.02f+.018f*rng.nextFloat());
                    cracks.moveTo(x,y);
                    for(int k=0;k<6;k++){
                        float jitter=(rng.nextFloat()-.5f)*step*1.7f;
                        x+=vertical?jitter:step*side;y+=vertical?step*side:jitter;
                        cracks.lineTo(x,y);
                        if(k==2||k==4){cracks.rLineTo(-jitter*2,step);cracks.moveTo(x,y);}
                    }
                }
                glass[band]=cracks;
            }
            int alpha=Math.max(28,(72-hp)*145/72);
            c.save();c.translate(left,0);c.clipRect(0,0,width,height);
            fracture.setStyle(Paint.Style.STROKE);
            fracture.setStrokeWidth(Math.max(2f,height/260f));fracture.setARGB(alpha,255,64,52);
            c.drawPath(glass[band],fracture);
            fracture.setStrokeWidth(Math.max(1f,height/600f));fracture.setARGB(alpha*3/4,220,245,255);
            c.drawPath(glass[band],fracture);c.restore();
        }
        private final Paint p=new Paint(Paint.ANTI_ALIAS_FLAG);
        private final Typeface hudFace=Typeface.create("sans-serif-medium",Typeface.NORMAL);
        private final Map<Integer,Integer> actionPointers=new HashMap<>();
        private int movement=-1,look=-1;
        private float baseX,baseY,lastX,lastY,stickX,stickY;
        private final float[] bx={0.91f,0.81f,0.92f,0.73f,0.85f,0.22f,0.70f,0.81f,0.91f,0.62f,0.81f,0.38f,0.60f,0.70f};
        private final float[] by={0.57f,0.75f,0.78f,0.74f,0.88f,0.79f,0.57f,0.48f,0.38f,0.58f,0.31f,0.79f,0.78f,0.26f};
        private final int[] masks={FIRE,ADS,RELOAD,USE,SWITCH,RUN,MELEE,1024,2048,4096,CYCLE_ITEM,VIEW,HEAL,SUPPORT};
        private final String[] labels={"Fire","ADS","Reload","Use","Swap","Run","Knife","Throw","Jump","Stance","Cycle","View","Heal","Call"};
        private int actionCount(){return bx.length;}
        private boolean showAction(int i){return switch(masks[i]){
            case RUN -> !matchPads[0].touchAutoSprint;
            case HEAL -> map==1&&mode!=2;
            case SUPPORT -> mode==2&&state.get().support[0][0]!=0;
            default -> true;
        };}
        Overlay(Context c){
            super(c);setFocusable(true);
            int seats=split?2:1,count=seats+game.bots;
            boardStats=new int[count*5];
            boardOrder=new int[count];
            boardNames=new String[count];
            boardLabels=new String[count];
            boardCells=new String[count*4];
            // Compute alphabetical ties once; badges aren't part of a player's name.
            for(int i=0;i<count;i++)boardNames[i]=i<seats?handles[i]:Careers.BOT[botRoster[i-seats]];
            for(int i=0;i<count;i++){
                for(String name:boardNames)if(name.compareToIgnoreCase(boardNames[i])<0)boardStats[5*i+4]++;
            }
            for(int i=0;i<count;i++){
                if(i>=seats)boardNames[i]="[BOT] "+boardNames[i];
                boardLabels[i]=(game.team?(i%2==0?"RED  ":"BLUE  "):"")+boardNames[i];
            }
        }
        private void text(Canvas c,String s,float x,float y,float size,int color,boolean centered) {
            p.setStyle(Paint.Style.FILL);p.setTextAlign(centered?Paint.Align.CENTER:Paint.Align.LEFT);
            p.setTypeface(hudFace);p.setTextSize(size);
            p.setShadowLayer(2f,0f,1f,Color.BLACK);p.setColor(color);c.drawText(s,x,y,p);p.clearShadowLayer();
        }
        private String matchName(int id,int seats){
            if(id<seats)return handles[id];
            int index=id-seats;
            return index<botRoster.length?"[BOT] "+Careers.BOT[botRoster[index]]:"[BOT]";
        }
        private void drawFeed(Canvas c,int[] feed,int seat,int seats,float left,float width,float h) {
            boolean confirmed=false;
            for(int n=0;n<feed.length && feed[n]!=0;n+=3) {
                int id=feed[n]-1;
                String victim=matchName(feed[n+1]-1,seats);
                if(n<12){
                    String row=matchName(id,seats)+" killed "+victim;
                    p.setTypeface(hudFace);
                    float size=Math.min(dp(10.5f),h*.028f);
                    p.setTextSize(size);
                    size*=Math.min(1f,width*.46f/Math.max(1f,p.measureText(row)));
                    text(c,row,left+dp(9),h*(.415f+(n/3)*.038f),size,id==seat?GOLD:INK,false);
                }
                if(!confirmed&&id==seat&&feed[n+2]<1650){
                    String line="YOU KILLED  "+victim;
                    float size=Math.min(dp(21),h*.061f);
                    p.setTypeface(hudFace);p.setTextSize(size);
                    size*=Math.min(1f,width*.82f/Math.max(1f,p.measureText(line)));
                    text(c,line,left+width*.5f,h*.66f,size,0xffff3e3a,true);
                    confirmed=true;
                }
            }
        }
        private float radius(){return Math.min(getWidth()*0.038f,getHeight()*0.087f);}
        private final android.text.TextPaint tileMeasure=new android.text.TextPaint();
        private void windowsStats(Canvas c,float left,float width,float h,int[] s){
            boolean castle=map==1&&mode!=2;
            String[] labels={mode==2?"Kills":"Wave","Score","Health","Armor","Ammo","Points",castle?"Amulet":"Throwable","Weapon"};
            String[] values={""+(mode==2?s[6]:s[8]),""+s[4],""+s[0],""+s[29],s[1]+"/"+s[2],""+s[5],
                castle?""+s[20]:ITEM_NAMES[s[25]/10]+" "+(s[25]%10),arsenal().weapon(s[3])+(s[23]>=100?" +"+s[23]/100:"")};
            int cols=split||width<dp(560)?4:8,rows=8/cols;
            float cw=width/cols,ch=Math.min(dp(37),h*.095f);
            for(int i=0;i<8;i++){
                float x=left+(i%cols)*cw,y=h-ch*(rows-i/cols);
                p.setColor(0xed1b1917);c.drawRect(x+1,y+1,x+cw,y+ch,p);
                c.save();c.clipRect(x+2,y,x+cw-2,y+ch);
                text(c,labels[i],x+dp(3),y+ch*.36f,ch*.29f,MUTED,false);
                p.setTextSize(ch*.42f);p.setTypeface(hudFace);
                tileMeasure.set(p);
                String value=android.text.TextUtils.ellipsize(values[i],tileMeasure,Math.max(1,cw-dp(6)),android.text.TextUtils.TruncateAt.END).toString();
                text(c,value,x+dp(3),y+ch*.86f,ch*.42f,i==2?0xfff27a6e:i==3?0xff83d6e3:i==1||i==5?GOLD:INK,false);
                c.restore();
            }
        }
        private final String[] standingsLines={"",""};
        private final int[][] standingsValues={{-1,-1,-1},{-1,-1,-1}};
        private final int[] boardStats,boardOrder;
        private final String[] boardNames,boardLabels,boardCells;
        private boolean boardTied;
        private Status sortedSnapshot;
        private void sortStanding(Status status,int seats,int count){
            if(sortedSnapshot==status)return;
            boolean changed=sortedSnapshot==null;
            for(int j=0;j<count;j++){
                for(int k=0;k<4;k++){
                    int value=j<seats?status.seat[j][BOARD_SEAT_FIELDS[k]]:status.bots[(j-seats)*4+k];
                    int at=j*5+k;
                    if(boardStats[at]!=value||boardCells[j*4+k]==null){
                        boardStats[at]=value;
                        boardCells[j*4+k]=Integer.toString(value);
                        changed=true;
                    }
                }
            }
            if(changed){
                int tie=nativeBoardOrder(game.team?3:mode,seats,boardStats,boardOrder);
                if(tie<0)throw new IllegalStateException("Invalid live roster");
                boardTied=tie==1;
            }
            sortedSnapshot=status;
        }
        private final android.text.TextPaint scoreMeasure=new android.text.TextPaint();
        private void boardCell(Canvas c,String label,int column,float left,float width,float y,float size,int color){
            // Give the longer score and point balances more room without clipping digits.
            float span=column<2?.095f:.14f;
            float x=column<2?.45f+column*span:.64f+(column-2)*span;
            scoreMeasure.setTypeface(hudFace);scoreMeasure.setTextSize(size);
            float scale=Math.min(1f,(span-.01f)*width/Math.max(1f,scoreMeasure.measureText(label)));
            text(c,label,left+width*(x+.5f*span),y,size*scale,color,true);
        }
        private void fitHeader(Canvas c,String label,float x,float y,float span,float size,int color){
            scoreMeasure.setTypeface(hudFace);scoreMeasure.setTextSize(size);
            CharSequence fit=android.text.TextUtils.ellipsize(label,scoreMeasure,Math.max(0,span),android.text.TextUtils.TruncateAt.END);
            text(c,fit.toString(),x,y,size,color,false);
        }
        private void drawMatchHeader(Canvas c,Status status,int i,int seats,float left,float width,String clock,int level){
            // Leave space for pause, the map and the controller toggle on the outer right edge only.
            float reserve=split?(i==1?dp(48):0):!controllers.isEmpty()?dp(MAP_HIT_DP+TOUCH_TOGGLE_WIDTH_DP+8):touchVisible?dp(MAP_HIT_DP+2):dp(48);
            float x=left+dp(8),span=width-reserve-dp(16);
            float bar=Math.min(dp(292),span),size=Math.min(dp(14),bar/17f);
            boolean tight=span<dp(440);
            float y=dp(tight?14:23);
            if(game.team){
                int red=status.teamTotal(game.rule,0),blue=status.teamTotal(game.rule,1);
                text(c,"RED "+red,x+bar*.15f,y,size,0xffff9e92,true);
                text(c,liveTeamLead(red,blue),x+bar*.5f,y,size,GOLD,true);
                text(c,"BLUE "+blue,x+bar*.85f,y,size,0xff92d5ff,true);
            }else{
                int count=seats+game.bots;
                sortStanding(status,seats,count);
                int first=boardOrder[0];
                int kills=boardStats[first*5];
                text(c,boardTied?"TIED":"LEADER",x,y,size,GOLD,false);
                fitHeader(c,boardTied?"First place":boardNames[first],x+bar*.28f,y,bar*.44f,size,INK);
                text(c,kills+(kills==1?" KILL":" KILLS"),x+bar*.86f,y,size,GOLD,true);
            }
            String meta=clock+"   Lv "+level+(split&&status.seat[i][35]==0?"   "+handles[i]:"");
            fitHeader(c,meta,tight?x+dp(2):x+bar+dp(8),dp(tight?28:23),
                tight?span-dp(2):span-bar-dp(8),dp(tight?11:13),INK);
        }
        private void drawLiveStanding(Canvas c,Status status,float left,float width,float top){
            int saved=c.save();c.clipRect(left,0,left+width,getHeight());
            float x=left+width*.25f,available=width*.73f,padding=dp(4),row=dp(15);
            p.setColor(0xcc141b21);c.drawRect(x,top,x+available,top+2*row+padding,p);
            for(int j=0;j<2;j++){
                int[] s=status.seat[j],v=standingsValues[j];
                if(v[0]!=s[6]||v[1]!=s[4]||v[2]!=s[5]){
                    v[0]=s[6];v[1]=s[4];v[2]=s[5];
                    standingsLines[j]="P"+(j+1)+"   "+s[6]+" kills   "+s[4]+" score   "+s[5]+" pts";
                }
                float size=dp(12);p.setTextSize(size);p.setTypeface(hudFace);
                size*=Math.min(1f,(available-2*padding)/Math.max(1,p.measureText(standingsLines[j])));
                text(c,standingsLines[j],x+padding,top+(j+1)*row,size,j==0?INK:0xffa6dd7d,false);
            }
            c.restoreToCount(saved);
        }
        @Override protected void onDraw(Canvas c) {
            final float w=getWidth(),h=getHeight();
            if(w<=0||h<=0||!playing||game==null)return;
            if(!worldReady) {
                c.drawColor(0xff141b22);
                text(c,"Loading "+MAP_NAMES[map],w/2,h/2,dp(20),INK,true);
                return;
            }
            Status status=state.get();
            if(game.diagnostic)text(c,"FPS "+game.measuredFps+"   ·   "+game.width+"x"+game.height,w*.5f,dp(44),dp(12),INK,true);
            if(game.captions&&android.os.SystemClock.uptimeMillis()<game.captionUntil)text(c,GUARD_CAPTION[game.captionIndex],w*.5f,h*.77f,dp(15),INK,true);
            int seats=split?2:1;
            for(int i=0;i<seats;i++) {
                int[] s=status.view(i);
                boolean watching=s[35]>0;
                int subject=watching?s[35]-1:i;
                float width=w/seats,left=i*width,center=left+width*.5f;
                damageGlass(c,left,width,h,s[0]);
                if(s[12]!=0){p.setColor(0x41c93531);c.drawRect(left,0,left+width,h,p);}
                p.setColor(0xb0151a20);c.drawRect(left,0,left+width,dp(38),p);
                String heading=mode==2?String.format(Locale.US,"%02d:%02d",Math.max(0,600-s[10])/60,Math.max(0,600-s[10])%60)
                    :"Wave "+Math.max(1,s[8])+(s[9]>0?"  ·  next in "+s[9]:"");
                if(game.rule==2){
                    int[] r=status.search;
                    heading="R"+r[0]+"  ·  "+(r[5]>0?r[5]:r[4])+"s";
                    String task=r[5]>0?(r[6]==0?"Red":"Blue")+" takes the round":r[7]>=0?
                        (i==r[1]?"Guard ":"Defuse ")+(char)('A'+r[7]):i!=r[1]?"Defend A / B":
                        r[14]==(subject<seats?subject:subject-seats+2)?"Plant at A or B":r[14]<0?"Recover bomb":"Escort carrier";
                    text(c,task,center,dp(split?113:80),dp(13),INK,true);
                }
                if(game.rule==3&&mapOverlay[i]==0){
                    int[] hill=status.search;
                    String task=hill[5]!=0?"Contested":hill[1]<0?"Unclaimed":hill[1]==0?"Red holding":"Blue holding";
                    text(c,"Hill "+hill[0]+"  ·  "+task+"  ·  "+hill[4]+"s",center,dp(split?113:80),dp(13),INK,true);
                }
                long gain=nativeEarnedXp(s[4],s[21],s[32]);
                long start=subject<seats?baseXp[subject]:botStartXp[subject-seats];
                long progress=nativeProgress(Math.min(start,Long.MAX_VALUE-gain)+gain);
                int lv=(int)(progress>>>32);
                if(mode==2)drawMatchHeader(c,status,i,seats,left,width,heading,lv);
                else text(c,(split&&!watching?handles[i]+"  ·  ":"")+heading+"  ·  Lv "+lv,left+dp(12),dp(24),dp(14),GOLD,false);
                float frac=(int)progress/1_000_000f;
                p.setColor(0xff393936);c.drawRect(left+dp(12),dp(32),left+width-dp(12),dp(35),p);
                p.setColor(GOLD);c.drawRect(left+dp(12),dp(32),left+dp(12)+(width-dp(24))*frac,dp(35),p);
                if(game.team){
                    float scale=Math.min(1f,width/dp(260));
                    p.setColor(0xdb10161c);c.drawRect(center-dp(113)*scale,dp(40),center+dp(113)*scale,dp(59),p);
                    text(c,i==0?"YOU: RED TEAM":"YOU: BLUE TEAM",center-dp(62)*scale,dp(54),dp(11)*scale,i==0?0xffff9e92:0xff92d5ff,true);
                    text(c,"\u25B2 ALLY",center+dp(15)*scale,dp(54),dp(10)*scale,0xff5fdeff,true);
                    text(c,"\u25C6 ENEMY",center+dp(77)*scale,dp(54),dp(10)*scale,0xffff7566,true);
                }
                if(map==1&&mode!=2){text(c,"Amulet "+s[20],left+dp(12),dp(53),dp(12),GOLD,false);
                    if(!watching&&s[0]>0&&s[0]<=20)text(c,controllers.isEmpty()?"Low health  ·  Heal":"Low health  ·  "+matchPads[i].healChord(),center,h*.42f,dp(14),INK,true);}
                if(!watching&&mode==2&&mapOverlay[i]==0){
                    int[] support=status.support[i];
                    String streak=support[0]!=0?SUPPORT_NAMES[support[0]]+"  ["+(!controllers.isEmpty()?"D-pad Left + RB":
                        touchVisible?"Call":matchKeys==null?"K":KeyboardLayout.label(matchKeys.physical(KeyboardLayout.SUPPORT_ACTION)))+"]"
                        :support[1]>0?"Support in "+support[1]+(support[1]==1?" kill":" kills"):"";
                    if(support[2]>0)streak="UAV "+support[2]+"s  "+streak;
                    if(support[3]==4)streak="Helicopter lock | Find cover";
                    else if(support[3]>0)streak="Incoming "+SUPPORT_NAMES[support[3]];
                    if(!streak.isEmpty())text(c,streak,center,h*.29f,dp(12),GOLD,true);
                }
                if(!watching&&android.os.SystemClock.uptimeMillis()<toastUntil[i])text(c,toast[i],center,h*.26f,dp(14),GOLD,true);
                float cy=h/2;
                if(s[0]>0) {
                    int alpha=status.reticleAlpha(i);
                    if(alpha>0) {
                        float unit=Math.min(1.6f,Math.max(.65f,Math.min(width,h)/540f)),gap=s[31]*.01f*unit;
                        p.setStrokeWidth(2*unit);p.setColor(s[30]==2?0xffa3efea:INK);p.setAlpha(alpha);
                        if(s[30]==2){p.setStyle(Paint.Style.STROKE);c.drawCircle(center,cy,gap+6*unit,p);p.setStyle(Paint.Style.FILL);gap+=7*unit;}
                        float edge=gap+unit*(s[30]==2?3:6);
                        c.drawLine(center-edge,cy,center-gap,cy,p);c.drawLine(center+gap,cy,center+edge,cy,p);
                        if(s[30]!=1)c.drawLine(center,cy-edge,center,cy-gap,p);c.drawLine(center,cy+gap,center,cy+edge,p);
                    }
                    if(s[13]!=0)HitMarker.draw(c,p,center,cy,Math.max(.55f,Math.min(width,h)/480f),s[13]);
                    if(s[34]>0&&s[33]>0){
                        float remaining=Math.min(1f,s[34]/850f);
                        float offset=Math.max(dp(25),38*Math.max(.55f,Math.min(width,h)/480f));
                        String label="+"+s[33]+" XP";
                        float size=Math.min(dp(13),(width*.48f-offset)/label.length());
                        if(size>0)text(c,label,center+offset,cy-dp(8)-dp(11)*(1-remaining),size,
                            (GOLD&0xffffff)|((int)(255*Math.min(1f,3*remaining))<<24),false);
                    }
                } else if(mode==2 && game.rule==2)text(c,"Eliminated  ·  Next round",center,cy,dp(17),INK,true);
                else if(mode==2&&s[17]<0)text(c,"Kill cam  ·  "+(-s[17])+"  ·  Fire or Use to skip",center,h*.18f,dp(15),GOLD,true);
                else if(mode==2&&s[17]>0)text(c,"Respawn in "+s[17],center,cy,dp(20),INK,true);
                else if(split)text(c,"Down  ·  Return next wave",center,cy,dp(15),INK,true);
                if(watching){
                    String prev=controllers.isEmpty()?"E":PadLayout.BUTTONS[matchPads[i].buttonFor(0)];
                    String hint=controllers.isEmpty()?(touchVisible?"":"E Prev   |   Fire Next   |   "):prev+" Prev   |   RT Next   |   ";
                    wheelLabel(c,hint+"Watching "+matchName(subject,seats)+(s[15]!=0?"   Reloading":""),center,h-dp(63),width-dp(18),dp(14),GOLD);
                }
                if(mode==2 && mapOverlay[i]==0)drawFeed(c,status.feed,i,seats,left,width,h);
                if(windowsGameplayHud)windowsStats(c,left,width,h,s);
                else {
                p.setColor(0xc7141b21);c.drawRect(left,h-dp(47),left+width,h,p);
                text(c,"HP "+s[0]+(s[29]>0?"  Armor "+s[29]+"%":"")+"    "+arsenal().weapon(s[3])+(s[23]>=100?" +"+s[23]/100:"")+"    "+s[1]+" / "+s[2],
                    left+dp(12),h-dp(27),dp(14),INK,false);
                text(c,"Kills "+s[6]+"  ·  Score "+s[4]+"  ·  Points "+s[5]+"  ·  "+ITEM_NAMES[s[25]/10]+" "+(s[25]%10),left+dp(12),h-dp(9),dp(12),GOLD,false);
                }
                if(!status.prompt[i].isEmpty())text(c,status.prompt[i],center,h*0.32f,dp(14),INK,true);
                long now=android.os.SystemClock.uptimeMillis();
                boolean board=mapOverlay[i]==2||mapPress[i].held(now);
                boolean targeting=mode==2 && status.support[i][29]!=0;
                if(board&&!targeting){
                    float top=h*.09f,row=Math.min(dp(22),h*.72f/(3+(split?2:1)+game.bots));
                    p.setColor(0xf01a242a);c.drawRect(left+width*.07f,top,left+width*.93f,top+row*(3+(split?2:1)+game.bots),p);
                    text(c,"MATCH LEADERBOARD",center,top+row,Math.min(dp(14),row*.8f),GOLD,true);
                    int count=seats+game.bots;sortStanding(status,seats,count);
                    float fs=Math.min(row*.74f,Math.min(dp(11),width*.028f));
                    for(int k=0;k<4;k++)boardCell(c,BOARD_COLUMNS[k],k,left,width,top+2*row,fs,INK);
                    for(int j=0;j<count;j++){
                        int id=boardOrder[j];float y=top+(j+3)*row;
                    if(id==subject){
                            p.setColor(0x24ffffff);
                            c.drawRect(left+width*.08f,y-.78f*row,left+width*.92f,y+.18f*row,p);
                        }
                        int color=game.team?((id&1)==i?0xff5fdeff:0xffff7566):INK;
                        fitHeader(c,boardLabels[id],left+width*.09f,y,width*.35f,fs,color);
                        for(int k=0;k<4;k++)boardCell(c,boardCells[id*4+k],k,left,width,y,fs,GOLD);
                    }
                }else{
                    boolean full=mapOverlay[i]==1||targeting;
                    if(split&&!full)drawLiveStanding(c,status,left,width,dp(64));
                    float mw=full?Math.min(width*.9f,h*1.16f):Math.min(width*.19f,h*.28f);
                    Bitmap layout=arsenal().layout;
                    if(full)mw=Math.min(mw,h*.78f*layout.getWidth()/layout.getHeight());
                    float mh=mw*layout.getHeight()/layout.getWidth();
                    float mx=full?center-mw/2:left+dp(10),my=full?(h-mh)/2:dp(61);
                    p.setColor(Color.WHITE);p.setFilterBitmap(false);c.drawBitmap(layout,null,new android.graphics.RectF(mx,my,mx+mw,my+mh),p);
                    if(game.rule==2)for(int site=0;site<2;site++){
                        int[] r=status.search;
                        int at=8+2*site;
                        float x=mx+mw*r[at]/(1000f*layout.getWidth()),y=my+mh*r[at+1]/(1000f*layout.getHeight());
                        float size=full?dp(12):dp(9);
                        p.setColor(0xed161b22);c.drawCircle(x,y,size*.74f,p);
                        text(c,site==0?"A":"B",x,y+size*.35f,size,r[7]==site?0xffff7759:GOLD,true);
                    }
                    if(game.rule==3){
                        int[] hill=status.search;
                        float x=mx+mw*hill[8]/(1000f*layout.getWidth()),y=my+mh*hill[9]/(1000f*layout.getHeight());
                        p.setColor(0xed161b22);c.drawCircle(x,y,dp(full?9:6),p);
                        int tint=hill[5]!=0?0xffffb919:hill[1]<0?0xff3fefea:hill[1]==0?0xffff3244:0xff3082ff;
                        text(c,String.valueOf(hill[0]),x,y+dp(3),dp(full?12:9),tint,true);
                    }
                    if(game.rule==2 && i==status.search[1] && status.search[5]==0 && status.search[7]<0){
                        int[] r=status.search;
                        float x=mx+mw*r[12]/(1000f*layout.getWidth()),y=my+mh*r[13]/(1000f*layout.getHeight());
                        float u=dp(full?2.1f:1.4f);
                        y+=y-my<12*u?7*u:-7*u;
                        p.setColor(0xff181915);c.drawRect(x-5*u,y-4*u,x+5*u,y+3*u,p);
                        p.setColor(GOLD);c.drawRect(x-4*u,y-2*u,x+4*u,y+2*u,p);c.drawRect(x-2*u,y-3.5f*u,x+2*u,y-u,p);
                        p.setColor(0xff181915);c.drawRect(x-u,y-3*u,x+u,y-2*u,p);c.drawRect(x-u,y-u,x+u,y+u,p);
                    }
                    int[] radar=status.radar;for(int j=0;j<radar[0];j++){int at=1+4*j,type=radar[at+2];float x=mx+mw*radar[at]/(1000f*layout.getWidth()),y=my+mh*radar[at+1]/(1000f*layout.getHeight());
                        if(type>=12){
                            int pilot=type-12;p.setColor(pilot==i||(game.team&&(pilot&1)==i)?0xff7adbea:0xffff7768);
                            c.drawLine(x-dp(5),y-dp(2),x+dp(5),y-dp(2),p);c.drawLine(x,y-dp(2),x,y+dp(3),p);c.drawLine(x-dp(3),y+dp(3),x+dp(3),y+dp(3),p);continue;
                        }
                        boolean teammate=type>=4&&type<8&&(type%2)==i;
                        if(type>=4&&type<6&&!teammate)continue;
                        if(mode==2&&type<2&&type!=i)continue;
                    p.setColor(type==i?GOLD:teammate||type<2||type==2?0xff7adbea:0xffed7771);c.drawCircle(x,y,full?dp(3):teammate?dp(2.4f):dp(1.6f),p);
                    if(type==i){float rad=radar[at+3]*.001f;c.drawLine(x,y,x+(float)Math.cos(rad)*dp(6),y+(float)Math.sin(rad)*dp(6),p);}
                    }
                if(watching){
                    float x=mx+mw*s[36]/(1000f*layout.getWidth()),y=my+mh*s[37]/(1000f*layout.getHeight()),rad=s[38]*.001f;
                    p.setColor(GOLD);c.drawCircle(x,y,dp(3),p);
                    c.drawLine(x,y,x+(float)Math.cos(rad)*dp(7),y+(float)Math.sin(rad)*dp(7),p);
                }
                    int[] support=status.support[i];
                if(!watching&&support[2]>0){
                        float beam=mx+mw*support[32]/1000f;
                        p.setColor(0x7057efad);c.drawRect(Math.max(mx,beam-dp(3)),my,beam+1,my+mh,p);
                    }
                    p.setColor(0xffff4b41);
                for(int j=0;!watching&&j<support[4];j++){
                        float x=mx+mw*support[5+2*j]/(1000f*layout.getWidth()),y=my+mh*support[6+2*j]/(1000f*layout.getHeight());
                        c.drawCircle(x,y,full?dp(3):dp(2),p);
                    }
                    if(targeting){
                        float tx=mx+mw*support[30]/(1000f*layout.getWidth()),ty=my+mh*support[31]/(1000f*layout.getHeight());
                        p.setColor(GOLD);c.drawLine(tx-dp(8),ty,tx+dp(8),ty,p);c.drawLine(tx,ty-dp(8),tx,ty+dp(8),p);
                        text(c,"AIRSTRIKE  |  "+(!controllers.isEmpty()?"Stick: aim   A: strike   LT: cancel":"Tap floor: strike   Outside: cancel"),center,my+mh+dp(15),dp(11),GOLD,true);
                    }
                }
            }
            p.setColor(GOLD);if(split)c.drawRect(w/2-1,0,w/2+1,h,p);
            text(c,"II",w-dp(26),dp(26),dp(20),INK,true);
            if(!split&&touchVisible)text(c,"MAP",w-dp(72),dp(26),dp(12),INK,true);
            if(!split&&touchVisible&&status.seat[0][35]>0) {
                if(mapOverlay[0]==0)for(int dir=0;dir<2;dir++){
                    float x=dir==0?w*.12f:w*.88f;
                    p.setColor(0xdc141b21);c.drawCircle(x,h*.6f,dp(28),p);
                    text(c,dir==0?"Prev":"Next",x,h*.6f+dp(4),dp(13),GOLD,true);
                }
            }else if(!split&&touchVisible) {
                float r=radius(),mx=movement<0?w*0.12f:baseX,my=movement<0?h*0.76f:baseY;
                p.setColor(0x72334554);c.drawCircle(mx,my,r*1.4f,p);
                float progress=input.sprintProgress;
                if(movement>=0&&progress>0){
                    p.setStyle(Paint.Style.STROKE);p.setStrokeWidth(dp(3));p.setColor(progress>=1?GOLD:0xffb3c8d6);
                    c.drawArc(mx-r*1.4f,my-r*1.4f,mx+r*1.4f,my+r*1.4f,220,100*progress,false,p);
                    p.setStyle(Paint.Style.FILL);
                }
                p.setColor(0xb8b3c8d6);c.drawCircle(mx+stickX,my+stickY,r*0.44f,p);
                for(int i=0;i<actionCount();i++){
                    if(!showAction(i))continue;
                    float size=buttonRadius(i);
                    boolean pressed=actionPointers.containsValue(masks[i]);
                    p.setColor(pressed?0xcc125342:i==0?0xb45c3d32:0xa63c4854);
                    c.drawCircle(w*bx[i],h*by[i],size,p);
                    p.setStyle(Paint.Style.STROKE);p.setStrokeWidth(dp(pressed?2:1));
                    p.setColor(pressed?MENU_FOCUS:i==0?0xeef2bf7a:0x77ffffff);
                    c.drawCircle(w*bx[i],h*by[i],size,p);
                    p.setStyle(Paint.Style.FILL);
                    text(c,labels[i]+(masks[i]==1024?" "+status.seat[0][25]%10:""),w*bx[i],h*by[i]+dp(4),dp(11),INK,true);
                }
            }
            synchronized(input){for(int seat=0;seat<seats;seat++)drawWheel(c,seat,w/seats,h);}
        }
        private void wheelLabel(Canvas c,String title,float x,float y,float width,float font,int color){
            p.setTypeface(hudFace);
            p.setTextSize(font);
            String label=android.text.TextUtils.ellipsize(title,wheelMeasure(font),width,android.text.TextUtils.TruncateAt.END).toString();
            text(c,label,x,y,font,color,true);
        }
        private final android.text.TextPaint measureWheel=new android.text.TextPaint();
        private android.text.TextPaint wheelMeasure(float font) {
            measureWheel.setTypeface(hudFace);measureWheel.setTextSize(font);return measureWheel;
        }
        private void drawWheel(Canvas c,int seat,float width,float h){
            WeaponWheel wheel=input.wheels[seat];
            if(!wheel.open||paused)return;
            float left=seat*width,x=left+width*.5f,y=h*.5f,r=Math.min(width*.46f,h*.398f);
            int n=wheel.count(),dark=0xfa0e141a,mint=0xff65e8cf;
            p.setColor(0x6002060a);c.drawRect(left,0,left+width,h,p);
            p.setColor(dark);c.drawCircle(x,y,r,p);
            int[] inv=wheel.inventory;
            for(int j=0;j<n;j++){
                int slot=wheel.page*WeaponWheel.PAGE+j,at=2+3*slot;
                boolean selected=slot==wheel.choice;
                float angle=(float)Math.toDegrees(wheel.origin())+360f*j/n;
                p.setColor(selected?GOLD:0xff25323e);
                c.drawArc(x-r,y-r,x+r,y+r,angle-180f/n+1,360f/n-2,true,p);
                float cx=x+(float)Math.cos(Math.toRadians(angle))*r*.77f,cy=y+(float)Math.sin(Math.toRadians(angle))*r*.77f;
                int ink=selected?dark:inv[at]==inv[1]?mint:INK;
                wheelLabel(c,WeaponWheel.label(arsenal().weapon(inv[at])),cx,cy-r*.018f,r*.43f,r*.074f,ink);
                text(c,inv[at+1]+" / "+inv[at+2],cx,cy+r*.078f,r*.066f,ink,true);
            }
            p.setColor(0xff0e141a);c.drawCircle(x,y,r*.55f,p);
            int index=2+3*(wheel.choice<0?wheel.current():wheel.choice);
            String title=wheel.choice<0?"SELECT":inv[index]==inv[1]?"EQUIPPED":"RELEASE TO EQUIP";
            text(c,title,x,y-r*.15f,r*.073f,GOLD,true);
            String name=arsenal().weapon(inv[index]);
            wheelLabel(c,name,x,y+r*.015f,r*.94f,Math.min(r*.11f,r*1.53f/Math.max(1,name.length())),INK);
            text(c,inv[index+1]+" / "+inv[index+2],x,y+r*.17f,r*.101f,mint,true);
            p.setColor(dark);c.drawRect(x-r*.7f,y+r*1.02f,x+r*.7f,y+r*1.16f,p);
            wheelLabel(c,matchPads[seat].wheelHint(wheel.page,wheel.pages()),x,y+r*1.12f,r*2f,r*.079f,INK);
        }
        private float buttonRadius(int index){
            return radius()*(masks[index]==FIRE?1.15f:masks[index]==ADS?1.04f:0.94f);
        }
        private int hit(float x,float y){
            double best=1.14;
            int bit=0;
            for(int i=0;i<actionCount();i++)if(showAction(i)){
                double cost=Math.hypot(x-getWidth()*bx[i],y-getHeight()*by[i])/buttonRadius(i);
                if(cost<best){best=cost;bit=masks[i];}
            }
            return bit;
        }
        void clear(){movement=look=-1;stickX=stickY=0;actionPointers.clear();}
        @Override public boolean onTouchEvent(MotionEvent e) {
            if(paused||!worldReady)return true;
            final int i=e.getActionIndex(),id=e.getPointerId(i);
            final float x=e.getX(i),y=e.getY(i);
            if(!split && state.get().support[0][29]!=0){
                if(e.getActionMasked()==MotionEvent.ACTION_DOWN){
                    Bitmap map=arsenal().layout;
                    float mw=Math.min(Math.min(getWidth()*.9f,getHeight()*1.16f),getHeight()*.78f*map.getWidth()/map.getHeight());
                    float mh=mw*map.getHeight()/map.getWidth();
                    float u=(x-(getWidth()-mw)/2)/mw,v=(y-(getHeight()-mh)/2)/mh;
                    if(u>=0&&v>=0&&u<1&&v<1){GameView view=game;view.queueEvent(()->nativeMapTarget(0,u*map.getWidth(),v*map.getHeight()));}
                    else {input.touch(CROUCH,true);input.touch(CROUCH,false);}
                }
                if(e.getActionMasked()==MotionEvent.ACTION_UP || e.getActionMasked()==MotionEvent.ACTION_CANCEL){clear();input.clearTouch();}
                return true;
            }
            boolean mouse=(e.getSource()&InputDevice.SOURCE_MOUSE)==InputDevice.SOURCE_MOUSE;
            if(mouse&&!split) {
                if(e.getActionMasked()==MotionEvent.ACTION_DOWN){
                    if(y<dp(43)&&x>getWidth()-dp(53))pauseGame(false);
                    else{input.touch(FIRE,true);lastX=x;lastY=y;requestPointerCapture();}
                } else if(e.getActionMasked()==MotionEvent.ACTION_UP||e.getActionMasked()==MotionEvent.ACTION_CANCEL)input.touch(FIRE,false);
                return true;
            }
            switch(e.getActionMasked()) {
                case MotionEvent.ACTION_DOWN:case MotionEvent.ACTION_POINTER_DOWN:
                    if(y<dp(43)&&x>getWidth()-dp(53)){pauseGame(false);return true;}
                    if(!split&&touchVisible&&y<dp(43)&&x>getWidth()-dp(MAP_HIT_DP)){mapOverlay[0]=(mapOverlay[0]+1)%3;return true;}
                    if(!split&&touchVisible&&state.get().seat[0][35]>0){
                        int bit=x<getWidth()/2f?USE:FIRE;
                        float cx=getWidth()*(bit==USE?.12f:.88f);
                        if(mapOverlay[0]==0&&Math.hypot(x-cx,y-getHeight()*.6f)<=dp(31)){
                            input.touch(bit,true);input.touch(bit,false);
                        }
                        return true;
                    }
                    if(!split&&touchVisible&&mode!=2&&y>getHeight()*.26f&&y<getHeight()*.36f&&state.get().prompt[0].contains("pts")){
                        input.touch(512,true);input.touch(512,false);return true;
                    }
                    if(split||!touchVisible)return true;
                    int bit=hit(x,y);
                    if(bit!=0){
                        actionPointers.put(id,bit);input.finger(bit,true);
                        if(bit==FIRE&&look<0&&matchPads[0].fireDrag){look=id;lastX=x;lastY=y;}
                    }
                    else if(x<getWidth()*.37f&&movement<0){movement=id;baseX=x;baseY=y;}
                    else if(look<0){look=id;lastX=x;lastY=y;}
                    break;
                case MotionEvent.ACTION_MOVE:
                    for(int p=0;p<e.getPointerCount();p++) {
                        int pointer=e.getPointerId(p);
                        if(pointer==movement) {
                            float dx=e.getX(p)-baseX,dy=e.getY(p)-baseY;
                            float r=radius()*1.13f,m=Math.max(r,(float)Math.hypot(dx,dy));
                            stickX=dx*r/m;stickY=dy*r/m;input.move(-dy/m,dx/m);
                        } else if(pointer==look) {
                            float nx=e.getX(p),ny=e.getY(p),sc=1f/Math.max(300,getHeight());
                            input.look((nx-lastX)*sc*2.7f,(ny-lastY)*sc*0.94f);lastX=nx;lastY=ny;
                        }
                    }
                    break;
                case MotionEvent.ACTION_UP:case MotionEvent.ACTION_POINTER_UP:
                    if(id==movement){movement=-1;stickX=stickY=0;input.move(0,0);}
                    if(id==look)look=-1;
                    Integer key=actionPointers.remove(id);
                    if(key!=null&&!actionPointers.containsValue(key))input.finger(key,false);
                    break;
                case MotionEvent.ACTION_CANCEL:clear();input.clearTouch();break;
                default: break;
            }
            invalidate();return true;
        }
        @Override public boolean onCapturedPointerEvent(MotionEvent e){
            if(!paused&&!split){
                if(e.getActionMasked()==MotionEvent.ACTION_MOVE)relativeMouse(e);
                else if(e.getActionMasked()==MotionEvent.ACTION_BUTTON_PRESS)input.touch(e.getActionButton()==MotionEvent.BUTTON_SECONDARY?ADS:FIRE,true);
                else if(e.getActionMasked()==MotionEvent.ACTION_BUTTON_RELEASE||e.getActionMasked()==MotionEvent.ACTION_UP)
                    input.touch(e.getActionButton()==MotionEvent.BUTTON_SECONDARY?ADS:FIRE,false);
                return true;
            }
            return false;
        }
    }
}
