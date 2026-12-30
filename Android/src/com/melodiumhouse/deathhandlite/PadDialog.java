package com.melodiumhouse.deathhandlite;

import android.app.AlertDialog;
import android.content.Context;
import android.view.InputDevice;
import android.view.KeyEvent;
import android.view.MotionEvent;
import android.view.Window;
import android.view.View;
import android.view.ViewGroup;
import android.widget.ListView;
import android.widget.ScrollView;
import android.widget.Button;
import java.lang.reflect.InvocationTargetException;
import java.lang.reflect.Proxy;

/** Android dialogs own a separate window, so activity gamepad handlers never see their events. */
final class PadDialog extends AlertDialog.Builder {
    PadDialog(Context context){super(context);}
    static int direction(MotionEvent e){
        return direction(e,-1);
    }
    private static float axis(MotionEvent e,int axis,int sample){
        return sample<0?e.getAxisValue(axis):e.getHistoricalAxisValue(axis,sample);
    }
    private static int direction(MotionEvent e,int sample){
        float x=axis(e,MotionEvent.AXIS_HAT_X,sample), y=axis(e,MotionEvent.AXIS_HAT_Y,sample);
        if(Math.max(Math.abs(x),Math.abs(y))<0.3f){x=axis(e,MotionEvent.AXIS_X,sample);y=axis(e,MotionEvent.AXIS_Y,sample);}
        if(Math.max(Math.abs(x),Math.abs(y))<0.55f)return 0;
        return Math.abs(x)>Math.abs(y)?(x>0?22:21):(y>0?20:19);
    }
    private static boolean move(AlertDialog dialog,int key){
        int dir=switch(key){case 19->View.FOCUS_UP;case 20->View.FOCUS_DOWN;case 21->View.FOCUS_LEFT;case 22->View.FOCUS_RIGHT;default->0;};
        if(dir==0)return false;
        ViewGroup root=(ViewGroup)dialog.getWindow().getDecorView();
        View current=dialog.getCurrentFocus();ListView list=dialog.getListView();
        if(list!=null && (current==null||current==list||current instanceof android.widget.CheckedTextView)
            && (key==19||key==20) && list.getCount()>0){
            int idx=list.getSelectedItemPosition();
            int next=idx<0?(key==20?0:list.getCount()-1):idx+(key==20?1:-1);
            if(next>=0 && next<list.getCount()){
                list.setFocusableInTouchMode(true);list.requestFocusFromTouch();list.setSelection(next);return true;
            }
        }
        if(current==null){
            if(list!=null&&list.getCount()>0){list.setFocusableInTouchMode(true);list.requestFocusFromTouch();list.setSelection(0);return true;}
            current=dialog.getButton(AlertDialog.BUTTON_POSITIVE);
        }
        int explicit=current==null?View.NO_ID:switch(key){case 19->current.getNextFocusUpId();case 20->current.getNextFocusDownId();case 21->current.getNextFocusLeftId();default->current.getNextFocusRightId();};
        View next=explicit!=View.NO_ID?root.findViewById(explicit):android.view.FocusFinder.getInstance().findNextFocus(root,current,dir);
        if(next==null)return false;
        next.setFocusableInTouchMode(true);return next.requestFocusFromTouch();
    }
    // The list is controlled by focus; only scroll reading/form content with the right stick.
    private static ScrollView readable(View v){
        if(v.getVisibility()!=View.VISIBLE)return null;
        if(v instanceof ScrollView s && (s.canScrollVertically(1)||s.canScrollVertically(-1)))return s;
        if(v instanceof ViewGroup g)for(int i=0;i<g.getChildCount();i++){
            ScrollView s=readable(g.getChildAt(i));if(s!=null)return s;
        }
        return null;
    }
    @Override public AlertDialog create(){
        AlertDialog dialog=super.create();
        Window window=dialog.getWindow();
        Window.Callback original=window.getCallback();
        PauseKeyPress confirm=new PauseKeyPress();
        PadRepeat repeat=new PadRepeat(key->{if(dialog.isShowing()&&window.getDecorView().hasWindowFocus())move(dialog,key);});
        PadRepeat reading=new PadRepeat(dir->{
            if(!dialog.isShowing()||!window.getDecorView().hasWindowFocus())return;
            ScrollView s=readable(window.getDecorView());
            if(s!=null)s.scrollBy(0,dir*Math.round(58*s.getResources().getDisplayMetrics().density));
        });
        android.hardware.input.InputManager inputs=(android.hardware.input.InputManager)getContext().getSystemService(Context.INPUT_SERVICE);
        android.hardware.input.InputManager.InputDeviceListener devices=new android.hardware.input.InputManager.InputDeviceListener(){
            public void onInputDeviceAdded(int id){}
            public void onInputDeviceChanged(int id){}
            public void onInputDeviceRemoved(int id){repeat.releaseDevice(id);reading.releaseDevice(id);}
        };
        window.getDecorView().addOnAttachStateChangeListener(new View.OnAttachStateChangeListener(){
            public void onViewAttachedToWindow(View v){if(inputs!=null)inputs.registerInputDeviceListener(devices,null);}
            public void onViewDetachedFromWindow(View v){repeat.stop();reading.stop();if(inputs!=null)inputs.unregisterInputDeviceListener(devices);}
        });
        window.setCallback((Window.Callback)Proxy.newProxyInstance(PadDialog.class.getClassLoader(),new Class<?>[]{Window.Callback.class},(proxy,method,args)->{
            if(method.getName().equals("dispatchGenericMotionEvent")){
                MotionEvent e=(MotionEvent)args[0];
                if(e.isFromSource(InputDevice.SOURCE_JOYSTICK)){
                    int vertical=PadLayout.lookAxis(e,true);
                    for(int i=0;i<=e.getHistorySize();i++){
                        int sample=i<e.getHistorySize()?i:-1,key=direction(e,sample);
                        repeat.sample(e.getDeviceId(),key);
                        float y=axis(e,vertical,sample);
                        reading.sample(e.getDeviceId(),Math.abs(y)>.35f?(y>0?1:-1):0);
                    }
                    return true;
                }
            }else if(method.getName().equals("onWindowFocusChanged")&&Boolean.FALSE.equals(args[0])){
                repeat.stop();reading.stop();confirm.clear();
            }else if(method.getName().equals("dispatchKeyEvent")){
                KeyEvent e=(KeyEvent)args[0];int key=e.getKeyCode();
                if(key>=19 && key<=22 && (e.isFromSource(InputDevice.SOURCE_GAMEPAD)||e.isFromSource(InputDevice.SOURCE_DPAD))){
                    if(e.getAction()==KeyEvent.ACTION_DOWN)move(dialog,key);return true;
                }
                if(key==KeyEvent.KEYCODE_BUTTON_A || key==KeyEvent.KEYCODE_BUTTON_B){
                    if(key==KeyEvent.KEYCODE_BUTTON_A){
                        if(!confirm.released(e))return true;
                        View focus=dialog.getCurrentFocus();ListView list=dialog.getListView();
                        if(focus instanceof Button){focus.performClick();return true;}
                        if(list!=null && (focus==list||focus==null||focus instanceof android.widget.CheckedTextView) && list.getCount()>0){
                            int idx=Math.max(0,list.getSelectedItemPosition());
                            list.performItemClick(list.getChildAt(idx-list.getFirstVisiblePosition()),idx,list.getItemIdAtPosition(idx));
                            return true;
                        }
                        if(focus!=null&&focus.performClick())return true;
                        Button accept=dialog.getButton(AlertDialog.BUTTON_POSITIVE);
                        if(accept!=null&&accept.isShown())accept.performClick();
                        return true;
                    }
                    return original.dispatchKeyEvent(new KeyEvent(e.getDownTime(),e.getEventTime(),e.getAction(),
                        key==KeyEvent.KEYCODE_BUTTON_A?KeyEvent.KEYCODE_DPAD_CENTER:KeyEvent.KEYCODE_BACK,e.getRepeatCount()));
                }
            }
            try{return method.invoke(original,args);}catch(InvocationTargetException ex){throw ex.getCause();}
        }));
        return dialog;
    }
}
