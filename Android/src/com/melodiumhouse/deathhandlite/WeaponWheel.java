package com.melodiumhouse.deathhandlite;

// All calls are made under the owning seat's input lock. Positive Y points down.
final class WeaponWheel {
    static final int PAGE=8, HOLD_MS=250, DIRECT=1<<30;
    // Native writes count, active, then owned (index, magazine, reserve) triples.
    final int[] inventory=new int[2+3*64];
    boolean pending,open;
    int page,choice=-1;
    private int turn;
    private long since;
        static String label(String name)
        {
            switch(name)
            {
                case "Remington 870": return "R870";
                case "Webley Mk VI": return "Webley";
                case "Captured MP40": return "MP40";
                case "Captured Kar98k": return "Kar98k";
                case "Sten Mk II": return "Sten";
                case "Lee-Enfield No.4": return "No.4";
                case "Thompson M1A1": return "M1A1";
                case "Desert Eagle": return "D. Eagle";
                case "Barrett M82": return "M82";
                case "Dragunov SVD": return "SVD";
                default: return name;
            }
        }
    void clear(){pending=open=false;page=turn=0;choice=-1;}
    void press(long now){clear();pending=true;since=now;}
    boolean ready(long now){return pending&&now-since>=HOLD_MS;}
    void page(int amount){if(open)turn=amount;}
    int pages(){return (inventory[0]+PAGE-1)/PAGE;}
    int count(){return Math.min(PAGE,inventory[0]-page*PAGE);}
    double origin(){return count()==2?Math.PI:-Math.PI/2;}
    int current(){for(int i=0;i<inventory[0];i++)if(inventory[2+i*3]==inventory[1])return i;return 0;}
    int state(){return open?(page<<8)|(choice+1):-1;}
    int turn(){return turn;}
    // One inventory snapshot and its matching Rust selection per frame.
    void accept(int packed){
        if(packed<0||inventory[0]<=0||inventory[0]>64||(packed>>8)>=pages()){clear();return;}
        page=packed>>8;
        choice=(packed&255)-1;
        if(choice!=-1&&(choice<page*PAGE||choice>=page*PAGE+count())){clear();return;}
        open=true;
        turn=0;
    }
    int release(long now,int tap){
        int bits=0;
        if(pending&&!ready(now))bits=tap;
        else if(open&&choice>=0){
            int i=inventory[2+choice*3];
            if(i!=inventory[1]&&i>=0&&i<64)bits=DIRECT|(i<<20);
        }
        clear();
        return bits;
    }
}
