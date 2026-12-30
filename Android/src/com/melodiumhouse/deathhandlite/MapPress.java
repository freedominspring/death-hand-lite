package com.melodiumhouse.deathhandlite;

/** The UI thread owns one Select gesture per viewport, independent of the touch map button. */
final class MapPress {
    private long down=-1;
    void press(long now){if(down<0)down=now;}
    boolean held(long now){return down>=0&&now-down>=350;}
    int release(long now,int overlay){
        if(down<0)return overlay;
        boolean scores=held(now);
        cancel();
        return scores||overlay==1?0:1;
    }
    void cancel(){down=-1;}
}
