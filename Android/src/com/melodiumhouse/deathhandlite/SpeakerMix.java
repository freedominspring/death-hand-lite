package com.melodiumhouse.deathhandlite;

import android.content.SharedPreferences;

/** P1 controls the shared speakers. Legacy global volume is the fallback for new profiles. */
final class SpeakerMix {
    static final String MASTER="master", FX="effects", VOICE="voice";
    private static String key(long owner,String channel){
        if(owner==0)return channel.equals(MASTER)?"volume":"mute";
        return "portable:"+owner+":"+channel;
    }
    private static String slider(long owner,String channel){
        return switch(channel){
            case MASTER -> key(owner,MASTER);
            case FX -> "fxVolume."+owner;
            case VOICE -> "voiceVolume."+owner;
            default -> throw new IllegalArgumentException(channel);
        };
    }
    static boolean muted(SharedPreferences prefs,long owner){
        return prefs.getBoolean(key(owner,"mute"),prefs.getBoolean("mute",false));
    }
    static void setMuted(SharedPreferences prefs,long owner,boolean value){
        prefs.edit().putBoolean(key(owner,"mute"),value).apply();
    }
    static int level(SharedPreferences prefs,long owner,String channel){
        int fallback=channel.equals(MASTER)?prefs.getInt("volume",10):10;
        int step=Math.max(0,Math.min(10,prefs.getInt(slider(owner,channel),fallback)));
        int exact=owner==0?-1:prefs.getInt(key(owner,channel+"1000"),-1);
        return exact>=0&&exact<=1000&&(exact+50)/100==step?exact:step*100;
    }
    static int adjust(SharedPreferences prefs,long owner,String channel,int delta){
        int current=level(prefs,owner,channel);
        int target=current+delta*100;
        if(!channel.equals(MASTER)&&(current==1000&&delta>0||current==0&&delta<0))
            target=delta>0?0:1000;
        int gain=Math.min(1000,Math.max(0,target));
        SharedPreferences.Editor edit=prefs.edit().putInt(slider(owner,channel),(gain+50)/100);
        if(owner!=0)edit.putInt(key(owner,channel+"1000"),gain);
        edit.apply();
        return gain;
    }
}
