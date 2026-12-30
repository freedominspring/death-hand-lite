package com.melodiumhouse.deathhandlite;

import android.view.KeyEvent;

/** A dialog may receive the release of the key that opened it in another window. */
final class PauseKeyPress {
    private int key = KeyEvent.KEYCODE_UNKNOWN, device;
    private long down = -1;
    void clear(){down=-1;}

    boolean released(KeyEvent event) {
        if (event.getAction() == KeyEvent.ACTION_DOWN && event.getRepeatCount() == 0) {
            key = event.getKeyCode();
            device = event.getDeviceId();
            down = event.getDownTime();
        } else if (event.getAction() == KeyEvent.ACTION_UP && down >= 0
                && key == event.getKeyCode() && device == event.getDeviceId()
                && down == event.getDownTime()) {
            down = -1;
            return !event.isCanceled();
        }
        return false;
    }
}
