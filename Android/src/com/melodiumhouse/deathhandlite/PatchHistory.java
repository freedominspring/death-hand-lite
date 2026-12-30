package com.melodiumhouse.deathhandlite;

import android.app.Dialog;
import android.content.Context;
import android.graphics.Typeface;
import android.hardware.input.InputManager;
import android.view.Gravity;
import android.view.InputDevice;
import android.view.KeyEvent;
import android.view.MotionEvent;
import android.view.View;
import android.widget.Button;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.TextView;
import java.io.BufferedReader;
import java.io.IOException;
import java.io.InputStreamReader;
import java.nio.charset.StandardCharsets;
import java.util.ArrayList;

/** One local timeline, with no dependency on an active career or match. */
final class PatchHistory extends Dialog implements InputManager.InputDeviceListener {
    private static final int MINT=0xff76e8c7, TEXT=0xffeff2f4, HEADER=0xff171b1e;
    private final float scale;
    private final ScrollView scroll;
    private final LinearLayout content;
    private final TextView counter;
    private final ArrayList<View> entries=new ArrayList<>();
    private final PadRepeat repeat=new PadRepeat(this::navigate);
    private int current=-1;

    PatchHistory(Context context,float scale){
        super(context,android.R.style.Theme_Material_NoActionBar);
        this.scale=scale;
        setTitle("What's New");
        LinearLayout root=stack(true), top=stack(false), bottom=stack(false);
        root.setBackgroundColor(0xff101315);
        top.setBackgroundColor(HEADER);
        top.setPadding(dp(20),0,dp(20),0);
        top.addView(label("What's New",20,TEXT,true),new LinearLayout.LayoutParams(0,-2,1));
        counter=label("",14,MINT,true);
        top.addView(counter);
        root.addView(top,new LinearLayout.LayoutParams(-1,dp(48)));
        scroll=new ScrollView(context);
        scroll.setScrollbarFadingEnabled(false);
        content=stack(true);
        content.setPadding(dp(20),0,dp(24),dp(14));
        scroll.addView(content);
        root.addView(scroll,new LinearLayout.LayoutParams(-1,0,1));
        read();
        scroll.setOnScrollChangeListener((v,x,y,ox,oy)->updateCounter());
        scroll.addOnLayoutChangeListener((v,l,t,r,b,ol,ot,or,ob)->updateCounter());
        bottom.setBackgroundColor(HEADER);
        action(bottom,"Back",this::dismiss);
        action(bottom,"Newer",()->jump(-1));
        action(bottom,"Older",()->jump(1));
        root.addView(bottom,new LinearLayout.LayoutParams(-1,dp(50)));
        setContentView(root);
    }

    private int dp(int value){return Math.round(value*getContext().getResources().getDisplayMetrics().density);}
    private LinearLayout stack(boolean vertical){
        LinearLayout row=new LinearLayout(getContext());
        row.setOrientation(vertical?LinearLayout.VERTICAL:LinearLayout.HORIZONTAL);
        row.setGravity(Gravity.CENTER_VERTICAL);
        return row;
    }
    private TextView label(String s,int size,int color,boolean bold){
        TextView v=new TextView(getContext());
        v.setText(s);v.setTextColor(color);v.setTextSize(size*scale);
        if(bold)v.setTypeface(Typeface.DEFAULT,Typeface.BOLD);
        return v;
    }
    private void action(LinearLayout row,String title,Runnable click){
        Button b=new Button(getContext());
        b.setText(title);b.setTextColor(MINT);b.setAllCaps(false);
        b.setTextSize(15*scale);b.setBackgroundResource(android.R.drawable.list_selector_background);
        b.setOnClickListener(v->click.run());
        row.addView(b,new LinearLayout.LayoutParams(0,-1,1));
    }
    private void paragraph(StringBuilder text){
        if(text.length()==0)return;
        TextView body=label(text.toString(),15,TEXT,false);
        body.setLineSpacing(dp(2),1);
        body.setPadding(0,0,0,dp(14));
        body.setBreakStrategy(android.text.Layout.BREAK_STRATEGY_SIMPLE);
        content.addView(body);
        text.setLength(0);
    }
    private void read(){
        try(BufferedReader r=new BufferedReader(new InputStreamReader(
                getContext().getAssets().open("PATCH_NOTES.md"),StandardCharsets.UTF_8))){
            StringBuilder body=new StringBuilder();
            String line;
            while((line=r.readLine())!=null){
                line=line.trim();
                if(line.startsWith("# ")){
                    paragraph(body);
                    View bar=new View(getContext());
                    bar.setBackgroundColor(MINT);
                    content.addView(bar,new LinearLayout.LayoutParams(dp(46),dp(2)));
                    entries.add(bar);
                    TextView heading=label(line.substring(2),17,0xffeac278,true);
                    heading.setPadding(0,dp(10),0,dp(10));content.addView(heading);
                }else if(line.isEmpty()){
                    if(body.length()!=0 && body.charAt(body.length()-1)!='\n')body.append("\n\n");
                }else{
                    boolean bullet=line.startsWith("- ");
                    if(body.length()!=0 && body.charAt(body.length()-1)!='\n')body.append(bullet?"\n\n":" ");
                    body.append(bullet?"\u2022  "+line.substring(2):line);
                }
            }
            paragraph(body);
        }catch(IOException e){
            content.addView(label("Could not read the bundled release notes.",16,TEXT,false));
        }
    }
    private void updateCounter(){
        if(entries.isEmpty())return;
        int i=0;
        while(i+1<entries.size() && entries.get(i+1).getTop()<=scroll.getScrollY())i++;
        if(!scroll.canScrollVertically(1) && scroll.getScrollY()>0)i=entries.size()-1;
        if(i==current)return;
        current=i;
        counter.setText("Entry "+(i+1)+" of "+entries.size());
    }
    private void jump(int step){
        if(entries.isEmpty())return;
        int at=Math.max(0,Math.min(entries.size()-1,current+step));
        scroll.scrollTo(0,entries.get(at).getTop());
    }
    private void navigate(int code){
        switch(code){
            case KeyEvent.KEYCODE_DPAD_UP,KeyEvent.KEYCODE_W -> scroll.scrollBy(0,-dp(52));
            case KeyEvent.KEYCODE_DPAD_DOWN,KeyEvent.KEYCODE_S -> scroll.scrollBy(0,dp(52));
            case KeyEvent.KEYCODE_PAGE_UP -> scroll.scrollBy(0,-Math.max(dp(52),scroll.getHeight()-dp(40)));
            case KeyEvent.KEYCODE_PAGE_DOWN,KeyEvent.KEYCODE_SPACE -> scroll.scrollBy(0,Math.max(dp(52),scroll.getHeight()-dp(40)));
            case KeyEvent.KEYCODE_DPAD_LEFT,KeyEvent.KEYCODE_BUTTON_L1,KeyEvent.KEYCODE_Q -> jump(-1);
            case KeyEvent.KEYCODE_DPAD_RIGHT,KeyEvent.KEYCODE_BUTTON_R1,KeyEvent.KEYCODE_E -> jump(1);
            case KeyEvent.KEYCODE_MOVE_HOME -> scroll.scrollTo(0,0);
            case KeyEvent.KEYCODE_MOVE_END -> scroll.scrollTo(0,content.getHeight());
        }
    }
    @Override public boolean dispatchKeyEvent(KeyEvent event){
        int code=event.getKeyCode();
        if(code==KeyEvent.KEYCODE_BUTTON_B || code==KeyEvent.KEYCODE_ESCAPE || code==KeyEvent.KEYCODE_BACK){
            if(event.getAction()==KeyEvent.ACTION_UP && !event.isCanceled())dismiss();
            return true;
        }
        if(code==KeyEvent.KEYCODE_BUTTON_A || code==KeyEvent.KEYCODE_ENTER || code==KeyEvent.KEYCODE_DPAD_CENTER)return true;
        if((code>=19&&code<=22)||code==KeyEvent.KEYCODE_BUTTON_L1||code==KeyEvent.KEYCODE_BUTTON_R1||
           code==KeyEvent.KEYCODE_MOVE_HOME||code==KeyEvent.KEYCODE_MOVE_END||
           code==KeyEvent.KEYCODE_PAGE_DOWN||code==KeyEvent.KEYCODE_PAGE_UP||code==KeyEvent.KEYCODE_SPACE||
           code==KeyEvent.KEYCODE_W||code==KeyEvent.KEYCODE_S||code==KeyEvent.KEYCODE_Q||code==KeyEvent.KEYCODE_E){
            if(event.getAction()==KeyEvent.ACTION_DOWN)navigate(code);
            return true;
        }
        return super.dispatchKeyEvent(event);
    }
    @Override public boolean dispatchGenericMotionEvent(MotionEvent e){
        if(!e.isFromSource(InputDevice.SOURCE_JOYSTICK))return super.dispatchGenericMotionEvent(e);
        int key=PadDialog.direction(e);
        float y=e.getAxisValue(PadLayout.lookAxis(e,true));
        if(key==0&&Math.abs(y)>.4f)key=y>0?KeyEvent.KEYCODE_DPAD_DOWN:KeyEvent.KEYCODE_DPAD_UP;
        repeat.sample(e.getDeviceId(),key);
        return true;
    }
    @Override protected void onStart(){
        super.onStart();
        getWindow().setLayout(-1,-1);
        getContext().getSystemService(InputManager.class).registerInputDeviceListener(this,null);
    }
    @Override protected void onStop(){
        repeat.stop();
        getContext().getSystemService(InputManager.class).unregisterInputDeviceListener(this);
        super.onStop();
    }
    @Override public void onWindowFocusChanged(boolean focused){
        super.onWindowFocusChanged(focused);
        if(!focused)repeat.stop();
    }
    public void onInputDeviceAdded(int id){}
    public void onInputDeviceChanged(int id){}
    public void onInputDeviceRemoved(int id){repeat.releaseDevice(id);}
}
