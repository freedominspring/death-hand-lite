package com.melodiumhouse.deathhandlite;

import android.graphics.Canvas;
import android.graphics.Paint;

final class HitMarker {
    // Rust supplies four ranges of six-word strokes once for both seats.
    private static final int[] STROKES=MainActivity.nativeHitMarkers();
    static void draw(Canvas c,Paint p,float x,float y,float scale,int kind){
        if(kind<1||kind>4||STROKES==null)return;
        int old=p.getColor();float stroke=p.getStrokeWidth();
        for(int i=STROKES[kind-1],end=STROKES[kind];i<end;i+=6){
            if(i==STROKES[kind-1]||STROKES[i]!=STROKES[i-6])p.setColor(STROKES[i]);
            if(i==STROKES[kind-1]||STROKES[i+1]!=STROKES[i-5])p.setStrokeWidth(STROKES[i+1]*scale);
            c.drawLine(x+STROKES[i+2]*scale,y+STROKES[i+3]*scale,
                       x+STROKES[i+4]*scale,y+STROKES[i+5]*scale,p);
        }
        p.setColor(old);p.setStrokeWidth(stroke);
    }
}
