/// The Android shell feeds this the detected controller count at launch, on
/// hotplug and on resume. It decides visibility, not gameplay routing.
#[derive(Debug, Default)]
pub struct TouchOverlay {
    controllers: usize,
    shown: bool,
}

impl TouchOverlay {
    pub fn refresh_controllers(&mut self, count: usize) {
        if self.controllers == 0 && count > 0 {
            self.shown = false;
        }
        self.controllers = count;
    }

    pub fn visible(&self) -> bool {
        self.controllers == 0 || self.shown
    }

    pub fn toggle_available(&self) -> bool {
        self.controllers > 0
    }

    pub fn toggle(&mut self) {
        if self.toggle_available() {
            self.shown = !self.shown;
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn connect_resume_manual_override_disconnect_and_reconnect() {
        let mut touch = TouchOverlay::default();
        assert!(touch.visible());
        assert!(!touch.toggle_available());
        touch.toggle();
        assert!(touch.visible());

        touch.refresh_controllers(1);
        assert!(!touch.visible());
        assert!(touch.toggle_available());
        touch.toggle();
        assert!(touch.visible());
        touch.refresh_controllers(1); // Resume with the same device.
        touch.refresh_controllers(2); // A second player joins.
        touch.refresh_controllers(1);
        assert!(touch.visible());
        touch.toggle();
        assert!(!touch.visible());
        touch.refresh_controllers(0);
        assert!(touch.visible());
        assert!(!touch.toggle_available());
        touch.refresh_controllers(1);
        assert!(!touch.visible());
        assert!(touch.toggle_available());
    }
}
