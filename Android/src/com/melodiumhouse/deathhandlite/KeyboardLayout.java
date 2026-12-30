package com.melodiumhouse.deathhandlite;

import android.content.SharedPreferences;
import android.view.KeyEvent;
import static android.view.KeyEvent.*;

/** Physical keys map to the solo game's existing actions, never to Android system commands. */
final class KeyboardLayout {
    static final String[] LABELS={"Move forward","Move back","Strafe left","Strafe right","Sprint",
        "Crouch","Prone","Jump","Look left","Look right","Look up","Look down","Reload","Interact","Fire","Aim",
        "Melee","Amulet heal","Throw item","Cycle throwable","Camera","Map / standings","Switch weapon","Wall-buy sight","Pause",
        "Slide","Weapon 1","Weapon 2","Weapon 3","Weapon 4","Weapon 5","Weapon 6","Lean left","Lean right","Competitive support"};
    static final int SUPPORT_ACTION=34;
    private static final int[] DEFAULTS={KEYCODE_W,KEYCODE_S,KEYCODE_A,KEYCODE_D,KEYCODE_SHIFT_LEFT,
        KEYCODE_C,KEYCODE_Z,KEYCODE_SPACE,KEYCODE_DPAD_LEFT,KEYCODE_DPAD_RIGHT,KEYCODE_DPAD_UP,KEYCODE_DPAD_DOWN,
        KEYCODE_R,KEYCODE_E,KEYCODE_F,KEYCODE_Q,KEYCODE_V,KEYCODE_T,KEYCODE_G,KEYCODE_H,KEYCODE_F5,
        KEYCODE_TAB,KEYCODE_GRAVE,KEYCODE_O,KEYCODE_P,KEYCODE_CTRL_LEFT,KEYCODE_1,KEYCODE_2,KEYCODE_3,KEYCODE_4,KEYCODE_5,KEYCODE_6,KEYCODE_J,KEYCODE_L,KEYCODE_K};
    static final int[] CHOICES;
    static {
        java.util.LinkedHashSet<Integer> allowed=new java.util.LinkedHashSet<>();
        for(int k=KEYCODE_A;k<=KEYCODE_Z;k++)allowed.add(k);
        for(int k=KEYCODE_0;k<=KEYCODE_9;k++)allowed.add(k);
        for(int k:DEFAULTS)allowed.add(k);
        for(int k:new int[]{KEYCODE_CTRL_LEFT,KEYCODE_ALT_LEFT,KEYCODE_PAGE_UP,KEYCODE_PAGE_DOWN,KEYCODE_COMMA,KEYCODE_PERIOD,KEYCODE_SLASH})allowed.add(k);
        CHOICES=new int[allowed.size()];int i=0;for(int k:allowed)CHOICES[i++]=k;
    }
    private final SharedPreferences prefs;
    private final String key;
    private final int[] mapped=DEFAULTS.clone();
    KeyboardLayout(SharedPreferences prefs,long owner){
        this.prefs=prefs;key="keyboard.v1."+owner;
        String encoded=prefs.getString(key,"");
        if(encoded.isEmpty())return;
        String[] values=encoded.split(",",-1);
        if(values.length!=32&&values.length!=34&&values.length!=mapped.length)return;
        java.util.HashSet<Integer> seen=new java.util.HashSet<>();int[] next=DEFAULTS.clone();
        try{for(int i=0;i<values.length;i++){next[i]=Integer.parseInt(values[i]);if(!assignable(next[i])||!seen.add(next[i]))return;}}
        catch(NumberFormatException e){return;}
        // dev26 let players use J or L for other actions. Preserve those bindings.
        for(int i=values.length;i<next.length;i++)if(!seen.add(next[i])){
            for(int candidate:CHOICES)if(seen.add(candidate)){next[i]=candidate;break;}
        }
        System.arraycopy(next,0,mapped,0,mapped.length);
    }
    static String label(int key){return KeyEvent.keyCodeToString(key).replace("KEYCODE_","").replace("DPAD_","").replace('_',' ');}
    static boolean assignable(int key){for(int k:CHOICES)if(k==key)return true;return false;}
    int physical(int action){return mapped[action];}
    int logical(int physical){
        if(physical==KEYCODE_SHIFT_RIGHT)physical=KEYCODE_SHIFT_LEFT;
        if(physical==KEYCODE_CTRL_RIGHT)physical=KEYCODE_CTRL_LEFT;
        if(physical==KEYCODE_ALT_RIGHT)physical=KEYCODE_ALT_LEFT;
        for(int i=0;i<mapped.length;i++)if(mapped[i]==physical)return DEFAULTS[i];return KEYCODE_UNKNOWN;
    }
    void bind(int action,int physical){
        if(!assignable(physical)||action<0||action>=mapped.length)throw new IllegalArgumentException("Invalid keyboard binding");
        for(int i=0;i<mapped.length;i++)if(mapped[i]==physical){mapped[i]=mapped[action];break;}
        mapped[action]=physical;
        StringBuilder values=new StringBuilder();for(int k:mapped){if(values.length()>0)values.append(',');values.append(k);}
        prefs.edit().putString(key,values.toString()).apply();
    }
    void reset(){System.arraycopy(DEFAULTS,0,mapped,0,mapped.length);prefs.edit().remove(key).apply();}
}
