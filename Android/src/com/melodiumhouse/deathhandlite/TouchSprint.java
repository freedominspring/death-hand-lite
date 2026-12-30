package com.melodiumhouse.deathhandlite;

/** One solo thumbstick. Tick on the simulation clock, even when the OS sends no MOVE event. */
final class TouchSprint {
    static final float HOLD=.34f;
    private float held;
    boolean active;
    void reset(){held=0;active=false;}
    boolean tick(float forward,float strafe,float seconds,boolean blocked){
        if(blocked || forward<(active?.48f:.64f) || Math.abs(strafe)>forward*(active?1.35f:1.10f)){
            reset();return false;
        }
        held=Math.min(HOLD,held+Math.max(0,Math.min(.1f,seconds)));
        return active=held>=HOLD;
    }
    float progress(){return held/HOLD;}
}
