//! A highlighted map is only a preview. Commit through the normal map-change
//! path so split seats and each mode's saved class keep their usual semantics.
use super::*;
use death_hand_lite_shell::minimap::Layout;
use operations::MAP_NAMES;

const LIST: f32 = 358.;
const TOP: f32 = 80.;
const STEP: f32 = 39.;

impl Options {
    pub(super) fn map_count(&self) -> usize {
        if self.rule < 2 { 2 } else { MAPS.len() }
    }
}

impl Lobby<'_> {
    pub(super) fn open_maps(&mut self) {
        if let Some(index) = self.rows().iter().position(|&r| r == Row::Map) {
            self.row = index;
            self.scroll = None;
            self.map_picker = Some(Picker {
                row: self.options.map,
                count: self.options.map_count(),
            });
        }
    }

    pub(super) fn verify_maps(&mut self, events: &ActiveEventLoop) -> Result<(),String> {
        let active = self.options.map;
        let before = (self.options.kits, self.options.owners, self.options.maps());
        self.pad_hints = true;
        self.row = self.rows().iter().position(|&r| r == Row::Map).unwrap();
        self.dispatch_menu(XINPUT_GAMEPAD_A,events);
        self.nav(KeyCode::Home,events);
        for i in 0..MAPS.len() {
            if self.map_picker.as_ref().map(|p| p.preview(active)) != Some(i) {
                return Err(format!("Wrong map in picker at {i}"));
            }
            self.paint()?;
            self.dispatch_menu(XINPUT_GAMEPAD_DPAD_DOWN,events);
        }
        self.dispatch_menu(XINPUT_GAMEPAD_B,events);
        if self.modal() || self.current()!=Row::Map
            || before != (self.options.kits, self.options.owners, self.options.maps()) {
            return Err("Preview changed map, seats or loadout".into());
        }
        self.dispatch_menu(XINPUT_GAMEPAD_A,events);
        self.dispatch_menu(XINPUT_GAMEPAD_DPAD_LEFT,events);
        self.dispatch_menu(XINPUT_GAMEPAD_A,events);
        if self.modal() || self.options.map != active-1 {
            return Err("Controller did not equip highlighted map".into());
        }
        self.pad_hints = false;
        let (x,y,k) = self.layout();
        let size = self.screen.as_ref().unwrap().window.inner_size();
        self.pointer = display::fixture_click(size, x+650.*k, y+230.*k)?;
        if !self.click_chrome(events) || self.map_picker.is_none() {
            return Err("Floor plan did not open map list".into());
        }
        self.nav(KeyCode::End,events);
        self.nav(KeyCode::NumpadEnter,events);
        if self.modal() || self.options.map != active || self.options.kits != before.0 {
            return Err("Keyboard did not restore map and kits".into());
        }
        println!("All nine map floor plans, cancel, equip and return verified");
        Ok(())
    }
}

// Compare the actual GL back buffer, before swapping, to the authored cells.
// This catches substituted art, inverted axes and stale previews of a different map.
pub(super) fn verify_pixels(root: &Path, id: usize, frame: &[u8], size: PhysicalSize<u32>) -> Result<(), String> {
    let bytes = std::fs::read(root.join(MAPS[id]).join("scene.dhs")).map_err(|e| e.to_string())?;
    let scene = death_hand_lite_shell::Scene::decode(&bytes).map_err(|e| e.to_string())?;
    let (x,y,k) = layout(size);
    let scale = k * (498./scene.width as f32).min(358./scene.height as f32);
    if scale < 1. { return Err("Map fixture window too small".into()); }
    for (i,cell) in scene.cells.iter().enumerate() {
        let dx = (i % scene.width) as f32 + 0.5 - scene.width as f32*0.5;
        let dy = (i / scene.width) as f32 + 0.5 - scene.height as f32*0.5;
        let px = (x+649.*k+dx*scale) as usize;
        let py = (y+273.*k+dy*scale) as usize;
        let at = ((size.height as usize-1-py)*size.width as usize+px)*4;
        let rgb = &frame[at..at+3];
        let floor = rgb[1] > 180 && rgb[2] > 150 && rgb[0] < 160;
        let wall = rgb.iter().all(|&v| v < 60);
        if (cell.tile == 0 && !floor) || (cell.tile != 0 && !wall) {
            return Err(format!("{} tile {i} preview mismatch at {px},{py}: {rgb:?}",MAPS[id]));
        }
    }
    println!("Layout {}: {} tile centers verified", MAPS[id],scene.cells.len());
    Ok(())
}

pub(super) fn draw(ui: &mut Canvas, plan: &Layout, (x,y,k): (f32,f32,f32), [left,top,w,h]: [f32;4]) {
    let scale = (w / plan.width as f32).min(h / plan.height as f32);
    let dx = left + (w - plan.width as f32 * scale) * 0.5;
    let dy = top + (h - plan.height as f32 * scale) * 0.5;
    ui.floor_plan(plan, x + dx*k, y + dy*k, scale*k, CYAN);
}

pub(super) struct Picker {
    row: usize,
    count: usize,
}

#[derive(Debug, PartialEq)]
pub(super) enum Action {
    Stay,
    Cancel,
    Select(usize),
}

impl Picker {
    pub(super) fn preview(&self, active: usize) -> usize {
        if self.row == self.count { active } else { self.row }
    }

    pub(super) fn nav(&mut self, key: KeyCode) -> Action {
        use KeyCode::*;
        match key {
            Escape => return Action::Cancel,
            Enter | NumpadEnter | Space if self.row == self.count => return Action::Cancel,
            Enter | NumpadEnter | Space => return Action::Select(self.row),
            ArrowUp | KeyW => self.row = cycle(self.row, -1, self.count + 1),
            ArrowDown | KeyS => self.row = cycle(self.row, 1, self.count + 1),
            ArrowRight | KeyD if self.row == self.count => self.row = 0,
            ArrowRight | KeyD => self.row = cycle(self.row, 1, self.count),
            ArrowLeft | KeyA => self.row = cycle(self.row, -1, self.count),
            Home => self.row = 0,
            End => self.row = self.count - 1,
            _ => (),
        }
        Action::Stay
    }

    pub(super) fn hit(&mut self, [px,py]: [f32;2], (x,y,k): (f32,f32,f32), click: bool) -> Option<KeyCode> {
        if k <= 0. { return None; }
        let (u,v) = ((px-x)/k, (py-y)/k);
        if (0. ..LIST).contains(&u) && v >= TOP {
            let i = ((v - TOP) / STEP) as usize;
            if i <= self.count && (v - TOP) % STEP < STEP - 4. {
                self.row = i;
                return click.then_some(KeyCode::Enter);
            }
        }
        if click && (480. ..520.).contains(&v) && (0. ..292.).contains(&u) {
            return Some(if u < 144. {KeyCode::Enter} else {KeyCode::Escape});
        }
        None
    }

    pub(super) fn paint(&self, ui: &mut Canvas, layout: (f32,f32,f32), o: &Options, plan: &Layout) {
        let (x,y,k) = layout;
        let choice = self.preview(o.map);
        let zoom = o.display_for(o.owners[0]).text_scale();
        ui.rect(x,y,5.*k,24.*k,CYAN,1.);
        ui.text(x+16.*k,y,3.*k,"CHOOSE MAP",WHITE);
        ui.text(x,y+43.*k,1.95*k,NAMES[o.rule],GRAY);
        for i in 0..=self.count {
            let active = i == o.map;
            let focus = i == self.row;
            let top = y + (TOP + STEP * i as f32)*k;
            let label = if i == self.count { "BACK" } else { MAP_NAMES[i] };
            ui.rect(x,top,LIST*k,(STEP-4.)*k,if focus { CYAN } else { SLATE },1.);
            let size = (2.*zoom).min(2.5);
            ui.menu_text([x+14.*k,top+17.*k,245.*k,size*k],false,label,if focus { INK } else { WHITE });
            if active {
                ui.text(x+273.*k,top+11.*k,1.75*k,"ACTIVE",if focus { INK } else { GOLD });
            }
        }
        ui.menu_text([x+386.*k,y+11.*k,526.*k,3.1*k],false,MAP_NAMES[choice],WHITE);
        ui.text(x+386.*k,y+43.*k,1.95*k,if choice == o.map { "ACTIVE" } else { "PREVIEW" },GOLD);
        ui.rect(x+386.*k,y+TOP*k,526.*k,386.*k,SLATE,1.);
        draw(ui,plan,layout,[400.,94.,498.,358.]);
        ui.commands(x,y+500.*k,k,ui.menu_pad,"BACK");
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn browse_confirm_back_and_scaled_pointer_have_the_same_choices() {
        for count in [2,MAPS.len()] {
            let mut p = Picker { row: 0, count };
            p.nav(KeyCode::ArrowLeft);
            assert_eq!(p.preview(0), count-1);
            assert_eq!(p.nav(KeyCode::Escape),Action::Cancel);
            p.nav(KeyCode::ArrowDown);
            assert_eq!(p.preview(0),0);
            assert_eq!(p.nav(KeyCode::Enter),Action::Cancel);
            for i in 0..count {
                let pt = [220., 50.+(TOP+i as f32*STEP+15.)*1.5];
                let layout = (80.,50.,1.5);
                assert_eq!(p.hit(pt,layout,false),None);
                assert_eq!(p.preview(0),i);
                assert_eq!(p.hit([pt[0],pt[1]+33.],layout,true),None);
                let key = p.hit(pt,layout,true).unwrap();
                assert_eq!(p.nav(key),Action::Select(i));
            }
        }
    }
}
