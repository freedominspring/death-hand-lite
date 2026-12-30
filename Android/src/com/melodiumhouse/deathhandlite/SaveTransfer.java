package com.melodiumhouse.deathhandlite;

import android.content.ContentValues;
import android.content.SharedPreferences;
import android.database.Cursor;
import android.database.sqlite.SQLiteDatabase;
import android.util.Base64;
import org.json.JSONArray;
import org.json.JSONException;
import org.json.JSONObject;
import java.io.*;
import java.nio.charset.StandardCharsets;
import java.util.*;

/** Versioned data only: never opens an imported SQLite database or executes its SQL. */
final class SaveTransfer {
    static final int MAX_BYTES=PortableSave.LIMIT;
    private static final String FORMAT="DeathHandLite.Android.Save.1";
    // Keep save transfer callable on minSdk 26, including builds without core library desugaring.
    private static final List<String> PLAYER_TABLES=Arrays.asList("run","award","mastery","run_action");
    // Root extension, not an eleventh ordered table. The original importer
    // requires exactly ten tables and ignores unknown top-level properties.
    private static final String[] DETAIL={"id","p","earned","elapsedMs","dealt100","taken100","downs","revives","heals","healed100","wavesSurvived"};
    private static final String[][] TABLES={
        {"person","id","name","bot","salt","pin","unlockAt","crew","xp","points","gold"},
        {"run","id","p","map","mode","kills","deaths","score","balance","wave","ended","rule","team","outcome","headshots","buys"},
        {"award","p","a"}, {"mastery","p","skill","xp"}, {"run_action","match","p","seq","utc","tick","kind","detail"},
        {"miner","id","p","kind","power"}, {"card","kind","serial","p","equipped"},
        {"chain","id","height","last","minted","pool"}, {"ledger","id","p","what","units","firstBlock","blocks"},
        {"listing","id","p","asset","price"}
    };

    static byte[] exportAll(Careers careers, SharedPreferences settings) throws Exception {
        ByteArrayOutputStream out=new ByteArrayOutputStream();
        write(careers,settings,out);
        return out.toByteArray();
    }

    // Limit bytes as they are encoded. Production stages the complete document before
    // opening the user-selected destination, so an over-limit history never truncates it.
    static void write(Careers careers,SharedPreferences settings,OutputStream out) throws Exception {
        OutputStream bounded=new OutputStream(){
            int remaining=MAX_BYTES;
            public void write(int v) throws IOException {write(new byte[]{(byte)v},0,1);}
            public void write(byte[] b,int at,int n)throws IOException{
                if(n>remaining)throw new IOException("Save exceeds the current 48 MiB transfer limit.");
                remaining-=n;out.write(b,at,n);
            }
        };
        android.util.JsonWriter json=new android.util.JsonWriter(new OutputStreamWriter(bounded,StandardCharsets.UTF_8));
        json.beginObject().name("format").value(FORMAT).name("exportedUtcMs").value(System.currentTimeMillis());
        json.name("tables").beginObject();
        SQLiteDatabase d=careers.getReadableDatabase();
        d.beginTransaction();
        try{
            for(String[] t:TABLES){
                json.name(t[0]).beginArray();
                try(Cursor c=d.query(t[0],Arrays.copyOfRange(t,1,t.length),null,null,null,null,null)){
                    while(c.moveToNext()){
                        json.beginArray();
                        for(int i=0;i<c.getColumnCount();i++)switch(c.getType(i)){
                            case Cursor.FIELD_TYPE_NULL -> json.nullValue();
                            case Cursor.FIELD_TYPE_INTEGER -> json.value(c.getLong(i));
                            case Cursor.FIELD_TYPE_STRING -> json.value(c.getString(i));
                            case Cursor.FIELD_TYPE_BLOB -> json.value(Base64.encodeToString(c.getBlob(i),Base64.NO_WRAP));
                            default -> throw new IOException("Unrecognized value in "+t[0]);
                        }
                        json.endArray();
                    }
                }
                json.endArray();
            }
            json.endObject().name("runDetails").beginArray();
            try(Cursor c=d.query("run_detail",DETAIL,null,null,null,null,null)){
                while(c.moveToNext()){
                    json.beginArray().value(c.getString(0));
                    for(int i=1;i<DETAIL.length;i++){
                        if(c.isNull(i))json.nullValue();else json.value(c.getLong(i));
                    }
                    json.endArray();
                }
            }
            json.endArray();
            d.setTransactionSuccessful();
        }finally{d.endTransaction();}
        json.name("settings").beginObject();
        for(Map.Entry<String,?> entry:settings.getAll().entrySet()){
            Object value=entry.getValue();String k=entry.getKey();
            if(value instanceof Boolean b)json.name(k).value(b.booleanValue());
            else if(value instanceof Number n)json.name(k).value(n);
            else if(value instanceof String str)json.name(k).value(str);
        }
        json.endObject().endObject();
        json.flush();
    }

    static void stage(InputStream in,File dest)throws IOException{
        try(OutputStream out=new BufferedOutputStream(new FileOutputStream(dest))){
            PortableSave.read(in,out);
        }
    }

    // Inspect only the roster for the dialog. Replay a staged file row by row during
    // restore; keep the legacy JSON entry point for small fixture and migration tests.
    static JSONObject preview(File file)throws Exception{
        JSONObject root=new JSONObject(),tables=new JSONObject();
        root.put("tables",tables);
        try(android.util.JsonReader in=reader(file)){
            in.beginObject();
            while(in.hasNext()){
                String key=in.nextName();
                if(key.equals("format"))root.put(key,in.nextString());
                else if(key.equals("tables")){
                    in.beginObject();
                    while(in.hasNext()){
                        if(!in.nextName().equals("person")){in.skipValue();continue;}
                        JSONArray people=new JSONArray();
                        in.beginArray();
                        while(in.hasNext()){
                            if(people.length()>=Careers.MAX_PROFILES+Careers.BOT.length)throw new IOException("Too many profiles.");
                            people.put(readRow(in));
                        }
                        in.endArray();tables.put("person",people);
                    }
                    in.endObject();
                }else if(key.equals("settings")){
                    JSONObject settings=new JSONObject();in.beginObject();
                    while(in.hasNext()){
                        String k=in.nextName();
                        if(settings.has(k))throw new IOException("Duplicate setting.");
                        switch(in.peek()){
                            case BOOLEAN -> settings.put(k,in.nextBoolean());
                            case STRING -> settings.put(k,in.nextString());
                            case NUMBER -> {
                                double v=in.nextDouble();
                                if(v==(int)v)settings.put(k,(int)v);else settings.put(k,v);
                            }
                            default -> throw new IOException("Invalid setting.");
                        }
                    }
                    in.endObject();root.put(key,settings);
                }else in.skipValue();
            }
            in.endObject();
            if(in.peek()!=android.util.JsonToken.END_DOCUMENT||!FORMAT.equals(root.optString("format"))||!root.has("settings"))
                throw new IOException("Select a Death Hand Lite save.");
        }
        if(profiles(root).isEmpty())throw new IOException("No player profiles in this save.");
        return root;
    }

    private static android.util.JsonReader reader(File file)throws IOException{
        return new android.util.JsonReader(new InputStreamReader(new BufferedInputStream(new FileInputStream(file)),StandardCharsets.UTF_8));
    }
    private static JSONArray readRow(android.util.JsonReader in)throws Exception{
        JSONArray row=new JSONArray();in.beginArray();
        while(in.hasNext()){
            if(row.length()>=16)throw new IOException("Invalid save row.");
            switch(in.peek()){
                case NULL -> {in.nextNull();row.put(JSONObject.NULL);}
                case NUMBER -> row.put(in.nextLong());
                case STRING -> row.put(in.nextString());
                default -> throw new IOException("Invalid save value.");
            }
        }
        in.endArray();return row;
    }

    static JSONObject read(InputStream in) throws Exception {
        ByteArrayOutputStream out=new ByteArrayOutputStream();
        byte[] buffer=new byte[32*1024]; int len;
        while((len=in.read(buffer))!=-1){
            if(out.size()+len>MAX_BYTES)throw new IOException("Save exceeds the current 48 MB transfer limit.");
            out.write(buffer,0,len);
        }
        JSONObject root=new JSONObject(out.toString("UTF-8"));
        if(!FORMAT.equals(root.optString("format")))throw new IOException("Select a Death Hand Lite Android save.");
        for(String[] t:TABLES)root.getJSONObject("tables").getJSONArray(t[0]);
        root.getJSONObject("settings");
        return root;
    }

    static List<JSONArray> profiles(JSONObject root) throws JSONException {
        ArrayList<JSONArray> people=new ArrayList<>();
        JSONArray rows=root.getJSONObject("tables").getJSONArray("person");
        if(rows.length()>Careers.MAX_PROFILES+Careers.BOT.length)throw new JSONException("Too many profiles.");
        for(int i=0;i<rows.length();i++){
            JSONArray row=rows.getJSONArray(i);
            if(row.getInt(2)==0)people.add(row);
        }
        return people;
    }

    private static void detail(SQLiteDatabase d,JSONArray row,Map<Long,Long> owners,boolean all)throws Exception{
        if(row.length()!=DETAIL.length||!(row.get(0) instanceof String)||!(row.get(1) instanceof Long||row.get(1) instanceof Integer))
            throw new IOException("Invalid match details.");
        Long owner=owners.get(row.getLong(1));
        if(owner==null){
            if(all)throw new IOException("Missing match owner.");
            return;
        }
        ContentValues values=new ContentValues();
        values.put("id",row.getString(0));
        values.put("p",owner);
        for(int i=2;i<DETAIL.length;i++){
            if(row.isNull(i))continue;
            Object v=row.get(i);
            if(!(v instanceof Long||v instanceof Integer)||row.getLong(i)<0)
                throw new IOException("Invalid match statistic.");
            values.put(DETAIL[i],row.getLong(i));
        }
        d.insertOrThrow("run_detail",null,values);
    }
    // SharedPreferences and SQLite cannot share a commit. Durably journal the
    // old typed values first, then retire the journal *inside* the import.
    // An interrupted import thus leaves either both new stores or an undo.
    static void journalSettings(SQLiteDatabase db,SharedPreferences settings)throws IOException{
        db.beginTransaction();
        try(android.database.sqlite.SQLiteStatement insert=db.compileStatement(
                "INSERT INTO import_undo(k,kind,v) VALUES(?,?,?)")){
            // Also cover a phone that has never saved a setting.
            db.execSQL("INSERT INTO import_undo(kind) VALUES('begin')");
            for(Map.Entry<String,?> pair:settings.getAll().entrySet()){
                Object value=pair.getValue();
                String type;
                if(value instanceof Boolean)type="bool";
                else if(value instanceof Integer)type="int";
                else if(value instanceof Long)type="long";
                else if(value instanceof Float)type="float";
                else if(value instanceof String)type="string";
                else throw new IOException("Unsupported local preference; save unchanged.");
                insert.bindString(1,pair.getKey());
                insert.bindString(2,type);
                insert.bindString(3,String.valueOf(value));
                insert.executeInsert();
            }
            db.setTransactionSuccessful();
        }finally{db.endTransaction();}
    }

    static synchronized void recoverSettings(Careers careers,SharedPreferences settings)throws IOException{
        SQLiteDatabase db=careers.getWritableDatabase();
        try(Cursor rows=db.rawQuery("SELECT k,kind,v FROM import_undo ORDER BY rowid",null)){
            if(!rows.moveToFirst())return;
            if(!"begin".equals(rows.getString(1)))throw new IOException("Incomplete settings journal.");
            SharedPreferences.Editor undo=settings.edit().clear();
            while(rows.moveToNext()){
                String key=rows.getString(0),value=rows.getString(2);
                switch(rows.getString(1)){
                    case "bool" -> undo.putBoolean(key,Boolean.parseBoolean(value));
                    case "int" -> undo.putInt(key,Integer.parseInt(value));
                    case "long" -> undo.putLong(key,Long.parseLong(value));
                    case "float" -> undo.putFloat(key,Float.parseFloat(value));
                    case "string" -> undo.putString(key,value);
                    default -> throw new IOException("Unrecognized settings journal.");
                }
            }
            if(!undo.commit())throw new IOException("Cannot restore device settings. Free space and reopen Lite.");
        }
        db.delete("import_undo",null,null);
    }

    static void restore(Careers careers, SharedPreferences settings, JSONObject root, Set<Long> selected, boolean all) throws Exception {
        restore(careers,settings,root,selected,all,null);
    }
    static synchronized void restore(Careers careers,SharedPreferences settings,JSONObject root,Set<Long> selected,boolean all,File file)throws Exception{
        JSONObject data=root.getJSONObject("tables");
        JSONObject prefs=root.getJSONObject("settings");
        Map<Long,Long> ids=new HashMap<>();
        recoverSettings(careers,settings);
        SQLiteDatabase d=careers.getWritableDatabase();
        journalSettings(d,settings);
        boolean started=false;
        try {
            d.beginTransaction();
            started=true;
            if(all){
                for(int i=TABLES.length-1;i>=0;i--)d.delete(TABLES[i][0],null,null);
            }
            try(android.util.JsonReader in=file==null?null:reader(file)){
            if(in!=null){
                in.beginObject();
                while(in.hasNext()){
                    String section=in.nextName();
                    if(section.equals("tables"))break;
                    if(section.equals("runDetails"))throw new IOException("Match details precede their results.");
                    in.skipValue();
                }
                in.beginObject();
            }
            for(String[] t:TABLES){
                boolean person=t[0].equals("person");
                if(in!=null&&!in.nextName().equals(t[0]))throw new IOException("Invalid save table order: "+t[0]);
                if(!all&&!person&&!PLAYER_TABLES.contains(t[0])){
                    if(in!=null)in.skipValue();
                    continue;
                }
                JSONArray rows=in==null?data.getJSONArray(t[0]):null;
                if(in!=null)in.beginArray();
                for(int r=0;in!=null?in.hasNext():r<rows.length();r++){
                    JSONArray row=in!=null?readRow(in):rows.getJSONArray(r);
                    if(t[0].equals("run") && row.length()==10)while(row.length()<t.length-1)row.put(JSONObject.NULL);
                    if(row.length()!=t.length-1)throw new IOException("Invalid "+t[0]+" record.");
                    long owner=person?row.getLong(0):!all?row.getLong(t[1].equals("p")?0:1):0;
                    if(!all && (person?!selected.contains(owner):!ids.containsKey(owner)))continue;
                    ContentValues values=new ContentValues();
                    for(int i=1;i<t.length;i++){
                        String col=t[i];Object value=row.get(i-1);
                        if(!all&&person){
                            if(col.equals("id"))continue;
                            // Crew activation belongs to the player, not the shared
                            // farm. Miners, cards and listings are skipped above.
                            if(col.equals("gold"))value=0;
                            if(col.equals("name")&&Careers.num(d,"SELECT count(*) FROM person WHERE name=? AND bot=0",value)>0)
                                throw new IOException("A profile named "+value+" already exists. No profiles were imported.");
                        }
                        if(!all&&col.equals("p"))value=ids.get(owner);
                        if(value==JSONObject.NULL)values.putNull(col);
                        else if(col.equals("pin")||col.equals("salt")){
                            byte[] bytes=Base64.decode((String)value,Base64.NO_WRAP);
                            if(bytes.length!=(col.equals("pin")?32:16))throw new IOException("Invalid PIN verifier.");
                            values.put(col,bytes);
                        }else if(value instanceof String str)values.put(col,str);
                        else if(value instanceof Integer||value instanceof Long)values.put(col,((Number)value).longValue());
                        else throw new IOException("Invalid value: "+col);
                    }
                    if(person){
                        String name=values.getAsString("name");
                        if(name==null||name.length()>24||name.codePoints().allMatch(Character::isWhitespace)||name.matches(".*[\\p{Cntrl}].*")
                                ||(values.getAsByteArray("pin")!=null)!=(values.getAsByteArray("salt")!=null))
                            throw new IOException("Invalid profile.");
                    }
                    long id=d.insertOrThrow(t[0],null,values);
                    if(person)ids.put(owner,id);
                }
                if(in!=null)in.endArray();
            }
            if(in!=null){
                in.endObject();
                // Both writers stream the extension after the ordered tables.
                boolean found=false;
                while(in.hasNext()){
                    if(!in.nextName().equals("runDetails")){in.skipValue();continue;}
                    if(found)throw new IOException("Duplicate match details.");
                    found=true;
                    in.beginArray();
                    while(in.hasNext())detail(d,readRow(in),ids,all);
                    in.endArray();
                }
                in.endObject();
            }else if(root.has("runDetails")){
                JSONArray detailRows=root.getJSONArray("runDetails");
                for(int i=0;i<detailRows.length();i++)detail(d,detailRows.getJSONArray(i),ids,all);
            }
            }
            if(!all&&!ids.keySet().containsAll(selected))throw new IOException("Missing selected profile.");
            for(Map.Entry<Long,Long> owner:ids.entrySet()){
                String key="portable:"+owner.getKey()+":";
                long kills=prefs.optLong(key+"kills",0),games=prefs.optLong(key+"games",0);
                if(kills<0||games<0||kills>Integer.MAX_VALUE||games>Integer.MAX_VALUE)
                    throw new IOException("Invalid lifetime counters.");
                if(kills!=0||games!=0)d.execSQL("INSERT INTO prior_totals(p,kills,games) VALUES(?,?,?)",new Object[]{owner.getValue(),kills,games});
                long bestScore=prefs.optLong(key+"bestScore",0),bestWave=prefs.optLong(key+"bestWave",0);
                if(bestScore<0||bestWave<0||bestScore>Integer.MAX_VALUE||bestWave>Integer.MAX_VALUE)
                    throw new IOException("Invalid personal bests.");
                if(bestScore!=0||bestWave!=0)d.execSQL("INSERT INTO prior_bests(p,bestScore,bestWave) VALUES(?,?,?)",new Object[]{owner.getValue(),bestScore,bestWave});
            }
            if(Careers.num(d,"SELECT count(*) FROM person WHERE bot=0")>Careers.MAX_PROFILES)
                throw new IOException("Too many player profiles. Select fewer or restore to a fresh library.");
            if(Careers.num(d,"SELECT count(*) FROM run WHERE map NOT BETWEEN 0 AND 8 OR mode NOT BETWEEN 0 AND 2 OR rule NOT BETWEEN 0 AND 3")!=0)
                throw new IOException("Invalid match history.");
            if(all && (Careers.num(d,"SELECT count(*) FROM chain")!=1
                || Careers.num(d,"SELECT coalesce(sum(gold),0) FROM person") + Careers.num(d,"SELECT pool FROM chain")!=Careers.num(d,"SELECT minted FROM chain")
                || Careers.num(d,"SELECT count(*) FROM card WHERE kind NOT IN (0,1) OR serial<1 OR serial>(CASE kind WHEN 0 THEN 5 ELSE 1000 END)")!=0
                || Careers.num(d,"SELECT count(*) FROM chain WHERE minted<0 OR minted>?",Careers.CAP)!=0))
                throw new IOException("The shared economy in this save did not pass validation.");
            SharedPreferences.Editor e=settings.edit();
            if(all)e.clear();
            // Selective imports skip globals. Give an old mobile profile its
            // previous effective mix and look without changing the receiving device.
            if(!all)for(Map.Entry<Long,Long> id:ids.entrySet()){
                String source="portable:"+id.getKey()+":", target="portable:"+id.getValue()+":";
                if(!prefs.has(source+"master"))
                    e.putInt(target+"master",Math.max(0,Math.min(10,prefs.optInt("volume",10))));
                if(!prefs.has(source+"mute"))e.putBoolean(target+"mute",prefs.optBoolean("mute",false));
                // Explicit pad:<owner> keys below take precedence over both defaults.
                PadLayout.restoreLook(e,id.getValue(),prefs.opt("sensitivity"),prefs.opt("toggleAds"));
            }
            Iterator<String> keys=prefs.keys();
            while(keys.hasNext()){
                String key=keys.next(), dest=all?key:PortableSave.selectedKey(key,ids);
                if(dest!=null)putSetting(e,dest,prefs.get(key));
            }
            if(!e.commit())throw new IOException("Device settings could not be written; import rolled back.");
            d.delete("import_undo",null,null);
            d.setTransactionSuccessful();
        }finally{
            try{if(started)d.endTransaction();}
            finally{recoverSettings(careers,settings);}
        }
    }
    private static void putSetting(SharedPreferences.Editor editor,String key,Object value){
        if(key.equals("sensitivity")||key.startsWith("pad:")&&(key.endsWith(":sensitivity")||key.endsWith(":mouseAccel"))){
            if(!(value instanceof Number n)||!Float.isFinite(n.floatValue()))throw new IllegalArgumentException("Invalid controller setting.");
            editor.putFloat(key,n.floatValue());
        }
        else if(value instanceof Boolean b)editor.putBoolean(key,b);
        else if(value instanceof Integer n)editor.putInt(key,n);
        else if(value instanceof Long n)editor.putLong(key,n);
        else if(value instanceof Number n)editor.putFloat(key,n.floatValue());
        else if(value instanceof String str)editor.putString(key,str);
    }
}
