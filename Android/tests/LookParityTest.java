package com.melodiumhouse.deathhandlite;

import android.content.SharedPreferences;
import java.lang.reflect.Proxy;
import java.util.HashMap;

public final class LookParityTest {
    private static void check(boolean value,String what){if(!value)throw new AssertionError(what);}
    static void run(SharedPreferences prefs){
        prefs.edit().putInt("volume",3).putBoolean("mute",true)
            .putInt("portable:61:master",7).putInt("portable:61:master1000",744)
            .putBoolean("portable:61:mute",false).putInt("fxVolume.61",2)
            .putInt("portable:61:effects1000",933).apply();
        check(SpeakerMix.muted(prefs,62)&&SpeakerMix.level(prefs,62,SpeakerMix.MASTER)==300,
            "global settings backfill a legacy owner");
        check(!SpeakerMix.muted(prefs,61)&&SpeakerMix.level(prefs,61,SpeakerMix.MASTER)==744
            &&SpeakerMix.level(prefs,61,SpeakerMix.FX)==200,"current slider overrides stale precision");
        check(SpeakerMix.adjust(prefs,61,SpeakerMix.MASTER,-1)==644&&prefs.getInt("portable:61:master",0)==6,
            "profile changes retain Windows precision");
        SpeakerMix.setMuted(prefs,61,true);
        SpeakerMix.setMuted(prefs,62,false);
        check(SpeakerMix.muted(prefs,61)&&!SpeakerMix.muted(prefs,62)
            &&SpeakerMix.level(prefs,61,SpeakerMix.MASTER)==644&&prefs.getBoolean("mute",false),
            "muting leaves volume, global fallback and other seats independent");
        prefs.edit().remove("volume").remove("mute").remove("portable:61:mute").remove("portable:62:mute")
            .remove("portable:61:master").remove("portable:61:master1000")
            .remove("fxVolume.61").remove("portable:61:effects1000").apply();
        String prefix="qa:class:",key=prefix+"2:";
        prefs.edit().putBoolean(key+"optic1",true).putBoolean(key+"optic0",true)
            .putBoolean(prefix+"3:optic1",true).putBoolean("qa:peer:2:optic1",true).apply();
        ClassDraft.quickWeapon(prefs,key,false,1);
        check(prefs.getBoolean(key+"optic1",false),"re-selecting the current gun retains sight");
        ClassDraft.quickWeapon(prefs,key,false,2);
        ClassDraft changed=new ClassDraft(prefs,prefix,2,8);
        check(changed.weapons[0]==2&&!changed.dots[1]&&!changed.dots[2]&&changed.dots[0],"primary swap retains only sidearm optic");
        ClassDraft.quickWeapon(prefs,key,true,3);
        check(!prefs.getBoolean(key+"optic0",false)&&prefs.getBoolean(prefix+"3:optic1",false)
            &&prefs.getBoolean("qa:peer:2:optic1",false),"quick swap isolation");
        check(ClassDraft.deployedSights(15,-1,0)==1&&ClassDraft.deployedSights(15,2,3)==12,
            "default survival pistol and custom kit ignore stale sight flags");
        prefs.edit().remove(key+"main").remove(key+"side").remove(prefix+"3:optic1").remove("qa:peer:2:optic1").apply();
        ClassDraft starter=new ClassDraft(prefs,prefix,4,8);
        starter.useMapStarters();starter.dots[0]=true;starter.perks[0]=0;
        starter.equip(prefs);
        check(java.util.Arrays.equals(ClassDraft.requested(prefs,prefix+"4:",4,false),new int[]{-1,0,0,-1}),
            "map starters keep their perk without a primary override");
        ClassDraft loaded=new ClassDraft(prefs,prefix,4,8);
        loaded.changeWeapon(1,0);
        check(loaded.mapStarters&&loaded.dots[0],"starter sight persists");
        loaded.changeWeapon(0,2);loaded.allUnlockedSights=true;loaded.equip(prefs);
        check(!new ClassDraft(prefs,prefix,4,8).mapStarters&&new ClassDraft(prefs,prefix,4,8).allUnlockedSights,
            "re-equipped primary and all-unlocked policy persist");
        check(ClassDraft.requested(prefs,prefix+"0:",0,false)[0]==-1
            &&ClassDraft.requested(prefs,prefix+"0:",0,true)[0]==1,"quick kit follows mode");
        WeaponWheel w=new WeaponWheel(),second=new WeaponWheel();
        MapPress left=new MapPress(),right=new MapPress();
        left.press(100);right.press(100);right.press(200);
        check(left.release(449,0)==1&&right.held(450),"tap map while peer holds scores");
        check(right.release(451,1)==0&&!right.held(452),"hold closes scores on release");
        left.press(500);left.cancel();
        check(!left.held(900)&&left.release(901,0)==0,"interrupted Select cannot stick or toggle");
        check(right.release(902,2)==2,"touch scoreboard ignores stray controller release");
        w.press(100);check(w.release(349,16)==16,"tap");
        w.inventory[0]=2;w.inventory[1]=0;w.inventory[5]=15;
        w.press(100);check(w.ready(350)&&w.state()==-1,"hold");w.accept(2);
        check(!second.pending&&w.release(365,16)==(WeaponWheel.DIRECT|(15<<20)),"wheel target above keyboard range");
        w.press(100);w.accept(2);w.accept(0);check(w.release(400,16)==0,"center cancel");
        w.inventory[0]=12;w.press(0);w.accept(1);w.page(1);
        check(w.turn()==1&&w.state()==1,"relative page request");
        w.accept(1<<8);check(w.turn()==0&&w.choice==-1&&w.page==1,"page resets target");
        w.accept((1<<8)|9);
        check(w.choice==8,"page");w.clear();check(w.release(380,16)==0,"interrupt");
        prefs.edit().putBoolean("toggleAds",false).putFloat("sensitivity",1.25f).apply();
        PadLayout a=new PadLayout(prefs,781), b=new PadLayout(prefs,782);
        check(a.wheelHint(0,2).equals("LB  1 / 2  RB    |    B  Cancel"),"actual page bindings");
        PadLayout swap=new PadLayout(prefs,797);
        swap.bind(5,2);swap.bind(9,7);swap.bind(1,0);
        check(new PadLayout(prefs,797).wheelHint(1,3).equals("X  2 / 3  RS    |    A  Cancel")
            &&b.wheelHint(0,1).equals("B  Cancel"),"wheel hints must follow each controller profile");
        prefs.edit().remove("pad:797:keys").apply();
        check(!a.toggleAds&&!b.toggleAds&&b.sensitivity==1.25f,"legacy choices survive upgrade");
        android.content.SharedPreferences.Editor transfer=prefs.edit();
        PadLayout.restoreLook(transfer,794,null,null);
        PadLayout.restoreLook(transfer,795,1.75d,true);
        PadLayout.restoreLook(transfer,796,1,false);
        transfer.apply();
        PadLayout defaults=new PadLayout(prefs,794),later=new PadLayout(prefs,795),whole=new PadLayout(prefs,796);
        check(defaults.toggleAds&&defaults.sensitivity==1f&&later.toggleAds&&later.sensitivity==1.75f
            &&!whole.toggleAds&&whole.sensitivity==1f&&!new PadLayout(prefs,781).toggleAds
            &&prefs.getFloat("sensitivity",0)==1.25f,"selected aim defaults, decimal and whole sensitivity remain owner-specific");
        for(long id=794;id<=796;id++)prefs.edit().remove("pad:"+id+":sensitivity").remove("pad:"+id+":toggleAds").apply();
        a.flipAim();a.adjustSensitivity(1);a.flipSprint();a.flipFireDrag();a.adjustAccel(1);
        PadLayout aa=new PadLayout(prefs,781),bb=new PadLayout(prefs,782);
        check(aa.toggleAds&&!bb.toggleAds&&aa.sensitivity==1.35f&&bb.sensitivity==1.25f,"ADS and look belong to owner");
        check(!aa.touchAutoSprint&&bb.touchAutoSprint&&!aa.fireDrag&&bb.fireDrag,"touch settings belong to owner");
        check(Math.abs(bb.mouseGain(24,0,0)-1.25f*1.35f)<.0001f,"mouse acceleration");
        check(Math.abs(bb.mouseGain(24,0,1)/bb.mouseGain(24,0,0)-.62f)<.0001f,"ADS mouse slowdown");
        check(bb.mouseGain(261,0,0)==0&&bb.mouseGain(Float.NaN,0,0)==0,"outliers discarded");
        check(PadLayout.axis(.62f,0)==.62f&&PadLayout.axis(-.62f,.15f)==-.62f
            &&PadLayout.axis(.32f,.35f)==0&&Math.abs(PadLayout.axis(.7f,.4f)-.62f)<.00001f
            &&PadLayout.axis(Float.NaN,0)==0&&PadLayout.axis(1.2f,0)==1,"linear sticks and device flat before Rust");
        check(!PadLayout.trigger(71/255f,0)&&PadLayout.trigger(72/255f,0)
            &&PadLayout.trigger(Float.NaN,.28f)&&!PadLayout.trigger(Float.POSITIVE_INFINITY,.27f),"original Windows trigger travel");
        prefs.edit().putFloat("pad:783:sensitivity",2f).apply();
        PadLayout fast=new PadLayout(prefs,783);
        fast.adjustSensitivity(-1);
        check(fast.sensitivity==1.9f,"Windows 200% setting descends by one step");
        fast.adjustSensitivity(1);fast.adjustSensitivity(1);
        check(new PadLayout(prefs,783).sensitivity==2f,"shared maximum survives reload");
        prefs.edit().remove("pad:783:sensitivity").apply();
        for(int hz:new int[]{30,60,120}){
            TouchSprint t=new TouchSprint();
            for(int i=0;i<hz;i++)check(!t.tick(0,1,1f/hz,false),"no sideways sprint");
            int frames=0;while(!t.tick(.85f,.3f,1f/hz,false)&&frames++<hz){}
            check(Math.abs((frames+1f)/hz-TouchSprint.HOLD)<=1.01f/hz&&t.active,"stationary thumb hold "+hz);
            check(t.tick(.55f,.1f,1f/hz,false),"threshold hysteresis");
            check(!t.tick(1,0,1f/hz,true)&&t.progress()==0,"ADS/fire/pause clears sprint");
            check(!t.tick(-1,0,1f/hz,false)&&!t.tick(0,0,1f/hz,false),"no reverse or released sprint");
        }
        prefs.edit().remove("toggleAds").remove("sensitivity").apply();
    }
    // Run the same checks on the host SDK interfaces without phone storage or a user profile.
    public static void main(String[] args) throws Exception {
        HashMap<String,Object> values=new HashMap<>();
        ClassLoader cl=LookParityTest.class.getClassLoader();
        Object editor=Proxy.newProxyInstance(cl,new Class[]{SharedPreferences.Editor.class},(o,m,a)->{
            if(m.getName().startsWith("put")){values.put((String)a[0],a[1]);return o;}
            if(m.getName().equals("remove")){values.remove(a[0]);return o;}
            if(m.getName().equals("apply"))return null;throw new AssertionError(m.getName());
        });
        SharedPreferences p=(SharedPreferences)Proxy.newProxyInstance(cl,new Class[]{SharedPreferences.class},(o,m,a)->{
            if(m.getName().equals("edit"))return editor;
            if(m.getName().startsWith("get"))return values.getOrDefault(a[0],a[1]);
            throw new AssertionError(m.getName());
        });
        run(p);System.out.println("PASS independent Select gestures, portable speaker mix, class optic changes, per-seat aim, mouse response, touch settings and timed sprint at 30/60/120 Hz");
        if(args.length==1){
            java.nio.file.Path root=java.nio.file.Paths.get(args[0]);
            java.util.List<String> pc=java.nio.file.Files.readAllLines(root.resolve("input-pc.txt"));
            check(pc.size()==2,"two owner settings");
            p.edit().putString("keyboard.v1.1",pc.get(0)).putString("pad:1:keys",pc.get(1)).apply();
            KeyboardLayout keyboard=new KeyboardLayout(p,1);
            PadLayout pad=new PadLayout(p,1);
            check(keyboard.logical(android.view.KeyEvent.KEYCODE_I)==android.view.KeyEvent.KEYCODE_W
                &&keyboard.logical(android.view.KeyEvent.KEYCODE_W)==android.view.KeyEvent.KEYCODE_UNKNOWN,
                "PC forward key after portable transfer");
            check(pad.buttonFor(0)==3&&pad.buttonFor(3)==0&&pad.healChord().equals("A+B"),
                "PC jump and switch plus local heal chord");
            keyboard.bind(0,android.view.KeyEvent.KEYCODE_B);
            pad.bind(1,0);
            check(new KeyboardLayout(p,2).physical(0)==android.view.KeyEvent.KEYCODE_W
                &&new PadLayout(p,2).buttonFor(0)==0,"other profile unchanged");
            java.nio.file.Files.write(root.resolve("input-phone.txt"),java.util.Arrays.asList(
                p.getString("keyboard.v1.1",""),p.getString("pad:1:keys","")));
            System.out.println("PASS Windows layout loaded and remapped using Android input classes");
        }
    }
}
