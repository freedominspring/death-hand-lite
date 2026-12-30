package com.melodiumhouse.deathhandlite;

import android.content.Context;
import android.database.Cursor;
import android.database.sqlite.SQLiteDatabase;
import android.database.sqlite.SQLiteOpenHelper;
import java.math.BigDecimal;
import java.security.MessageDigest;
import java.security.SecureRandom;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.List;
import java.util.UUID;
import javax.crypto.SecretKeyFactory;
import javax.crypto.spec.PBEKeySpec;

/** All ownership and transfers live in this private offline installation. */
final class Careers extends SQLiteOpenHelper {
    static final long UNIT=100000000L,CAP=21000000L*UNIT,BLOCK=MainActivity.nativeEconomy(6,0,0,0);
    static final String[] MINERS={"Hand-Crank Miner","Vacuum Tube Rig","Neon Hash Array","Cold Core Tower","Quantum Relay Farm"};
    static final int[] COST=catalog(0,MINERS.length), POWER=catalog(1,MINERS.length);
    static final String[] CARD={"Pink Pistol","Red Pistol"};
    static final int[] SUPPLY=catalog(2,CARD.length),PRICE=catalog(3,CARD.length);
    private static int[] catalog(int column,int size){
        int[] values=new int[size];
        for(int i=0;i<size;i++){
            long value=MainActivity.nativeEconomy(4,column,i,0);
            if(value<=0 || value>Integer.MAX_VALUE)throw new IllegalStateException("Invalid farm catalog");
            values[i]=(int)value;
        }
        return values;
    }
    static final String[] AWARDS={"Not Today, Teeth","Lights Out","Nothing Personal","Retail Therapy","Not on the Guest List","No One Called Last Orders","The Castle Accountant","Miners Keepers"};
    static final String[] BOT={"Morgan Blake","Casey Ward","Quinn Ellis","Robin Hale","Ash Mercer","Sam Brooks","Drew Hale","Alex Cross","Riley Wells","Max Hall","Jamie Vale"};
    Careers(Context c){this(c,"careers-v1.db");}
    Careers(Context c,String file){super(c,file,null,3);}
    public void onConfigure(SQLiteDatabase d){d.setForeignKeyConstraintsEnabled(true);}
    // Only undated lifetime counters that predate detailed history. Derived
    // from the portable preferences; no synthetic match or extra XP reward.
    @Override public void onOpen(SQLiteDatabase d){
        super.onOpen(d);
        // Private recovery journal, never part of an exported career.
        d.execSQL("CREATE TABLE IF NOT EXISTS import_undo(k TEXT,kind TEXT NOT NULL,v TEXT)");
        d.execSQL("CREATE TABLE IF NOT EXISTS prior_totals(p INTEGER PRIMARY KEY REFERENCES person(id) ON DELETE CASCADE,kills INTEGER NOT NULL,games INTEGER NOT NULL)");
        d.execSQL("CREATE TABLE IF NOT EXISTS prior_bests(p INTEGER PRIMARY KEY REFERENCES person(id) ON DELETE CASCADE,bestScore INTEGER NOT NULL,bestWave INTEGER NOT NULL)");
        // Additive so the previous app can still open its version-3 database.
        d.execSQL("CREATE TABLE IF NOT EXISTS run_detail(id TEXT NOT NULL,p INTEGER NOT NULL,earned INTEGER,elapsedMs INTEGER,dealt100 INTEGER,taken100 INTEGER,downs INTEGER,revives INTEGER,heals INTEGER,healed100 INTEGER,wavesSurvived INTEGER,PRIMARY KEY(id,p),FOREIGN KEY(id,p) REFERENCES run(id,p) ON DELETE CASCADE)");
    }
    public void onCreate(SQLiteDatabase d){
        d.execSQL("CREATE TABLE person(id INTEGER PRIMARY KEY,name TEXT COLLATE NOCASE NOT NULL,bot INTEGER NOT NULL DEFAULT 0,salt BLOB,pin BLOB,unlockAt INTEGER NOT NULL DEFAULT 0,crew INTEGER NOT NULL DEFAULT 0,xp INTEGER NOT NULL DEFAULT 0,points INTEGER NOT NULL DEFAULT 0 CHECK(points>=0),gold INTEGER NOT NULL DEFAULT 0 CHECK(gold>=0),UNIQUE(bot,name))");
        d.execSQL("CREATE TABLE run(id TEXT NOT NULL,p INTEGER REFERENCES person(id),map INTEGER,mode INTEGER,kills INTEGER,deaths INTEGER,score INTEGER,balance INTEGER,wave INTEGER,ended INTEGER,PRIMARY KEY(id,p))");
        d.execSQL("CREATE TABLE award(p INTEGER REFERENCES person(id),a INTEGER,PRIMARY KEY(p,a))");
        d.execSQL("CREATE TABLE miner(id TEXT PRIMARY KEY,p INTEGER REFERENCES person(id),kind INTEGER,power INTEGER)");
        d.execSQL("CREATE TABLE card(kind INTEGER,serial INTEGER,p INTEGER REFERENCES person(id),equipped INTEGER DEFAULT 0,PRIMARY KEY(kind,serial))");
        d.execSQL("CREATE UNIQUE INDEX one_pistol ON card(p) WHERE equipped=1");
        d.execSQL("CREATE TABLE chain(id INTEGER PRIMARY KEY CHECK(id=1),height INTEGER,last INTEGER,minted INTEGER,pool INTEGER)");
        d.execSQL("INSERT INTO chain VALUES(1,0,?,0,0)",new Object[]{System.currentTimeMillis()});
        d.execSQL("CREATE TABLE ledger(id INTEGER PRIMARY KEY,p INTEGER REFERENCES person(id),what TEXT,units INTEGER,firstBlock INTEGER,blocks INTEGER)");
        d.execSQL("CREATE TABLE listing(id INTEGER PRIMARY KEY,p INTEGER REFERENCES person(id),asset TEXT UNIQUE NOT NULL,price INTEGER NOT NULL CHECK(price>0))");
        d.execSQL("CREATE TABLE mastery(p INTEGER REFERENCES person(id),skill TEXT,xp INTEGER NOT NULL,PRIMARY KEY(p,skill))");
        createRunActions(d);
        addRunDetail(d);
    }
    private static void addRunDetail(SQLiteDatabase d){
        // NULL means an older run for which this information was not collected.
        for(String col:new String[]{"rule INTEGER","team INTEGER","outcome TEXT","headshots INTEGER","buys INTEGER"})
            d.execSQL("ALTER TABLE run ADD COLUMN "+col);
    }
    private static void createRunActions(SQLiteDatabase d){
        d.execSQL("CREATE TABLE run_action(match TEXT NOT NULL,p INTEGER REFERENCES person(id),seq INTEGER NOT NULL,utc INTEGER NOT NULL,tick INTEGER NOT NULL,kind TEXT NOT NULL,detail TEXT NOT NULL,PRIMARY KEY(match,p,seq))");
    }
    public void onUpgrade(SQLiteDatabase d,int a,int b){
        if(a<1||b!=3)throw new IllegalStateException("Unsupported career database revision");
        if(a==1)createRunActions(d);
        if(a<3)addRunDetail(d);
    }
    interface Work<T>{T run(SQLiteDatabase db);}
    private <T>T tx(Work<T> work){
        SQLiteDatabase d=getWritableDatabase();d.beginTransaction();
        try{T result=work.run(d);d.setTransactionSuccessful();return result;}finally{d.endTransaction();}
    }
    static Cursor query(SQLiteDatabase d,String sql,Object...args){
        String[] a=new String[args.length];for(int i=0;i<a.length;i++)a[i]=String.valueOf(args[i]);
        return d.rawQuery(sql,a);
    }
    static long num(SQLiteDatabase d,String sql,Object...args){
        try(Cursor c=query(d,sql,args)){return c.moveToFirst()?c.getLong(0):0;}
    }
    long num(String sql,Object...args){return num(getReadableDatabase(),sql,args);}
    Cursor rows(String sql,Object...args){return query(getReadableDatabase(),sql,args);}
    Cursor history(long owner,int page,int size){
        // Page first. The action key starts with (match,p), so two seats in
        // one match remain distinct without a lifetime scan per result.
        return rows("SELECT r.*,(SELECT SUM(CASE WHEN a.kind='shot' THEN 1 ELSE 0 END) "+
            "FROM run_action a WHERE a.match=r.id AND a.p=r.p) AS shots,"+
            "d.earned,d.elapsedMs,d.dealt100,d.taken100,d.downs,d.revives,d.heals,d.healed100,d.wavesSurvived FROM "+
            "(SELECT map,mode,kills,deaths,score,wave,ended,balance,rule,team,outcome,headshots,buys,id,p "+
            "FROM run WHERE p=? ORDER BY ended DESC,id DESC LIMIT ? OFFSET ?) r "+
            "LEFT JOIN run_detail d ON d.id=r.id AND d.p=r.p ORDER BY r.ended DESC,r.id DESC",
            owner,size+1,(long)page*size);
    }
    Cursor ledgerHistory(long last,int page,int size){
        return rows("SELECT coalesce(name,'System') AS name,what,units,firstBlock,blocks,ledger.id FROM ledger LEFT JOIN person ON p=person.id WHERE ledger.id<=? ORDER BY ledger.id DESC LIMIT ? OFFSET ?",last,size+1,(long)page*size);
    }
    private static long firstResult(boolean weekly,long now){
        // Zero means an undated import. Keep it for lifetime results only.
        return weekly?Math.max(1L,now-7L*86400000):0L;
    }
    // Keep each visible metric with the matching column and Windows tie breakers.
    enum Rank {
        SCORE("Total score",3,"s DESC,b DESC,k DESC"),
        KILLS("Total kills",4,"k DESC,s DESC"),
        WAVE("Best wave",5,"w DESC,s DESC"),
        MATCHES("Matches played",7,"runs DESC,s DESC"),
        XP("Career XP",8,"person.xp DESC,s DESC");

        final String label,order;
        final int column;
        Rank(String label,int column,String order){this.label=label;this.column=column;this.order=order;}
        Rank forPeriod(boolean weekly){return weekly&&this==XP?SCORE:this;}
        Rank next(boolean weekly){
            Rank[] ranks=values();
            return ranks[(ordinal()+1)%ranks.length].forPeriod(weekly);
        }
    }
    Cursor rankings(boolean humans,boolean weekly,Rank sort,int page,long now){
        return rows(standings(humans,weekly)+" ORDER BY "+sort.forPeriod(weekly).order+",name COLLATE NOCASE,person.id LIMIT 11 OFFSET ?",
            firstResult(weekly,now),weekly?now:Long.MAX_VALUE,10L*Math.max(0,page));
    }
    long lifetimeKills(long owner){
        return num("SELECT coalesce(sum(kills),0)+coalesce((SELECT kills FROM prior_totals WHERE p=?),0) FROM run WHERE p=?",owner,owner);
    }
    Cursor summary(long owner){
        return rows("SELECT coalesce(sum(kills),0)+coalesce((SELECT kills FROM prior_totals WHERE p=?),0),"+
            "max(coalesce(max(score),0),coalesce((SELECT bestScore FROM prior_bests WHERE p=?),0)),"+
            "max(coalesce(max(wave),0),coalesce((SELECT bestWave FROM prior_bests WHERE p=?),0)),"+
            "count(*)+coalesce((SELECT games FROM prior_totals WHERE p=?),0),"+
            "coalesce(sum(deaths),0),coalesce(sum(score),0) FROM run WHERE p=?",owner,owner,owner,owner,owner);
    }
    private static String standings(boolean humans,boolean weekly){
        String kills=weekly?"":"+coalesce(prior.kills,0)",games=weekly?"":"+coalesce(prior.games,0)";
        String wave="coalesce(max(wave),0)",best="coalesce(max(score),0)";
        if(!weekly){
            wave="max("+wave+",coalesce(peaks.bestWave,0))";
            best="max("+best+",coalesce(peaks.bestScore,0))";
        }
        return "SELECT person.id,name,bot,coalesce(sum(score),0) s,coalesce(sum(run.kills),0)"+kills+" k,"+
            wave+" w,"+best+" b,count(run.id)"+games+" runs,person.xp "+
            "FROM person LEFT JOIN run ON run.p=person.id AND ended BETWEEN ? AND ? "+
            (weekly?"":"LEFT JOIN prior_totals prior ON prior.p=person.id LEFT JOIN prior_bests peaks ON peaks.p=person.id ")+
            (humans?"WHERE bot=0 ":"")+"GROUP BY person.id HAVING "+(weekly?"count(run.id)>0":"bot=0 OR runs>0 OR k>0");
    }
    Cursor recordTotals(boolean humans,boolean weekly,long now){
        return rows("SELECT count(*),coalesce(sum(runs),0),coalesce(sum(s),0),coalesce(sum(k),0) FROM ("+standings(humans,weekly)+")",
            firstResult(weekly,now),weekly?now:Long.MAX_VALUE);
    }
    static long subsidy(long height,long minted){
        return MainActivity.nativeEconomy(0,height,minted,0);
    }
    Cursor farmOverview(long owner){
        return rows("SELECT points,gold,(SELECT count(*) FROM miner WHERE p=person.id),"+
            "(SELECT count(*) FROM card WHERE p=person.id),"+
            "(SELECT coalesce(sum(power),0) FROM miner WHERE p=person.id AND crew=1 AND NOT EXISTS(SELECT 1 FROM listing WHERE asset=miner.id)),"+
            "(SELECT coalesce(sum(power),0) FROM miner JOIN person crewOwner ON crewOwner.id=miner.p WHERE crewOwner.crew=1 AND NOT EXISTS(SELECT 1 FROM listing WHERE asset=miner.id)),"+
            "height,minted,pool,(SELECT count(*) FROM ledger),(SELECT count(*) FROM listing WHERE asset LIKE 'card:%'),"+
            "(SELECT count(*) FROM listing WHERE asset NOT LIKE 'card:%'),last FROM person CROSS JOIN chain WHERE person.id=?",owner);
    }
    // Read-only estimate. Only settle() credits wallets and apportions rounding residuals.
    static long poolShare(long pool,long personal,long total){
        return MainActivity.nativeEconomy(1,pool,personal,total);
    }
    // Windows stores a three-digit zero-based operator index. Bots have separate slots.
    static final int MAX_PROFILES=1000;
    long person(String name,boolean bot){
        String n=name.trim();
        if(n.isEmpty()||n.length()>24||n.matches(".*[\\p{Cntrl}].*"))throw new IllegalArgumentException("Use a name of 1 to 24 characters.");
        return tx(d->{
            if(!bot && num(d,"SELECT count(*) FROM person WHERE name=? AND bot=0",n)>0)throw new IllegalArgumentException("That profile already exists.");
            if(!bot && num(d,"SELECT count(*) FROM person WHERE bot=0")>=MAX_PROFILES)throw new IllegalArgumentException("Profile limit reached.");
            d.execSQL("INSERT OR IGNORE INTO person(name,bot) VALUES(?,?)",new Object[]{n,bot?1:0});
            return num(d,"SELECT id FROM person WHERE name=? AND bot=?",n,bot?1:0);
        });
    }
    String name(long id){try(Cursor c=rows("SELECT name FROM person WHERE id=?",id)){return c.moveToFirst()?c.getString(0):"";}}
    boolean locked(long id){return num("SELECT pin IS NOT NULL FROM person WHERE id=?",id)!=0;}
    private static byte[] derive(String pin,byte[] salt){
        if(!pin.matches("[0-9]{4,8}"))throw new IllegalArgumentException("Use 4 to 8 digits.");
        PBEKeySpec s=new PBEKeySpec(pin.toCharArray(),salt,120000,256);
        try{return SecretKeyFactory.getInstance("PBKDF2WithHmacSHA256").generateSecret(s).getEncoded();}
        catch(java.security.GeneralSecurityException e){throw new IllegalStateException(e);}finally{s.clearPassword();}
    }
    void setPin(long id,String pin){
        byte[] salt=new byte[16];new SecureRandom().nextBytes(salt);byte[] hash=derive(pin,salt);
        getWritableDatabase().execSQL("UPDATE person SET salt=?,pin=? WHERE id=? AND bot=0 AND pin IS NULL",new Object[]{salt,hash,id});
    }
    boolean verify(long id,String pin,boolean remove){
        return tx(d->{try(Cursor c=query(d,"SELECT salt,pin,unlockAt FROM person WHERE id=? AND bot=0",id)){
            if(!c.moveToFirst()||c.isNull(1)||c.getLong(2)>System.currentTimeMillis())return false;
            if(!pin.matches("[0-9]{4,8}")||!MessageDigest.isEqual(c.getBlob(1),derive(pin,c.getBlob(0)))){
                d.execSQL("UPDATE person SET unlockAt=? WHERE id=?",new Object[]{System.currentTimeMillis()+2000,id});return false;
            }
            if(remove)d.execSQL("UPDATE person SET pin=NULL,salt=NULL,unlockAt=0 WHERE id=?",new Object[]{id});
            return true;
        }});
    }
    static class Result {
        final long id; final int kills,deaths,headshots,buys; int score,points;
        int healed,contactXp,newAwards,shots,bonus;
        long earnedXp;
        Integer rule,team;
        Long elapsedMs;
        // Matches match_report::combat_details: seven combat values, then
        // the acknowledged shot, headshot and wall purchase counts.
        static final int COMBAT_FIELDS=10;
        Integer dealt100,taken100,downs,revives,heals,healed100,wavesSurvived;
        void combat(int[] details,int seat){
            int start=seat*COMBAT_FIELDS;
            dealt100=details[start];taken100=details[start+1];
            downs=details[start+2];revives=details[start+3];heals=details[start+4];
            healed100=details[start+5];wavesSurvived=details[start+6];
            shots=details[start+7];
        }
        static Result bot(long id,int[] scores,int bot,int[] details,int seat){
            int at=bot*4,start=seat*COMBAT_FIELDS;
            return new Result(id,scores[at],scores[at+1],scores[at+2],scores[at+3],details[start+8],details[start+9]);
        }
        String outcome;
        final java.util.Map<String,Integer> gains=new java.util.HashMap<>();
        Result(long id,int kills,int deaths,int score,int points,int headshots,int buys){
            this.id=id;this.kills=kills;this.deaths=deaths;this.score=score;this.points=points;this.headshots=headshots;this.buys=buys;
        }
    }
    static int flags(int mode,Result r,int wave,boolean winner){
        return MainActivity.nativeAwards(mode,r.kills,r.headshots,r.buys,wave,winner);
    }
    static int awards(SQLiteDatabase d,long id,int flags){
        int fresh=0;
        for(int a=0;a<8;a++)if((flags&(1<<a))!=0){
            d.execSQL("INSERT OR IGNORE INTO award VALUES(?,?)",new Object[]{id,a});
            if(num(d,"SELECT changes()")==1)fresh|=1<<a;
        }
        return fresh;
    }
    int award(long id,int mask){return tx(d->awards(d,id,mask));}
    long recordActions(String match,long[] profiles,long sequence,String batch){
        return tx(d->{
            long seq=sequence;
            for(String line:batch.split("\n")){
                String[] a=line.split("\t",5);
                if(a.length!=5)throw new IllegalArgumentException("Incomplete match action.");
                int seat=Integer.parseInt(a[0]);
                if(seat<0||seat>=profiles.length||profiles[seat]==0)continue;
                long ms=Long.parseLong(a[1]);
                d.execSQL("INSERT OR IGNORE INTO run_action VALUES(?,?,?,?,?,?,?)",
                    new Object[]{match,profiles[seat],++seq,Long.parseLong(a[2]),ms,a[3],a[4]});
            }
            return seq;
        });
    }
    void finish(String match,int map,int mode,int wave,List<Result> participants,long winner){
        // A match crosses the weekly boundary as one unit, even if processing
        // the first player's rewards takes longer than a clock tick.
        long finishedAt=System.currentTimeMillis();
        tx(d->{for(Result r:participants){
            d.execSQL("INSERT OR IGNORE INTO run(id,p,map,mode,kills,deaths,score,balance,wave,ended,rule,team,outcome,headshots,buys) VALUES(?,?,?,?,?,?,?,?,?,?,?,?,?,?,?)",
                new Object[]{match,r.id,map,mode,r.kills,r.deaths,r.score,r.points,wave,finishedAt,r.rule,r.team,r.outcome,r.headshots,r.buys});
            if(num(d,"SELECT changes()")==0){
                r.earnedXp=num(d,"SELECT earned FROM run_detail WHERE id=? AND p=?",match,r.id);
                continue;
            }
            long earned=MainActivity.nativeEarnedXp(r.score,r.healed,r.contactXp);
            r.earnedXp=earned;
            d.execSQL("INSERT INTO run_detail(id,p,earned,elapsedMs,dealt100,taken100,downs,revives,heals,healed100,wavesSurvived) VALUES(?,?,?,?,?,?,?,?,?,?,?)",
                new Object[]{match,r.id,earned,r.elapsedMs,r.dealt100,r.taken100,r.downs,r.revives,r.heals,r.healed100,r.wavesSurvived});
            d.execSQL("UPDATE person SET xp=MIN(2147483647,xp+?),points=points+? WHERE id=?",new Object[]{earned,r.score,r.id});
            r.newAwards|=awards(d,r.id,flags(mode,r,wave,winner==r.id));
            for(java.util.Map.Entry<String,Integer> e:r.gains.entrySet())if(e.getValue()>0){
                d.execSQL("INSERT OR IGNORE INTO mastery VALUES(?,?,0)",new Object[]{r.id,e.getKey()});
                d.execSQL("UPDATE mastery SET xp=MIN(1000000000,xp+?) WHERE p=? AND skill=?",new Object[]{e.getValue(),r.id,e.getKey()});
            }
        }return null;});
    }
    void crew(long id){tx(d->{settle(d,System.currentTimeMillis());d.execSQL("UPDATE person SET crew=1 WHERE id=? AND bot=0",new Object[]{id});return null;});}
    void miner(long id,int kind){tx(d->{settle(d,System.currentTimeMillis());
        if(num(d,"SELECT crew FROM person WHERE id=?",id)==0)throw new IllegalArgumentException("Activate your farm crew first.");
        if(num(d,"SELECT points FROM person WHERE id=?",id)<COST[kind])throw new IllegalArgumentException("Not enough Score Points.");
        d.execSQL("UPDATE person SET points=points-? WHERE id=?",new Object[]{COST[kind],id});
        String key=UUID.randomUUID().toString();d.execSQL("INSERT INTO miner VALUES(?,?,?,?)",new Object[]{key,id,kind,POWER[kind]});
        d.execSQL("INSERT INTO ledger(p,what,units) VALUES(?,?,0)",new Object[]{id,"Bought "+MINERS[kind]+" "+key+" for "+COST[kind]+" points"});return null;});}
    static String gold(long units){return BigDecimal.valueOf(units,8).stripTrailingZeros().toPlainString();}
    long fee(int kind){return fee(getReadableDatabase(),kind);}
    static long fee(SQLiteDatabase d,int kind){
        return pricedFee(d,PRICE[kind]*UNIT);
    }
    void buyCard(long id,int kind){tx(d->{settle(d,System.currentTimeMillis());
        long serial=1, cost=PRICE[kind]*UNIT+fee(d,kind);
        // An imported collection can have gaps. Never reissue an occupied serial.
        try(Cursor c=query(d,"SELECT serial FROM card WHERE kind=? ORDER BY serial",kind)){
            while(c.moveToNext()&&c.getLong(0)==serial)serial++;
        }
        if(serial>SUPPLY[kind])throw new IllegalArgumentException("Sold out.");
        if(num(d,"SELECT gold FROM person WHERE id=?",id)<cost)throw new IllegalArgumentException("Not enough GOLD including fee.");
        d.execSQL("UPDATE person SET gold=gold-? WHERE id=?",new Object[]{cost,id});
        d.execSQL("UPDATE chain SET pool=pool+?",new Object[]{cost});
        d.execSQL("INSERT INTO card VALUES(?,?,?,0)",new Object[]{kind,serial,id});
        d.execSQL("INSERT INTO ledger(p,what,units) VALUES(?,?,?)",new Object[]{id,CARD[kind]+" #"+serial,-cost});
        return null;});}
    void equip(long id,int kind,long serial){tx(d->{
        if(num(d,"SELECT count(*) FROM listing WHERE asset=?",cardKey(kind,serial))>0)throw new IllegalArgumentException("Cancel the listing before equipping.");
        try(Cursor c=query(d,"SELECT equipped FROM card WHERE p=? AND kind=? AND serial=?",id,kind,serial)){
            if(!c.moveToFirst())throw new IllegalArgumentException("Not your card.");
            int on=c.getInt(0);d.execSQL("UPDATE card SET equipped=0 WHERE p=?",new Object[]{id});
            if(on==0)d.execSQL("UPDATE card SET equipped=1 WHERE p=? AND kind=? AND serial=?",new Object[]{id,kind,serial});
        }return null;});}
    int skin(long id){return (int)num("SELECT kind+1 FROM card WHERE p=? AND equipped=1",id);}
    static String cardKey(int kind,long serial){return "card:"+kind+":"+serial;}
    static long units(String amount){try{
        long n=new BigDecimal(amount.trim()).movePointRight(8).longValueExact();
        if(n<=0||n>CAP)throw new ArithmeticException();return n;
    }catch(ArithmeticException|NumberFormatException ex){throw new IllegalArgumentException("Enter a positive GOLD amount, up to eight decimal places.");}}
    private static void own(SQLiteDatabase d,long id,String key){
        long count;
        if(key.startsWith("card:")){
            String[] a=key.split(":");count=num(d,"SELECT count(*) FROM card WHERE p=? AND kind=? AND serial=?",id,a[1],a[2]);
        }else count=num(d,"SELECT count(*) FROM miner WHERE p=? AND id=?",id,key);
        if(count!=1)throw new IllegalArgumentException("You no longer own this item.");
    }
    void list(long id,String key,long price){tx(d->{
        if(price<=0||price>CAP)throw new IllegalArgumentException("Invalid price.");
        own(d,id,key);settle(d,System.currentTimeMillis());
        if(num(d,"SELECT count(*) FROM listing WHERE asset=?",key)!=0)throw new IllegalArgumentException("Already listed.");
        if(key.startsWith("card:")){String[] a=key.split(":");d.execSQL("UPDATE card SET equipped=0 WHERE p=? AND kind=? AND serial=?",new Object[]{id,a[1],a[2]});}
        d.execSQL("INSERT INTO listing(p,asset,price) VALUES(?,?,?)",new Object[]{id,key,price});
        d.execSQL("INSERT INTO ledger(p,what,units) VALUES(?,?,0)",new Object[]{id,"Listed "+key+" at "+gold(price)+" GOLD"});return null;
    });}
    void cancel(long id,long lot){tx(d->{settle(d,System.currentTimeMillis());d.execSQL("DELETE FROM listing WHERE p=? AND id=?",new Object[]{id,lot});return null;});}
    static long pricedFee(SQLiteDatabase d,long price){return MainActivity.nativeEconomy(2,num(d,"SELECT minted FROM chain"),price,0); }
    private static void moveAsset(SQLiteDatabase d,long from,long to,String key){
        own(d,from,key);if(key.startsWith("card:")){
            String[] a=key.split(":");d.execSQL("UPDATE card SET p=?,equipped=0 WHERE p=? AND kind=? AND serial=?",new Object[]{to,from,a[1],a[2]});
        }else d.execSQL("UPDATE miner SET p=? WHERE id=? AND p=?",new Object[]{to,key,from});
    }
    private static void transfer(SQLiteDatabase d,long from,long to,long price,long fee,String reason){
        if(from==to || num(d,"SELECT count(*) FROM person WHERE id=?",to)!=1)throw new IllegalArgumentException("Choose another profile.");
        if(num(d,"SELECT gold FROM person WHERE id=?",from)<price+fee)throw new IllegalArgumentException("Not enough GOLD including fee.");
        d.execSQL("UPDATE person SET gold=gold-? WHERE id=?",new Object[]{price+fee,from});
        d.execSQL("UPDATE person SET gold=gold+? WHERE id=?",new Object[]{price,to});
        d.execSQL("UPDATE chain SET pool=pool+?",new Object[]{fee});
        d.execSQL("INSERT INTO ledger(p,what,units) VALUES(?,?,?),(?,?,?)",new Object[]{from,reason+" to #"+to+" incl fee",-(price+fee),to,reason+" from #"+from,price});
    }
    void purchase(long buyer,long lot){tx(d->{settle(d,System.currentTimeMillis());
        try(Cursor c=query(d,"SELECT p,asset,price FROM listing WHERE id=?",lot)){
            if(!c.moveToFirst())throw new IllegalArgumentException("Listing no longer available.");
            long seller=c.getLong(0),price=c.getLong(2);String key=c.getString(1);
            transfer(d,buyer,seller,price,key.startsWith("card:")?pricedFee(d,price):0,"Market "+key);
            moveAsset(d,seller,buyer,key);d.execSQL("DELETE FROM listing WHERE id=?",new Object[]{lot});
        }return null;
    });}
    static long sendFee(long amount){return MainActivity.nativeEconomy(3,amount,0,0); }
    void send(long id,long recipient,long amount,String key){tx(d->{
        settle(d,System.currentTimeMillis());
        if(key==null){
            if(amount<=0||amount>CAP)throw new IllegalArgumentException("Invalid amount.");
            transfer(d,id,recipient,amount,sendFee(amount),"GOLD");
        }else{
            if(num(d,"SELECT count(*) FROM listing WHERE asset=?",key)!=0)throw new IllegalArgumentException("Cancel the listing first.");
            transfer(d,id,recipient,0,key.startsWith("card:")?fee(d,Integer.parseInt(key.split(":")[1])):0,"Gift "+key);
            moveAsset(d,id,recipient,key);
        }
        return null;
    });}
    void settle(long now){tx(d->{settle(d,now);return null;});}
    private static void settle(SQLiteDatabase d,long now){
        long height,last,minted,pool;
        try(Cursor c=query(d,"SELECT height,last,minted,pool FROM chain")){c.moveToFirst();height=c.getLong(0);last=c.getLong(1);minted=c.getLong(2);pool=c.getLong(3);}
        if(now<=last)return;
        List<long[]> crew=new ArrayList<>();
        try(Cursor c=query(d,"SELECT p,sum(power) FROM miner JOIN person ON person.id=miner.p WHERE crew=1 AND NOT EXISTS(SELECT 1 FROM listing WHERE asset=miner.id) GROUP BY p ORDER BY name COLLATE NOCASE,p")){
            while(c.moveToNext())crew.add(new long[]{c.getLong(0),c.getLong(1)});
        }
        // Resolve elapsed time against the crew *before* this transaction.
        long end=MainActivity.nativeEconomy(5,last,now,crew.isEmpty()?0:1);
        if(end<last||BLOCK<=0)throw new IllegalStateException("Invalid mining clock. No balances changed.");
        if(crew.isEmpty()){d.execSQL("UPDATE chain SET last=?",new Object[]{end});return;}
        long due=(end-last)/BLOCK;
        if(due==0)return;
        // Rust groups identical payouts, with residual ties in SQL roster order.
        long[] shares=new long[crew.size()+2];
        while(due>0){
            for(int i=0;i<crew.size();i++)shares[i+2]=crew.get(i)[1];
            if(!MainActivity.nativeDistribute(height,minted,pool,due,shares))
                throw new IllegalStateException("Invalid mining state. No balances changed.");
            long blocks=shares[0];
            for(int i=0;i<crew.size();i++)if(shares[i+2]>0){
                long[] who=crew.get(i);
                long credit=shares[i+2];
                d.execSQL("UPDATE person SET gold=gold+? WHERE id=?",new Object[]{credit,who[0]});
                d.execSQL("INSERT INTO ledger(p,what,units,firstBlock,blocks) VALUES(?,'Mining',?,?,?)",new Object[]{who[0],credit,height+1,blocks});
                awards(d,who[0],128);
            }
            minted+=shares[1];pool=0;last+=blocks*BLOCK;height+=blocks;due-=blocks;
        }
        d.execSQL("UPDATE chain SET height=?,last=?,minted=?,pool=?",new Object[]{height,last,minted,pool});
        if(num(d,"SELECT coalesce(sum(gold),0) FROM person")+pool!=minted)throw new IllegalStateException("Wallet conservation check failed.");
    }
}
