package com.melodiumhouse.deathhandlite;

import android.content.res.AssetFileDescriptor;
import android.content.res.AssetManager;
import android.media.AudioAttributes;
import android.media.MediaPlayer;
import android.media.SoundPool;
import android.os.Handler;
import android.os.HandlerThread;
import android.os.SystemClock;
import android.util.Log;
import java.io.IOException;
import java.util.*;

/** Index once; resolve variants, open assets and manage decoded samples off the render thread. */
final class GameSounds {
    private final Map<String,List<String>> bank=new HashMap<>();
    private final LinkedHashMap<String,Sample> cache=new LinkedHashMap<>(64,.75f,true);
    private final Map<Integer,Sample> loading=new HashMap<>();
    private final Set<MediaPlayer> streams=new HashSet<>();
    private final Random rng=new Random();
    private final HandlerThread thread=new HandlerThread("Lite audio");
    private final Handler work;
    private final AssetManager assets;
    private final AudioAttributes attrs=new AudioAttributes.Builder().setUsage(AudioAttributes.USAGE_GAME)
            .setContentType(AudioAttributes.CONTENT_TYPE_SONIFICATION).build();
    private SoundPool pool;
    private final PlaybackHealth health=new PlaybackHealth();
    // Only the sound worker records results. A full pool during a short
    // burst is normal; do not tear it down for one dropped voice.
    static final class PlaybackHealth {
        private long since, cooldown;
        private int failures;
        boolean failed(long now){
            if(failures++==0)since=now;
            if(failures<4||now-since<750||now<cooldown)return false;
            cooldown=now+5000;failures=0;return true;
        }
        void success(){failures=0;}
    }
    private volatile boolean paused,closed;
    private static final class Sample { int id; boolean ready; float gain; long until,started; }
    GameSounds(AssetManager assets) throws IOException {
        this.assets=assets;
        index("sound",false);index("sound/_generated",true);
        thread.start();work=new Handler(thread.getLooper());
        pool=newPool();
        work.post(()->{for(String k:new String[]{"hit","headshot","kill","pistol","reload","playerhit","zombie_growl"})
            for(String f:bank.getOrDefault(k,Collections.emptyList()))sample(f,0);});
    }
    private SoundPool newPool(){
        SoundPool next=new SoundPool.Builder().setMaxStreams(12).setAudioAttributes(attrs).build();
        next.setOnLoadCompleteListener((p,id,status)->work.post(()->{
            // Sample IDs can be reused by a replacement pool.
            if(p!=pool||closed)return;
            Sample s=loading.remove(id);if(s==null)return;
            s.ready=status==0;
            if(!s.ready){cache.values().remove(s);p.unload(id);Log.w("DeathHandLite","Audio decode failed: "+id);return;}
            if(!paused&&s.until>=SystemClock.uptimeMillis())playReady(s,s.gain);
        }));
        return next;
    }
    private void playReady(Sample s,float gain){
        if(pool.play(s.id,gain,gain,1,0,1)!=0)health.success();
        else rejected();
    }
    private void rejected(){
        if(closed||paused||!health.failed(SystemClock.uptimeMillis()))return;
        SoundPool previous=pool;
        try{pool=newPool();}
        catch(RuntimeException e){Log.w("DeathHandLite","Audio recovery deferred",e);return;}
        loading.clear();cache.clear();
        previous.release();
        Log.w("DeathHandLite","Recreated game effects after sustained playback failures");
    }
    private void index(String dir,boolean fallback)throws IOException{
        for(String f:assets.list(dir)){
            int i=f.lastIndexOf('.');if(i<=0||!f.substring(i).matches("\\.(mp3|wav|ogg)"))continue;
            String key=f.substring(0,i), base=key.replaceFirst("_[0-9]{2}$","");
            if(fallback&&bank.containsKey(base))continue;
            String path=dir+"/"+f;
            bank.computeIfAbsent(base,k->new ArrayList<>()).add(path);
            if(!key.equals(base))bank.computeIfAbsent(key,k->new ArrayList<>()).add(path);
        }
    }
    private void sample(String path,float gain){
        Sample s=cache.get(path);
        if(s!=null&&!s.ready&&SystemClock.uptimeMillis()-s.started>5000){
            cache.remove(path);loading.remove(s.id);pool.unload(s.id);s=null;
        }
        if(s==null){
            try(AssetFileDescriptor fd=assets.openFd(path)){
                if(cache.size()>=48){
                    Iterator<Sample> it=cache.values().iterator();Sample old=it.next();it.remove();
                    loading.remove(old.id);pool.unload(old.id);
                }
                s=new Sample();s.started=SystemClock.uptimeMillis();s.id=pool.load(fd,1);if(s.id==0){rejected();return;}
                cache.put(path,s);loading.put(s.id,s);
            }catch(IOException e){Log.w("DeathHandLite",path,e);return;}
        }
        if(gain<=0)return;
        if(s.ready)playReady(s,gain);
        else{s.gain=gain;s.until=SystemClock.uptimeMillis()+500;}
    }
    private void stream(String path,float gain){
        if(streams.size()>=2)return;
        MediaPlayer m=new MediaPlayer();
        try(AssetFileDescriptor fd=assets.openFd(path)){
            m.setAudioAttributes(attrs);m.setDataSource(fd.getFileDescriptor(),fd.getStartOffset(),fd.getLength());
            m.setVolume(gain,gain);streams.add(m);
            m.setOnPreparedListener(p->{if(!paused&&!closed)p.start();else finish(p);});
            m.setOnCompletionListener(this::finish);
            m.setOnErrorListener((p,a,b)->{finish(p);return true;});m.prepareAsync();
        }catch(IOException|RuntimeException e){streams.remove(m);m.release();Log.w("DeathHandLite",path,e);}
    }
    private void finish(MediaPlayer m){if(streams.remove(m))m.release();}
    private void one(String k,float g){List<String> choices=bank.get(k);if(choices==null||g<=0)return;
        String path=choices.get(rng.nextInt(choices.size()));
        if(k.contains("loop")||k.contains("roomtone")||k.contains("ambience"))stream(path,g);
        else sample(path,g);}
    void playFrame(String[] names,int[] status,int offset,float master,float effects,float voice){
        if(closed||paused||master<=0)return;
        // The GL thread reuses status immediately. Copy only the emitted words,
        // then resolve and play the whole batch in order on the sound worker.
        int[] events=Arrays.copyOfRange(status,offset+1,offset+1+status[offset]);
        work.post(()->{
            if(closed||paused)return;
            for(int word:events){
                String key=names[word&65535];
                one(key,master*(key.startsWith("voice_")?voice:effects)*(word>>>16)/1000f);
            }
        });
    }
    void play(String key,float gain){
        if(closed||paused||gain<=0)return;
        work.post(()->{if(!closed&&!paused)one(key,gain);});
    }
    void autoPause(){paused=true;work.post(()->{pool.autoPause();for(MediaPlayer m:new ArrayList<>(streams))finish(m);});}
    void autoResume(){paused=false;work.post(()->{health.success();pool.autoResume();});}
    void release(){closed=true;work.post(()->{for(MediaPlayer m:new ArrayList<>(streams))finish(m);pool.release();thread.quitSafely();});}
}
