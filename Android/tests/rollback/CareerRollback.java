package com.melodiumhouse.deathhandlite;

import android.content.ContextWrapper;
import android.content.SharedPreferences;
import android.database.sqlite.SQLiteDatabase;
import java.io.File;
import java.io.FileInputStream;
import java.io.FileOutputStream;
import java.nio.file.Files;
import java.nio.charset.StandardCharsets;
import java.lang.reflect.Proxy;
import java.util.*;
import org.json.JSONObject;

/** Run in three fresh VMs on one disposable emulator: dev72 seed, current upgrade, dev72 reopen.
 * Uses each revision's production dex, native library, SQLite schema and save codec.
 * Only preferences are in memory. No installation, Android user directory or real saves. */
public final class CareerRollback {
    private static final String CLASS="class:1:0:dm:2:";
    private static final String SHOT="0\t17\t100017\tshot\tbunker_shotgun\n1\t33\t100033\tshot\tbunker_pistol\n";

    private static class Sandbox extends ContextWrapper {
        final File dir;
        Sandbox(File dir){super(null);this.dir=dir;}
        @Override public File getDatabasePath(String name){return new File(dir,name);}
        @Override public SQLiteDatabase openOrCreateDatabase(String name,int mode,SQLiteDatabase.CursorFactory factory){
            return SQLiteDatabase.openOrCreateDatabase(getDatabasePath(name),factory);
        }
        @Override public SQLiteDatabase openOrCreateDatabase(String name,int mode,SQLiteDatabase.CursorFactory factory,android.database.DatabaseErrorHandler errors){
            return SQLiteDatabase.openOrCreateDatabase(getDatabasePath(name).getPath(),factory,errors);
        }
    }
    private static SharedPreferences prefs(){
        Map<String,Object> values=new HashMap<>(),pending=new HashMap<>();
        ClassLoader cl=CareerRollback.class.getClassLoader();
        Object edit=Proxy.newProxyInstance(cl,new Class[]{SharedPreferences.Editor.class},(o,m,a)->{
            String k=m.getName();
            if(k.startsWith("put")){pending.put((String)a[0],a[1]);return o;}
            if(k.equals("clear")){values.clear();return o;}
            if(k.equals("apply")||k.equals("commit")){values.putAll(pending);pending.clear();return true;}
            throw new AssertionError(k);
        });
        return (SharedPreferences)Proxy.newProxyInstance(cl,new Class[]{SharedPreferences.class},(o,m,a)->{
            String k=m.getName();
            if(k.equals("edit"))return edit;
            if(k.equals("getAll"))return new HashMap<>(values);
            if(k.startsWith("get"))return values.getOrDefault(a[0],a[1]);
            throw new AssertionError(k);
        });
    }
    private static void check(boolean value,String label){if(!value)throw new AssertionError(label);}
    private static void play(Careers c,String match){
        Careers.Result a=new Careers.Result(1,3,1,5001,233,1,2);
        Careers.Result b=new Careers.Result(2,4,0,103,603,0,0);
        Careers.Result bot=new Careers.Result(3,1,4,100,10,0,0);
        a.gains.put("bunker_shotgun",310);a.healed=10;b.contactXp=3;
        a.rule=b.rule=1;a.team=0;b.team=1;
        c.finish(match,0,2,1,Arrays.asList(a,b,bot),1);
        c.recordActions(match,new long[]{1,2},0,SHOT);
    }
    private static void verify(Careers c,int runs){
        check(c.verify(1,"1286",false)&&c.num("SELECT count(*) FROM person WHERE bot=1")==1,"PIN or roster");
        check(c.num("SELECT count(*) FROM run")==3*runs,"runs");
        check(c.num("SELECT xp FROM person WHERE id=1")==2510*runs&&c.num("SELECT xp FROM person WHERE id=2")==55*runs,"XP rounding");
        check(c.num("SELECT count(*) FROM run_action WHERE p=1 AND utc=100017 AND detail='bunker_shotgun'")==runs
            &&c.num("SELECT count(*) FROM run_action WHERE p=2 AND utc=100033 AND detail='bunker_pistol'")==runs,"seat UTC");
        check(c.num("SELECT xp FROM mastery WHERE p=1 AND skill='bunker_shotgun'")==310*runs,"mastery");
        check(c.num("SELECT points FROM person WHERE id=1")==5001*runs-2500,"points");
        check(c.num("SELECT count(*) FROM miner WHERE p=1")==1&&c.skin(1)==2,"miner and card");
        check(c.num("SELECT minted FROM chain")==c.num("SELECT SUM(gold) FROM person")+c.num("SELECT pool FROM chain"),"gold");
    }
    private static void export(Careers c,SharedPreferences settings,File path)throws Exception{
        check(path.createNewFile(),"refuse overwritten export");
        try(FileOutputStream file=new FileOutputStream(path)){SaveTransfer.write(c,settings,file);}
    }
    // Consumes the actual Windows phone_pc_phone fixture, not reconstructed tables.
    private static void portable(Sandbox box)throws Exception{
        for(boolean bug:new boolean[]{true,false}){
            android.content.Intent draft=MainActivity.feedbackIntent(bug,"1.2.3+utc");
            check(android.content.Intent.ACTION_SENDTO.equals(draft.getAction()),"compose only");
            check(draft.getData().toString().startsWith("mailto:joseph@melodiumhouse.com?subject=")
                &&draft.getData().toString().contains("1.2.3%2Butc"),"recipient and version");
            check(draft.getStringExtra(android.content.Intent.EXTRA_SUBJECT).contains(bug?"Bug report":"Suggestion")
                &&draft.getStringExtra(android.content.Intent.EXTRA_TEXT).contains(bug?"Steps to reproduce":"My suggestion")
                &&!draft.hasExtra(android.content.Intent.EXTRA_STREAM),"plain feedback template");
        }
        for(boolean export:new boolean[]{true,false}){
            android.content.Intent intent=MainActivity.saveIntent(export);
            check(intent.getAction().equals(export?android.content.Intent.ACTION_CREATE_DOCUMENT:android.content.Intent.ACTION_OPEN_DOCUMENT)
                &&intent.hasCategory(android.content.Intent.CATEGORY_OPENABLE),"picker action");
            android.net.Uri uri=intent.getParcelableExtra(android.provider.DocumentsContract.EXTRA_INITIAL_URI);
            check(android.provider.DocumentsContract.getDocumentId(uri).equals("primary:Download"),"Downloads target");
            if(export)check(intent.getStringExtra(android.content.Intent.EXTRA_TITLE).endsWith(".dhlsave"),"picker extension");
        }
        File dir=box.dir,archive=new File(dir,"windows.dhlsave"),file=new File(dir,"windows.json");
        try(FileInputStream input=new FileInputStream(archive)){SaveTransfer.stage(input,file);}
        JSONObject preview=SaveTransfer.preview(file);
        check(SaveTransfer.profiles(preview).size()==2,"Windows preview");
        SharedPreferences settings=prefs();
        try(Careers c=new Careers(box,"portable.db");Careers one=new Careers(box,"selected.db")){
            SaveTransfer.restore(c,settings,preview,Collections.emptySet(),true,file);
            check(c.verify(1,"0123",false)&&c.num("SELECT count(*) FROM person WHERE bot=1")==11,"PIN or bot roster");
            check(c.num("SELECT gold FROM person WHERE id=1 AND name='Nova' AND xp=9000 AND points=143")==120000007
                &&c.num("SELECT points FROM person WHERE id=2 AND name='Ray' AND xp=100")==32,"careers");
            check(c.num("SELECT xp FROM person WHERE id=5 AND name='Morgan Blake' AND bot=1")==220
                &&c.num("SELECT count(*) FROM run WHERE id='abc'")==3,"shared match");
            check(c.num("SELECT utc FROM run_action WHERE p=2 AND match='abc' AND seq=2 AND detail='miss\tpistol'")==1799999999111L
                &&c.num("SELECT count(*) FROM run_action WHERE p=2 AND match='partial'")==1,"seat and incomplete history");
            check(c.num("SELECT count(*) FROM run WHERE id='left'")==0
                &&c.num("SELECT count(*) FROM run_action WHERE match='left'")==3
                &&c.num("SELECT utc FROM run_action WHERE match='left' AND p=2 AND kind='shot'")==1800000000017L
                &&c.num("SELECT utc FROM run_action WHERE match='left' AND p=2 AND kind='reload_started'")==1800000000050L,
                "No award or duplicate for a quit, but keep both P2 events");
            try(android.database.Cursor history=c.history(2,0,10)){
                check(history.moveToFirst() && history.getInt(9)==1 && history.getLong(15)==1
                    && MainActivity.historyScore(history).equals("30 score   9 points left")
                    && !history.isNull(12) && history.getInt(12)==0
                    &&history.getLong(16)==55&&history.getLong(17)==122930&&history.isNull(18)&&history.getLong(19)==9600
                    && history.getString(13).equals("abc") && !history.moveToNext(),"Blue history excludes other seat and unfinished shots");
            }
            try(android.database.Cursor history=c.history(1,0,10)){
                check(history.moveToFirst() && MainActivity.historyScore(history).equals("700 score   130 points left")
                    && history.getInt(12)==2,"Red history keeps its own purchases and unspent points");
            }
            try(android.database.Cursor legacy=c.rows("SELECT 0,0,0,0,77,0,0,NULL UNION ALL SELECT 0,0,0,0,77,0,0,0")){
                check(legacy.moveToFirst() && MainActivity.historyScore(legacy).equals("77 score")
                    && legacy.moveToNext() && MainActivity.historyScore(legacy).equals("77 score   0 points left"),
                    "Unknown legacy balance is not the same as zero");
            }
            check(c.num("SELECT count(*) FROM listing")==2&&c.skin(1)==2
                &&c.num("SELECT count(*) FROM miner m JOIN listing l ON l.asset=m.id AND l.p=m.p WHERE m.p=1")==1,"farm");
            check(settings.getInt("class:1:1:dm:active",-1)==2&&settings.getInt("class:1:1:dm:2:main",-1)==13
                &&settings.getBoolean("class:1:1:dm:2:optic13",false),"classes");
            check(settings.getFloat("pad:1:sensitivity",0f)==1.25f&&!settings.getBoolean("pad:2:fireDrag",true),"controls");
            for(int id=1;id<=2;id++){
                check(settings.getInt("splitQuality."+id,-1)==0&&!settings.getBoolean("diagnostics."+id,true),
                    "Windows defaults must be explicit for both players");
            }
            one.person("Keep",false);
            SharedPreferences partial=prefs();
            partial.edit().putInt("splitQuality.1",2).putBoolean("diagnostics.1",true).commit();
            SaveTransfer.restore(one,partial,preview,Collections.singleton(1L),false,file);
            check(one.verify(2,"0123",false)&&one.num("SELECT count(*) FROM person WHERE name='Keep' AND id=1")==1
                &&one.num("SELECT count(*) FROM listing")==0&&one.num("SELECT count(*) FROM miner")==0,"selected owner");
            check(one.num("SELECT count(*) FROM person WHERE id=2 AND name='Nova' AND crew=1 AND points=143 AND gold=0")==1
                &&one.num("SELECT crew FROM person WHERE id=1")==0&&one.num("SELECT count(*) FROM card")==0,
                "Crew and unspent score belong only to the selected owner, never the shared assets");
            check(one.num("SELECT count(*) FROM run_detail")==1&&one.num("SELECT dealt100 FROM run_detail WHERE p=2")==4375,"selected statistics");
            check(one.num("SELECT count(*) FROM run_action WHERE match='left'")==1
                &&one.num("SELECT utc FROM run_action WHERE match='left' AND p=2 AND kind='jump'")==1800000000033L,
                "Only P1's unfinished action follows the selected profile to slot two");
            check(partial.getBoolean("class:2:1:dm:2:optic13",false)&&partial.getFloat("pad:2:sensitivity",0f)==1.25f,"selected controls");
            check(partial.getInt("splitQuality.2",-1)==0&&!partial.getBoolean("diagnostics.2",true)
                &&partial.getInt("splitQuality.1",-1)==2&&partial.getBoolean("diagnostics.1",false),
                "selected display moved to P2 without changing the resident P1");
            KeyboardLayout keys=new KeyboardLayout(settings,1);
            PadLayout pad=new PadLayout(settings,1);
            check(keys.physical(0)==android.view.KeyEvent.KEYCODE_I&&pad.buttonFor(0)==3&&pad.buttonFor(3)==0,
                "full import keeps Windows jump, swap and forward");
            check(new KeyboardLayout(partial,1).physical(0)==android.view.KeyEvent.KEYCODE_W
                &&new PadLayout(partial,1).buttonFor(0)==0
                &&new KeyboardLayout(partial,2).physical(0)==android.view.KeyEvent.KEYCODE_I
                &&new PadLayout(partial,2).buttonFor(0)==3
                &&partial.getString("portable:2:padMirror","").equals("3120596784"),
                "selected owner's remap and mirror follow slot 1 to 2");
            keys.bind(0,android.view.KeyEvent.KEYCODE_B);
            pad.bind(1,0);
            // These edits must override the original PC-only display snapshot on return.
            settings.edit().putInt("splitQuality.1",2).putBoolean("diagnostics.1",true)
                .putInt("splitQuality.2",1).putBoolean("diagnostics.2",false).commit();
            check(new KeyboardLayout(settings,2).physical(0)==android.view.KeyEvent.KEYCODE_W
                &&new PadLayout(settings,2).buttonFor(1)==1,"second player mappings stay independent");
            Careers.Result first=new Careers.Result(1,3,1,5001,233,1,2);
            Careers.Result second=new Careers.Result(2,4,0,103,603,0,0);
            second.contactXp=3;
            int[] combat={4100,0,0,0,0,0,0,1,0,0,8475,1225,2,1,3,5234,1,1,0,0};
            first.combat(combat,0);
            second.combat(combat,1);
            check(first.shots==1&&second.shots==1,"split shot counts");
            c.recordActions("guest",new long[]{1,2},0,SHOT);
            long before=c.num("SELECT xp FROM person WHERE id=1");
            SQLiteDatabase db=c.getWritableDatabase();
            db.execSQL("CREATE TEMP TRIGGER test_abort BEFORE INSERT ON run_detail WHEN NEW.p=2 BEGIN SELECT RAISE(ABORT,'P2 interrupted'); END");
            try{
                c.finish("guest",0,2,1,Arrays.asList(first,second),1);
                throw new AssertionError("interrupted result committed");
            }catch(android.database.SQLException expected){
                check(c.num("SELECT count(*) FROM run WHERE id='guest'")==0&&c.num("SELECT xp FROM person WHERE id=1")==before,
                    "rollback includes P1");
                check(c.num("SELECT count(*) FROM run_action WHERE match='guest'")==2,"final actions retained");
            }finally{db.execSQL("DROP TRIGGER test_abort");}
            c.finish("guest",0,2,1,Arrays.asList(first,second),1);
            c.finish("guest",0,2,1,Arrays.asList(first,second),1);
            check(c.num("SELECT xp FROM person WHERE id=1")==before+first.earnedXp&&second.earnedXp==55,"retry credits each seat exactly once");
            check(c.num("SELECT earned FROM run_detail WHERE p=2 AND id='guest'")==55,"new XP receipt");
            check(c.num("SELECT count(*) FROM run_detail WHERE p=2 AND id='guest' AND dealt100=8475 AND taken100=1225 AND downs=2 AND revives=1 AND heals=3 AND healed100=5234 AND wavesSurvived=1")==1,"P2 detailed combat");
            check(c.num("SELECT dealt100 FROM run_detail WHERE p=1 AND id='guest'")==4100,"P1 combat isolated");
            check(c.num("SELECT xp FROM person WHERE id=2")==155,"new match");
            check(c.lifetimeKills(1)==21&&one.lifetimeKills(2)==18,"undated kills, full and partial");
            try(android.database.Cursor summary=c.summary(1)){
                check(summary.moveToFirst()&&summary.getLong(0)==21&&summary.getLong(3)==6
                    &&summary.getLong(4)==4&&summary.getLong(5)==5701,"lifetime kills and matches, recorded deaths and score");
                check(summary.getLong(1)==8000&&summary.getLong(2)==23,"older career peaks survive new match");
            }
            try(android.database.Cursor moved=one.summary(2);android.database.Cursor resident=one.summary(1)){
                check(moved.moveToFirst()&&moved.getLong(1)==8000&&moved.getLong(2)==23,"selected profile retains peaks");
                check(resident.moveToFirst()&&resident.getLong(1)==0&&resident.getLong(2)==0,"resident peaks untouched");
            }
            try(android.database.Cursor overall=c.rankings(true,false,Careers.Rank.KILLS,0,1800000000000L)){
                check(overall.moveToFirst()&&overall.getLong(0)==1&&overall.getLong(4)==21&&overall.getLong(7)==6,"all time");
                check(overall.getLong(5)==23&&overall.getLong(6)==8000,"all-time personal bests");
            }
            try(android.database.Cursor weekly=c.rankings(true,true,Careers.Rank.WAVE,0,1800000000000L)){
                check(weekly.moveToFirst()&&weekly.getLong(5)==1&&weekly.getLong(6)<=5001,"weekly uses dated matches only");
            }
            try(android.database.Cursor matches=c.rankings(true,false,Careers.Rank.MATCHES,0,1800000000000L)){
                check(matches.moveToFirst()&&matches.getLong(0)==1&&matches.getLong(Careers.Rank.MATCHES.column)==6,"imported prior matches");
            }
            long last=c.num("SELECT max(ended) FROM run");
            try(android.database.Cursor period=c.recordTotals(true,true,last)){
                long since=last-7L*86400000;
                check(period.moveToFirst()&&period.getLong(3)==c.num("SELECT sum(kills) FROM run WHERE p IN (1,2) AND ended>=?",since)
                    &&period.getLong(1)==c.num("SELECT count(*) FROM run WHERE p IN (1,2) AND ended>=?",since),"weekly ignores undated totals");
            }
            File next=new File(dir,"guest.json");
            export(c,settings,next);
            try(FileInputStream in=new FileInputStream(next);FileOutputStream out=new FileOutputStream(new File(dir,"guest.dhlsave"))){
                PortableSave.write(in,next.length(),out);
            }
        }
        System.out.println("PASS portable Windows to Android SQLite full and selected restore, new match and export");
    }
    // Decode with the former Java layout offsets only in this regression.
    private static void checkMinimap(byte[] scene,String name) {
        java.nio.ByteBuffer b=java.nio.ByteBuffer.wrap(scene).order(java.nio.ByteOrder.LITTLE_ENDIAN);
        boolean arena=b.get(3)=='2';
        int w=b.getInt(4),h=b.getInt(8),rooms=b.getInt(36);
        b.position(arena?56:48);
        for(int i=0;i<rooms;i++){int len=b.getInt();b.position(b.position()+len);}
        int[] pixels=MainActivity.nativeMinimap(scene);
        check(pixels!=null&&pixels.length==2+w*h&&pixels[0]==w&&pixels[1]==h,name+" dimensions");
        for(int i=0;i<w*h;i++){
            int tile=b.getInt(b.position()+i*(arena?29:25));
            check(pixels[i+2]==(tile==0?0xff65717a:0xff202930),name+" radar tile");
        }
        check(MainActivity.nativeMinimap(Arrays.copyOf(scene,scene.length-1))==null,name+" incomplete scene");
    }
    // Simulate the same tied split match in both JNI interfaces. Alphabetical
    // order must not transfer P1's award to the bot displayed ahead of P1.
    private static void checkBoard(){
        int[] live={7,2,700,80,2, 5,0,900,90,1, 7,2,700,800,0};
        int[] before=live.clone(),order=new int[3];
        check(MainActivity.nativeBoardOrder(2,2,live,order)==1&&Arrays.equals(order,new int[]{2,0,1}),"shared first place");
        check(MainActivity.nativeBoardOrder(1,2,live,order)==0&&Arrays.equals(order,new int[]{1,0,2}),"competitive points");
        check(Arrays.equals(live,before),"scoreboard changed match data");
        int[] results=new int[12];
        for(int i=0;i<3;i++)System.arraycopy(live,5*i,results,4*i,4);
        check(MainActivity.nativeStandings(2,2,false,0,0,results)
            &&Arrays.equals(results,new int[]{2,1500,1,0, 4,350,3,0, 2,0,1,0}),"rank, bonus and tie by owner");
    }
    // The obsolete Java composer lives only here, as an independent oracle
    // for every stored slot and skin index. Exercise the actual JNI entry points.
    private static void banks(File dir)throws Exception{
        checkBoard();
        int[] strokes=MainActivity.nativeHitMarkers();
        check(strokes!=null&&strokes.length==293
            &&Arrays.equals(Arrays.copyOf(strokes,5),new int[]{5,53,101,197,293})
            &&strokes[245]==0xffff4838&&strokes[287]==0xfffff88c,"hit marker ranges and lethal headshot");
        String[] maps={"bunker","colditz","dry_dock","lantern_row","alpine_switch","ochre_court","midway","painted_steps","brass_arcade"};
        byte[][] authored=new byte[maps.length][];
        for(int m=0;m<maps.length;m++)authored[m]=Files.readAllBytes(new File(dir,maps[m]+"/rules.tsv").toPath());
        byte[] extras=Files.readAllBytes(new File(dir,"armory.tsv").toPath());
        String tail=new String(extras,StandardCharsets.UTF_8);
        StringBuilder shared=new StringBuilder();String beacon=null;
        for(int m=0;m<2;m++)for(String line:new String(authored[m],StandardCharsets.UTF_8).split("\\r?\\n")){
            if(line.startsWith("weapon\tbunker_beacon70\t"))beacon=line;
            else if(line.startsWith("weapon\t")||line.startsWith("skinoptic\t"))shared.append(line).append('\n');
        }
        check(beacon!=null,"Beacon rule");shared.append(beacon).append('\n').append(tail);
        java.lang.reflect.Method load=MainActivity.class.getDeclaredMethod("nativeLoad",byte[].class,byte[].class,
            int.class,boolean.class,int.class,int.class,int.class,boolean.class);
        java.lang.reflect.Method wheel=MainActivity.class.getDeclaredMethod("nativeInventory",int.class,int[].class,int.class,int.class,float.class,float.class);
        java.lang.reflect.Method status=MainActivity.class.getDeclaredMethod("nativeStatus",int.class,int[].class);
        load.setAccessible(true);wheel.setAccessible(true);status.setAccessible(true);
        int count=0;
        for(int i=0;i<maps.length;i++){
            String map=maps[i];
            byte[] scene=Files.readAllBytes(new File(dir,map+"/scene.dhs").toPath());
            checkMinimap(scene,map);
            for(int mode=i<2?0:2;mode<=2;mode++){
                boolean dm=mode==2;
                StringBuilder legacy=new StringBuilder();
                for(String line:new String(authored[i],StandardCharsets.UTF_8).split("\\r?\\n"))
                    if(!dm||!line.startsWith("weapon\t")&&!line.startsWith("skinoptic\t"))legacy.append(line).append('\n');
                legacy.append(dm?shared:tail);
                byte[] rules=MainActivity.nativeRules(authored[i],authored[0],authored[1],extras,dm);
                String expected=legacy.toString().replace("\r\n","\n");
                check(rules!=null&&expected.equals(new String(rules,StandardCharsets.UTF_8).replace("\r\n","\n")),map+" weapon bank mode "+mode);
                check((Boolean)load.invoke(null,scene,rules,mode,true,0,1,73,false),map+" native load");
                byte[] list="bunker/reload-0-1.png\nbunker/prop-1.png\ncolditz/prop-1.png\n".getBytes(StandardCharsets.UTF_8);
                byte[] plan=MainActivity.nativeTexturePlan(i,list);
                check(plan!=null&&Arrays.equals(plan,MainActivity.nativeTexturePlan(i,list)),map+" texture restore");
                String paths=new String(plan,StandardCharsets.UTF_8);
                check(paths.startsWith("0\t"+map+"/textureAtlas.png\n")&&paths.contains("\n391\tpose-7.png\n")
                    &&!paths.contains("\n392\t"),map+" same avatar on both seats");
                check(!paths.contains("\n180\t") && paths.contains("\n181\t")== (i<2),map+" props");
                check(!paths.contains("\n422\tbunker/reload-0-1.png\n") &&
                    paths.contains("\n423\tbunker/reload-0-1.png\n")== (dm||i==0),map+" optional reload");
                check(paths.contains("\n483\t")==!dm && paths.contains("\n270\t")==!dm,map+" mode art");
                if(dm)check(paths.contains("\n418\tcolditz/thompson-reload-0.png\n")&&
                    paths.contains("\n495\tbunker/beacon-0.png\n"),map+" merged art");
                for(int seat=0;seat<2;seat++){
                    int[] inv=new int[194],hud=new int[36];status.invoke(null,seat,hud);
                    int packed=(Integer)wheel.invoke(null,seat,inv,-1,0,0f,0f);
                    check(packed==0&&inv[0]>0&&inv[1]==hud[3],map+" active weapon");
                    int active=-1;
                    for(int j=0;j<inv[0];j++)if(inv[2+3*j]==inv[1])active=2+3*j;
                    check(active>=2&&inv[active+1]==hud[1]&&inv[active+2]==hud[2],map+" ammo");
                    if(dm){
                        check(inv[0]==2&&(Integer)wheel.invoke(null,seat,inv,packed,0,-.5f,0f)==1,map+" left");
                        check((Integer)wheel.invoke(null,seat,inv,packed,0,.5f,0f)==2,map+" right");
                    }
                    count++;
                }
                check((Integer)wheel.invoke(null,2,new int[194],-1,0,1f,0f)==-1,"no third seat");
                check((Boolean)load.invoke(null,scene,rules,mode,true,3,1,73,false),map+" bot load");
                paths=new String(MainActivity.nativeTexturePlan(i,list),StandardCharsets.UTF_8);
                check(paths.contains("\n394\tpose-10.png\n")&&paths.contains("\n402\tpose-18.png\n")
                    &&paths.contains("\n395\tpose-11.png\n")&&paths.contains("\n403\tpose-19.png\n")
                    &&!paths.contains("\n404\t"),map+" bot reload and melee poses");
            }
        }
        check(count==26,"bank coverage");
        System.out.println("PASS banks original weapon/skin order, two-seat starting weapon and ammo, Rust wheel, 26 seat checks, live tie and awards");
    }
    public static void main(String[] args)throws Exception{
        File dir=new File(args[0]).getCanonicalFile();
        check(dir.getPath().matches("/data/local/tmp/lite-rollback-[a-z0-9-]+")&&dir.isDirectory(),"disposable directory");
        Sandbox box=new Sandbox(dir);
        String step=args[1];
        if(step.equals("banks")){banks(dir);return;}
        if(step.equals("portable")){portable(box);return;}
        boolean seed=step.equals("seed"),upgrade=step.equals("upgrade");
        check(seed||upgrade||step.equals("reopen"),"phase");
        check(box.getDatabasePath("career.db").exists()!=seed,"database lifecycle");
        File old=new File(dir,"old.json"),next=new File(dir,"converted.json");
        SharedPreferences settings=prefs();
        try(Careers c=new Careers(box,"career.db")){
            if(seed){
                c.person("First",false);c.person("Second",false);c.person("Teammate",true);
                c.setPin(1,"1286");
                play(c,"legacy");
                c.crew(1);c.miner(1,0);
                c.settle(c.num("SELECT last FROM chain")+10*Careers.BLOCK);
                c.buyCard(1,1);c.equip(1,1,1);
                verify(c,1);
                settings.edit().putBoolean(CLASS+"optic1",true).putInt(CLASS+"main",1)
                    .putFloat("pad:1:mouseAccel",0f).putBoolean("guardSubtitles.1",true)
                    .putFloat("sensitivity",1.65f).putBoolean("toggleAds",false).commit();
                export(c,settings,old);
            }else if(upgrade){
                verify(c,1);
                JSONObject preview=SaveTransfer.preview(old);
                check(SaveTransfer.profiles(preview).size()==2,"human count");
                try(Careers copy=new Careers(box,"full.db");Careers partial=new Careers(box,"one.db")){
                    SaveTransfer.restore(copy,settings,preview,Collections.emptySet(),true,old);
                    verify(copy,1);
                    check(settings.getBoolean(CLASS+"optic1",false),"class sight");
                    partial.person("Keep",false);
                    SharedPreferences one=prefs();
                    one.edit().putFloat("sensitivity",.9f).putBoolean("toggleAds",true).commit();
                    SaveTransfer.restore(partial,one,preview,Collections.singleton(1L),false,old);
                    check(partial.verify(2,"1286",false)&&partial.num("SELECT count(*) FROM person")==2,"selected PIN");
                    check(partial.num("SELECT count(*) FROM person WHERE id=2 AND crew=1 AND points=2501 AND gold=0")==1,
                        "Legacy owner retains activation without a miner refund");
                    check(partial.num("SELECT utc FROM run_action WHERE p=2")==100017&&partial.num("SELECT count(*) FROM miner")==0,"selected history only");
                    check(one.getBoolean("class:2:0:dm:2:optic1",false)&&one.getBoolean("guardSubtitles.2",false)
                        &&one.getFloat("pad:2:mouseAccel",1f)==0f,"remapped owner");
                    check(!one.getBoolean("pad:2:toggleAds",true)&&one.getFloat("pad:2:sensitivity",0)==1.65f
                        &&one.getBoolean("toggleAds",false)&&one.getFloat("sensitivity",0)==.9f,"selective look defaults");
                    try{
                        SaveTransfer.restore(partial,one,preview,Collections.singleton(1L),false,old);
                        throw new AssertionError("duplicate import");
                    }catch(java.io.IOException expected){check(partial.num("SELECT count(*) FROM person")==2,"conflict");}
                }
                play(c,"converted");play(c,"converted");
                check(c.num("SELECT count(*) FROM run_detail")==3,"new detail once per owner, no historical guesses");
                c.settle(c.num("SELECT last FROM chain")+2*Careers.BLOCK);
                verify(c,2);
                check(c.num("SELECT height FROM chain")==12&&c.num("SELECT gold FROM person WHERE id=1")==600*Careers.UNIT,"settlement");
                export(c,settings,next);
            }else{
                verify(c,2);
                check(c.num("SELECT gold FROM person WHERE id=1")==600*Careers.UNIT,"old reader balance");
                JSONObject preview=SaveTransfer.preview(next);
                check(SaveTransfer.profiles(preview).size()==2,"old preview");
                try(Careers copy=new Careers(box,"rollback.db")){
                    SaveTransfer.restore(copy,settings,preview,Collections.emptySet(),true,next);
                    verify(copy,2);
                    check(settings.getBoolean(CLASS+"optic1",false),"old reader sight");
                }
            }
        }
        System.out.println("PASS "+step+" SQLite, owners, PIN, XP, weapons, actions and farm");
    }
}
