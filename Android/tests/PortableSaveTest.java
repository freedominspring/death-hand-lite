package com.melodiumhouse.deathhandlite;

import java.io.*;
import java.nio.file.*;
import java.util.Arrays;
import java.nio.charset.StandardCharsets;

/** Standalone host check. Give it the synthetic Rust portable test output folder. */
public final class PortableSaveTest {
    private static byte[] read(byte[] input)throws IOException {
        ByteArrayOutputStream out=new ByteArrayOutputStream();
        PortableSave.read(new ByteArrayInputStream(input),out);
        return out.toByteArray();
    }
    private static void reject(byte[] bytes)throws IOException{
        try{read(bytes);throw new AssertionError("Accepted a corrupt transfer");}
        catch(IOException expected){}
    }
    private static void selectedPreferences(){
        java.util.Map<Long,Long> ids=new java.util.HashMap<>();
        for(long i=1;i<=1000;i++)ids.put(i,1001-i);
        for(String[] pair:new String[][]{
                {"class:1:1:dm:2:optic10","class:1000:1:dm:2:optic10"},
                {"pad:10:fireDrag","pad:991:fireDrag"},
                {"portable:101:padMirror","portable:900:padMirror"},
                {"keyboard.v1.1","keyboard.v1.1000"},
                {"fps.10","fps.991"},
                {"diagnostics.17","diagnostics.984"},
                {"splitQuality.80","splitQuality.921"},
                {"character:1000","character:1"}}){
            if(!pair[1].equals(PortableSave.selectedKey(pair[0],ids)))
                throw new AssertionError("Wrong selected owner for "+pair[0]);
        }
        for(String key:new String[]{"map","renderScale","keyboard.v1.1001","pad:1001:keys",
                "pad:01:keys","pad:1","class::0","pad:+1:keys","character:1:10","unknown.10",
                "fps.9999999999999999999","fps.-1","pad:0:keys","keyboard.v1.",
                "diagnostics.1001","splitQuality.0"})
            if(PortableSave.selectedKey(key,ids)!=null)throw new AssertionError("Imported "+key);
    }
    public static void main(String[] args)throws IOException{
        selectedPreferences();
        Path dir=Paths.get(args[0]);
        // Use the production reader to discard Windows-only members. The
        // Windows runner checks both shooters and their net balances again.
        byte[] mixed=read(Files.readAllBytes(dir.resolve("mixed.dhlsave")));
        ByteArrayOutputStream returned=new ByteArrayOutputStream();
        PortableSave.write(new ByteArrayInputStream(mixed),mixed.length,returned);
        Files.write(dir.resolve("mixed-return.dhlsave"),returned.toByteArray());
        byte[] pc=Files.readAllBytes(dir.resolve("windows.dhlsave"));
        byte[] json=read(pc);
        String text=new String(json,StandardCharsets.UTF_8);
        int last=-1;
        for(String table:new String[]{"person","run","award","mastery","run_action","miner","card","chain","ledger","listing"}){
            int index=text.indexOf("\""+table+"\":[");
            if(index<=last)throw new AssertionError("Missing or out-of-order "+table);
            last=index;
        }
        if(!text.contains("\"Nova\"")||!text.contains("miss\\tpistol")||!text.contains("class:1:1:dm:2:optic13")
                ||!text.contains("\"splitQuality.1\":")||!text.contains("\"diagnostics.1\":"))
            throw new AssertionError("Snapshot incomplete");
        reject(Arrays.copyOf(pc,pc.length-1));
        reject(Arrays.copyOf(pc,pc.length+1));
        pc[pc.length-36]^=1;
        reject(pc);
        for(String name:new String[]{"android","returned"}){
            byte[] raw=name.equals("returned")?json:Files.readAllBytes(dir.resolve("android.json"));
            if(!Arrays.equals(raw,read(raw)))throw new AssertionError("Legacy JSON");
            ByteArrayOutputStream out=new ByteArrayOutputStream();
            PortableSave.write(new ByteArrayInputStream(raw),raw.length,out);
            byte[] bytes=out.toByteArray();
            if(!Arrays.equals(raw,read(bytes)))throw new AssertionError("Mobile round trip");
            Files.write(dir.resolve(name+".dhlsave"),bytes);
            bytes[bytes.length-1]^=1;
            reject(bytes);
        }
        System.out.println("PASS selected owner keys, PC archive, ordered tables, mobile archive, legacy, corruption, trailing bytes, truncation");
    }
}
