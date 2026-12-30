package com.melodiumhouse.deathhandlite;

import android.os.Handler;
import android.os.Looper;
import java.util.function.IntConsumer;

/** A held analog control may send only one MOVE until it is released. */
final class PadRepeat {
    private final Handler main=new Handler(Looper.getMainLooper());
    private final IntConsumer action;
    private int device=-1, direction;
    private final Runnable tick=new Runnable(){
        public void run(){if(direction!=0){int key=direction;action.accept(key);if(direction==key)main.postDelayed(this,170);}}
    };
    PadRepeat(IntConsumer action){this.action=action;}
    void sample(int id,int key){
        if(key==0){if(device==id)stop();return;}
        if(device==id&&direction==key)return;
        stop();device=id;direction=key;action.accept(key);
        if(direction==key)main.postDelayed(tick,400);
    }
    void stop(){main.removeCallbacks(tick);direction=0;device=-1;}
    void releaseDevice(int id){if(id==device)stop();}
}
