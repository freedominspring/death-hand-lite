package com.melodiumhouse.deathhandlite;

import android.app.Instrumentation;
import android.graphics.Bitmap;
import android.graphics.BitmapFactory;
import android.opengl.*;
import android.os.Bundle;
import java.io.*;
import java.lang.reflect.Method;
import java.nio.*;
import java.util.*;

/** Disposable-guest acceptance check; uses the installed game's JNI and assets without opening a career. */
public final class EffectsCheck extends Instrumentation {
    private static final int W=384,H=216;
    private static final String[] MAPS={"bunker","colditz"};
    private Method init,load,tex,input,draw,status,radar,prompt;
    private final Map<Integer,int[]> texture=new HashMap<>();
    private final Map<Integer,Double> opaqueAspect=new HashMap<>();
    private final int[] vitals=new int[26],entities=new int[161];
    private File output;
    private static Method entry(String name,Class<?>... args) throws Exception {
        Method m=MainActivity.class.getDeclaredMethod(name,args);m.setAccessible(true);return m;
    }
    private void sample(int seat,float f,float side,float yaw,float pitch,int bits) throws Exception {
        input.invoke(null,seat,f,side,yaw,pitch,bits,0f,0f,1f/30f,1f,1f,false,false,false,0f,0f);
    }
    private void initMethods() throws Exception {
        init=entry("nativeInit");load=entry("nativeLoad",byte[].class,byte[].class,int.class,boolean.class,int.class,int.class,int.class,boolean.class);
        tex=entry("nativeTexture",int.class,int.class,int.class,int.class);
        input=entry("nativeInput",int.class,float.class,float.class,float.class,float.class,int.class,
            float.class,float.class,float.class,float.class,float.class,boolean.class,boolean.class,boolean.class,float.class,float.class);
        draw=entry("nativeDraw",int.class,int.class,float.class,boolean.class,int.class);
        status=entry("nativeStatus",int.class,int[].class);radar=entry("nativeRadar",int[].class);
        prompt=entry("nativePrompt",int.class);
    }
    private byte[] asset(String path) throws Exception {
        try(InputStream in=getTargetContext().getAssets().open(path);ByteArrayOutputStream b=new ByteArrayOutputStream()){
            byte[] buf=new byte[16384];int n;while((n=in.read(buf))!=-1)b.write(buf,0,n);return b.toByteArray();
        }
    }
    private void upload(int slot,String path) throws Exception {
        BitmapFactory.Options opt=new BitmapFactory.Options();opt.inPremultiplied=false;opt.inScaled=false;
        try(InputStream in=getTargetContext().getAssets().open(path)){
            Bitmap bmp=BitmapFactory.decodeStream(in,null,opt);
            int[] id={0};GLES30.glGenTextures(1,id,0);GLES30.glBindTexture(GLES30.GL_TEXTURE_2D,id[0]);
            for(int p:new int[]{GLES30.GL_TEXTURE_MIN_FILTER,GLES30.GL_TEXTURE_MAG_FILTER})GLES30.glTexParameteri(GLES30.GL_TEXTURE_2D,p,GLES30.GL_LINEAR);
            for(int p:new int[]{GLES30.GL_TEXTURE_WRAP_S,GLES30.GL_TEXTURE_WRAP_T})GLES30.glTexParameteri(GLES30.GL_TEXTURE_2D,p,GLES30.GL_CLAMP_TO_EDGE);
            GLUtils.texImage2D(GLES30.GL_TEXTURE_2D,0,bmp,0);
            int[] old=texture.put(slot,new int[]{id[0],bmp.getWidth(),bmp.getHeight()});
            tex.invoke(null,slot,id[0],bmp.getWidth(),bmp.getHeight());bmp.recycle();
            if(old!=null)GLES30.glDeleteTextures(1,old,0);
        }
    }
    private byte[] frame(int comfort) throws Exception {
        draw.invoke(null,W,H,0f,true,comfort);
        ByteBuffer b=ByteBuffer.allocateDirect(W*H*4);
        GLES30.glReadPixels(0,0,W,H,GLES30.GL_RGBA,GLES30.GL_UNSIGNED_BYTE,b);
        if(GLES30.glGetError()!=0)throw new AssertionError("GLES readback failed");
        byte[] result=new byte[b.capacity()];b.rewind();b.get(result);return result;
    }
    private void save(String name,byte[] rgba) throws Exception {
        int[] pixels=new int[W*H];
        for(int y=0;y<H;y++)for(int x=0;x<W;x++){int i=4*((H-1-y)*W+x);
            pixels[y*W+x]=0xff000000|(rgba[i]&255)<<16|(rgba[i+1]&255)<<8|(rgba[i+2]&255);}
        Bitmap b=Bitmap.createBitmap(pixels,W,H,Bitmap.Config.ARGB_8888);
        try(FileOutputStream out=new FileOutputStream(new File(output,name+".png"))){b.compress(Bitmap.CompressFormat.PNG,100,out);}finally{b.recycle();}
    }
    private int differences(byte[] a,byte[] b) {
        int count=0;for(int i=0;i<a.length;i+=4){int d=0;for(int j=0;j<3;j++)d+=Math.abs((a[i+j]&255)-(b[i+j]&255));if(d>24)count++;}return count;
    }
    private void step(float yaw,float pitch,int bits) throws Exception {
        sample(0,0f,0f,yaw,pitch,bits);draw.invoke(null,W,H,1f/30f,false,0);
        status.invoke(null,0,vitals);radar.invoke(null,(Object)entities);
    }
    private static float wrap(double a){return(float)Math.atan2(Math.sin(a),Math.cos(a));}
    private static float turn(float delta){return Math.max(-1f,Math.min(1f,delta));}
    private int corpse(String map,byte[] scene,byte[] rules) throws Exception {
        if(!(Boolean)load.invoke(null,scene,rules,0,false,0,0,9876,false))throw new AssertionError("map");
        int lastKills=0,fallPixels=0,bodyPixels=0;
        double bodyX=0,bodyY=0;
        for(int t=0;t<1600;t++){
            radar.invoke(null,(Object)entities);
            double px=entities[1]*.001,py=entities[2]*.001,yaw=entities[4]*.001,near=Double.POSITIVE_INFINITY,target=yaw;
            for(int j=1;j<entities[0];j++){int k=1+j*4;if(entities[k+2]!=3)continue;
                double dx=entities[k]*.001-px,dy=entities[k+1]*.001-py,d=Math.hypot(dx,dy);
                if(d<near){near=d;target=Math.atan2(dy,dx);}}
            int buttons=(near<13&&t%5==0?1:0)|(near<1.4&&t%24==0?64:0);
            step(turn(wrap(target-yaw)),0,buttons);
            if(vitals[6]>lastKills){
                bodyX=px+near*Math.cos(target);bodyY=py+near*Math.sin(target);
                // Mask taking a fall separately from living actors (present in both comfort modes).
                if(fallPixels==0){
                    for(int sample=0;sample<8;sample++){
                    if(sample!=0)step(0,0,0);
                    byte[] on=frame(4),reduced=frame(5);
                    for(int i=270;i<294;i++)if(texture.containsKey(i))tex.invoke(null,i,0,1,1);
                    byte[] off=frame(4),reducedOff=frame(5);
                    for(int i=270;i<294;i++)if(texture.containsKey(i)){
                        int[] slot=texture.get(i);tex.invoke(null,i,slot[0],slot[1],slot[2]);
                    }
                    int n=0;
                    for(int k=0;k<on.length;k+=4){
                        int normal=0,still=0;
                        for(int c=0;c<3;c++){normal+=Math.abs((on[k+c]&255)-(off[k+c]&255));still+=Math.abs((reduced[k+c]&255)-(reducedOff[k+c]&255));}
                        if(normal>24 && still<8)n++;
                    }
                    if(n>=4){fallPixels=n;save(map+"-fall-on",on);save(map+"-fall-off",off);break;}
                    }
                }
            }
            lastKills=vitals[6];
            if(lastKills>0 && fallPixels>0 && t%5==0){
                // Facing the last fallen enemy, advance along walkable ground instead
                // of rotating blindly away from distant Colditz guard bodies.
                for(int j=0;j<21;j++){
                    double dx=bodyX-entities[1]*.001,dy=bodyY-entities[2]*.001,dist=Math.hypot(dx,dy);
                    float look=turn(wrap(Math.atan2(dy,dx)-entities[4]*.001));
                    sample(0,dist>1.6?1f:0f,0f,look,j==0?-.5f:j==1?(float)Math.max(0,0.27-0.52/Math.max(0.1,dist)):0f,0);
                    draw.invoke(null,W,H,1f/30f,false,0);status.invoke(null,0,vitals);radar.invoke(null,(Object)entities);
                    byte[] on=frame(0),off=frame(4);int n=differences(on,off);bodyPixels=Math.max(n,bodyPixels);
                    if(n>=18){save(map+"-corpse-on",on);save(map+"-corpse-off",off);return n;}
                }
                step(0,.27f,0);
            }
            if(vitals[0]<=0)break;
        }
        throw new AssertionError(map+" kills="+vitals[6]+" HP="+vitals[0]+" captured fall="+fallPixels+" largest settled body="+bodyPixels);
    }
    private int explosion(String map,byte[] scene,byte[] rules) throws Exception {
        for(int heading=0;heading<8;heading++){
            if(!(Boolean)load.invoke(null,scene,rules,2,false,0,0,9876,false))throw new AssertionError("map");
            for(int j=0;j<heading;j++)step(.7853982f,0,0);
            step(0,0,1024);
            boolean heard=false;
            for(int j=0;j<44;j++){
                step(0,0,0);heard|=(vitals[14]&256)!=0;
                if(!heard)continue;
                byte[] on=frame(0);
                for(int s=409;s<=416;s++)tex.invoke(null,s,0,1,1);
                byte[] off=frame(0);
                for(int s=409;s<=416;s++){int[] k=texture.get(s);tex.invoke(null,s,k[0],k[1],k[2]);}
                int n=differences(on,off);
                if(n>=18){save(map+"-blast-on",on);save(map+"-blast-off",off);return n;}
            }
        }
        throw new AssertionError(map+" no visible explosion");
    }
    private int sightBlend(String map,byte[] scene,byte[] rules) throws Exception {
        if(!(Boolean)load.invoke(null,scene,rules,0,false,0,0,9876,false))throw new AssertionError("map");
        status.invoke(null,0,vitals);
        int gun=vitals[3],hip=10+4*gun,ads=hip+3;
        upload(hip,map+"/weapon-"+gun+"-0.png");upload(ads,map+"/weapon-"+gun+"-3.png");
        step(0,0,2);
        if(vitals[24]<=40||vitals[24]>=680)throw new AssertionError(map+" no blend interval: "+vitals[24]);
        byte[] both=frame(0);int n=Integer.MAX_VALUE;
        for(int slot:new int[]{hip,ads}){
            tex.invoke(null,slot,0,1,1);
            n=Math.min(n,differences(both,frame(0)));
            int[] k=texture.get(slot);tex.invoke(null,slot,k[0],k[1],k[2]);
        }
        if(n<18)throw new AssertionError(map+" incomplete two-layer sight transition: "+n);
        for(int i=0;i<5;i++)step(0,0,2);
        byte[] aimed=frame(0);
        tex.invoke(null,hip,0,1,1);int hipLeak=differences(aimed,frame(0));
        int[] k=texture.get(hip);tex.invoke(null,hip,k[0],k[1],k[2]);
        if(vitals[24]!=1000||hipLeak!=0)throw new AssertionError(map+" hip at full ADS");
        if((((Integer)draw.invoke(null,W,H,0f,true,0)>>>8)&255)!=0)
            throw new AssertionError(map+" extra crosshair at full first-person ADS");
        save(map+"-sight-transition",both);save(map+"-sight-settled",aimed);
        return n;
    }
    private String shoulderCues(String map,byte[] scene,byte[] rules) throws Exception {
        MainActivity.Status hud=new MainActivity.Status();
        for(int shoulder=0;shoulder<2;shoulder++){
            if(!(Boolean)load.invoke(null,scene,rules,1,true,0,0,9876,false))throw new AssertionError("split");
            for(int i=0;i<2;i++)sample(i,0,0,0,0,shoulder==i?1<<18:0);
            hud.frameFlags=(Integer)draw.invoke(null,W,H,1f/30f,false,0);
            if(hud.reticleAlpha(shoulder)!=187||hud.reticleAlpha(1-shoulder)!=240)
                throw new AssertionError(map+" wrong shoulder reticle "+shoulder+" flags="+hud.frameFlags);
            // Aim only the first-person seat; the neighboring camera stays over the shoulder.
            for(int n=0;n<6;n++){
                for(int i=0;i<2;i++)sample(i,0,0,0,0,shoulder==i?0:2);
                hud.frameFlags=(Integer)draw.invoke(null,W,H,1f/30f,false,0);
            }
            if(hud.reticleAlpha(shoulder)!=187||hud.reticleAlpha(1-shoulder)!=0)
                throw new AssertionError(map+" split ADS reticle "+shoulder+" flags="+hud.frameFlags);
        }
        return "both shoulder / ADS orders";
    }
    private int impact(String map,byte[] scene,byte[] rules) throws Exception {
        for(int heading=0;heading<12;heading++){
            if(!(Boolean)load.invoke(null,scene,rules,2,false,0,0,9876,false))throw new AssertionError("map");
            for(int j=0;j<heading;j++)step(.5236f,0,0);
            step(0,0,1);
            int[] atlas=texture.get(417);
            for(int j=0;j<4;j++){
                byte[] on=frame(0);tex.invoke(null,417,0,1,1);
                byte[] off=frame(0);tex.invoke(null,417,atlas[0],atlas[1],atlas[2]);
                int n=differences(on,off);
                if(n>=4){save(map+"-impact-on",on);save(map+"-impact-off",off);return n;}
                step(0,0,0);
            }
        }
        throw new AssertionError(map+" no visible shot impact");
    }
    private String heal(byte[] scene,byte[] rules,boolean split) throws Exception {
        if(!(Boolean)load.invoke(null,scene,rules,0,split,0,0,1234,false))throw new AssertionError("heal setup");
        int[] state=new int[29];int seat=-1,seats=split?2:1;
        for(int i=0;i<5400 && seat<0;i++){
            draw.invoke(null,W,H,1f/30f,false,0);
            for(int who=0;who<seats;who++){
                status.invoke(null,who,state);
                if(state[0]>20 && state[0]<=55){seat=who;break;}
            }
        }
        if(seat<0)throw new AssertionError("No wounded living operator");
        int startEnergy=state[20],mask=0,greens=0,smallest=Integer.MAX_VALUE;
        int x0=W*seat/seats,x1=W*(seat+1)/seats,side=(int)((x1-x0)*.54);
        for(int i=0;i<101 && mask!=15;i++){
            sample(seat,0f,0f,0f,0f,i==0?128:0);
            draw.invoke(null,W,H,1f/30f,false,0);
            if(i!=2 && i!=27 && i!=52 && i!=77)continue;
            int stage=i/25,slot=234+stage;byte[] on=frame(0);
            tex.invoke(null,slot,0,1,1);byte[] off=frame(0);
            int[] k=texture.get(slot);tex.invoke(null,slot,k[0],k[1],k[2]);
            int changed=0,green=0,leak=0;
            for(int y=0;y<H;y++)for(int x=0;x<W;x++){
                int p=4*(y*W+x),delta=0;
                for(int c=0;c<3;c++)delta+=Math.abs((on[p+c]&255)-(off[p+c]&255));
                if(delta<=24)continue;
                if(x<x0||x>=x1){leak++;continue;}
                changed++;int r=on[p]&255,g=on[p+1]&255,b=on[p+2]&255;
                if(g>150 && g-r>65 && g-b>45)green++;
            }
            if(changed<side*side*.08 || changed>side*side*.56 || green>side*side*.01 || leak!=0)
                throw new AssertionError("heal seat="+seat+" frame="+stage+" changed="+changed+" keyed="+green+" peer="+leak);
            mask|=1<<stage;greens+=green;smallest=Math.min(smallest,changed);
            save("colditz-heal-"+(split?"split":"solo")+"-"+stage,on);
        }
        status.invoke(null,seat,state);
        if(mask!=15 || state[20]>=startEnergy || state[21]<20)throw new AssertionError("Heal did not advance");
        return "P"+(seat+1)+" four visible stages, minimum foreground="+smallest+", chroma green="+greens+", peer bleed=0, restored HP="+state[21];
    }
    private void loadView(byte[] scene,byte[] rules,double x,double y,double yaw,int mode,boolean split) throws Exception {
        byte[] camera=scene.clone();
        ByteBuffer.wrap(camera).order(ByteOrder.LITTLE_ENDIAN).position(12).putDouble(x).putDouble(y).putDouble(yaw);
        if(!(Boolean)load.invoke(null,camera,rules,mode,split,0,0,1234,false))
            throw new AssertionError("Could not load authored resource test scene");
    }
    private int layer(String name,int slot,int minimum) throws Exception {
        byte[] on=frame(0);
        tex.invoke(null,slot,0,1,1);byte[] off=frame(0);
        int[] k=texture.get(slot);tex.invoke(null,slot,k[0],k[1],k[2]);
        int count=differences(on,off);
        if(count<minimum || (minimum==0 && count!=0))throw new AssertionError(name+" unexpected pixels="+count);
        if(minimum>0)save(name,on);
        return count;
    }

    private void panelAspect(String name,int slot,int rightEdge) throws Exception {
        byte[] on=frame(0);
        tex.invoke(null,slot,0,1,1);byte[] off=frame(0);
        int[] art=texture.get(slot);tex.invoke(null,slot,art[0],art[1],art[2]);
        int left=rightEdge,right=-1,top=H,bottom=-1;
        for(int y=0;y<H;y++)for(int x=0;x<rightEdge;x++){
            int i=(y*W+x)*4,d=0;
            for(int c=0;c<3;c++)d+=Math.abs((on[i+c]&255)-(off[i+c]&255));
            if(d<20)continue;
            left=Math.min(left,x);right=Math.max(right,x);top=Math.min(top,y);bottom=Math.max(bottom,y);
        }
        double expected=opaqueAspect.get(slot),visible=(double)(right-left+1)/(bottom-top+1);
        if(right-left<18 || bottom-top<38 || left<1 || right>=rightEdge-1 || top<1 || bottom>=H-1
                || Math.abs(visible/expected-1)>.11)
            throw new AssertionError(name+" incorrect visible aspect: "+visible+" != "+expected
                +" ("+left+","+top+" to "+right+","+bottom+")");
        save(name,on);
    }

    private double visibleSpriteRatio(String path) throws Exception {
        try(InputStream in=getTargetContext().getAssets().open(path)){
            Bitmap b=BitmapFactory.decodeStream(in);
            try {
                int w=b.getWidth(),h=b.getHeight(),left=w,right=-1,top=h,bottom=-1;
                int[] row=new int[w];
                for(int y=0;y<h;y++){
                    b.getPixels(row,0,w,0,y,w,1);
                    for(int x=0;x<w;x++)if((row[x]>>>24)>=51){
                        left=Math.min(left,x);right=Math.max(right,x);top=Math.min(top,y);bottom=Math.max(bottom,y);
                    }
                }
                return (double)(right-left+1)/(bottom-top+1);
            } finally {b.recycle();}
        }
    }

    private void aim(int seat,double yaw) throws Exception {
        radar.invoke(null,(Object)entities);
        float current=entities[4+4*seat]*.001f;
        float remaining=wrap(yaw-current);
        while(Math.abs(remaining)>.003f){
            float delta=turn(remaining);remaining-=delta;
            sample(seat,0f,0f,delta,0f,0);
            draw.invoke(null,W,H,1f/60f,false,0);
        }
    }

    private void letWaveBannerClear() throws Exception {
        for(int i=0;i<34;i++)draw.invoke(null,32,18,.08f,false,0);
    }

    private void buy(int seat,int weapon,String offer,int charge) throws Exception {
        int[] before=new int[26],after=new int[26];
        String label=(String)prompt.invoke(null,seat);
        if(!label.equals(offer))throw new AssertionError("P"+(seat+1)+" expected "+offer+" but saw "+label);
        status.invoke(null,seat,before);
        sample(seat,0f,0f,0f,0f,8);
        draw.invoke(null,W,H,1f/60f,false,0);
        sample(seat,0f,0f,0f,0f,0);
        draw.invoke(null,W,H,1f/60f,false,0);
        status.invoke(null,seat,after);
        if(after[3]!=weapon || before[5]-after[5]!=charge)
            throw new AssertionError("P"+(seat+1)+" bought "+after[3]+" with charge "+(before[5]-after[5]));
    }

    private String overlappingWallBuys(byte[] scene,byte[] rules) throws Exception {
        loadView(scene,rules,4.36,20.28,0.,0,false);
        aim(0,Math.atan2(21.5-20.28,4.99-4.36));
        letWaveBannerClear();
        String label=(String)prompt.invoke(null,0);
        status.invoke(null,0,vitals);
        int current=vitals[3];
        buy(0,current,"AK-47  |  2400 pts",0); // Genuine authored price is not affordable at spawn.
        // Only the fixture price is reduced; the shipped offer, inventory and debit paths are used.
        String[] lines=new String(rules,java.nio.charset.StandardCharsets.UTF_8).split("\\r?\\n");
        for(int i=0;i<lines.length;i++){
            if(!lines[i].startsWith("weapon\tbunker_ak47\t"))continue;
            String[] cols=lines[i].split("\\t",-1);cols[14]="275";lines[i]=String.join("\t",cols);
        }
        byte[] affordable=String.join("\n",lines).getBytes(java.nio.charset.StandardCharsets.UTF_8);
        loadView(scene,affordable,4.36,20.28,0.,0,false);
        aim(0,Math.atan2(21.5-20.28,4.99-4.36));
        letWaveBannerClear();
        buy(0,4,"AK-47  |  275 pts",275);
        loadView(scene,affordable,4.36,20.28,0.,0,true);
        radar.invoke(null,(Object)entities);
        double x=entities[5]*.001,y=entities[6]*.001;
        aim(1,Math.atan2(21.5-y,4.99-x));
        letWaveBannerClear();
        buy(1,4,"AK-47  |  275 pts",275);
        status.invoke(null,0,vitals);
        if(vitals[5]!=500 || vitals[3]==4)throw new AssertionError("P2 purchase changed P1");
        return label+" rejected at 500 pts; successful AK-47 debit for solo and P2 with a 275-point fixture";
    }
    private boolean walkable(byte[] scene,double x,double y) {
        ByteBuffer b=ByteBuffer.wrap(scene).order(ByteOrder.LITTLE_ENDIAN);
        int w=b.getInt(4),h=b.getInt(8),rooms=b.getInt(36);
        if(x<0 || y<0 || x>=w || y>=h)return false;
        b.position(48);
        for(int i=0;i<rooms;i++)b.position(b.position()+4+b.getInt(b.position()));
        return b.getInt(b.position()+25*((int)y*w+(int)x))==0;
    }
    private String mapArt(String map) throws Exception {
        String p=map+"/";upload(0,p+"textureAtlas.png");
        upload(175,p+(map.equals("bunker")?"wood.png":"furniture.png"));
        upload(361,p+"perk-0.png");upload(475,p+"perk-1.png");
        upload(474,p+"station-cases.png");
        upload(476,p+"power-off.png");upload(477,p+"power-on.png");upload(478,p+"trap-off.png");
        if(map.equals("colditz")){upload(1,p+"castleStoneTexture.png");upload(2,p+"castleRoofTexture.png");upload(3,p+"castleGateTexture.png");}
        byte[] scene=asset(p+"scene.dhs"),rules=asset(p+"rules.tsv");
        List<String[]> rows=new ArrayList<>(),walls=new ArrayList<>();
        Map<String,String> art=new HashMap<>();List<String> ids=new ArrayList<>();
        for(String line:new String(rules,java.nio.charset.StandardCharsets.UTF_8).split("\\r?\\n")) {
            String[] r=line.split("\\t",-1);rows.add(r);
            if(r[0].equals("panelart"))art.put(r[1],r[2]);
            if(r[0].equals("weapon"))ids.add(r[1]);
            if(r[0].equals("panel"))walls.add(r);
        }
        int panels=0,stations=0;
        for(String[] r:walls){
            int w=Integer.parseInt(r[8]);String id=ids.get(w),path=art.get(id);
            if(!("panel-"+id+".png").equals(path))throw new AssertionError("Wall material does not match "+id);
            int slot=MainActivity.WALL_ART_SLOT+w;upload(slot,p+path);opaqueAspect.put(slot,visibleSpriteRatio(p+path));
            double x=Double.parseDouble(r[1]),y=Double.parseDouble(r[2]);
            double offset=(Double.parseDouble(r[4])+Double.parseDouble(r[5]))*.5,yaw;
            switch(r[3]){
                case "west": x-=.65;y+=offset;yaw=0;break;
                case "east": x+=1.65;y+=offset;yaw=Math.PI;break;
                case "north": x+=offset;y-=.65;yaw=Math.PI*.5;break;
                case "south": x+=offset;y+=1.65;yaw=-Math.PI*.5;break;
                default: throw new AssertionError("wall face");
            }
            // One head-on fixture per viewport layout resolves the texture's actual pixel ratio.
            if(!walkable(scene,x,y))throw new AssertionError("Non-walkable wall-buy fixture for "+id);
            for(boolean split:new boolean[]{false,true}){
                loadView(scene,rules,x,y,yaw,0,split);
                panelAspect(map+"-"+id+(split?"-split":"-solo"),slot,split?W/2:W);
                letWaveBannerClear();
                String label=(String)prompt.invoke(null,0);
                String[] weapon=rows.stream().filter(a->a[0].equals("weapon")&&a[1].equals(id)).findFirst().orElseThrow();
                if(!label.startsWith(weapon[2]+"  |") && !label.startsWith(weapon[2]+":") && !label.startsWith(weapon[2]+" ammo"))
                    throw new AssertionError(map+" "+id+" unexpected live prompt: "+label);
            }
            panels++;
        }
        for(String[] r:rows){
            if(!r[0].equals("station")||!(r[1].equals("ammo")||r[1].equals("box")))continue;
            String kind=r[1].equals("ammo")?"ammocase":"mysterycase";
            String[] sizes=rows.stream().filter(a->a[0].equals(kind)).findFirst().orElseThrow();
            double x=Double.parseDouble(r[2]),y=Double.parseDouble(r[3]),a=Double.parseDouble(sizes[1]);
            if(!walkable(scene,x,y))throw new AssertionError(map+" "+r[1]+" is buried");
            boolean[] found={false,false};
            for(boolean split:new boolean[]{false,true})for(int direction=0;direction<8;direction++){
                double d=a+(direction+(split?2:0))*Math.PI*.25;
                double cx=x+Math.cos(d)*1.45,cy=y+Math.sin(d)*1.45;
                if(!walkable(scene,cx,cy)||!walkable(scene,(x+cx)*.5,(y+cy)*.5))continue;
                loadView(scene,rules,cx,cy,d+Math.PI,0,split);
                layer(map+"-"+r[1]+(split?"-split":"-solo"),474,60);
                found[split?1:0]=true;
                break;
            }
            if(!found[0]||!found[1])throw new AssertionError(map+" "+r[1]+" has no test approach");
            stations++;
        }
        if(panels!=6||stations!=2)throw new AssertionError("Incomplete map art coverage");
        if(!(Boolean)load.invoke(null,scene,rules,2,true,0,0,1234,false))throw new AssertionError("Deathmatch load");
        layer(map+"-deathmatch-no-supplies",474,0);
        return panels+" proportional named weapon panels and "+stations+" supply cases in solo and split; no case art in Deathmatch"
            +(map.equals("bunker")?"; "+overlappingWallBuys(scene,rules):"");
    }
    private String enemyBars(String map,boolean split,int mode) throws Exception {
        String path=map+"/";int seats=split?2:1;
        byte[] scene=asset(path+"scene.dhs"),rules=asset(path+"rules.tsv");
        if(mode==2){
            // A visibility assertion needs opponents in sight, not a random match
            // where all eight opponents may remain behind closed walls.
            ByteBuffer header=ByteBuffer.wrap(scene).order(ByteOrder.LITTLE_ENDIAN);
            StringBuilder starts=new StringBuilder();
            outer:for(int y=1;y<header.getInt(8)-1;y++)for(int x=1;x<header.getInt(4)-5;x++){
                boolean clear=true;
                for(int k=0;k<=4;k++)clear&=walkable(scene,x+k+.5,y+.5);
                if(!clear)continue;
                for(int k=0;k<=4;k+=2)starts.append("arena\t").append(x+k+.5).append('\t').append(y+.5).append('\n');
                break outer;
            }
            if(starts.length()==0)throw new AssertionError("No clear arena sightline");
            rules=(new String(rules,java.nio.charset.StandardCharsets.UTF_8)
                .replaceAll("(?m)^(?:arena|solo)\\t[^\\n]*\\n?", "").trim()+"\n"+starts).getBytes(java.nio.charset.StandardCharsets.UTF_8);
        }
        if(!(Boolean)load.invoke(null,scene,rules,mode,split,mode==2?1:0,0,417,false))throw new AssertionError("vitals setup");
        int seen=0;int[] peak=new int[seats];
        for(int t=0;t<900;t++){
            for(int i=0;i<seats;i++)sample(i,0f,0f,0.067f,0f,0);
            draw.invoke(null,W,H,1f/30f,false,0);
            if(t%5!=0)continue;
            byte[] rgba=frame(0);
            for(int i=0;i<seats;i++){
                int count=0;
                for(int y=0;y<H;y++)for(int x=i*W/seats;x<(i+1)*W/seats;x++){
                    int n=4*(y*W+x);
                    if((rgba[n]&255)==247&&(rgba[n+1]&255)==92&&(rgba[n+2]&255)==76)count++;
                }
                peak[i]=Math.max(peak[i],count);if(count>=3)seen|=1<<i;
            }
            if(seen==(1<<seats)-1){save(map+"-health-bars-"+mode+"-"+seats,rgba);return Arrays.toString(peak);}
        }
        throw new AssertionError(map+" mode="+mode+" seats="+seats+" visible health-bar pixels="+Arrays.toString(peak));
    }
    // Use a pair of real starts for each fallback-site test. Explicit arena sites
    // have an eight-unit spawn exclusion and must not be forced onto a player.
    // Pixel checks go through the installed game's ordinary renderer, including split view.
    private String objectives(String map) throws Exception {
        String dir=map+"/";
        upload(0,dir+"textureAtlas.png");
        byte[] scene=asset(dir+"scene.dhs"),raw=asset(dir+"rules.tsv");
        Method rules=entry("nativeTeamRules",int.class),hud=entry("nativeSearchHud",int[].class);
        int[] r=new int[15];
        for(boolean split:new boolean[]{false,true}){
            if(!(Boolean)load.invoke(null,scene,raw,2,split,split?10:11,0,321,false))throw new AssertionError("load");
            rules.invoke(null,2);radar.invoke(null,(Object)entities);hud.invoke(null,(Object)r);
            if(r[14]!=-1 || !String.valueOf(prompt.invoke(null,0)).contains("Pick up bomb | First pick 8s"))throw new AssertionError("case "+Arrays.toString(r));
            step(0,0,8);hud.invoke(null,(Object)r);
            if(r[14]!=0)throw new AssertionError("Use failed: "+Arrays.toString(r));
            String pair=map.equals("bunker")
                ? "arena\t20.5\t14.5\n"+(split?"arena\t42.5\t18.2":"arena\t44.2\t4.6")
                : (split?"arena\t14.5\t24.5\narena\t33.2\t31.6":"arena\t33.2\t31.6\narena\t48.4\t31.3");
            StringBuilder data=new StringBuilder();
            for(String line:new String(raw,java.nio.charset.StandardCharsets.UTF_8).split("\\r?\\n")){
                if(!line.isEmpty()&&!line.startsWith("arena\t"))data.append(line).append('\n');
            }
            byte[] fixture=data.append(pair).append('\n').toString().getBytes(java.nio.charset.StandardCharsets.UTF_8);
            if(!(Boolean)load.invoke(null,scene,fixture,2,split,split?10:11,0,321,false))throw new AssertionError("test sites");
            rules.invoke(null,2);step(0,0,8);step(0,0,0);step(0,0,8);
            for(int tick=0;tick<63;tick++)step(0,0,0);
            hud.invoke(null,(Object)r);
            if(r[7]!=(split?1:0))throw new AssertionError("plant "+Arrays.toString(r));
            if(!split){
                rules.invoke(null,3);
                byte[] before=frame(0);
                step(0,0,0);hud.invoke(null,(Object)r);
                byte[] after=frame(0);
                if(r[1]!=0 || differences(before,after)<300)throw new AssertionError("No red capture area "+Arrays.toString(r));
                save(map+"-red-hill",after);
            }
        }
        return "case pickup, A/B planted via Use, neutral to red floor pixels";
    }
    private String squadRadar(String map) throws Exception{
        String dir=map+"/";byte[] scene=asset(dir+"scene.dhs"),rules=asset(dir+"rules.tsv");
        for(boolean split:new boolean[]{false,true}){
            if(!(Boolean)load.invoke(null,scene,rules,2,split,split?10:11,0,321,false))throw new AssertionError("load");
            entry("nativeTeamRules",int.class).invoke(null,1);radar.invoke(null,(Object)entities);
            int[] count={0,0};
            for(int j=0;j<entities[0];j++){int k=entities[3+j*4];if(k>=4&&k<=7)count[k%2]++;}
            if(count[0]!=5||count[1]!=(split?5:6))throw new AssertionError(map+" squad radar "+Arrays.toString(count));
        }
        return "solo and split team radar before firing";
    }
    private String muzzle(String map) throws Exception {
        String dir=map+"/";
        byte[] scene=asset(dir+"scene.dhs");
        String[] rows=new String(asset(dir+"rules.tsv"),"UTF-8").split("\\r?\\n");
        upload(0,dir+"textureAtlas.png");
        int verified=0;
        for(int gun:map.equals("bunker")?new int[]{2}:new int[]{1,2,5}){
            for(int f=0;f<4;f++)upload(10+gun*4+f,dir+"weapon-"+gun+"-"+f+".png");
            byte[][] frames=new byte[2][];String id="";
            for(int trial=0;trial<2;trial++){
                String[] fixture=rows.clone();int index=0;
                for(int i=0;i<fixture.length;i++)if(fixture[i].startsWith("weapon\t")){
                    String[] r=fixture[i].split("\t",-1);r[8]=index==gun?"1":"0";
                    if(index++==gun){id=r[1];r[6]=r[5];if(trial==1){r[52]="0.04";r[53]="0.12";}}
                    fixture[i]=String.join("\t",r);
                }
                byte[] rules=String.join("\n",fixture).getBytes("UTF-8");
                if(!(Boolean)load.invoke(null,scene,rules,0,false,0,0,781,false))throw new AssertionError(id);
                step(0,0,0);int clip=vitals[1];step(0,0,1);
                if(vitals[1]!=clip-1||vitals[3]!=gun)throw new AssertionError("wrong shot "+id);
                frames[trial]=frame(0);
                if(trial==0){
                    save(id+"-barrel",frames[0]);for(int j=0;j<16;j++)step(0,0,2);
                    if(vitals[24]!=1000)throw new AssertionError("not ADS "+id);
                    save(id+"-iron",frame(0));
                }
            }
            if(differences(frames[0],frames[1])<3)throw new AssertionError("no visible tracer response to muzzle change: "+id);
            verified++;
        }
        return verified+" live firing anchors and settled iron sights";
    }
    private boolean matchOnly,healOnly,artOnly,opticsOnly,barsOnly,muzzleOnly;
    @Override public void onCreate(Bundle args){super.onCreate(args);matchOnly=args!=null&&"yes".equals(args.getString("finishMatches"));healOnly=args!=null&&"yes".equals(args.getString("heal"));artOnly=args!=null&&"yes".equals(args.getString("mapArt"));opticsOnly=args!=null&&"yes".equals(args.getString("optics"));barsOnly=args!=null&&"yes".equals(args.getString("enemyBars"));muzzleOnly=args!=null&&"yes".equals(args.getString("muzzle"));start();}
    private String optics(String map) throws Exception {
        String dir=map+"/";byte[] scene=asset(dir+"scene.dhs"),rules=asset(dir+"rules.tsv");
        if(map.equals("bunker")){
            // Include all expanded weapon IDs in the installed GLES test, without
            // fabricating sprite slots or granting attachments to scoped weapons.
            String base=new String(rules,"UTF-8");
            rules=(base+(base.endsWith("\n")?"":"\n")+new String(asset("armory.tsv"),"UTF-8")).getBytes("UTF-8");
            String[] sheets={"smg","diesel","carbine","arcadeheavy","flash","hands"};
            for(int j=0;j<sheets.length;j++)upload(507+j,"armory/"+sheets[j]+".png");

        }
        List<String[]> weapons=new ArrayList<>();for(String line:new String(rules,"UTF-8").split("\\r?\\n"))
            if(line.startsWith("weapon\t"))weapons.add(line.split("\t"));
        upload(0,dir+"textureAtlas.png");
        for(int view:new int[]{0,1,5})upload(501+view,"hip-optic-"+view+".png");
        upload(513,"armory/sighted.png");
        upload(514,"integrated-hip.png");
        Method deploy=entry("nativeLoadout",int.class,int[].class);
        int proved=0;
        for(int w=0;w<weapons.size();w++){
            String[] rule=weapons.get(w);if(rule[49].equals("-"))continue;
            if(!rule[1].startsWith("dm_")){
                for(int f=0;f<4;f++){
                    upload(10+4*w+f,dir+"weapon-"+w+"-"+f+".png");
                    if(rule[1].equals("ww2_thompson_m1a1"))upload(418+f,dir+"thompson-reload-"+f+".png");
                    else upload(422+w*4+f,dir+"reload-"+w+"-"+f+".png");
                }
                upload(240+w,dir+"optic-"+w+".png");
            }
            if(!(Boolean)load.invoke(null,scene,rules,2,false,0,0,723,false))throw new AssertionError("map "+map);
            boolean side=rule[3].equals("pistol");
            int[] cl=new int[40];cl[0]=side?1:w;cl[1]=side?w:0;cl[6]=1<<w;cl[7+w]=300;
            deploy.invoke(null,0,cl);
            step(0,0,0);
            if(side)step(0,0,16);
            for(int i=0;i<8;i++)step(0,0,0);
            if(vitals[3]!=w)throw new AssertionError("wrong weapon "+rule[1]);
            int clip=vitals[1];step(0,0,1);
            if(vitals[1]!=clip-1)throw new AssertionError("shot did not fire "+rule[1]);
            byte[] fired=frame(0);
            for(int view:new int[]{0,1,5})tex.invoke(null,501+view,0,1,1);
            if(differences(fired,frame(0))!=0)throw new AssertionError("Overlay drawn over integrated hip "+rule[1]);
            tex.invoke(null,514,0,1,1);
            byte[] without=frame(0);int lens=0;
            for(int k=0;k<fired.length;k+=4){
                int r=fired[k]&255,g=fired[k+1]&255,b=fired[k+2]&255;
                if(r>g+45&&r>b+45&&r>(without[k]&255)+22)lens++;
            }
            if(lens==0)throw new AssertionError("No luminous hip-fire lens "+rule[1]);
            for(int slot:new int[]{501,502,506,513,514}){int[] t=texture.get(slot);tex.invoke(null,slot,t[0],t[1],t[2]);}
            for(int i=0;i<15;i++)step(0,0,2);
            byte[] aimed=frame(0);int k=4*((H/2)*W+W/2);
            if((aimed[k]&255)<(aimed[k+1]&255)+45)throw new AssertionError("ADS aim point is not lit "+rule[1]);
            save(rule[1]+"-hip",fired);save(rule[1]+"-ads",aimed);
            step(0,0,0);
            step(0,0,4);
            for(int i=0;i<14;i++)step(0,0,0);
            if(vitals[15]!=1)throw new AssertionError("No reload "+rule[1]);
            byte[] reload=frame(0);
            for(int slot:new int[]{501,502,506,513,514})tex.invoke(null,slot,0,1,1);
            byte[] bare=frame(0);
            for(int slot:new int[]{501,502,506,513,514}){int[] t=texture.get(slot);tex.invoke(null,slot,t[0],t[1],t[2]);}
            int reloadLens=0;
            for(int px=4*W*H/18;px<reload.length;px+=4){
                int red=reload[px]&255;
                if(red>(reload[px+1]&255)+45 && red>(reload[px+2]&255)+45 && red>(bare[px]&255)+22)reloadLens++;
            }
            if(differences(reload,bare)<5||reloadLens==0)throw new AssertionError("No visible reload lens "+rule[1]);
            save(rule[1]+"-reload",reload);
            proved++;
        }
        if(proved!=(map.equals("bunker")?19:4))throw new AssertionError("Missing optic comparison: "+map);
        return proved+" live hip-fire, reload and ADS comparisons";
    }
    private String audioFrame(String map,byte[] scene,byte[] rules) throws Exception {
        if(!(Boolean)load.invoke(null,scene,rules,0,true,0,0,1234,false))throw new AssertionError("audio init");
        String[] names=((String)entry("nativeAudioNames").invoke(null)).split("\n");
        String shot=map.equals("bunker")?"pistol":"webley_fire";
        int[] packet=new int[36+1+34*4];
        sample(0,0,0,0,0,1);sample(1,0,0,0,0,1);
        draw.invoke(null,W,H,1f/30f,false,0);
        for(int seat=0;seat<2;seat++){
            status.invoke(null,seat,packet);
            int count=0;
            for(int i=0;i<packet[36];i++){
                int word=packet[37+i];
                if(names[word&65535].equals(shot)&&(word>>>16)==1000)count++;
            }
            if((packet[14]&1)==0||count!=1)throw new AssertionError("missing/duplicate "+shot+" seat "+seat);
            status.invoke(null,seat,packet);
            if(packet[36]!=0||(packet[14]&1)!=0)throw new AssertionError("replayed audio");
        }
        return "two-seat "+shot+" cue IDs and gains, one drain";
    }
    private int auditCombatRows(int seats) throws Exception {
        Method drain=entry("nativeDrainActions",byte[].class);
        Method report=entry("nativeCombatDetails",int[].class);
        int[] counts=new int[seats*3],packed=new int[seats*Careers.Result.COMBAT_FIELDS];
        if((Boolean)report.invoke(null,new int[packed.length-1]))throw new AssertionError("short report accepted");
        byte[] batch=new byte[4096];
        for(;;){
            int n=(Integer)drain.invoke(null,batch);
            if(n<0)throw new AssertionError("action buffer overflow");
            if(n==0)break;
            for(String line:new String(batch,0,n,java.nio.charset.StandardCharsets.UTF_8).split("\n")){
                String[] fields=line.split("\t",5);
                int slot=Integer.parseInt(fields[0]);
                int column=switch(fields[3]){case "shot"->0;case "headshot_kill"->1;case "wall_buy"->2;default->-1;};
                if(column>=0&&slot>=0&&slot<seats)counts[slot*3+column]++;
            }
        }
        if(!(Boolean)report.invoke(null,packed))throw new AssertionError("terminal report unavailable");
        int shots=0;
        for(int i=0;i<seats;i++){
            int at=i*Careers.Result.COMBAT_FIELDS+7;
            for(int k=0;k<3;k++)if(packed[at+k]!=counts[i*3+k])throw new AssertionError("seat "+i+" activity "+k);
            shots+=counts[i*3];
        }
        return shots;
    }
    private String finishMatch(String map,int mode) throws Exception {
        String p=map+"/";
        if(!(Boolean)load.invoke(null,asset(p+"scene.dhs"),asset(p+"rules.tsv"),mode,true,mode==2?5:0,0,1234,false))throw new AssertionError("match init");
        int[] other=new int[29];
        for(int i=0;i<8200;i++){
            // Use the real simulation clock, combat and terminal condition. No save or fabricated result.
            draw.invoke(null,32,18,0.08f,false,0);
            if(i%12!=0)continue;
            status.invoke(null,0,vitals);status.invoke(null,1,other);
            if(vitals[11]!=0){
                if(other[11]==0 || vitals[10]<1 || (mode!=2 && (vitals[0]>0 || other[0]>0)))
                    throw new AssertionError(map+" inconsistent terminal state");
                int shots=auditCombatRows(mode==2?7:2);
                if(mode==2&&shots==0)throw new AssertionError("no bot shots recorded");
                return "time="+vitals[10]+"s wave="+vitals[8]+" audited shots="+shots+" seats HP="+vitals[0]+"/"+other[0]
                    +" kills="+vitals[6]+"/"+other[6]+" score="+vitals[4]+"/"+other[4];
            }
        }
        throw new AssertionError(map+" mode "+mode+" never ended: t="+vitals[10]);
    }
    @Override public void onStart(){
        Bundle result=new Bundle();int rc=0;
        EGLDisplay d=EGL14.eglGetDisplay(EGL14.EGL_DEFAULT_DISPLAY);
        try{
            if(!Arrays.asList("ranchu","goldfish").contains(android.os.Build.HARDWARE))throw new AssertionError("Disposable emulator only");
            output=new File(getTargetContext().getExternalFilesDir(null),"lite-effects-qa");if(!output.isDirectory()&&!output.mkdirs())throw new IOException("evidence directory");
            int[] v=new int[2];if(!EGL14.eglInitialize(d,v,0,v,1))throw new AssertionError("eglInitialize");
            int[] attr={EGL14.EGL_RENDERABLE_TYPE,64,EGL14.EGL_SURFACE_TYPE,EGL14.EGL_PBUFFER_BIT,EGL14.EGL_RED_SIZE,8,EGL14.EGL_GREEN_SIZE,8,EGL14.EGL_BLUE_SIZE,8,EGL14.EGL_ALPHA_SIZE,8,EGL14.EGL_DEPTH_SIZE,24,EGL14.EGL_NONE};
            EGLConfig[] cfg=new EGLConfig[1];int[] count={0};
            if(!EGL14.eglChooseConfig(d,attr,0,cfg,0,1,count,0)||count[0]==0)throw new AssertionError("ES3 pbuffer config");
            EGLContext c=EGL14.eglCreateContext(d,cfg[0],EGL14.EGL_NO_CONTEXT,new int[]{EGL14.EGL_CONTEXT_CLIENT_VERSION,3,EGL14.EGL_NONE},0);
            EGLSurface s=EGL14.eglCreatePbufferSurface(d,cfg[0],new int[]{EGL14.EGL_WIDTH,W,EGL14.EGL_HEIGHT,H,EGL14.EGL_NONE},0);
            if(!EGL14.eglMakeCurrent(d,s,s,c))throw new AssertionError("ES3 pbuffer current");
            initMethods();if(!(Boolean)init.invoke(null))throw new AssertionError("Game shader init failed");
            byte[] levels=asset("levels.txt");
            if(MainActivity.nativeLevels(levels)!=105||MainActivity.nativeLevels(levels)!=105||
               MainActivity.nativeProgress(1193)!=(2L<<32)||
               MainActivity.nativeProgress(Long.MAX_VALUE)!=((105L<<32)|1000000L))
                throw new AssertionError("Career level bridge");
            if(opticsOnly){for(String map:MAPS)result.putString(map,optics(map));rc=-1;return;}
            if(muzzleOnly){for(String map:MAPS)result.putString(map,muzzle(map)+"; "+squadRadar(map));rc=-1;return;}
            if(barsOnly){for(String map:MAPS){
                upload(0,map+"/textureAtlas.png");
                for(int mode:new int[]{0,2})for(boolean split:new boolean[]{false,true})
                    result.putString(map+"-"+mode+"-"+split,enemyBars(map,split,mode));
            }rc=-1;return;}
            if(artOnly){
                for(String map:MAPS)result.putString(map,mapArt(map)+"; "+objectives(map));
                rc=-1;return;
            }
            if(healOnly){
                String p="colditz/";upload(0,p+"textureAtlas.png");
                upload(1,p+"castleStoneTexture.png");upload(2,p+"castleRoofTexture.png");upload(3,p+"castleGateTexture.png");
                for(int i=0;i<4;i++)upload(234+i,p+"amuletHealSheet"+i+".png");
                byte[] scene=asset(p+"scene.dhs"),rules=asset(p+"rules.tsv");
                result.putString("solo",heal(scene,rules,false));result.putString("split",heal(scene,rules,true));
                rc=-1;return;
            }
            if(matchOnly){
                for(String map:MAPS)for(int mode=0;mode<3;mode++)
                    result.putString(map+"-mode"+mode,finishMatch(map,mode));
                rc=-1;return;
            }
            for(int i=0;i<8;i++)upload(409+i,"blast-"+i+".png");
            upload(417,"impacts.png");
            for(String map:MAPS){
                String p=map+"/";upload(0,p+"textureAtlas.png");upload(408,p+"corpses.png");upload(175,p+"wood.png");
                for(int i=0;i<(map.equals("colditz")?24:13);i++)upload(270+i,p+"dir-"+i+".png");
                if(map.equals("colditz")){upload(1,p+"castleStoneTexture.png");upload(2,p+"castleRoofTexture.png");upload(3,p+"castleGateTexture.png");}
                byte[] scene=asset(p+"scene.dhs"),rules=asset(p+"rules.tsv");
                result.putString(map+"-sound",audioFrame(map,scene,rules));
                int body=corpse(map,scene,rules),blast=explosion(map,scene,rules);
                result.putString(map,"corpse pixels="+body+"; blast pixels="+blast+"; impact pixels="+impact(map,scene,rules)+"; sight blend pixels="+sightBlend(map,scene,rules));
                result.putString(map+"-reticles",shoulderCues(map,scene,rules));
            }
            EGL14.eglMakeCurrent(d,EGL14.EGL_NO_SURFACE,EGL14.EGL_NO_SURFACE,EGL14.EGL_NO_CONTEXT);
            EGL14.eglDestroySurface(d,s);EGL14.eglDestroyContext(d,c);rc=-1;
        }catch(Throwable t){result.putString("error",android.util.Log.getStackTraceString(t));}
        finally{EGL14.eglTerminate(d);finish(rc,result);}
    }
}
