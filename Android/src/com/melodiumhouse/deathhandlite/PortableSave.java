package com.melodiumhouse.deathhandlite;

import java.io.*;
import java.nio.charset.StandardCharsets;
import java.security.MessageDigest;
import java.security.NoSuchAlgorithmException;
import java.util.Arrays;
import java.util.List;
import java.util.Map;

/** The Rust backup envelope. Only the portable table snapshot is ever extracted on Android. */
final class PortableSave {
    static final int LIMIT=48*1024*1024;
    private static final List<String> PLAYER_OPTIONS=Arrays.asList("keyboard.v1","menuScale","padHints","splitQuality","guardSubtitles","persistentCorpses",
        "diagnostics","fps","reducedMotion","reducedFlashes","worldVolume","combatVolume","uiVolume","reducedShake","fxVolume","voiceVolume");

    // Match Rust portable/classes.rs. The owner is a whole field, not a
    // substring: class keys also contain map, slot and weapon indices.
    static String selectedKey(String key,Map<Long,Long> ids){
        int first=key.indexOf(':'), start, end=key.length();
        if(first>=0){
            start=first+1;
            switch(key.substring(0,first)){
                case "pad": case "class": case "portable":
                    end=key.indexOf(':',start);
                    break;
                case "character": break;
                default: return null;
            }
        }else{
            int dot=key.lastIndexOf('.');
            if(dot<0||!PLAYER_OPTIONS.contains(key.substring(0,dot)))return null;
            start=dot+1;
        }
        if(end<=start||end-start>19||key.charAt(start)=='0')return null;
        for(int i=start;i<end;i++)if(key.charAt(i)<'0'||key.charAt(i)>'9')return null;
        long owner;
        try{owner=Long.parseLong(key.substring(start,end));}
        catch(NumberFormatException overflow){return null;}
        Long dest=ids.get(owner);
        return dest==null?null:key.substring(0,start)+dest+key.substring(end);
    }
    private static final byte[] MAGIC="DeathHandLite.Windows.Rust.1\n".getBytes(StandardCharsets.US_ASCII);
    private static final byte[] MEMBER="portable.json".getBytes(StandardCharsets.US_ASCII);

    private static MessageDigest digest() throws IOException {
        try { return MessageDigest.getInstance("SHA-256"); }
        catch(NoSuchAlgorithmException e){throw new IOException(e);}
    }
    private static void check(boolean ok)throws IOException {
        if(!ok)throw new IOException("Incomplete or unsupported Lite transfer. Export it again on the original device.");
    }
    private static void copy(InputStream in,OutputStream out,MessageDigest hash,long size,byte[] buffer)throws IOException {
        while(size>0){
            int n=in.read(buffer,0,(int)Math.min(size,buffer.length));
            check(n>0);
            if(out!=null)out.write(buffer,0,n);
            if(hash!=null)hash.update(buffer,0,n);
            size-=n;
        }
    }
    static void write(InputStream in,long size,OutputStream out)throws IOException{
        check(size>0&&size<=LIMIT);
        MessageDigest hash=digest();
        out.write(MAGIC);
        byte[] header=new byte[9+MEMBER.length];
        header[0]=(byte)MEMBER.length;
        System.arraycopy(MEMBER,0,header,1,MEMBER.length);
        for(int i=0;i<8;i++)header[1+MEMBER.length+i]=(byte)(size>>>(8*i));
        hash.update(header);
        out.write(header);
        copy(in,out,hash,size,new byte[32768]);
        check(in.read()==-1);
        out.write(0);
        out.write(hash.digest());
    }
    static void read(InputStream source,OutputStream out)throws IOException{
        DataInputStream in=new DataInputStream(new BufferedInputStream(source));
        in.mark(MAGIC.length);
        byte[] buf=new byte[32768];
        if(in.read()!=MAGIC[0]){
            // Previous Android versions wrote the tables directly as JSON.
            in.reset();
            int left=LIMIT;
            for(int n;(n=in.read(buf))!=-1;){
                if(n>left)throw new IOException("Save exceeds the current 48 MiB transfer limit.");
                out.write(buf,0,n);left-=n;
            }
            return;
        }
        in.reset();
        byte[] head=new byte[MAGIC.length];
        in.readFully(head);
        check(Arrays.equals(head,MAGIC));
        MessageDigest hash=digest();
        boolean found=false;
        for(int n;(n=in.readUnsignedByte())!=0;){
            byte[] member=new byte[n];
            in.readFully(member);
            hash.update((byte)n);
            hash.update(member);
            in.readFully(buf,0,8);
            hash.update(buf,0,8);
            long len=0;
            for(int i=7;i>=0;i--)len=(len<<8)|(buf[i]&255L);
            check(len>=0);
            boolean portable=Arrays.equals(member,MEMBER);
            if(portable){
                check(!found&&len>0&&len<=LIMIT);
                found=true;
            }
            copy(in,portable?out:null,hash,len,buf);
        }
        byte[] expected=new byte[32];
        in.readFully(expected);
        check(found&&MessageDigest.isEqual(hash.digest(),expected)&&in.read()==-1);
    }
}
