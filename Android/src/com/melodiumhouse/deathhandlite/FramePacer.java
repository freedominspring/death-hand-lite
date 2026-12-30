package com.melodiumhouse.deathhandlite;

/** Schedule on actual display ticks. No sleeps or queued catch-up draws. */
final class FramePacer {
    static final int[] CAPS={60,90,120,144,30,0};
    static int next(int current){return advance(current,1);}
    static int advance(int current,int dir){for(int i=0;i<CAPS.length;i++)if(CAPS[i]==current)return CAPS[Math.floorMod(i+dir,CAPS.length)];return 60;}
    private long deadline;
    void reset(){deadline=0;}
    boolean due(long now,int hz){
        if(hz<=0)return true;
        long step=1_000_000_000L/hz;
        if(deadline==0||now-deadline>step*3)deadline=now;
        if(now+400_000L<deadline)return false;
        deadline+=step;return true;
    }
}
