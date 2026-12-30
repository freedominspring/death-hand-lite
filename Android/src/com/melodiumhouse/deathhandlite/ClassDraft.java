package com.melodiumhouse.deathhandlite;

import android.content.SharedPreferences;

/** Edits are private to one slot until Save & Equip, as on the Windows class screen. */
final class ClassDraft {
    final String prefix;
    final int slot;
    final int[] weapons=new int[2], perks=new int[2];
    final boolean[] dots;
    boolean mapStarters,allUnlockedSights;
    ClassDraft(SharedPreferences prefs,String prefix,int slot,int weaponCount){
        this.prefix=prefix;this.slot=slot;String key=prefix+slot+":";
        mapStarters=prefs.getBoolean(key+"mapStarters",false);
        allUnlockedSights=prefs.getBoolean(key+"allUnlockedSights",false);
        weapons[0]=prefs.getInt(key+"main",1);weapons[1]=prefs.getInt(key+"side",0);
        for(int i=0;i<2;i++){
            if(weapons[i]<0||weapons[i]>=weaponCount)weapons[i]=i==0&&weaponCount>1?1:0;
            int k=prefs.getInt(key+"perk"+i,-1);perks[i]=k>=0&&k<4?k:-1;
        }
        dots=new boolean[weaponCount];
        for(int w=0;w<dots.length;w++)dots[w]=prefs.getBoolean(key+"optic"+w,false);
    }
    static void quickWeapon(SharedPreferences prefs,String key,boolean side,int index){
        String field=key+(side?"side":"main");
        int previous=prefs.getInt(field,side?0:1);
        SharedPreferences.Editor edit=prefs.edit().putInt(field,index);
        if(previous!=index)edit.remove(key+"optic"+previous);
        edit.apply();
    }
    // Only the resolved class can supply optics. Old preferences may still name
    // unrelated guns, including a weapon rejected by a level or map gate.
    static int deployedSights(int selected,int main,int side){
        return selected & ((main<0?0:1<<main)|(1<<side));
    }
    void useMapStarters(){
        dots[weapons[0]]=false;
        if(weapons[1]!=0)dots[weapons[1]]=false;
        mapStarters=true;weapons[0]=1;weapons[1]=0;
    }
    void changeWeapon(int pos,int index){
        if(mapStarters&&pos==1&&index==0)return;
        if(weapons[pos]!=index)dots[weapons[pos]]=false;
        mapStarters=false;
        weapons[pos]=index;
    }
    static int[] requested(SharedPreferences settings,String key,int slot,boolean dm){
        boolean starter=!dm&&(slot==0||settings.getBoolean(key+"mapStarters",false));
        return new int[]{starter?-1:settings.getInt(key+"main",1),starter?0:settings.getInt(key+"side",0),
            slot==0?-1:settings.getInt(key+"perk0",-1),slot==0?-1:settings.getInt(key+"perk1",-1)};
    }
    void equip(SharedPreferences prefs){
        String key=prefix+slot+":";
        SharedPreferences.Editor edit=prefs.edit().putInt(prefix+"active",slot)
            .putBoolean(key+"mapStarters",mapStarters).putBoolean(key+"allUnlockedSights",allUnlockedSights)
            .putInt(key+"main",weapons[0]).putInt(key+"side",weapons[1]);
        for(int i=0;i<2;i++)edit.putInt(key+"perk"+i,perks[i]);
        for(int w=0;w<dots.length;w++)edit.putBoolean(key+"optic"+w,dots[w]);
        edit.apply();
    }
}
