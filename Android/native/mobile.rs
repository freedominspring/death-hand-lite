use death_hand_lite_shell::{
    Scene,
    aim::Look,
    arena::{Input, Match, Mode, WEAPON_CAP},
};
use std::{cell::RefCell, ptr, slice};

use death_hand_lite_shell::simulation::Simulation;
use death_hand_lite_shell::career::{Activity, LevelTable, write_counted_actions};
use std::sync::OnceLock;
use death_hand_lite_shell::soundscape::{ANDROID_NAMES, Soundscape};
#[path = "../../RustShell/src/hit_marker.rs"]
mod hit_marker;
#[path = "../../RustShell/src/live_board.rs"]
mod live_board;
#[path = "../../RustShell/src/world_renderer.rs"]
mod world_renderer;
use world_renderer::Renderer;

struct Runtime {
    game: Option<Match<'static>>,
    activity: [Activity; 12],
    data: Option<(Box<Scene>, Box<death_hand_lite_shell::arena::Rules>)>,
    graphics: Option<Renderer>,
    simulation: Simulation,
    audio: Soundscape,
}

thread_local! {
    static RUNTIME: RefCell<Runtime> = const { RefCell::new(Runtime{
        game: None, data: None, graphics: None, simulation: Simulation::new(),
        audio: Soundscape::new(), activity: [Activity::EMPTY; 12],
    }) };
}

impl Drop for Runtime {
    fn drop(&mut self) {
        self.game = None;
    }
}

#[unsafe(no_mangle)]
unsafe extern "C" fn dh_hit_markers(dst:*mut i32, capacity:usize)->usize {
    let words=hit_marker::packed();
    if dst.is_null() || words.len()>capacity { return 0; }
    unsafe { ptr::copy_nonoverlapping(words.as_ptr(),dst,words.len()); }
    words.len()
}

#[unsafe(no_mangle)]
unsafe extern "C" fn dh_minimap(src:*const u8, size:usize, dst:*mut i32, capacity:usize)->usize {
    if src.is_null() || dst.is_null() || size>16*1024*1024 || capacity>512*512+2 { return 0; }
    let Ok(scene)=Scene::decode(unsafe{slice::from_raw_parts(src,size)}) else{return 0};
    scene.write_minimap(unsafe{slice::from_raw_parts_mut(dst,capacity)}).unwrap_or(0)
}

#[unsafe(no_mangle)]
unsafe extern "C" fn dh_rules(raw:*const *const u8, sizes:*const i32, dm:i32, output:*mut u8, capacity:i32)->i32 {
    // The JNI adapter holds the four immutable input arrays for this call only.
    let mut rows=["";4];
    for (i,row) in rows.iter_mut().enumerate(){
        let data=unsafe{slice::from_raw_parts(*raw.add(i),*sizes.add(i) as usize)};
        let Ok(text)=std::str::from_utf8(data) else{return 0};
        *row=text;
    }
    let [authored,bunker,colditz,extra]=rows;
    let Ok(rules)=death_hand_lite_shell::content::compose(authored,[bunker,colditz],extra,dm!=0) else{return 0};
    if rules.len()>capacity as usize {return 0;}
    unsafe{ptr::copy_nonoverlapping(rules.as_ptr(),output,rules.len());}
    rules.len() as i32
}

#[unsafe(no_mangle)]
unsafe extern "C" fn dh_textures(map:i32, names:*const u8, size:usize, dst:*mut u8, capacity:usize) -> usize {
    use death_hand_lite_shell::content::{MAPS, match_textures, texture_plan};
    use std::io::Write;
    let Some(name) = MAPS.get(map as usize) else { return 0 };
    if names.is_null() || dst.is_null() || size>1024*1024 || capacity>65536 { return 0; }
    let Ok(list)=std::str::from_utf8(unsafe{slice::from_raw_parts(names,size)}) else{return 0};
    let files=list.lines().map(str::to_owned).collect();
    let mut out=unsafe{slice::from_raw_parts_mut(dst,capacity)};
    RUNTIME.with_borrow(|rt| {
        let Some(game)=&rt.game else{return 0};
        let Ok(plan)=texture_plan(name,game.mode,game.rules,&files) else{return 0};
        for (slot,path) in match_textures(&plan,game) {
            if writeln!(out,"{slot}\t{path}").is_err() {return 0;}
        }
        capacity-out.len()
    })
}

#[unsafe(no_mangle)]
unsafe extern "C" fn dh_load(
    s: *const u8,
    sl: usize,
    r: *const u8,
    rl: usize,
    mode: i32,
    split: i32,
    bots: i32,
    primary: i32,
    seed: i32,
    holiday: i32,
) -> i32 {
    let Ok(scene) = Scene::decode(unsafe { slice::from_raw_parts(s, sl) }) else {
        return 0;
    };
    let Ok(text) = std::str::from_utf8(unsafe { slice::from_raw_parts(r, rl) }) else {
        return 0;
    };
    let Ok(rules) = death_hand_lite_shell::arena::Rules::decode(&scene, text) else {
        return 0;
    };
    if scene.arena_sky.is_some() && mode!=2 { return 0; }
    RUNTIME.with_borrow_mut(|rt| {
        rt.game = None;
        rt.activity.fill(Activity::EMPTY);
        rt.data = Some((Box::new(scene), Box::new(rules)));
        let (scene, rules) = rt.data.as_ref().unwrap();
        // On this GL thread the boxes outlive the match; dropping or replacing
        // an arena always drops the borrower first.
        let scene = unsafe { &*(&**scene as *const Scene) };
        let rules = unsafe { &*(&**rules as *const _) };
        rt.game = Some(Match::seeded(
            scene,
            rules,
            match mode {
                1 => Mode::Competitive,
                2 => Mode::Deathmatch,
                _ => Mode::Survival,
            },
            split != 0,
            bots.max(0) as usize,
            primary.max(0) as usize,
            seed as u32,
            holiday != 0,
        ));
        rt.simulation = Simulation::new();
        rt.audio = Soundscape::new();
        if let Some(gfx) = &mut rt.graphics {
            gfx.dirty = true;
        }
    });
    1
}

#[unsafe(no_mangle)]
unsafe extern "C" fn dh_init() -> i32 {
    RUNTIME.with_borrow_mut(|rt| {
        rt.graphics = unsafe { Renderer::new() };
        rt.graphics.is_some() as i32
    })
}

#[unsafe(no_mangle)]
extern "C" fn dh_tex(slot: i32, id: i32, w: i32, h: i32) {
    RUNTIME.with_borrow_mut(|rt| {
        if let Some(gfx) = &mut rt.graphics {
            gfx.set_texture(slot as usize, id as u32, w, h);
        }
    });
}

#[unsafe(no_mangle)]
extern "C" fn dh_input(seat: i32, forward: f32, strafe: f32, yaw: f32, pitch: f32, bits: i32,
    x: f32, up: f32, seconds: f32, sensitivity: f32, vertical: f32, invert: i32, toggle: i32, reset: i32,
    move_forward:f32, move_side:f32) {
    use death_hand_lite_shell::aim::controller_axis;
    RUNTIME.with_borrow_mut(|rt| {
        let Some(game) = &mut rt.game else { return };
        if reset != 0 && seat == 0 { rt.simulation.reset_input(game); }
        rt.simulation.player_input(game, seat as usize, Input {
            forward: forward as f64+controller_axis(move_forward as f64),
            strafe: strafe as f64+controller_axis(move_side as f64),
            look: yaw as f64, pitch: pitch as f64, buttons: bits as u32,
        }, Look {
            stick: [controller_axis(x as f64), controller_axis(up as f64)], seconds: seconds as f64, sensitivity: sensitivity as f64,
            vertical: vertical as f64, invert: invert != 0, toggle: toggle != 0,
        });
    });
}

#[unsafe(no_mangle)]
unsafe extern "C" fn dh_draw(w: i32, h: i32, dt: f32, paused: i32, comfort: i32) -> i32 {
    RUNTIME.with_borrow_mut(|rt| {
        let mut frame_flags=0;
        if let (Some(game), Some(gfx)) = (&mut rt.game, &mut rt.graphics) {
            if w <= 0 || h <= 0 {
                return 0;
            }
            frame_flags = rt.simulation.advance(game, dt as f64, paused != 0) as i32;
            unsafe {
                gfx.comfort = comfort;
                gfx.draw(game, w, h);
            }
            // Low byte remains the sprint mask. Send both rendered camera fades
            // without touching the 36-word career/status and audio packet.
            for (seat, alpha) in gfx.reticle_alpha.iter().take(game.players.len()).enumerate() {
                frame_flags |= i32::from(*alpha) << (8 + seat * 8);
            }
        }
        frame_flags
    })
}

#[unsafe(no_mangle)]
extern "C" fn dh_earned_xp(score: i32, healed: i32, contact: i32) -> i64 {
    death_hand_lite_shell::career::earned_xp(score, healed, contact)
}

// Shared by the UI and GL threads. Activity recreation may supply the same
// thresholds again; never switch the table under an existing career.
static LEVELS: OnceLock<LevelTable> = OnceLock::new();
#[unsafe(no_mangle)]
unsafe extern "C" fn dh_levels(data:*const u8, size:usize)->i32 {
    if data.is_null() || size==0 || size>65536 {return 0}
    let Ok(text)=std::str::from_utf8(unsafe{slice::from_raw_parts(data,size)}) else{return 0};
    let Ok(levels)=LevelTable::read(text) else{return 0};
    let count=levels.count();
    if let Err(table)=LEVELS.set(levels) {
        if LEVELS.get()!=Some(&table){return 0}
    }
    count as i32
}
#[unsafe(no_mangle)]
extern "C" fn dh_progress(xp:i64)->i64 {
    let Some(table)=LEVELS.get() else{return 0};
    let (level,fraction)=table.progress(xp);
    ((level as i64)<<32)|i64::from(fraction)
}

#[unsafe(no_mangle)]
extern "C" fn dh_economy(op:i32,x:i64,y:i64,z:i64)->i64{
    use death_hand_lite_shell::economy::*;
    match op {
        0=>subsidy(x,y),1=>estimate(x,y,z),2=>market_fee(x,y),3=>transfer_fee(x),
        4=>catalog(x,y).unwrap_or(-1),
        5=>settled_through(x,y,z!=0).unwrap_or(-1),
        6=>BLOCK_MS,
        _=>-1,
    }
}

#[unsafe(no_mangle)]
unsafe extern "C" fn dh_distribute(height:i64,minted:i64,pool:i64,due:i64,values:*mut i64,n:usize)->i32{
    if values.is_null()||n<3{return 0;}
    let data=unsafe{slice::from_raw_parts_mut(values,n)};
    let Some(batch)=death_hand_lite_shell::economy::distribute(height,minted,pool,due,&data[2..]) else{return 0};
    data[0]=batch.count;
    data[1]=batch.minted;
    data[2..].copy_from_slice(&batch.credits);
    1
}

#[unsafe(no_mangle)]
extern "C" fn dh_awards(mode: i32, kills: i32, headshots: i32, buys: i32, wave: i32, won: i32) -> i32 {
    death_hand_lite_shell::career::award_mask(mode == 2, kills, headshots, buys, wave, won != 0)
}

#[unsafe(no_mangle)]
unsafe extern "C" fn dh_actions(out: *mut u8, count: usize) -> i32 {
    RUNTIME.with_borrow_mut(|rt| {
        let Some(g) = &mut rt.game else { return 0 };
        if out.is_null() || count > i32::MAX as usize { return -1; }
        let mut buffer = unsafe { slice::from_raw_parts_mut(out, count) };
        write_counted_actions(&mut g.actions, &mut buffer, count, &mut rt.activity)
            .map_or(-1, |size| size as i32)
    })
}

#[unsafe(no_mangle)]
unsafe extern "C" fn dh_inventory(seat:i32, out:*mut i32, previous:i32, turn:i32, x:f32, y:f32)->i32 {
    use death_hand_lite_shell::wheel::Wheel;
    RUNTIME.with_borrow(|rt| {
        if let Some(p)=rt.game.as_ref().and_then(|g|g.players.get(seat as usize)) {
            let slots=unsafe{std::slice::from_raw_parts_mut(out,194)};
            p.wheel_inventory(slots);
            return Wheel::from_inventory(Wheel::unpack(previous),slots,turn,x as f64,y as f64).map_or(-1,Wheel::pack);
        }
        -1
    })
}

#[unsafe(no_mangle)]
extern "C" fn dh_gate(index:i32, authored:i32, beacon:i32, legacy:i32, levels:i32, bot_kind:i32, side:i32)->i32 {
    use death_hand_lite_shell::classes;
    if !(0..29).contains(&index) || legacy<0 || levels<1 {return 0;}
    let gate=classes::unlock(index as usize,authored,beacon!=0,legacy as usize,levels as usize);
    if bot_kind==0 {gate as i32}
    else {classes::bot_gate(bot_kind==2,side!=0,index as usize,authored,gate)}
}

#[unsafe(no_mangle)]
unsafe extern "C" fn dh_player_kit(gates:*const i32,n:usize,level:i32,kit:*mut i32)->i32 {
    use death_hand_lite_shell::{classes,arena::WEAPON_CAP};
    if gates.is_null() || kit.is_null() || !(1..=WEAPON_CAP).contains(&n) || level<1{return 0;}
    let requested=unsafe{std::ptr::read(kit.cast::<[i32;4]>())};
    let chosen=classes::player(unsafe{slice::from_raw_parts(gates,n)},level as usize,requested);
    unsafe{std::ptr::copy_nonoverlapping(chosen.as_ptr(),kit,4)};
    1
}

#[unsafe(no_mangle)]
extern "C" fn dh_class_limit(i:i32)->i32{
    use death_hand_lite_shell::classes::*;
    match i {0..=3=>GATES[i as usize] as i32,4=>SECOND_PERK as i32,5=>DOT_XP,_=>-1}
}

#[unsafe(no_mangle)]
extern "C" fn dh_bot_identity(mode: i32, seed: i32, slot: i32) -> i32 {
    use death_hand_lite_shell::arena::{BOT_NAMES, bot_identity};
    if !(0..=2).contains(&mode) || !(0..BOT_NAMES.len() as i32).contains(&slot) {return -1;}
    let kind = [Mode::Survival, Mode::Competitive, Mode::Deathmatch][mode as usize];
    bot_identity(kind, seed as u32, slot as usize) as i32
}

#[unsafe(no_mangle)]
unsafe extern "C" fn dh_select_bot(gates:*const i32,n:usize,level:i32,slot:i32,rotation:i32,out:*mut i32)->i32 {
    use death_hand_lite_shell::{classes,arena::WEAPON_CAP};
    if gates.is_null() || out.is_null() || !(1..=WEAPON_CAP).contains(&n) || level<1 || slot<0 || rotation<0{return 0;}
    let choice=classes::select(unsafe{slice::from_raw_parts(gates,n)},level as usize,slot as usize,rotation as usize);
    let output=unsafe{slice::from_raw_parts_mut(out,6)};
    output.fill(-1);
    if let (Some(p),Some(s))=(choice.primary,choice.side){output[0]=p as i32;output[1]=s as i32;}
    for (flag,on) in output[2..].iter_mut().zip(choice.perks){if on {*flag=0;}}
    1
}

fn contest_mode(mode: i32, red: i32, blue: i32) -> Option<death_hand_lite_shell::match_report::Contest> {
    use death_hand_lite_shell::match_report::Contest;
    Some(match mode {
        0=>Contest::Survival, 1=>Contest::Points, 2=>Contest::Solo, 3=>Contest::Teams([red,blue]), _=>return None
    })
}

// Frozen HUD values only: never read the GL thread's live arena on the UI thread.
#[unsafe(no_mangle)]
unsafe extern "C" fn dh_board_order(mode:i32, humans:i32, data:*const i32, count:usize, out:*mut i32) -> i32 {
    if !(1..=live_board::MAX).contains(&count) || data.is_null() || out.is_null() { return -1; }
    let Some(contest) = contest_mode(mode,0,0) else {return -1};
    let input = unsafe {slice::from_raw_parts(data.cast::<[i32;5]>(), count)};
    let slots = unsafe {slice::from_raw_parts_mut(out, count)};
    let mut rows = [[0;4];live_board::MAX];
    for (r, values) in rows.iter_mut().zip(input) {
        r.copy_from_slice(&values[..4]);
    }
    live_board::order(contest, humans as usize, &rows[..count],
        |a,b| input[a][4].cmp(&input[b][4]), slots).map_or(-1,i32::from)
}

#[unsafe(no_mangle)]
unsafe extern "C" fn dh_standings(mode:i32, humans:i32, left:i32, red:i32, blue:i32, rows:*mut i32, count:usize) -> i32 {
    use death_hand_lite_shell::match_report::standings;
    if !(1..=2).contains(&humans) || !(humans as usize..=12).contains(&count) || rows.is_null(){return 0;}
    let Some(contest) = contest_mode(mode,red,blue) else {return 0};
    let data=unsafe{slice::from_raw_parts_mut(rows.cast::<[i32;4]>(),count)};
    let result=standings(contest,humans as usize,left!=0,data);
    for (row,p) in data.iter_mut().zip(result) {
        *row=[p.outcome as i32,p.bonus,p.place as i32,0];
    }
    1
}

#[unsafe(no_mangle)]
extern "C" fn dh_sound_names() -> *const u8 {
    ANDROID_NAMES.as_ptr()
}

#[unsafe(no_mangle)]
unsafe extern "C" fn dh_observed_hud(seat: i32, out: *mut i32) {
    use death_hand_lite_shell::match_report::{STATUS_LEN,display_status};
    RUNTIME.with_borrow(|rt| {
        let Some(g) = &rt.game else {return;};
        let Some(slot) = g.observer(seat as usize) else {return;};
        let Some(values) = display_status(g, seat as usize) else {return;};
        let (xy,yaw) = if let Some(p) = g.players.get(slot) {
            (p.xy,p.yaw)
        } else {
            let e=&g.enemies[slot-g.players.len()];
            (e.xy,e.yaw)
        };
        let dst=unsafe {slice::from_raw_parts_mut(out,STATUS_LEN+3)};
        dst[..STATUS_LEN].copy_from_slice(&values);
        dst[STATUS_LEN..].copy_from_slice(&[(xy[0]*1000.) as i32,(xy[1]*1000.) as i32,(yaw*1000.) as i32]);
    });
}

#[unsafe(no_mangle)]
unsafe extern "C" fn dh_status(seat: i32, out: *mut i32, capacity: usize) -> usize {
    use death_hand_lite_shell::match_report::{take_status, STATUS_LEN};
    if out.is_null() || capacity < STATUS_LEN { return 0; }
    let target = unsafe { slice::from_raw_parts_mut(out, capacity) };
    RUNTIME.with_borrow_mut(|rt| {
        let Some(g) = &mut rt.game else { return 0 };
        let Some(values) = take_status(g, seat as usize) else { return 0 };
        target[..STATUS_LEN].copy_from_slice(&values);
        STATUS_LEN + rt.audio.android_events(g, seat as usize, &values, &mut target[STATUS_LEN..])
    })
}

#[unsafe(no_mangle)]
unsafe extern "C" fn dh_loadout(seat: i32, src: *const i32) {
    RUNTIME.with_borrow_mut(|rt| {
        if let Some(g) = &mut rt.game {
            if (seat as usize) < g.players.len() {
                let options = 7 + WEAPON_CAP;
                let a = unsafe { slice::from_raw_parts(src, options + 4) };
                g.deploy(
                    seat as usize,
                    a[0],
                    a[1],
                    [a[2], a[3], a[4], a[5]],
                    &a[7..options],
                    a[6],
                );
                g.players[seat as usize].character = a[options + 0].clamp(0, 2) as usize;
                g.skill = a[options + 1];
                g.revives = a[options + 2] != 0;
                g.bot_loot = a[options + 3] != 0;
            }
        }
    });
}
#[unsafe(no_mangle)]
unsafe extern "C" fn dh_mastery(seat: i32, out: *mut i32) {
    RUNTIME.with_borrow(|rt| {
        if let Some(p) = rt.game.as_ref().and_then(|g| g.players.get(seat as usize)) {
            unsafe {
                ptr::copy_nonoverlapping(p.xp.as_ptr(), out, p.xp.len().min(WEAPON_CAP));
                *out.add(WEAPON_CAP) = p.perk_gain;
            }
        }
    });
}
#[unsafe(no_mangle)]
unsafe extern "C" fn dh_bot_loadout(slot: i32, src: *const i32) {
    let a = unsafe { slice::from_raw_parts(src, 6 + WEAPON_CAP) };
    let mut xp = [0; WEAPON_CAP];
    xp.copy_from_slice(&a[6..]);
    RUNTIME.with_borrow_mut(|rt| {
        if let Some(g) = &mut rt.game {
            g.deploy_bot(slot as usize, a[0] as usize, a[1] as usize, [a[2], a[3], a[4], a[5]], xp);
        }
    });
}
#[unsafe(no_mangle)]
unsafe extern "C" fn dh_bot_mastery(slot: i32, out: *mut i32) {
    RUNTIME.with_borrow(|rt| {
        if let Some(e) = rt.game.as_ref().and_then(|g| g.enemies.get(slot as usize)) {
            let gain = e.career_gains();
            unsafe { ptr::copy_nonoverlapping(gain.as_ptr(), out, gain.len()); }
        }
    });
}
#[unsafe(no_mangle)]
extern "C" fn dh_team_rules(rule: i32) {
    RUNTIME.with_borrow_mut(|rt| {
        if let Some(g)=&mut rt.game {g.competitive_rules(rule);}
    });
}
#[unsafe(no_mangle)]
unsafe extern "C" fn dh_match_feed(out:*mut i32) {
    RUNTIME.with_borrow(|rt| {
        if let Some(g)=&rt.game {
            let rows=g.match_feed();
            unsafe {ptr::copy_nonoverlapping(rows.as_ptr(),out,rows.len());}
        }
    });
}
#[unsafe(no_mangle)]
unsafe extern "C" fn dh_search_hud(out: *mut i32) {
    RUNTIME.with_borrow(|rt| {
        if let Some(g)=&rt.game {
            let hill=g.hardpoint_hud();
            let state=if hill[0]>0 {hill} else {g.search_hud()};
            unsafe {ptr::copy_nonoverlapping(state.as_ptr(),out,state.len());}
        }
    });
}
#[unsafe(no_mangle)]
unsafe extern "C" fn dh_team_score(out: *mut i32) {
    RUNTIME.with_borrow(|rt| {
        if let Some(g)=&rt.game {
            let score=g.team_score();
            unsafe { ptr::copy_nonoverlapping(score.as_ptr(),out,2); }
        }
    });
}
#[unsafe(no_mangle)]
unsafe extern "C" fn dh_radar(out: *mut i32) {
    RUNTIME.with_borrow(|rt| {
        if let Some(g) = &rt.game {
            let mut n = 0usize;
            let mut push = |xy: [f64; 2], kind: i32, yaw: f64| {
                if n >= 40 {
                    return;
                }
                let record = [
                    (xy[0] * 1000.) as i32,
                    (xy[1] * 1000.) as i32,
                    kind,
                    (yaw * 1000.) as i32,
                ];
                unsafe {
                    ptr::copy_nonoverlapping(record.as_ptr(), out.add(1 + n * 4), 4);
                }
                n += 1;
            };
            for (i, p) in g.players.iter().enumerate() {
                if p.hp > 0. {
                    push(p.xy, i as i32, p.yaw);
                }
            }
            for (owner,xy,_,yaw) in g.aircraft(){push(xy,12+owner as i32,yaw);}
            for (slot,e) in g.enemies.iter().enumerate() {
                if g.team_deathmatch && g.mode==Mode::Deathmatch && e.hp>0.{
                    push(e.xy,4+g.bot_team(slot) as i32+if e.attack>0.{2}else{0},e.yaw);continue;
                }
                if e.hp > 0. && (g.mode != Mode::Deathmatch || e.attack > 0.) {
                    push(e.xy, if e.crew { 2 } else { 3 }, 0.);
                }
            }
            unsafe {
                *out = n as i32;
            }
        }
    });
}

#[unsafe(no_mangle)]
unsafe extern "C" fn dh_support(seat: i32, out: *mut i32) {
    RUNTIME.with_borrow(|rt| {
        let mut data = [0; 33];
        if let Some(g) = &rt.game {
            data[..4].copy_from_slice(&g.support_hud(seat as usize));
            if let Some(at)=g.support_cursor(seat as usize){data[29]=1;data[30]=(at[0]*1000.) as i32;data[31]=(at[1]*1000.) as i32;}
            data[32]=if (0..2).contains(&seat){(g.scan_phase(seat as usize)*1000.) as i32}else{-1};
            for (i, at) in g.scan_markers(seat as usize).take(12).enumerate() {
                data[4] += 1;
                data[5 + 2*i] = (at[0]*1000.) as i32;
                data[6 + 2*i] = (at[1]*1000.) as i32;
            }
        }
        unsafe { ptr::copy_nonoverlapping(data.as_ptr(),out,data.len()); }
    });
}
#[unsafe(no_mangle)]
extern "C" fn dh_map_target(seat:i32,x:f32,y:f32){
    RUNTIME.with_borrow_mut(|rt|if let Some(g)=&mut rt.game{g.mark_airstrike(seat as usize,[x as f64,y as f64],true);});
}
#[unsafe(no_mangle)]
unsafe extern "C" fn dh_combat_details(out: *mut i32, capacity: usize) -> usize {
    if out.is_null() || !(10..=120).contains(&capacity) { return 0; }
    let target = unsafe { slice::from_raw_parts_mut(out, capacity) };
    RUNTIME.with_borrow(|rt| rt.game.as_ref().map_or(0, |g| {
        death_hand_lite_shell::match_report::combat_details(g, &rt.activity, target)
    }))
}

#[unsafe(no_mangle)]
unsafe extern "C" fn dh_career(skin1: i32, skin2: i32, out: *mut i32) {
    RUNTIME.with_borrow_mut(|rt| {
        if let Some(g) = &mut rt.game {
            for (seat, p) in g.players.iter_mut().enumerate() {
                p.skin = if seat == 0 { skin1 } else { skin2 }.clamp(0, 2) as usize;
            }
            for (i, e) in g
                .enemies
                .iter()
                .filter(|e| e.crew || g.mode == Mode::Deathmatch)
                .take(11)
                .enumerate()
            {
                unsafe {
                    ptr::copy_nonoverlapping(e.record.as_ptr(), out.add(i * 4), 4);
                }
            }
        }
    });
}

#[unsafe(no_mangle)]
unsafe extern "C" fn dh_prompt(seat: i32, out: *mut u8, count: usize) {
    RUNTIME.with_borrow(|rt| {
        if let Some(g) = &rt.game {
            let i = seat as usize;
            if i >= g.players.len() || count == 0 {
                return;
            }
            let prompt = death_hand_lite_shell::match_report::prompt(g, i);
            for (index, c) in prompt.bytes().take(count - 1).enumerate() {
                unsafe {
                    *out.add(index) = if c.is_ascii() { c } else { b' ' };
                }
            }
        }
    });
}
