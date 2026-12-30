package com.melodiumhouse.deathhandlite;

import android.content.SharedPreferences;
import android.view.KeyEvent;
import android.view.InputDevice;
import android.view.MotionEvent;

/** Gameplay bindings only. Android navigation, Start and Select always retain their meanings. */
final class PadLayout {
    static final String[] BUTTONS={"A","B","X","Y","LB","RB","LS","RS","D-pad down","D-pad right"};
    static final String[] ACTIONS={"Jump / skip replay","Toggle crouch","Use / reload","Switch weapon",
        "Wall-buy sight","Throw selected item","Sprint / slide","Melee","Toggle prone","Cycle throwable"};
    private static final int[] CODES={KeyEvent.KEYCODE_BUTTON_A,KeyEvent.KEYCODE_BUTTON_B,
        KeyEvent.KEYCODE_BUTTON_X,KeyEvent.KEYCODE_BUTTON_Y,KeyEvent.KEYCODE_BUTTON_L1,
        KeyEvent.KEYCODE_BUTTON_R1,KeyEvent.KEYCODE_BUTTON_THUMBL,KeyEvent.KEYCODE_BUTTON_THUMBR,
        KeyEvent.KEYCODE_DPAD_DOWN,KeyEvent.KEYCODE_DPAD_RIGHT};
    private final int[] actions={0,1,2,3,5,9,6,7,8,4};
    private final String prefix;
    final SharedPreferences prefs;
    volatile float vertical;
    volatile boolean invert;
    volatile boolean toggleAds, touchAutoSprint, fireDrag;
    volatile float sensitivity, mouseAccel;
    static final float[] VERTICAL={0.65f,0.8f,1f,1.25f,1.5f};
    static final int[] SCALE={100,90,75,67,50};
    private int verticalIndex;
    // Individual imports must not inherit another device's old global aim settings.
    static void restoreLook(SharedPreferences.Editor edit,long owner,Object sensitivity,Object toggle){
        String prefix="pad:"+owner+":";
        float gain=sensitivity instanceof Number n?n.floatValue():1f;
        if(!Float.isFinite(gain))throw new IllegalArgumentException("Invalid look speed.");
        edit.putFloat(prefix+"sensitivity",Math.max(.45f,Math.min(2f,gain)));
        edit.putBoolean(prefix+"toggleAds",!(toggle instanceof Boolean b)||b);
    }
    // Older JSON saves encoded 1.0 and 0.0 as integral numbers.
    private static float decimal(SharedPreferences prefs,String key,float fallback){
        try{return prefs.getFloat(key,fallback);}
        catch(ClassCastException mismatch){
            Object old=prefs.getAll().get(key);
            if(!(old instanceof Number n))return fallback;
            float value=n.floatValue();
            prefs.edit().putFloat(key,value).apply();
            return value;
        }
    }
    PadLayout(SharedPreferences prefs,long owner){
        this.prefs=prefs;prefix="pad:"+owner+":";
        toggleAds=prefs.getBoolean(prefix+"toggleAds",prefs.getBoolean("toggleAds",true));
        sensitivity=decimal(prefs,prefix+"sensitivity",decimal(prefs,"sensitivity",1f));
        mouseAccel=decimal(prefs,prefix+"mouseAccel",.35f);
        touchAutoSprint=prefs.getBoolean(prefix+"touchSprint",true);
        fireDrag=prefs.getBoolean(prefix+"fireDrag",true);
        int seen=0;
        String encoded=prefs.getString(prefix+"keys","");
        int len=encoded.length();
        if(len==8 || len==actions.length){
            for(int i=0;i<len;i++){int n=encoded.charAt(i)-'0';if(n<0||n>=len)break;seen|=1<<n;}
            if(seen==(1<<len)-1){
                for(int i=0;i<len;i++)actions[i]=encoded.charAt(i)-'0';
                if(len==8){actions[8]=8;actions[9]=9;}
            }
        }
        verticalIndex=Math.max(0,Math.min(4,prefs.getInt(prefix+"vertical",2)));
        vertical=VERTICAL[verticalIndex];invert=prefs.getBoolean(prefix+"invert",false);
    }
    int logicalKey(int physical){for(int i=0;i<CODES.length;i++)if(CODES[i]==physical)return CODES[actions[i]];return physical;}
    int buttonFor(int action){for(int i=0;i<actions.length;i++)if(actions[i]==action)return i;throw new IllegalArgumentException("Unknown action");}
    void bind(int action,int physical){
        if(physical<0||physical>=actions.length)throw new IllegalArgumentException("Unknown button");
        int old=buttonFor(action);actions[old]=actions[physical];actions[physical]=action;
        StringBuilder s=new StringBuilder(actions.length);for(int a:actions)s.append(a);
        prefs.edit().putString(prefix+"keys",s.toString()).apply();
    }
    String healChord(){return BUTTONS[buttonFor(3)]+"+"+BUTTONS[buttonFor(1)];}
    String wheelHint(int page,int pages){
        String cancel=BUTTONS[buttonFor(1)]+"  Cancel";
        if(pages<=1)return cancel;
        return BUTTONS[buttonFor(5)]+"  "+(page+1)+" / "+pages+"  "+BUTTONS[buttonFor(9)]+"    |    "+cancel;
    }
    void cycleVertical(){verticalIndex=(verticalIndex+1)%VERTICAL.length;vertical=VERTICAL[verticalIndex];prefs.edit().putInt(prefix+"vertical",verticalIndex).apply();}
    void flipVertical(){invert=!invert;prefs.edit().putBoolean(prefix+"invert",invert).apply();}
    void flipAim(){toggleAds=!toggleAds;prefs.edit().putBoolean(prefix+"toggleAds",toggleAds).apply();}
    void flipSprint(){touchAutoSprint=!touchAutoSprint;prefs.edit().putBoolean(prefix+"touchSprint",touchAutoSprint).apply();}
    void flipFireDrag(){fireDrag=!fireDrag;prefs.edit().putBoolean(prefix+"fireDrag",fireDrag).apply();}
    void adjustSensitivity(int dir){sensitivity=Math.max(.45f,Math.min(2f,Math.round((sensitivity+.1f*dir)*100)/100f));prefs.edit().putFloat(prefix+"sensitivity",sensitivity).apply();}
    void adjustAccel(int dir){mouseAccel=Math.max(0f,Math.min(1f,Math.round((mouseAccel+.10f*dir)*100)/100f));prefs.edit().putFloat(prefix+"mouseAccel",mouseAccel).apply();}
    float mouseGain(float dx,float dy,float ads){
        if(!Float.isFinite(dx)||!Float.isFinite(dy)||Math.abs(dx)>260||Math.abs(dy)>260)return 0;
        return sensitivity*(1-.38f*Math.max(0,Math.min(1,ads)))*(1+mouseAccel*Math.min(2.4f,(float)Math.hypot(dx,dy)/24));
    }
    void reset(){prefs.edit().remove(prefix+"keys").remove(prefix+"vertical").remove(prefix+"invert").apply();}
    // Keep the stick linear here. Rust handles the original PC response
    // curve; the weapon wheel instead needs the uncurved direction.
    static float axis(float value,float deviceFlat){
        if(!Float.isFinite(value)||!Float.isFinite(deviceFlat))return 0;
        float magnitude=Math.min(1f,Math.abs(value));
        float flat=Math.min(.95f,deviceFlat);
        if(magnitude<=flat)return 0;
        if(flat>.24f)magnitude=.24f+.76f*(magnitude-flat)/(1f-flat);
        return Math.copySign(magnitude,value);
    }
    static boolean trigger(float normal,float alternate){
        return Float.isFinite(normal)&&normal>=.28f||Float.isFinite(alternate)&&alternate>=.28f;
    }
    private static boolean stickRange(InputDevice device,int source,int axis){
        InputDevice.MotionRange range=device.getMotionRange(axis,source);
        return range!=null && range.getMin()<0 && range.getMax()>0;
    }
    static int lookAxis(boolean vertical,boolean zr,boolean rxry){
        if(!zr&&rxry)return vertical?MotionEvent.AXIS_RY:MotionEvent.AXIS_RX;
        return vertical?MotionEvent.AXIS_RZ:MotionEvent.AXIS_Z;
    }
    static int lookAxis(MotionEvent e,boolean vertical){
        InputDevice d=e.getDevice();int s=e.getSource();
        return lookAxis(vertical,d!=null&&stickRange(d,s,MotionEvent.AXIS_Z)&&stickRange(d,s,MotionEvent.AXIS_RZ),
            d!=null&&stickRange(d,s,MotionEvent.AXIS_RX)&&stickRange(d,s,MotionEvent.AXIS_RY));
    }
    static int scale(int index){return SCALE[index>=0&&index<SCALE.length?index:0];}
    static int pixels(int px,int percent){return Math.max(1,(int)Math.round(px*(percent/100.0)));}
    static float pitch(float axis,float seconds,float vertical,boolean invert){
        // Android reports stick-up as negative. The game camera uses positive pitch for up.
        return axis*seconds*(460f/540f)*vertical*(invert?1f:-1f);
    }
    static float lookRate(float adsAmount){return 1f-.32f*Math.max(0f,Math.min(1f,adsAmount));}
}
