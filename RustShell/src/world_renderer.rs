//! One shader, geometry and actor path for desktop GL 3.3 and Android GLES 3.
use death_hand_lite_shell::arena::{Match, Mode, player_pose};
use std::{ffi::c_void, ptr};

#[cfg(windows)]
mod gl {
    pub use crate::desktop_gl::*;
    pub const COLOR_DEPTH: u32 = COLOR_BUFFER_BIT | DEPTH_BUFFER_BIT;
    pub use crate::desktop_gl::{
        CreateShader as glCreateShader,
        ShaderSource as glShaderSource,
        CompileShader as glCompileShader,
        GetShaderiv as glGetShaderiv,
        GetShaderInfoLog as glGetShaderInfoLog,
        CreateProgram as glCreateProgram,
        AttachShader as glAttachShader,
        LinkProgram as glLinkProgram,
        GetProgramiv as glGetProgramiv,
        DeleteShader as glDeleteShader,
        UseProgram as glUseProgram,
        GenBuffers as glGenBuffers,
        BindBuffer as glBindBuffer,
        BufferData as glBufferData,
        GenVertexArrays as glGenVertexArrays,
        BindVertexArray as glBindVertexArray,
        EnableVertexAttribArray as glEnableVertexAttribArray,
        VertexAttribPointer as glVertexAttribPointer,
        GetUniformLocation as glGetUniformLocation,
        Uniform1i as glUniform1i,
        Uniform1f as glUniform1f,
        Uniform2f as glUniform2f,
        Uniform4f as glUniform4f,
        Enable as glEnable,
        Disable as glDisable,
        DepthMask as glDepthMask,
        BlendFunc as glBlendFunc,
        Clear as glClear,
        ClearColor as glClearColor,
        Viewport as glViewport,
        Scissor as glScissor,
        ActiveTexture as glActiveTexture,
        BindTexture as glBindTexture,
        DrawArrays as glDrawArrays,
    };
}

#[cfg(target_os = "android")]
mod gl {
    use super::c_void;
    #[link(name = "GLESv3")]
    unsafe extern "C" {
        pub fn glCreateShader(kind: u32) -> u32;
        pub fn glShaderSource(id: u32, count: i32, source: *const *const u8, len: *const i32);
        pub fn glCompileShader(id: u32);
        pub fn glGetShaderiv(id: u32, pname: u32, value: *mut i32);
        pub fn glGetShaderInfoLog(id: u32, max: i32, len: *mut i32, data: *mut u8);
        pub fn glCreateProgram() -> u32;
        pub fn glAttachShader(program: u32, shader: u32);
        pub fn glLinkProgram(program: u32);
        pub fn glGetProgramiv(program: u32, pname: u32, value: *mut i32);
        pub fn glDeleteShader(shader: u32);
        pub fn glUseProgram(program: u32);
        pub fn glGenBuffers(n: i32, buffers: *mut u32);
        pub fn glBindBuffer(target: u32, buffer: u32);
        pub fn glBufferData(target: u32, bytes: isize, data: *const c_void, usage: u32);
        pub fn glGenVertexArrays(n: i32, arrays: *mut u32);
        pub fn glBindVertexArray(array: u32);
        pub fn glEnableVertexAttribArray(index: u32);
        pub fn glVertexAttribPointer(
            index: u32,
            size: i32,
            ty: u32,
            norm: u8,
            stride: i32,
            offset: *const c_void,
        );
        pub fn glGetUniformLocation(program: u32, name: *const u8) -> i32;
        pub fn glUniform1i(at: i32, val: i32);
        pub fn glUniform1f(at: i32, val: f32);
        pub fn glUniform2f(at: i32, x: f32, y: f32);
        pub fn glUniform4f(at: i32, x: f32, y: f32, z: f32, w: f32);
        pub fn glEnable(cap: u32);
        pub fn glDisable(cap: u32);
        pub fn glDepthMask(flag: u8);
        pub fn glBlendFunc(src: u32, dst: u32);
        pub fn glClear(mask: u32);
        pub fn glClearColor(r: f32, g: f32, b: f32, a: f32);
        pub fn glViewport(x: i32, y: i32, w: i32, h: i32);
        pub fn glScissor(x: i32, y: i32, w: i32, h: i32);
        pub fn glActiveTexture(texture: u32);
        pub fn glBindTexture(target: u32, texture: u32);
        pub fn glDrawArrays(mode: u32, first: i32, count: i32);
    }
    pub const ARRAY_BUFFER: u32 = 0x8892;
    pub const DYNAMIC_DRAW: u32 = 0x88e8;
    pub const STATIC_DRAW: u32 = 0x88e4;
    pub const VERTEX_SHADER: u32 = 0x8b31;
    pub const FRAGMENT_SHADER: u32 = 0x8b30;
    pub const COMPILE_STATUS: u32 = 0x8b81;
    pub const LINK_STATUS: u32 = 0x8b82;
    pub const FLOAT: u32 = 0x1406;
    pub const DEPTH_TEST: u32 = 0x0b71;
    pub const SCISSOR_TEST: u32 = 0x0c11;
    pub const BLEND: u32 = 0x0be2;
    pub const SRC_ALPHA: u32 = 0x0302;
    pub const ONE_MINUS_SRC_ALPHA: u32 = 0x0303;
    pub const TRIANGLES: u32 = 4;
    pub const COLOR_DEPTH: u32 = 0x4100;
    pub const TEXTURE0: u32 = 0x84c0;
    pub const TEXTURE_2D: u32 = 0x0de1;
}
use gl::*;

#[cfg(windows)]
#[path = "actor_check.rs"]
mod actor_check;

const SHADER_V: &[u8] = br#"layout(location=0) in vec3 aPos;
layout(location=1) in vec2 aUv;
layout(location=2) in float aTile;
layout(location=3) in float aShade;
uniform vec4 camera;
uniform vec2 optic;
uniform float magnification;
uniform float eye;
uniform vec4 planeLight;
uniform int screen;
#ifdef LITE_DESKTOP
// Keep a homogeneous reference in the same interpolator as the texture
// coordinates. Some desktop drivers delivered uv/w and shade/w unchanged
// when the program also read gl_FragCoord.w for floors.
out vec4 projected;
out float projectedDepth;
#else
out vec2 uv;
out float shade;
out float depth;
#endif
flat out float tile;
flat out int plane;
flat out int accent;
void main(){
    tile=aTile;
#ifdef LITE_DESKTOP
    projected=vec4(aUv,aShade,1.);
    projectedDepth=0.;
#else
    uv=aUv; shade=aShade; depth=0.;
#endif
    plane=0; accent=5;
    if(aTile>=64.){
        int tag=int(aTile)-64;
        tile=float(planeLight.z>0.5?(tag/64)%64:tag%64);
        plane=1+(tag/4096)%3;
        accent=tag/12288;
    }
    if(screen!=0){ gl_Position=vec4(aPos.xy,0.0,1.0); return; }
    vec2 d=aPos.xy-camera.xy;
    float f=dot(d,camera.zw);
    float s=dot(d,vec2(-camera.w,camera.z));
    gl_Position=vec4(vec2(s*optic.x,(aPos.z-eye)*2.0-f*optic.y)*magnification,f*1.0005-0.075,f);
    // A camera-facing billboard has constant depth. Normalize once at its
    // vertices so even a clipped triangle keeps its atlas UVs affine.
    if(aTile<0. && f>0.0)gl_Position/=f;
#ifdef LITE_DESKTOP
    projectedDepth=f;
#else
    depth=f;
#endif
}
"#;
const SHADER_F: &[u8] = br#"
#ifdef LITE_DESKTOP
in vec4 projected;
in float projectedDepth;
#else
in vec2 uv;
in float shade;
in float depth;
#endif
flat in float tile;
uniform sampler2D image;
uniform vec4 camera;
uniform vec2 planeRay;
uniform int kind;
uniform vec2 pixels;
uniform float weather;
uniform vec2 skyParams;
uniform float muzzleLight;
uniform vec4 planeLight;
uniform vec4 arenaSkyTop;
uniform vec4 arenaSkyBottom;
flat in int plane;
flat in int accent;
out vec4 color;
void main(){
#ifdef LITE_DESKTOP
    float scale=1./max(projected.w,.000001);
    vec2 uv=projected.xy*scale;
    float shade=projected.z*scale;
    float depth=projectedDepth*scale;
#endif
    if(kind==15){
#ifdef LITE_DESKTOP
        vec3 inks[12]=vec3[12](vec3(.937,.949,.957),vec3(.063,.075,.086),vec3(.98,.34,.27),
            vec3(1.,.745,.376),vec3(.463,.910,.78),vec3(.647,.686,.71),vec3(.29,.65,1.),
            vec3(.11,.13,.145),vec3(.45,.88,.43),vec3(.09,.106,.118),vec3(.122,.188,.18),vec3(.192,.216,.235));
        // Top half: red-channel type masks. Bottom half: original color prompt sprites.
        vec4 glyph=texture(image,vec2(uv.x,uv.y*.5));
        color=tile>11.5 ? vec4(glyph.rgb,shade*glyph.a) : vec4(inks[clamp(int(tile),0,11)],shade*glyph.r);
#else
        vec3 inks[9]=vec3[9](vec3(.96,.96,.93),vec3(.035,.043,.055),vec3(.96,.32,.24),
            vec3(.97,.73,.36),vec3(.28,.86,.80),vec3(.64,.69,.75),vec3(.20,.47,1.),
            vec3(.10,.125,.16),vec3(.45,.88,.43));
        color=vec4(inks[clamp(int(tile),0,8)],shade*texture(image,uv).r);
#endif
        return;
    }
    if(kind==14){
        vec3 inks[6]=vec3[6](vec3(.25,.94,.92),vec3(1.,.20,.27),vec3(.19,.51,1.),
                            vec3(1.,.73,.1),vec3(1.,.78,.21),vec3(.28,.96,.79));
        vec3 tint=inks[int(tile+.5)%6];
        if(tile<6.){
            float r=length(2.*uv-1.);
            if(r>1.)discard;
            float stripe=step(.88,r)*step(r,.91);
            color=vec4(mix(tint,vec3(1.),stripe*.75),r>.88?.96:.40);
        } else {
            vec2 p=abs(uv-.5);
            vec3 ink=vec3(.065,.082,.10);
            if(tile<12.){
                // Two contrasting terminal badges, marked in their own material rather than the HUD.
                float x=uv.x,y=uv.y;
                bool mark=shade<.5?
                    (abs(p.x-.31*(y-.1))<.063||(abs(y-.60)<.05&&p.x<.18)) :
                    (abs(x-.31)<.055 || (abs(x-.69)<.055 && p.y<.29) ||
                    ((p.y<.048 || p.y>.29)&&p.x<.18));
                bool letter=mark&&p.y<.39;
                bool bolt=max(abs(p.x-.381),abs(p.y-.381))<.027;
                color=vec4(bolt?vec3(.53,.58,.57):letter||max(p.x,p.y)>.44?tint:ink,1.);
            } else if(tile<18.) {
                color=vec4((p.y>.29||p.x>.41)?tint:ink,1.);
            } else if(tile<23.5){
                bool strap=abs(p.x-.32)<.048||p.y>.4;
                color=vec4(max(p.x,p.y)<.092?vec3(1.):strap?tint:ink,1.);
            } else {
                vec3 steel=vec3(.294,.345,.369),rim=vec3(.53,.58,.57);
                vec3 lamp=mix(tint,vec3(1.),shade);
                vec3 front=ink;
                if(tile<29.5){
                    if(uv.y<.25)front=steel;
                    else if(p.y<.36 && uv.y>.34 && fract(uv.x*9.+uv.y*.7)<.52)front=tint;
                }else if(tile<35.5){
                    if(p.x>.41||p.y>.43)front=steel;
                    else if(p.x<.33 && uv.y>.4 && fract(uv.y*8.)<.3)front=rim;
                    else if(p.x<.34 && abs(uv.y-.2)<.074 && fract(uv.x*7.5)<.76)
                        front=uv.x<.56?lamp:steel;
                }else if(uv.y<.59 && p.x<.36)front=lamp;
                color=vec4(front,1.);
            }
        }
        return;
    }
    if(kind==4||kind==6){
        float r=length((uv-.5)*2.);
        if(r>=1.)discard;
        if(kind==6){
            float alpha=(1.-smoothstep(.43,1.,r))*.22
                + (smoothstep(.60,.71,r)-smoothstep(.86,.98,r))*.19;
            color=vec4(.42,.71,.84,alpha*shade);return;
        }
        float alpha=.09+.09*(1.-smoothstep(.75,.80,r))+.15*(1.-smoothstep(.53,.58,r));
        color=vec4(0.,0.,0.,alpha);return;
    }
    if(kind==13){
        vec2 d=abs((uv-.5)*pixels);
        float r=min(pixels.x,pixels.y)*.415;
        float p=length(d);
        if(p>r){color=vec4(.03,.035,.04,.89);return;}
        if(p<1.4){color=vec4(1.,.25,.08,1.);return;}
        float a=max(d.x,d.y);
        float b=min(d.x,d.y);
        bool tick=a>r*.09 && a<r*.72 && abs(fract(a*6./r+.5)-.5)*r/6.<.85;
        if(p>r-2. || (a>3. && b<(tick?4.5:.82))){color=vec4(.05,.06,.06,.96);return;}
        discard;
    }
    if(kind==10){
        float r=length((uv-.5)*2.);
        if(r>=1.)discard;
        color=vec4(1.,.16,.10,max(1.-smoothstep(.20,.32,r),.35*(1.-r)*(1.-r)));return;
    }
    if(kind==3){
        float horizon=max(.01,clamp(.5+skyParams.x,0.,1.));
        float row=clamp(uv.y/horizon,0.,1.);
        if(arenaSkyTop.a>.5){color=vec4(mix(arenaSkyTop.rgb,arenaSkyBottom.rgb,row),1.);return;}
        float night=clamp(1.-1.45*planeLight.x,0.,1.);
        float outdoor=clamp((night-.28)/.72,0.,1.);
        vec3 top=mix(vec3(127,185,229),vec3(18,24,44),outdoor);
        vec3 bottom=mix(vec3(241,206,130),vec3(34,48,75),outdoor);
        vec3 sky=mix(top,bottom,row);
        float band=min(.42,horizon);
        float t=(uv.y-horizon+band)/max(band,.01);
        if(skyParams.y>.5&&t>=0.){
            float n=clamp((night-.18)/.82,0.,1.);
            t=clamp(t,0.,1.);
            sky=mix(sky,mix(vec3(25,32,42),vec3(8,11,18),t),mix(mix(18.,42.,n),mix(58.,92.,n),t)/255.);
        }
        color=vec4(sky/255.,1.);return;
    }
    if(kind==7){
        color=tile<.5?vec4(.04,.08,.07,.97):tile<1.5?vec4(.62,1.,.79,1.):vec4(1.,.63,.26,1.);
        return;
    }
    if(kind==11){color=vec4(mix(vec3(255,227,165),vec3(143,16,25),clamp(tile*.1,0.,1.))/255.,.78);return;}
    if(kind==12){
        const vec3 paint[9]=vec3[9](vec3(78,95,83),vec3(69,132,157),vec3(139,151,132),vec3(93,111,88),vec3(255,186,64),vec3(44,51,55),vec3(142,151,146),vec3(255,240,197),vec3(255,58,41));
        color=vec4(paint[clamp(int(tile+.5),0,8)]*shade/255.,1.);return;
    }
    if(kind==9){
        color=tile<.5?vec4(.07,.07,.10,1.):tile<1.5?vec4(.37,.87,1.,1.):tile<2.5?vec4(1.,.46,.40,1.):tile<3.5?vec4(247.,92.,76.,255.)/255.:vec4(1.,.85,.50,1.);
        return;
    }
    vec4 src;
    if(kind==1){
        vec2 cell=floor(pixels/vec2(4.,12.));
        vec2 base=vec2(mod(tile,4.),floor(tile/4.))*cell;
        // Differentiate continuous UVs, never fract(uv) at a tile seam.
        // At shallow angles prefilter the floor footprint without pulling
        // neighboring materials into the last row of a non-power-of-two tile.
        if(plane!=0){
            float side=gl_FragCoord.x*planeRay.x+planeRay.y;
#ifdef LITE_DESKTOP
            vec2 world=camera.xy+(camera.zw+vec2(-camera.w,camera.z)*side)*depth;
#else
            vec2 world=camera.xy+(camera.zw+vec2(-camera.w,camera.z)*side)/gl_FragCoord.w;
#endif
            vec2 coord=world*(plane==3?.68:.72);
            vec2 footprint=fwidth(coord)*cell;
            float lod=clamp(log2(max(1.,max(footprint.x,footprint.y))),0.,3.);
            vec2 inset=min(cell*.45,vec2(1.5*exp2(ceil(lod))-.5));
            src=textureLod(image,(base+clamp(fract(coord)*cell,inset,cell-inset))/pixels,lod);
        }else{
#ifdef LITE_DESKTOP
            // Keep the projection on the authored face, including at grazing
            // angles. Level zero alone aliases rivets and mortar during motion.
            vec2 footprint=fwidth(uv)*cell;
            float lod=clamp(log2(max(1.,max(footprint.x,footprint.y))),0.,3.);
            vec2 inset=vec2(1.5*exp2(ceil(lod))-.5);
            src=textureLod(image,(base+clamp(uv*cell,inset,cell-inset))/pixels,lod);
#else
            src=textureLod(image,(base+clamp(fract(uv)*cell,vec2(.5),cell-.5))/pixels,0.);
#endif
        }
    }else if(kind==2){
        src=texture(image,uv);
        // Windows draws the textured quad then overlays its authored shadow or warm highlight.
        if(shade<.98)src.rgb*=1.-floor(clamp((1.-shade)*170.,0.,150.))/255.;
        else if(shade>1.02)src.rgb=mix(src.rgb,vec3(247.,211.,106.)/255.,floor(clamp((shade-1.)*80.,0.,28.))/255.);
        color=vec4(src.rgb,1.);return;
    }
    else { src=texture(image,uv); if(kind!=8 && src.a<0.20) discard; }
    if(kind==5){color=vec4(src.rgb,src.a*shade);return;}
    float light=kind==0 && depth==0.0?1.:clamp(1.07-depth/43.,0.31,1.)*shade;
#ifdef LITE_DESKTOP
    if(kind==1 && plane==0){
        // GpuWallScene.WallShade: no near fog, bounded darkening, 42/255
        // side shadow. Preserve the fascia's separate authored shade.
        float face=shade>.8?1.:(shade>.69?213./255.:shade);
        light=face*(1.-clamp((depth-2.)*6.5,0.,118.)/255.);
    }
#endif
    if(plane!=0){
        bool ceilRow=plane==3;
        light=ceilRow?clamp(.92-depth/34.,.22,.82):clamp(1.16-depth/22.,.3,1.);
        if(plane==2)light*=.52+.64*planeLight.x;
        else if(planeLight.w>.5){
            float f=planeLight.y;
            light*=ceilRow?clamp(.64+.1*f-depth/96.,.38,.78):clamp(.68+.11*f-depth/90.,.43,.82);
            const vec3 accents[6]=vec3[6](vec3(154,43,25),vec3(62,129,139),vec3(56,118,70),vec3(126,86,42),vec3(75,92,112),vec3(118,64,40));
            src.rgb=mix(src.rgb,accents[accent]/255.,ceilRow?.04+.03*f:.035+.028*f);
        }
#ifdef LITE_DESKTOP
        if(plane==1) light=max(light,clamp(1.12-depth/26.,.30,.96));
        if(ceilRow) light=max(light,clamp(.88-depth/32.,.22,.78));
#endif
        color=vec4(src.rgb*(light+vec3(1.,.65,.32)*muzzleLight*max(0.,1.-depth/4.)),1.);return;
    }
    vec3 fog=mix(vec3(0.035,0.041,0.049),vec3(0.14,0.19,0.27),weather);
    vec3 localLight=vec3(1.,.65,.32)*muzzleLight*(depth>0.?max(0.,1.-depth/4.):0.);
    color=vec4(mix(src.rgb*(light+localLight),fog,clamp((depth-21.)/92.,0.,0.53)),kind==8?1.:src.a);
}
"#;

#[derive(Clone, Copy, Default)]
struct Texture {
    id: u32,
    w: i32,
    h: i32,
}
impl Texture {
    // Eight 256 x 320 views, with the edge samples inside the selected cell.
    fn facing(self, dir: usize) -> Option<[[f64; 2]; 4]> {
        if self.id == 0 || self.w != 2048 || self.h != 320 || dir >= 8 {
            return None;
        }
        let left = (dir as f64 * 256. + 0.5) / self.w as f64;
        let right = ((dir + 1) as f64 * 256. - 0.5) / self.w as f64;
        Some([[left, 0.], [right, 0.], [right, 1.], [left, 1.]])
    }
}
#[repr(transparent)]
#[derive(Clone, Copy)]
struct Vertex([f32; 7]);

impl Vertex {
    fn new(p: [f64; 3], uv: [f64; 2], material: i32, shade: f64) -> Self {
        Self([
            p[0] as f32,
            p[1] as f32,
            p[2] as f32,
            uv[0] as f32,
            uv[1] as f32,
            material as f32,
            shade as f32,
        ])
    }
}

fn quad(out: &mut Vec<Vertex>, p: [[f64; 3]; 4], uv: [[f64; 2]; 4], material: i32, shade: f64) {
    for i in [0, 1, 2, 0, 2, 3] {
        out.push(Vertex::new(p[i], uv[i], material, shade));
    }
}

fn supply_case(cases: &mut Vec<Vertex>, at: [f64; 2], sizes: [f64; 4], cells: [usize; 5]) {
    let [angle, w, l, h] = sizes;
    if w<=0. || l<=0. || h<=0. {return;}
    let (s, c) = angle.sin_cos();
    let pt = |x: f64, y: f64, z: f64| {
        [
            at[0] - x * s + y * c,
            at[1] + x * c + y * s,
            z,
        ]
    };
    let base = [
        pt(-w / 2., -l / 2., 0.),
        pt(w / 2., -l / 2., 0.),
        pt(w / 2., l / 2., 0.),
        pt(-w / 2., l / 2., 0.),
    ];
    let top = base.map(|[x, y, _]| [x, y, h]);
    let uv=|cell| {
        let a=(cell as f64*96.+0.5)/672.;
        let b=((cell+1) as f64*96.-0.5)/672.;
        [[a,0.5/96.],[b,0.5/96.],[b,95.5/96.],[a,95.5/96.]]
    };
    quad(cases,[top[0],top[3],top[2],top[1]],uv(cells[4]),0,1.);
    for k in 0..4 {
        let j = (k + 1) % 4;
        quad(
            cases,
            [top[k], top[j], base[j], base[k]],
            uv(cells[k]),
            0,
            [0.72,0.88,1.,0.82][k],
        );
    }
}

const FULL: [[f64; 2]; 4] = [[0., 0.], [1., 0.], [1., 1.], [0., 1.]];

fn fit_panel(mut v: [[f64; 3]; 4], texture: Texture, lens_ratio: f64, split:bool) -> [[f64; 3]; 4] {
    let width = (v[1][0] - v[0][0]).hypot(v[1][1] - v[0][1]);
    let height = v[0][2] - v[3][2];
    let desired = texture.w as f64 / texture.h.max(1) as f64 / lens_ratio;
    // Give panoramic panels enough horizontal margin in a half-width view.
    // Uniform world scale keeps the artwork stable as the camera approaches.
    let inset=if split && texture.w>texture.h*2 {0.74} else {1.};
    let width_scale = (height * desired / width).min(1.) * inset;
    let height_scale = (width / (height * desired)).min(1.) * inset;
    let center = std::array::from_fn::<_, 3, _>(|i| (v[0][i] + v[2][i]) * 0.5);
    for p in &mut v {
        for i in 0..3 {
            p[i] = center[i] + (p[i] - center[i]) * if i == 2 { height_scale } else { width_scale };
        }
    }
    v
}

const CASE_ATLAS: usize = 474;
const PERK_PURCHASED: usize = 475;
const POWER_MARKER: usize = 476;
const TRAP_MARKER: usize = 478;
const PROJECTILE_ART: usize = 480;
const WALL_ART_SLOT: usize = 483;
const BEACON_SLOT: usize = WALL_ART_SLOT + 12;
const HIP_OPTIC_SLOT: usize = BEACON_SLOT + 6;
const ARMORY_SLOT: usize = HIP_OPTIC_SLOT + 6;
const HIP_SHEET: usize = ARMORY_SLOT + 7;
const TEXTURE_SLOTS: usize = HIP_SHEET + 1;

// The angled shotgun has a much smaller sight than the straight-on illustration.
// Bring both drawings to the same housing width at the single pose change.
// Never pull the bottom of the straight-on sleeves above the viewport edge.
fn shotgun_raise(aim: bool, ads: f64, natural_height: f64, pivot_y: f64) -> f64 {
    let t = (ads * 2. - if aim { 1. } else { 0. }).clamp(0., 1.);
    let ease = t*t*(3.-2.*t);
    if !aim {
        return 1. + 0.58 * ease;
    }
    let start = 0.51 / (1. - pivot_y);
    let end = natural_height.max(start);
    (start + (end - start) * ease) / natural_height
}

struct Mesh {
    buffer: u32,
    layout: u32,
    vertices: i32,
}
impl Mesh {
    unsafe fn new() -> Self {
        let (mut buffer, mut layout) = (0, 0);
        unsafe {
            glGenBuffers(1, &mut buffer);
            glGenVertexArrays(1, &mut layout);
            glBindVertexArray(layout);
            glBindBuffer(ARRAY_BUFFER, buffer);
            for (index, (size, offset)) in
                [(3, 0), (2, 12), (1, 20), (1, 24)].into_iter().enumerate()
            {
                glEnableVertexAttribArray(index as u32);
                glVertexAttribPointer(
                    index as u32,
                    size,
                    FLOAT,
                    0,
                    size_of::<Vertex>() as i32,
                    offset as *const c_void,
                );
            }
        }
        Self {
            buffer,
            layout,
            vertices: 0,
        }
    }

    unsafe fn upload(&mut self, src: &[Vertex], frequent: bool) {
        self.vertices = src.len() as i32;
        unsafe {
            glBindBuffer(ARRAY_BUFFER, self.buffer);
            let data = src.first().map_or(ptr::null(), |v| v.0.as_ptr()).cast();
            glBufferData(
                ARRAY_BUFFER,
                size_of_val(src) as isize,
                data,
                if frequent { DYNAMIC_DRAW } else { STATIC_DRAW },
            );
        }
    }

    unsafe fn draw(&self) {
        if self.vertices == 0 {
            return;
        }
        unsafe {
            glBindVertexArray(self.layout);
            glDrawArrays(TRIANGLES, 0, self.vertices);
        }
    }
}

pub(crate) struct Renderer {
    #[cfg(windows)]
    pub(crate) actor_draws: Option<Vec<(usize, [f64; 2], usize, Option<usize>)>>,
    #[cfg(windows)]
    draw_seat: usize,
    #[cfg(windows)]
    pub(crate) view_origins: [Option<[f64; 2]>; 2],
    #[cfg(windows)]
    pub(crate) verify_world_only: bool,
    pub(crate) comfort: i32,
    pub(crate) reticle_alpha: [u8; 2],
    peer_view: ([f64; 2], f64, f64),
    sky: Mesh,
    sky_params: i32,
    arena_sky: [i32;2],
    muzzle_light: i32,
    fittings: Mesh,
    supply_cases: Mesh,
    program: u32,
    walls: Mesh,
    floors: Mesh,
    scenery: [Mesh; 3],
    sprite: Mesh,
    textures: [Texture; TEXTURE_SLOTS],
    door_mask: Vec<bool>,
    scenery_revision: u64,
    pub(crate) dirty: bool,
    batch: Vec<Vertex>,
    camera: i32,
    optic: i32,
    magnification: i32,
    zoom: f64,
    eye: i32,
    screen: i32,
    kind: i32,
    pixels: i32,
    weather: i32,
    plane_light: i32,
    plane_ray: i32,
}

impl Renderer {
    fn operator_strip(&self, avatar: usize, group: usize, pose: Option<usize>) -> usize {
        let base = 300 + avatar * 8 + group;
        if let Some(action) = pose {
            let slot = 384 + avatar * 8 + action;
            if self.textures[slot].id != 0 {
                return slot;
            }
        }
        base
    }

    #[cfg(windows)]
    pub(crate) fn reset_scene(&mut self) {
        // Lobby cards and map assets share slot numbers. Drop only their GL names;
        // the shader, persistent meshes and current context survive the handoff.
        for texture in &mut self.textures {
            if texture.id != 0 {
                unsafe { gl::DeleteTextures(1, &texture.id); }
                *texture = Texture::default();
            }
        }
        self.view_origins = [None; 2];
        self.verify_world_only = false;
        self.dirty = true;
        self.reticle_alpha = [0; 2];
        self.comfort = 0;
    }

    pub(crate) fn set_texture(&mut self, slot: usize, id: u32, w: i32, h: i32) {
        if let Some(tex) = self.textures.get_mut(slot) {
            *tex = Texture { id, w, h };
        }
    }

    #[cfg(windows)]
    pub(crate) fn wall_atlas(&self) -> (u32, usize, usize) {
        let t = self.textures[0];
        (t.id, t.w as usize, t.h as usize)
    }

    pub(crate) unsafe fn new() -> Option<Self> {
        unsafe fn compile(kind: u32, source: &[u8]) -> Option<u32> {
            unsafe {
                let id = glCreateShader(kind);
                #[cfg(windows)]
                let prefix = "#version 330 core\n#define LITE_DESKTOP 1\n";
                #[cfg(target_os = "android")]
                let prefix = if kind == FRAGMENT_SHADER {
                    "#version 300 es\nprecision highp float;\n"
                } else { "#version 300 es\n" };
                let sources = [prefix.as_ptr(), source.as_ptr()];
                let sizes = [prefix.len() as i32, source.len() as i32];
                glShaderSource(id, 2, sources.as_ptr().cast(), sizes.as_ptr());
                glCompileShader(id);
                let mut ok = 0;
                glGetShaderiv(id, COMPILE_STATUS, &mut ok);
                if ok == 0 {
                    let mut log = [0u8; 2048];
                    let mut size = 0;
                    glGetShaderInfoLog(id, log.len() as i32, &mut size, log.as_mut_ptr().cast());
                    log_error(&log[..(size.max(0) as usize).min(log.len())]);
                    glDeleteShader(id);
                    None
                } else {
                    Some(id)
                }
            }
        }
        unsafe {
            let vs = compile(VERTEX_SHADER, SHADER_V)?;
            let fs = compile(FRAGMENT_SHADER, SHADER_F)?;
            let program = glCreateProgram();
            glAttachShader(program, vs);
            glAttachShader(program, fs);
            glLinkProgram(program);
            glDeleteShader(vs);
            glDeleteShader(fs);
            let mut linked = 0;
            glGetProgramiv(program, LINK_STATUS, &mut linked);
            if linked == 0 {
                return None;
            }
            glUseProgram(program);
            glUniform1i(glGetUniformLocation(program, b"image\0".as_ptr().cast()), 0);
            glActiveTexture(TEXTURE0);
            let u = |key: &[u8]| glGetUniformLocation(program, key.as_ptr().cast());
            let mut sky = Mesh::new();
            let mut verts = Vec::with_capacity(6);
            quad(
                &mut verts,
                [[-1., 1., 0.], [1., 1., 0.], [1., -1., 0.], [-1., -1., 0.]],
                FULL,
                0,
                1.,
            );
            sky.upload(&verts, false);
            Some(Self {
                #[cfg(windows)]
                actor_draws: None,
                #[cfg(windows)]
                draw_seat: 0,
                #[cfg(windows)]
                verify_world_only: false,
                #[cfg(windows)]
                view_origins: [None; 2],
                comfort: 0,
                reticle_alpha: [0; 2],
                peer_view: ([0.; 2], std::f64::consts::FRAC_PI_3, 1.),
                sky,
                sky_params: u(b"skyParams\0"),
                arena_sky: [u(b"arenaSkyTop\0"),u(b"arenaSkyBottom\0")],
                muzzle_light: u(b"muzzleLight\0"),
                fittings: Mesh::new(),
                supply_cases: Mesh::new(),
                program,
                walls: Mesh::new(),
                floors: Mesh::new(),
                scenery: std::array::from_fn(|_| Mesh::new()),
                sprite: Mesh::new(),
                textures: [Texture::default(); TEXTURE_SLOTS],
                door_mask: vec![],
                scenery_revision: 0,
                dirty: true,
                batch: Vec::with_capacity(6),
                camera: u(b"camera\0"),
                optic: u(b"optic\0"),
                magnification: u(b"magnification\0"),
                zoom: 1.,
                eye: u(b"eye\0"),
                screen: u(b"screen\0"),
                kind: u(b"kind\0"),
                pixels: u(b"pixels\0"),
                weather: u(b"weather\0"),
                plane_light: u(b"planeLight\0"),
                plane_ray: u(b"planeRay\0"),
            })
        }
    }

    unsafe fn rebuild(&mut self, game: &Match) {
        let scene = game.scene;
        let mut floors = Vec::new();
        let mut walls = Vec::new();
        let accents: Vec<_> = scene
            .rooms
            .iter()
            .map(|r| death_hand_lite_shell::geometry::floor_accent(&r.to_ascii_lowercase()) as i32)
            .collect();
        for y in 0..scene.height {
            for x in 0..scene.width {
                let c = &scene.cells[y * scene.width + x];
                let (ix, iy) = (x as i32, y as i32);
                let (x, y) = (x as f64, y as f64);
                let flat = |z| {
                    [
                        [x, y, z],
                        [x + 1., y, z],
                        [x + 1., y + 1., z],
                        [x, y + 1., z],
                    ]
                };
                let uvs = |scale| {
                    [
                        [x * scale, y * scale],
                        [(x + 1.) * scale, y * scale],
                        [(x + 1.) * scale, (y + 1.) * scale],
                        [x * scale, (y + 1.) * scale],
                    ]
                };
                if self.dirty && c.tile <= 0 {
                    // Two atlas indices, surface type and room tint in the existing vertex slot.
                    let surface = |day: i32, night: i32, kind: i32| {
                        64 + day.clamp(0, 47)
                            + 64 * night.clamp(0, 47)
                            + 4096 * kind
                            + 12288 * accents.get(c.room).copied().unwrap_or(5)
                    };
                    quad(
                        &mut floors,
                        flat(0.),
                        uvs(0.72),
                        surface(c.floor_day, c.floor_night, c.exterior as i32),
                        if c.exterior { 0.68 } else { 0.66 },
                    );
                    if let Some(tex) = c.ceiling.filter(|_| !c.exterior) {
                        quad(&mut floors, flat(1.), uvs(0.68), surface(tex, tex, 2), 1.);
                        // Exposed edges use the same roof thickness as the PC wall rays.
                        // Batch once with the static world, never across a solid wall.
                        if scene.arena_sky.is_some() {
                            for (dx,dy,a,b) in [
                                (-1,0,[x,y],[x,y+1.]), (1,0,[x+1.,y],[x+1.,y+1.]),
                                (0,-1,[x,y],[x+1.,y]), (0,1,[x,y+1.],[x+1.,y+1.]),
                            ] {
                                let (nx,ny)=(ix+dx,iy+dy);
                                if nx<0 || ny<0 || nx as usize>=scene.width || ny as usize>=scene.height {continue;}
                                let adjacent=&scene.cells[ny as usize*scene.width+nx as usize];
                                if adjacent.tile==0 && adjacent.exterior {
                                    quad(&mut floors,[[a[0],a[1],1.18],[b[0],b[1],1.18],
                                        [b[0],b[1],1.],[a[0],a[1],1.]],
                                        [[0.,0.],[1.,0.],[1.,0.18],[0.,0.18]],32,if dx==0 {0.66} else {0.52});
                                }
                            }
                        }
                    }
                }
                let tile = game.grid.tile_at(ix, iy);
                if tile == 0 {
                    continue;
                }
                let top = game.scene.wall_heights.get(iy as usize*game.scene.width+ix as usize).copied().unwrap_or(1.) as f64;
                for (dx, dy, a, b) in [
                    (-1, 0, [x, y], [x, y + 1.]),
                    (1, 0, [x + 1., y], [x + 1., y + 1.]),
                    (0, -1, [x, y], [x + 1., y]),
                    (0, 1, [x, y + 1.], [x + 1., y + 1.]),
                ] {
                    if game.grid.tile_at(ix + dx, iy + dy) == 0 {
                        quad(
                            &mut walls,
                            [
                                [a[0], a[1], top],
                                [b[0], b[1], top],
                                [b[0], b[1], 0.],
                                [a[0], a[1], 0.],
                            ],
                            FULL,
                            if tile == 4 { 3 } else { c.wall.max(0) },
                            if dx == 0 { 0.86 } else { 0.70 },
                        );
                    }
                }
            }
        }
        if self.dirty || self.scenery_revision != game.scenery_revision {
            unsafe {
                self.rebuild_fittings(game);
            }
        }
        if self.dirty {
            unsafe {
                self.upload_static_world(game, &floors);
            }
        }
        unsafe {
            self.walls.upload(&walls, false);
        }
        self.dirty = false;
        self.door_mask.clone_from(&game.doors_open);
    }
    unsafe fn rebuild_fittings(&mut self, game: &Match) {
        let mut furniture = vec![];
        for (i, p) in game.rules.props.iter().enumerate() {
            if game.prop_broken(i) {
                continue;
            }
            let (s, c) = p.angle.sin_cos();
            let pt = |x: f64, y: f64, z: f64| [p.xy[0] + x * c - y * s, p.xy[1] + x * s + y * c, z];
            let mut block = |x: f64, y: f64, z: f64, w: f64, l: f64, h: f64| {
                let floor = [
                    pt(x, y, z),
                    pt(x + w, y, z),
                    pt(x + w, y + l, z),
                    pt(x, y + l, z),
                ];
                let top = floor.map(|[x, y, z]| [x, y, z + h]);
                quad(&mut furniture, top, FULL, 0, 0.98);
                for i in 0..4 {
                    let j = (i + 1) % 4;
                    quad(
                        &mut furniture,
                        [top[i], top[j], floor[j], floor[i]],
                        FULL,
                        0,
                        0.72 + i as f64 * 0.04,
                    );
                }
            };
            let (w, l, h) = (p.w, p.l, p.h);
            match furniture_type(p) {
                1 => block(-w / 2., -l / 2., 0., w, l, h.max(0.16)),
                shape @ (2 | 3) => {
                    let z = h * if shape == 2 { 0.49 } else { 0.82 };
                    block(-w / 2., -l / 2., z, w, l, h * 0.12);
                    let leg = w.min(l) * 0.13;
                    for x in [-w * 0.46, w * 0.46 - leg] {
                        for y in [-l * 0.46, l * 0.46 - leg] {
                            block(x, y, 0., leg, leg, z);
                        }
                    }
                    if shape == 2 && !p.key.contains("stool") {
                        block(-w / 2., l * 0.35, z, w, l * 0.15, h - z);
                    }
                }
                _ => {}
            }
        }
        let mut cases = Vec::with_capacity(60);
        for (kind, sizes, cells) in [
            ("ammo",game.rules.ammo_case,[1,1,1,0,2]),
            ("box",game.rules.mystery_case,[4,5,4,3,6]),
        ] {
            if game.mode == Mode::Deathmatch {break;}
            let Some(box_def)=game.rules.stations.iter().find(|s|s.kind==kind) else {continue;};
            supply_case(&mut cases, box_def.xy, sizes, cells);
        }
        unsafe {
            self.fittings.upload(&furniture, false);
            self.supply_cases.upload(&cases, false);
        }
        self.scenery_revision = game.scenery_revision;
    }
    unsafe fn upload_static_world(
        &mut self,
        game: &Match,
        floors: &[Vertex],
    ) {
        let mut facade: [Vec<Vertex>; 3] = std::array::from_fn(|_| Vec::new());
        for (face, &[l,t,r,b]) in game.scene.facades.iter().zip(&game.rules.facade_uvs) {
            quad(
                &mut facade[face.material as usize],
                face.vertices,
                [[l,t],[r,t],[r,b],[l,b]],
                0,
                face.shade,
            );
        }
        unsafe {
            self.floors.upload(floors, false);
            for (mesh, data) in self.scenery.iter_mut().zip(facade.iter()) {
                mesh.upload(data, false);
            }
        }
    }

    unsafe fn texture(&self, slot: usize, kind: i32) -> bool {
        let Some(t) = self.textures.get(slot).filter(|t| t.id > 0) else {
            return false;
        };
        unsafe {
            glBindTexture(TEXTURE_2D, t.id);
            glUniform1i(self.kind, kind);
            glUniform2f(self.pixels, t.w as f32, t.h as f32);
        }
        true
    }

    unsafe fn actor(&mut self, pos: [f64; 2], yaw: f64, size: f64, sprite: usize, light: f64) {
        unsafe {
            self.actor_frame(pos, yaw, size, sprite, light, None, 0., 1., 0.);
        }
    }
    unsafe fn actor_frame(
        &mut self,
        pos: [f64; 2],
        yaw: f64,
        size: f64,
        sprite: usize,
        light: f64,
        dir: Option<usize>,
        z: f64,
        vertical_scale: f64,
        shear: f64,
    ) {
        unsafe {self.actor_rotated(pos,yaw,size,sprite,light,dir,z,vertical_scale,shear,1.,0.)}
    }
    unsafe fn actor_rotated(&mut self,pos:[f64;2],yaw:f64,size:f64,sprite:usize,light:f64,
        dir:Option<usize>,z:f64,vertical_scale:f64,shear:f64,widen:f64,roll:f64) {
        let player = (300..324).contains(&sprite) || (384..408).contains(&sprite);
        let (size, width_scale) = if player && dir.is_some() {
            let (view, fov, aspect) = self.peer_view;
            let Some([h, scale]) =
                death_hand_lite_shell::arena::peer_canvas(view, yaw, fov, aspect, pos)
            else {
                return;
            };
            (h, scale)
        } else {
            (size, 1.)
        };
        let Some(tex) = self.textures.get(sprite).copied().filter(|t| t.id != 0) else {
            return;
        };
        let ratio = if dir.is_some() {
            0.8
        } else if sprite >= 160 {
            tex.w as f64 / tex.h.max(1) as f64
        } else {
            (tex.w as f64 / tex.h.max(1) as f64).clamp(0.23, 0.85)
        };
        let d = size * ratio * width_scale * widen * 0.5;
        let (s, c) = yaw.sin_cos();
        let [x, y] = pos;
        let height = size * vertical_scale;
        let (view, fov, _) = self.peer_view;
        if !death_hand_lite_shell::geometry::billboard_visible(
            [x - view[0], y - view[1]],
            [c, s],
            (fov * 0.5).tan(),
            d + height * (shear.abs()+roll.sin().abs()),
        ) {
            return;
        }
        if !unsafe { self.texture(sprite, 0) } {
            return;
        }
        let lift = z + if dir.is_some() { -height * 0.0625 } else { 0. };
        let uv = if let Some(d) = dir {
            let Some(cell) = tex.facing(d) else { return };
            cell
        } else {
            FULL
        };
        #[cfg(windows)]
        if (player || sprite == 130) && let Some(trace) = &mut self.actor_draws {
            trace.push((self.draw_seat, pos, sprite, dir));
        }
        self.batch.clear();
        let (sr,cr)=roll.sin_cos();
        let vertex=|side:f64,h:f64| {
            let side=side+h*shear;let up=h+lift-z;
            let across=side*cr-up*sr;
            [x-s*across,y+c*across,z+side*sr+up*cr]
        };
        quad(
            &mut self.batch,
            [vertex(-d,height),vertex(d,height),vertex(d,0.),vertex(-d,0.)],
            uv,
            -1,
            light,
        );
        unsafe {
            self.sprite.upload(&self.batch, true);
            self.sprite.draw();
        }
    }

    // Floor, terminals and case share one untextured depth-tested pass per viewport.
    unsafe fn objectives(&mut self,game:&Match,yaw:f64) {
        let h=game.hardpoint_hud();
        let r=game.search_hud();
        if h[0]==0 && (r[0]==0 || r[5]!=0) {return;}
        let at=|data:&[i32],i:usize|[data[i] as f64*0.001,data[i+1] as f64*0.001];
        self.batch.clear();
        let disk=|v:&mut Vec<Vertex>,[x,y]:[f64;2],a:f64,mat:i32|{
            let z=0.016;
            quad(v,[[x-a,y-a,z],[x+a,y-a,z],[x+a,y+a,z],[x-a,y+a,z]],FULL,mat,1.);
        };
        let (sn,cs)=yaw.sin_cos();
        let face=|v:&mut Vec<Vertex>,[x,y]:[f64;2],width:f64,bottom:f64,top:f64,mat:i32,shade:f64|{
            let u=sn*width*0.5;
            let t=cs*width*0.5;
            quad(v,[[x+u,y-t,top],[x-u,y+t,top],[x-u,y+t,bottom],[x+u,y-t,bottom]],FULL,mat,shade);
        };
        if h[0]>0 {
            disk(&mut self.batch,at(&h,8),2.2,if h[5]!=0 {3}else{h[1]+1});
        }else{
            for n in 0..2 {
                let center=at(&r,8+2*n);
                let mat=if r[7]==n as i32 {1}else{4+n as i32};
                disk(&mut self.batch,center,1.2,mat);
                let pulse=if mat==1 && game.seconds%0.7<0.35 {1.}else{0.};
                face(&mut self.batch,center,0.70,0.,0.18,24+mat,0.);
                face(&mut self.batch,center,0.45,0.17,0.51,30+mat,pulse);
                face(&mut self.batch,center,0.216,0.98,1.061,36+mat,pulse);
                face(&mut self.batch,center,0.49,0.49,0.98,6+mat,n as f64);
            }
            if r[14]<0 {
                let case=at(&r,12);
                let mat=if r[7]<0 {4}else{1};
                face(&mut self.batch,case,0.24,0.28,0.38,12+mat,1.);
                face(&mut self.batch,case,0.64,0.01,0.30,18+mat,1.);
            }
        }
        unsafe {
            glDepthMask(0);
            glUniform1i(self.kind,14);
            self.sprite.upload(&self.batch,true);
            self.sprite.draw();
            glUniform1i(self.kind,0);
            glDepthMask(1);
        }
    }

    unsafe fn view(&mut self, game: &Match, seat: usize, left: i32, w: i32, h: i32) {
        #[cfg(windows)]
        { self.draw_seat = seat; }
        self.reticle_alpha[seat] = 0;
        let p = &game.players[seat];
        let replay = game.replay(seat);
        let observing = game.observer(seat);
        let live = game.observer_camera(seat);
        if p.hp <= 0. && game.mode == Mode::Deathmatch && replay.is_none() && live.is_none() {
            unsafe {
                glClearColor(0., 0., 0., 1.);
                glClear(COLOR_DEPTH);
            }
            return;
        }
        let mut historic;
        let camera = if let Some((k, f)) = replay {
            historic = p.clone();
            f.actor(k).apply_camera(&mut historic);
            &historic
        } else if let Some(view)=live.as_ref() {
            view
        } else {
            p
        };
        let pos = if p.hp > 0. && replay.is_none() {
            game.camera_xy(p)
        } else {
            camera.xy
        };
        let shoulder = camera.third_person && pos != camera.xy;
        #[cfg(windows)]
        let pos = self.view_origins[seat].unwrap_or(pos);
        if camera.hp > 0. && replay.is_none() {
            self.reticle_alpha[seat] = crate::hit_marker::reticle_alpha(shoulder, camera.ads);
        }
        let fov = std::f64::consts::PI
            * (1.0 / 3.0 * (1. - camera.ads) + camera.ads / if shoulder { 4. } else { 4.4 });
        self.peer_view = (pos, fov, w as f64 / h.max(1) as f64);
        let t = ((camera.ads-0.15)/0.85).clamp(0.,1.);
        self.zoom = if shoulder || camera.reload>0. || camera.knife>0. || camera.throw_anim>0. || camera.heal>0. {1.}
            else {1.+(game.rules.weapons[camera.weapon].magnification()-1.)*t*t*(3.-2.*t)};
        let outdoor=|x:i32,y:i32| x>=0 && y>=0 && (x as usize)<game.scene.width && (y as usize)<game.scene.height
            && game.scene.cells[y as usize*game.scene.width+x as usize].exterior;
        let (x,y)=((pos[0]-0.5).floor() as i32,(pos[1]-0.5).floor() as i32);
        let (u,v)=((pos[0]-0.5-x as f64) as f32,(pos[1]-0.5-y as f64) as f32);
        let b=|x,y| if outdoor(x,y){1.}else{0.};
        let sky_exposure=(b(x,y)*(1.-u)+b(x+1,y)*u)*(1.-v)+(b(x,y+1)*(1.-u)+b(x+1,y+1)*u)*v;
        let show_castle=!game.scene.facades.is_empty() && (-4..=4).any(|dy|
            (-4..=4).any(|dx| outdoor(x+dx,y+dy) && game.grid.tile_at(x+dx,y+dy)==0));
        unsafe {
            glClearColor(0.025,0.028,0.034,1.);
            glClear(COLOR_DEPTH);
            glUseProgram(self.program);
            glUniform1f(
                self.muzzle_light,
                if self.comfort & 3 != 0 {
                    0.
                } else {
                    (camera.fire_flash / 0.09).clamp(0., 1.) as f32 * 0.28
                },
            );
            glUniform4f(
                self.camera,
                pos[0] as f32,
                pos[1] as f32,
                camera.yaw.cos() as f32,
                camera.yaw.sin() as f32,
            );
            glUniform2f(
                self.optic,
                (1. / (fov * 0.5).tan()) as f32,
                (camera.pitch * 2.) as f32,
            );
            glUniform1i(self.screen, 0);
            glUniform1f(self.magnification,self.zoom as f32);
            let half=(fov*0.5).tan()/self.zoom;
            let dx=2.*half/w.max(1) as f64;
            glUniform2f(self.plane_ray,dx as f32,(-half-dx*left as f64) as f32);
            glUniform1f(self.eye, camera.eye() as f32);
            glUniform1f(self.weather, sky_exposure);
            let (sun, flicker, night) =
                death_hand_lite_shell::geometry::floor_lighting(game.seconds);
            let arena = game.scene.arena_sky;
            for (index, uniform) in self.arena_sky.into_iter().enumerate() {
                let color=arena.map_or(0,|colors| colors[index]);
                let component=|shift:u32| ((color>>shift)&255) as f32/255.;
                glUniform4f(uniform,component(16),component(8),component(0),component(24));
            }
            glUniform4f(
                self.plane_light,
                if arena.is_some(){0.96}else{sun},
                if self.comfort & 1 != 0 { 0.45 } else { flicker },
                (arena.is_none()&&night) as u8 as f32,
                (arena.is_none()&&game.scene.facades.is_empty()) as u8 as f32,
            );
            {
                glDisable(DEPTH_TEST);
                glDepthMask(0);
                glDisable(BLEND);
                glUniform1i(self.screen, 1);
                glUniform1i(self.kind, 3);
                glUniform2f(
                    self.sky_params,
                    (camera.pitch*self.zoom) as f32,
                    (!game.scene.facades.is_empty()) as i32 as f32,
                );
                self.sky.draw();
                glUniform1i(self.screen, 0);
            }
            glEnable(DEPTH_TEST);
            glDepthMask(1);
            glDisable(BLEND);
            if self.texture(0, 1) {
                self.floors.draw();
                self.walls.draw();
            }
            if show_castle {
                for idx in 0..3 {
                    if self.texture(1 + idx, 2) {
                        self.scenery[idx].draw();
                    }
                }
            }
            glEnable(BLEND);
            glBlendFunc(SRC_ALPHA, ONE_MINUS_SRC_ALPHA);
            // Depth-test footprints against the environment without writing an invisible occluder.
            self.batch.clear();
            let mut shadow = |xy: [f64; 2], facing: f64, prone: bool| {
                let (s, c) = facing.sin_cos();
                let (rx, ry) = if prone { (0.50, 0.24) } else { (0.17, 0.25) };
                let pt = |x: f64, y: f64| {
                    [
                        xy[0] + c * x * rx - s * y * ry,
                        xy[1] + s * x * rx + c * y * ry,
                        0.006,
                    ]
                };
                quad(
                    &mut self.batch,
                    [pt(-1., -1.), pt(1., -1.), pt(1., 1.), pt(-1., 1.)],
                    FULL,
                    0,
                    1.,
                );
            };
            if let Some((killer, frame)) = replay {
                for (i, a) in frame.iter().enumerate() {
                    if i != killer && a.hp > 0. {
                        shadow(a.xy, a.yaw, a.stance == 2);
                    }
                }
            } else {
                for a in &game.players {
                    if !ptr::eq(a, camera) && a.hp > 0. {
                        shadow(a.xy, a.yaw, a.stance == 2);
                    }
                }
                for e in &game.enemies {
                    if e.hp > 0.
                        && (e.crew || game.mode == Mode::Deathmatch)
                        && death_hand_lite_shell::arena::distance(pos, e.xy) < 32.
                    {
                        shadow(e.xy, e.yaw, false);
                    }
                }
            }
            if !self.batch.is_empty() {
                glDepthMask(0);
                glUniform1i(self.kind, 4);
                self.sprite.upload(&self.batch, true);
                self.sprite.draw();
                glDepthMask(1);
                glUniform1i(self.kind, 0);
            }
            if self.texture(175, 8) || self.texture(0, 1) {
                self.fittings.draw();
            }
            if self.texture(CASE_ATLAS, 8) || self.texture(0, 1) {
                self.supply_cases.draw();
            }
            if replay.is_none()
                && self.comfort & 4 == 0
                && !game.corpses.is_empty()
                && self.texture(408, 0)
            {
                self.batch.clear();
                let rows = game.rules.corpse_sizes.len().div_ceil(4) as f64;
                for b in &game.corpses {
                    if self.comfort & 1 == 0 && b.falling(game.seconds).is_some(){continue;}
                    let dx = b.xy[0] - pos[0];
                    let dy = b.xy[1] - pos[1];
                    if dx * dx + dy * dy > 45. * 45. {
                        continue;
                    }
                    let [w, l] = game.rules.corpse_sizes[b.frame];
                    let (at, angle, width, length) = b.pose(game.seconds, self.comfort & 1 != 0);
                    let (w, l) = (w * width * 0.5, l * length * 0.5);
                    let (s, c) = angle.sin_cos();
                    let pt = |x, y| [at[0] + x * c - y * s, at[1] + x * s + y * c, 0.009];
                    let u = (b.frame % 4) as f64 / 4.;
                    let v = (b.frame / 4) as f64 / rows;
                    let uv = [
                        [u, v],
                        [u + 0.25, v],
                        [u + 0.25, v + 1. / rows],
                        [u, v + 1. / rows],
                    ];
                    quad(
                        &mut self.batch,
                        [pt(-w, l), pt(w, l), pt(w, -l), pt(-w, -l)],
                        uv,
                        0,
                        0.96,
                    );
                }
                if !self.batch.is_empty() {
                    self.sprite.upload(&self.batch, true);
                    self.sprite.draw();
                }
            }
            if game.mode != Mode::Deathmatch {
                for (i,s) in game.rules.stations.iter().enumerate() {
                    if !game.station_room_open(s.room) {continue;}
                    let slot = match s.kind.as_str() {
                        "power" => POWER_MARKER + usize::from(game.power),
                        "trap" => TRAP_MARKER + usize::from(game.trap_running(i)),
                        "perk" if !game.rules.perk_panels.iter().any(|(_,r)|Some(*r)==s.room) =>
                            if camera.quick_reload_active() { PERK_PURCHASED } else {361},
                        _ => continue,
                    };
                    self.actor(s.xy,camera.yaw,if s.kind=="perk" {0.42} else {0.25},slot,1.);
                }
                let perk=if camera.quick_reload_active() { PERK_PURCHASED } else {361};
                if self.texture(perk,0) {
                    self.batch.clear();
                    for (verts,room) in &game.rules.perk_panels {
                        if game.station_room_open(Some(*room)) {
                            quad(&mut self.batch,*verts,FULL,0,1.);
                        }
                    }
                    if !self.batch.is_empty() {
                        self.sprite.upload(&self.batch,true);
                        self.sprite.draw();
                    }
                }
                // World z and horizontal FOV use different scale factors in this projection.
                let lens_ratio = w as f64 / (2. * h.max(1) as f64 * (fov * 0.5).tan());
                for (verts, weapon) in &game.rules.panels {
                    let slot = WALL_ART_SLOT + weapon;
                    if !self.texture(slot, 0) {
                        continue;
                    }
                    self.batch.clear();
                    quad(&mut self.batch, fit_panel(*verts, self.textures[slot], lens_ratio,game.players.len()>1), FULL, 0, 1.);
                    self.sprite.upload(&self.batch, true);
                    self.sprite.draw();
                }
            }
            if replay.is_none() && game.mode==Mode::Deathmatch {self.objectives(game,camera.yaw);}
            if !game.loot.is_empty() || !game.drops.is_empty() {
                self.batch.clear();
                let mut marker = |pos: [f64; 2], radius: f64, shade: f64| {
                    let [x,y]=pos;
                    let z=0.025;
                    quad(&mut self.batch, [[x-radius,y-radius,z],[x+radius,y-radius,z],
                        [x+radius,y+radius,z],[x-radius,y+radius,z]], FULL, 0, shade);
                };
                for &(at, k, ttl) in &game.loot {
                    marker(at, if k == 11 {0.32} else {0.31}, ttl.clamp(0., 1.));
                }
                for drop in &game.drops {
                    marker(drop.xy, 0.23, 0.44);
                }
                glDepthMask(0);
                glUniform1i(self.kind, 6);
                self.sprite.upload(&self.batch, true);
                self.sprite.draw();
                glDepthMask(1);
            }
            // First-person textures include arms. Batch the world pickups as low cases.
            if !game.drops.is_empty() && self.texture(CASE_ATLAS, 8) {
                self.batch.clear();
                for d in &game.drops {
                    let size = if game.rules.weapons[d.weapon].sidearm { 0.26 } else { 0.38 };
                    supply_case(&mut self.batch, d.xy, [0., size, 0.18, 0.12], [1,1,1,0,2]);
                }
                self.sprite.upload(&self.batch, true);
                self.sprite.draw();
            }
            for &(pos, k, _) in &game.loot {
                if k == 11 && self.texture(351,0) {
                    self.batch.clear();
                    let phase=game.seconds*0.42;
                    for side in 0..4 {
                        let (s,c)=(phase+side as f64*std::f64::consts::FRAC_PI_2).sin_cos();
                        let (n,e)=(c,-s);
                        quad(&mut self.batch,
                            [[pos[0],pos[1],0.68],[pos[0]+c*0.18,pos[1]+s*0.18,0.31],[pos[0],pos[1],0.04],[pos[0]+e*0.18,pos[1]+n*0.18,0.31]],
                            FULL,0,0.72+side as f64*0.08);
                    }
                    self.sprite.upload(&self.batch,true);
                    self.sprite.draw();
                } else {
                    let scale = match k { 9 | 10 => 0.39, 3..=5 => 0.30, _ => 0.35 };
                    self.actor_frame(pos, camera.yaw, scale, 340 + k, 1., None, 0.055, 1., 0.);
                }
            }
            for m in &game.missiles {
                if m.kind == 1 && m.active {
                    self.actor(m.xy,camera.yaw,0.42,410+((game.seconds*9.) as usize%5),1.);
                } else { self.actor(m.xy, camera.yaw, 0.19, PROJECTILE_ART + m.kind, 1.); }
            }
            if replay.is_none() && !game.blasts.is_empty() {
                glDepthMask(0);
                for &(xy, born, size) in &game.blasts {
                    let t = ((game.seconds - born) / 0.55).clamp(0., 0.999);
                    let height = if self.comfort & 1 != 0 {
                        size * 0.7
                    } else {
                        size * (0.42 + t * 0.7)
                    };
                    self.actor(xy, camera.yaw, height, 409 + (t * 8.) as usize, 1.);
                }
                glDepthMask(1);
            }
            let (view_sin, view_cos) = camera.yaw.sin_cos();
            if replay.is_none() && !game.impacts.is_empty() && self.texture(417,0) {
                let tex=self.textures[417];
                let (pad_u,pad_v)=(0.5/tex.w as f64,0.5/tex.h as f64);
                self.batch.clear();
                for fx in &game.impacts {
                    let (dx,dy)=(fx.xy[0]-pos[0],fx.xy[1]-pos[1]);
                    if dx*view_cos+dy*view_sin<0.04 || dx*dx+dy*dy>2304. {continue;}
                    let t=((game.seconds-fx.born)/0.30).clamp(0.,0.999);
                    let half=0.5*fx.size*(if self.comfort&1!=0 {1.} else {1.+0.36*t});
                    let (u,v)=(fx.column as f64/5.,(t*4.).floor()/4.);
                    let point=|right:f64,up:f64|[fx.xy[0]-view_sin*half*right,fx.xy[1]+view_cos*half*right,fx.z+half*up];
                    quad(&mut self.batch,[point(-1.,1.),point(1.,1.),point(1.,-1.),point(-1.,-1.)],
                        [[u+pad_u,v+pad_v],[u+0.2-pad_u,v+pad_v],[u+0.2-pad_u,v+0.25-pad_v],[u+pad_u,v+0.25-pad_v]],0,1.-t*0.23);
                }
                if !self.batch.is_empty() {
                    glDepthMask(0);self.sprite.upload(&self.batch,true);self.sprite.draw();glDepthMask(1);
                }
            }
            let in_view = |xy: [f64; 2]| {
                let dx = xy[0] - pos[0];
                let dy = xy[1] - pos[1];
                dx * view_cos + dy * view_sin >= -1. && dx * dx + dy * dy < 1500.
            };
            for (i, pane) in game.rules.windows.iter().enumerate() {
                if !in_view(pane.xy) {
                    continue;
                }
                let Some(frame) = game.window_frame(i) else {
                    continue;
                };
                if !self.texture(180 + frame, 0) {
                    continue;
                }
                let pt = |t, z| {
                    let face = if pane.high { 1.004 } else { -0.004 };
                    let x = pane.cell[0] as f64;
                    let y = pane.cell[1] as f64;
                    if pane.x_side {
                        [x + face, y + t, z]
                    } else {
                        [x + t, y + face, z]
                    }
                };
                let [a, b] = pane.offsets;
                self.batch.clear();
                quad(
                    &mut self.batch,
                    [pt(a, 0.87), pt(b, 0.87), pt(b, 0.15), pt(a, 0.15)],
                    FULL,
                    0,
                    0.88,
                );
                self.sprite.upload(&self.batch, true);
                self.sprite.draw();
            }
            if game.mode != Mode::Deathmatch {
                for (i, b) in game.rules.breaches.iter().enumerate() {
                    if !in_view(b.xy) {
                        continue;
                    }
                    let frac = game.breach_hp[i] / b.max;
                    if !self.texture(
                        362 + if frac > 0.65 {
                            2
                        } else if frac > 0.25 {
                            1
                        } else {
                            0
                        },
                        0,
                    ) {
                        continue;
                    }
                    let (s, c) = ((b.xy[0] * 13. + b.xy[1] * 7.) * 0.17).sin_cos();
                    let pt =
                        |x: f64, y: f64| [b.xy[0] + x * c - y * s, b.xy[1] + x * s + y * c, 0.012];
                    self.batch.clear();
                    quad(
                        &mut self.batch,
                        [
                            pt(-0.525, -0.39),
                            pt(0.525, -0.39),
                            pt(0.525, 0.39),
                            pt(-0.525, 0.39),
                        ],
                        FULL,
                        0,
                        0.88,
                    );
                    self.sprite.upload(&self.batch, true);
                    self.sprite.draw();
                }
            }
            for (i, prop) in game.rules.props.iter().enumerate() {
                let Some(frame) = game.prop_frame(i) else {
                    continue;
                };
                let broken = game.prop_broken(i);
                let dx = prop.xy[0] - pos[0];
                let dy = prop.xy[1] - pos[1];
                if dx * camera.yaw.cos() + dy * camera.yaw.sin() < -1.
                    || dx * dx + dy * dy > 1500.
                    || !broken && furniture_type(prop) != 0
                {
                    continue;
                }
                if if broken { prop.debris_flat } else { prop.flat } {
                    if !self.texture(180 + frame, 0) {
                        continue;
                    }
                    let (s, c) = prop.angle.sin_cos();
                    let pt = |x: f64, y: f64| {
                        [
                            prop.xy[0] + x * c - y * s,
                            prop.xy[1] + x * s + y * c,
                            0.015,
                        ]
                    };
                    let (w, l) = if broken {
                        (
                            prop.debris_size[1].max(0.42) / 2.,
                            prop.debris_size[2].max(0.32) / 2.,
                        )
                    } else {
                        (prop.w / 2., prop.l / 2.)
                    };
                    self.batch.clear();
                    quad(
                        &mut self.batch,
                        [pt(-w, -l), pt(w, -l), pt(w, l), pt(-w, l)],
                        FULL,
                        0,
                        0.92,
                    );
                    self.sprite.upload(&self.batch, true);
                    self.sprite.draw();
                } else {
                    self.actor(
                        prop.xy,
                        camera.yaw,
                        if broken { prop.debris_size[0] } else { prop.h },
                        180 + frame,
                        0.93,
                    );
                }
            }
            let angle = |at: [f64; 2], yaw: f64| {
                ((((pos[1] - at[1]).atan2(pos[0] - at[0]) - yaw) / (std::f64::consts::FRAC_PI_4)
                    + 0.5)
                    .floor() as i32
                    & 7) as usize
            };
            let group = |i: usize| game.rules.weapons[i].art_group;
            if let Some((killer, frame)) = replay {
                for (i, a) in frame.iter().enumerate() {
                    if i == killer || a.hp <= 0. {
                        continue;
                    }
                    let g = if a.skin > 0 && game.rules.weapons[a.weapon].id == "bunker_pistol" {
                        5 + a.skin
                    } else {
                        group(a.weapon)
                    };
                    let slot = self.operator_strip(a.avatar, g, a.pose);
                    if self.textures[slot].id != 0 {
                        let [skew, height] = death_hand_lite_shell::arena::pose_motion(
                            angle(a.xy, a.yaw),
                            a.stance,
                            a.pose,
                            a.stride,
                            a.shot / 0.09,
                            a.action,
                            group(a.weapon) == 1,
                            game.rules.weapons[a.weapon].reload_commit,
                        );
                        self.actor_frame(
                            a.xy,
                            camera.yaw,
                            0.96,
                            slot,
                            1.,
                            Some(angle(a.xy, a.yaw)),
                            a.z,
                            height,
                            skew,
                        );
                    } else {
                        self.actor(a.xy, camera.yaw, 0.96, 130, 1.);
                    }
                }
            } else {
                if self.comfort & 1 == 0 {
                    for b in game.corpses.iter().rev() {
                        let Some((at,yaw,ease,roll))=b.falling(game.seconds) else {
                            if game.seconds-b.born>0.61 {break} else {continue}
                        };
                        if in_view(at) {
                            self.actor_rotated(at,camera.yaw,b.size,270+b.class,0.92,Some(angle(at,yaw)),0.,
                                1.-0.65*ease,0.,1.+0.12*ease,roll);
                        }
                    }
                }
                for b in &game.fallen {
                    let age=game.seconds-b.born;
                    if !in_view(b.xy) || (self.comfort&4!=0 && (age>=0.48 || self.comfort&1!=0)){continue;}
                    let slot=300+b.avatar*8+b.group;
                    if !self.texture(slot,0){continue;}
                    let dir=angle(b.xy,b.facing);
                    let Some(uv) = self.textures[slot].facing(dir) else { continue };
                    let t=if self.comfort&1!=0{1.}else{(age/0.48).clamp(0.,1.)};
                    let (s,c)=(t*t*(3.-2.*t)*std::f64::consts::FRAC_PI_2).sin_cos();
                    let (dy,dx)=b.tilt.sin_cos();
                    let sign=if view_cos*dx+view_sin*dy>=0.{1.}else{-1.};
                    let (wx,wy)=((-view_sin*(1.-t)-dy*sign*t)*0.38,(view_cos*(1.-t)+dx*sign*t)*0.38);
                    let pt=|u:f64,v:f64|[b.xy[0]+wx*u+dx*b.reach*s*v,b.xy[1]+wy*u+dy*b.reach*s*v,0.015+b.height*c*v];
                    self.batch.clear();
                    quad(&mut self.batch,[pt(-1.,0.9375),pt(1.,0.9375),pt(1.,-0.0625),pt(-1.,-0.0625)],
                        uv,0,0.92);
                    self.sprite.upload(&self.batch,true);self.sprite.draw();
                }
                for (i, e) in game.enemies.iter().enumerate() {
                    if observing==Some(i+game.players.len()) || e.hp <= 0. || death_hand_lite_shell::arena::distance(pos, e.xy) > 45. {
                        continue;
                    }
                    let base = 80 + e.class * 2;
                    let facing = angle(e.xy, e.yaw);
                    let operator = game.mode == Mode::Deathmatch || e.crew;
                    let (pose, reload) = if operator {
                        e.reload_pose(game.seconds, &game.rules.weapons[e.weapon])
                    } else { (None, 0.) };
                    let directional = if operator {
                        self.operator_strip(e.avatar(), group(e.weapon), pose)
                    } else {
                        270 + e.class
                    };
                    if self.textures[directional].id != 0
                    {
                        let [hit,scale]=if self.comfort&1==0 {e.body_hit.pose(game.seconds,camera.yaw)}else{[0.,1.]};
                        let [shear, height] = if operator {
                            death_hand_lite_shell::arena::pose_motion(
                                facing, 0, pose, e.stride(), e.attack / 0.18,
                                [reload, e.melee_phase(), 0.], group(e.weapon)==1, game.rules.weapons[e.weapon].reload_commit,
                            )
                        } else { [e.zombie_lean(), 1.] };
                        self.actor_frame(
                            e.xy,
                            camera.yaw,
                            e.size,
                            directional,
                            if e.hurt > 0. { 1.07 } else { 0.92 },
                            Some(facing),
                            0.,
                            (1.-0.035*e.hit_pulse())*scale*height,
                            if operator {shear+hit} else {shear},
                        );
                        continue;
                    }
                    let sprite = if game.mode == Mode::Deathmatch || e.crew {
                        130
                    } else if e.attack > 0.05 && self.textures[base + 1].id > 0 {
                        base + 1
                    } else {
                        base
                    };
                    self.actor(
                        e.xy,
                        camera.yaw,
                        e.size,
                        sprite,
                        if e.hurt > 0. { 1.07 } else { 0.92 },
                    );
                }
                for (j,other) in game.players.iter().enumerate() {
                    if observing!=Some(j) && !ptr::eq(other, camera) && other.hp > 0. {
                        let g = if other.skin > 0
                            && game.rules.weapons[other.weapon].id == "bunker_pistol"
                        {
                            5 + other.skin
                        } else {
                            group(other.weapon)
                        };
                        let skin = if game.rules.weapons[other.weapon].id == "bunker_pistol" {
                            other.skin
                        } else {
                            0
                        };
                        let pose = player_pose(
                            group(other.weapon),
                            other.stance,
                            skin,
                            other.reload,
                            other.knife,
                            other.throw_anim,
                        );
                        let slot = self.operator_strip(other.character, g, pose);
                        if self.textures[slot].id != 0 {
                            let [skew, height] = death_hand_lite_shell::arena::pose_motion(
                                angle(other.xy, other.yaw),
                                other.stance,
                                pose,
                                other.stride,
                                other.fire_flash / 0.09,
                                other.action_phase(),
                                group(other.weapon) == 1,
                                game.rules.weapons[other.weapon].reload_commit,
                            );
                            let [hit,scale]=if self.comfort&1==0 {other.body_hit.pose(game.seconds,camera.yaw)}else{[0.,1.]};
                            self.actor_frame(
                                other.xy,
                                camera.yaw,
                                0.96,
                                slot,
                                1.,
                                Some(angle(other.xy, other.yaw)),
                                other.z,
                                height*scale,
                                skew+hit,
                            );
                        } else {
                            self.actor(other.xy, camera.yaw, 0.96, 130, 1.);
                        }
                    }
                }
            }
            if replay.is_none() {
                self.draw_aircraft(game);
                self.team_markers(game, seat, pos, camera.yaw, camera.eye(), camera.pitch);
            }
            glDisable(DEPTH_TEST);
            glUniform1i(self.screen, 1);
        }
        if shoulder {
            let weapon = &game.rules.weapons[p.weapon];
            let skin = if weapon.id == "bunker_pistol" {
                p.skin
            } else {
                0
            };
            let group = if skin > 0 { 5 + skin } else { weapon.art_group };
            let pose = player_pose(
                weapon.art_group,
                p.stance,
                skin,
                p.reload,
                p.knife,
                p.throw_anim,
            );
            let slot = self.operator_strip(p.character, group, pose);
            if unsafe { self.texture(slot, 0) } {
                let direction = (((pos[1] - p.xy[1]).atan2(pos[0] - p.xy[0]) - p.yaw)
                    / std::f64::consts::FRAC_PI_4
                    + 0.5)
                    .floor() as i32
                    & 7;
                let [x, mut y, dw, mut dh] =
                    death_hand_lite_shell::arena::shoulder_canvas(w as f64 / h.max(1) as f64);
                let [shear, scale] = death_hand_lite_shell::arena::pose_motion(
                    direction as usize,
                    p.stance,
                    pose,
                    p.stride,
                    p.fire_flash / 0.09,
                    p.action_phase(),
                    weapon.art_group == 1,
                    weapon.reload_commit,
                );
                let [hit,hit_scale]=if self.comfort&1==0{p.body_hit.pose(game.seconds,p.yaw)}else{[0.,1.]};
                let shear=shear+hit;let scale=scale*hit_scale;
                y += dh * 0.9375 * (1. - scale);
                dh *= scale;
                let skew = dh * h as f64 / w.max(1) as f64 * shear;
                let pt = |x: f64, y: f64| [2. * x - 1., 1. - 2. * y, 0.];
                let Some(uv) = self.textures[slot].facing(direction as usize) else { return };
                self.batch.clear();
                quad(
                    &mut self.batch,
                    [
                        pt(x + skew, y),
                        pt(x + dw + skew, y),
                        pt(x + dw, y + dh),
                        pt(x, y + dh),
                    ],
                    uv,
                    0,
                    1.,
                );
                unsafe {
                    self.sprite.upload(&self.batch, true);
                    self.sprite.draw();
                }
            }
            return;
        }
        #[cfg(windows)]
        if self.verify_world_only { return; }
        let weapon = &game.rules.weapons[camera.weapon];
        let throwing = camera.throw_anim > 0. && self.textures[355].id != 0;
        let action = camera.heal > 0. || camera.knife > 0. || throwing;
        if !action && let Some(atlas)=weapon.atlas {
            unsafe {self.armory_view(game,seat,camera,w,h,atlas,replay.is_none() && p.hp>0.);}
            return;
        }
        if !action && weapon.id=="bunker_beacon70" {
            unsafe {self.beacon(camera,w,h,game,seat,replay.is_none() && p.hp>0.);}
            return;
        }
        let layers=if action{[1.,0.]}else{camera.view_layers(camera.dots[camera.weapon])};
        for (layer,alpha) in layers.into_iter().enumerate() {
        if alpha <= 0.02 {continue}
        let aim = layer==1;
        let slot = (if camera.skin != 0 && weapon.id == "bunker_pistol" {
            150 + 4 * (camera.skin - 1)
        } else {
            10 + weapon.art_slot * 4
        }) + if aim {
            3
        } else if camera.reload > 0. {
            2
        } else if camera.fire_flash > 0.035 {
            1
        } else {
            0
        };
        let optic = aim && camera.dots[camera.weapon] && !action;
        let skin_optic = optic && camera.skin > 0 && weapon.id == "bunker_pistol";
        let calibration = if skin_optic {
            game.rules.skin_optics[camera.skin - 1]
        } else {
            weapon.optic
        };
        let mut hip_pose=if camera.reload>0.{2}else if camera.fire_flash>0.035{1}else{0};
        let slot = if throwing {
            355 + ((1. - camera.throw_anim / 0.46) * 6.).clamp(0., 5.) as usize
        } else if camera.heal > 0. {
            234 + ((1. - camera.heal / 3.25) * 4.).clamp(0., 3.) as usize
        } else if camera.knife > 0. {
            let t = 1. - camera.knife / 0.38;
            230 + if t < 0.2 {
                0
            } else if t < 0.45 {
                1
            } else if t < 0.72 {
                2
            } else {
                3
            }
        } else if weapon.id == "ww2_thompson_m1a1" && camera.reload > 0. && camera.reload_length > 0. {
            let stage=((1. - camera.reload/camera.reload_length)*4.).clamp(0.,3.) as usize;
            hip_pose=3+stage;418+stage
        } else if camera.reload>0. && camera.reload_length>0. {
            let t=1.-camera.reload/camera.reload_length;
            let stage=if t<0.22{0}else if t<(weapon.reload_commit-0.08).max(0.42){1}else if t<(weapon.reload_commit+0.14).min(0.84){2}else{3};
            let desired=if weapon.id=="bunker_pistol" && camera.skin>0 {466+4*(camera.skin-1)+stage} else {422+weapon.art_slot*4+stage};
            if self.textures[desired].id!=0 {hip_pose=3+stage;desired}else{slot}
        } else if skin_optic {
            251 + camera.skin
        } else if optic {
            240 + weapon.art_slot
        } else {
            slot
        };
        let illustrated=if !action && !aim && (camera.reload<=0. || weapon.id=="bunker_shotgun") && camera.dots[camera.weapon] && self.textures[HIP_SHEET].id!=0 {
            let skin=if weapon.id=="bunker_pistol" {camera.skin} else if (3..=5).contains(&hip_pose){hip_pose-2}else{0};
            weapon.illustrated_hip.get(skin).copied()
        } else {None};
        let slot=if illustrated.is_some(){HIP_SHEET}else{slot};
        if !unsafe { self.texture(slot, 5) } {
            continue;
        }
        let tex = self.textures[slot];
        let viewport_ratio = w.max(1) as f64 / h.max(1) as f64;
        let ww = if aim && weapon.id=="ww2_thompson_m1a1" {(540.*viewport_ratio*0.44).max(430.)} else if aim { weapon.ads[0] } else { weapon.hip[0] };
        let dw = if action {
            0.54
        } else if optic {
            72. * (h as f64 / 540.).min(w as f64 / 640.) * tex.w as f64
                / (calibration[2] * tex.h as f64 * w as f64)
        } else {
            (ww / (540. * viewport_ratio)).min(0.95)
        };
        let aspect=illustrated.map_or(tex.h as f64/tex.w.max(1) as f64,|a|a[3]/a[2]);
        let dw = if weapon.id=="bunker_shotgun" && camera.reload<=0. &&
            (optic || illustrated.is_some()) && camera.ads>0. {
            dw * shotgun_raise(aim, camera.ads, dw*viewport_ratio*aspect, calibration[1])
        } else { dw };
        let dh = dw * viewport_ratio * aspect;
        let dy = (weapon.hip[2] / 540.).clamp(0.2, 1.);
        let motion=if self.comfort & 2==0 && !action && !optic {camera.view_pose(weapon,aim)}else{[0.,0.,0.,1.]};
        let (mut x, mut y) = if action {
            (0.5 - dw / 2., 1. - dh)
        } else if optic {
            (0.5 - dw * calibration[0], 0.5 - dh * calibration[1])
        } else if aim {
            (0.5 - dw * weapon.ads[1]+motion[0]/(540.*viewport_ratio), 0.5 - dh * weapon.ads[2]+motion[1]/540.)
        } else {
            (
                0.5 - dw / 2. + ((weapon.hip[1]*(1.-0.85*camera.ads.min(0.7))+motion[0])/(540.*viewport_ratio)).min(0.40),
                (1.-dy+motion[1]/540.).min(1.-0.30*dh),
            )
        };
        if !action && !aim && camera.dots[camera.weapon] && (camera.ads<=0. || camera.reload>0.)
            && let Some(mounts)=&weapon.hip_mounts {
            let vw=540.*viewport_ratio;
            let mount=illustrated.map_or(mounts[hip_pose],|a|[a[4],a[5],0.16,0.,0.]);
            let (dx,dy)=Self::hip_correction(mount,vw,[x*vw,y*540.,dw*vw,dh*540.],motion[2],motion[3]);
            x+=dx/vw;
            y+=dy/540.;
        }
        let (sin,cos)=motion[2].sin_cos();
        if illustrated.is_some() && camera.reload>0. {y=y.min(390./540.-dh*0.5);}
        if let Some(a)=illustrated && camera.ads>0. && camera.reload<=0. {
            let t=(camera.ads/0.5).min(1.);
            let pull=t*t*(3.-2.*t);
            let (lx,ly)=((a[4]-0.5)*dw*viewport_ratio,(a[5]-0.5)*dh);
            x+=pull*(0.5-x-dw*0.5-motion[3]*(lx*cos-ly*sin)/viewport_ratio);
            y+=pull*(0.5-y-dh*0.5-motion[3]*(lx*sin+ly*cos));
            y=y.max(1.-dh*0.5-motion[3]*(dh*cos-dw*viewport_ratio*sin.abs())*0.5);
        }
        let barrel=illustrated.map_or(weapon.barrel[(camera.fire_flash>0.035) as usize],|a|[a[6],a[7]]);
        let (cx,cy)=(x+dw*0.5,y+dh*0.5);
        let p2 = |px:f64,py:f64| {
            let (dx,dy)=((px-cx)*viewport_ratio,(py-cy));
            [2.*(cx+motion[3]*(dx*cos-dy*sin)/viewport_ratio)-1.,1.-2.*(cy+motion[3]*(dx*sin+dy*cos)),0.]
        };
        if !action && replay.is_none() && p.hp>0. && camera.reload<=0. && aim==(layers[1]>layers[0]) && !game.tracers.is_empty(){
            let [u,v]=if optic{[calibration[0],calibration[1]+0.025]}else if aim{[weapon.ads[1],weapon.ads[2]+0.025]}
                else{barrel};
            unsafe{self.barrel_traces(game,seat,camera,w,h,p2(x+dw*u,y+dh*v));}
        }
        self.batch.clear();
        quad(
            &mut self.batch,
            [p2(x, y), p2(x + dw, y), p2(x + dw, y + dh), p2(x, y + dh)],
            illustrated.map_or(FULL,|a|{
                let uv=|u,v|[u/tex.w as f64,v/tex.h as f64];
                let (l,r,t,b)=(a[0]+0.5,a[0]+a[2]-0.5,a[1]+0.5,a[1]+a[3]-0.5);
                [uv(l,t),uv(r,t),uv(r,b),uv(l,b)]
            }),
            0,
            alpha,
        );
        unsafe {
            self.sprite.upload(&self.batch, true);
            self.sprite.draw();
        }
        if !action && camera.reload<=0. && camera.fire_flash>0. && self.comfort&2==0 && aim==(layers[1]>layers[0]){
            let [u,v]=barrel;
            let origin=if aim {[0.,0.,0.]} else {p2(x+dw*u,y+dh*v)};
            unsafe {self.flash_at(camera.fire_flash,origin,viewport_ratio,aim);}
        }
        if optic {
            // Composite on the same frame and viewport as the calibrated ADS aperture.
            unsafe { self.aim_dot(w,h); }
        } else if illustrated.is_none() && !action && !aim && camera.dots[camera.weapon] {
            if let Some(mounts)=&weapon.hip_mounts {
                let mut mount=mounts[hip_pose];
                if weapon.id=="bunker_pistol" && camera.skin>0 {mount[3]=(22+camera.skin) as f64;}
                unsafe{self.hip_optic(mount,[x,y,dw,dh],viewport_ratio,alpha,p2);}
            }
        }
        }
    }

    // At low resolution a smaller quad can miss every pixel center of the bright core.
    unsafe fn aim_dot(&mut self,w:i32,h:i32){
        let radius=(5.5*(h as f64/540.).min(w as f64/640.)).max(3.8);
        let (rx,ry)=(2.*radius/w as f64,2.*radius/h as f64);
        self.batch.clear();
        quad(&mut self.batch,[[-rx,ry,0.],[rx,ry,0.],[rx,-ry,0.],[-rx,-ry,0.]],FULL,0,1.);
        unsafe{glUniform1i(self.kind,10);self.sprite.upload(&self.batch,true);self.sprite.draw();}
    }

    // Same 540-unit receiver guard as Windows FrameHipMount. Apply to the
    // parent before drawing hands, muzzle effects, weapon or sight.
    fn hip_correction(mount:[f64;5], vw:f64, rect:[f64;4], angle:f64, scale:f64)->(f64,f64){
        let [x,y,w,h]=rect;
        let (dx,dy)=((mount[0]-0.5)*w,(mount[1]-0.5)*h);
        let (sn,cs)=angle.sin_cos();
        let mx=x+w*0.5+scale*(dx*cs-dy*sn);
        let my=y+h*0.5+scale*(dx*sn+dy*cs);
        let edge=(6.+0.65*w*mount[2]*scale).min(vw*0.45);
        (mx.clamp(edge,vw-edge)-mx,(540.-78_f64.max(edge)-my).min(0.))
    }

    // Both sprite families use the desktop paint anchors. Rotate in square pixels
    // before applying the parent pose, including in narrow split-screen viewports.
    unsafe fn hip_optic(&mut self, mount:[f64;5], dst:[f64;4], aspect:f64, alpha:f64,
                        project:impl Fn(f64,f64)->[f64;3]){
        let [mx,my,size,view,angle]=mount;
        let [x,y,dw,dh]=dst;
        let slot=ARMORY_SLOT+6;
        if !unsafe{self.texture(slot,5)} {return;}
        let tex=self.textures[slot];
        let mw=dw*size*0.8;
        let mh=mw*0.8;
        let uv=|u:f64,v:f64|[(80.*view+u)/tex.w as f64,(1920.+v)/tex.h as f64];
        let (sn,cs)=angle.to_radians().sin_cos();
        let corner=|u:f64,v:f64|{
            let dx=(u-0.5)*mw;
            let dy=(v-0.84)*mh;
            project(x+dw*mx+dx*cs-dy*sn,y+dh*my+(dx*sn+dy*cs)*aspect)
        };
        self.batch.clear();
        quad(&mut self.batch,[corner(0.,0.),corner(1.,0.),corner(1.,1.),corner(0.,1.)],
            [uv(0.5,0.5),uv(79.5,0.5),uv(79.5,63.5),uv(0.5,63.5)],0,alpha);
        unsafe{self.sprite.upload(&self.batch,true);self.sprite.draw();}
    }

    // Screen pieces use pixels in the same 540-high coordinate space as the desktop art.
    unsafe fn piece(&mut self,slot:usize,src:[f64;4],dst:[f64;4],ratio:f64,alpha:f64){
        if !unsafe{self.texture(slot,5)} {return;}
        let tex=self.textures[slot];
        let [u,v,sw,sh]=src;
        let [x,y,dw,dh]=dst;
        let pt=|a:f64,b:f64|[a/(270.*ratio),-b/270.,0.];
        let uv=|a,b|[a/tex.w as f64,b/tex.h as f64];
        self.batch.clear();
        quad(&mut self.batch,[pt(x,y),pt(x+dw,y),pt(x+dw,y+dh),pt(x,y+dh)],
            [uv(u+0.5,v+0.5),uv(u+sw-0.5,v+0.5),uv(u+sw-0.5,v+sh-0.5),uv(u+0.5,v+sh-0.5)],0,alpha);
        unsafe{self.sprite.upload(&self.batch,true);self.sprite.draw();}
    }

    unsafe fn flash_at(&mut self,time:f64,p:[f64;3],ratio:f64,aim:bool){
        let slot=ARMORY_SLOT+4;
        let f=((1.-time/0.09)*8.).clamp(0.,7.) as usize;
        let (w,h)=((self.textures[slot].w/4) as f64,(self.textures[slot].h/2) as f64);
        let s=if aim {58.}else{94.};
        unsafe{self.piece(slot,[(f%4) as f64*w+1.,(f/4) as f64*h+1.,w-2.,h-2.],
            [p[0]*270.*ratio-s*0.5,-p[1]*270.-s*0.5,s,s],ratio,if aim{0.38}else{0.95});}
    }

    unsafe fn armory_view(&mut self,game:&Match,seat:usize,p:&death_hand_lite_shell::arena::Player,
        w:i32,h:i32,rect:[usize;11],live:bool){
        let gun=&game.rules.weapons[p.weapon];
        let ratio=w.max(1) as f64/h.max(1) as f64;
        let aim=p.view_layers(true)[1]>0.5;
        let dot=p.dots[p.weapon];
        if aim && gun.magnification()>1. {
            self.batch.clear();
            quad(&mut self.batch,[[-1.,1.,0.],[1.,1.,0.],[1.,-1.,0.],[-1.,-1.,0.]],FULL,0,1.);
            unsafe{
                glUniform1i(self.kind,13);glUniform2f(self.pixels,w as f32,h as f32);
                self.sprite.upload(&self.batch,true);self.sprite.draw();
            }
            return;
        }
        let t=if p.reload>0. {(1.-p.reload/p.reload_length.max(0.01)).clamp(0.,1.)}else{0.};
        let col=if aim {1}else if !(0.11..0.91).contains(&t){0}else if (0.34..=0.73).contains(&t){3}else{2};
        let illustrated=if dot && col==0 && self.textures[HIP_SHEET].id!=0 {gun.illustrated_hip.first().copied()} else {None};
        let (slot,u,v,sw,sh)=if aim && dot {
            let Some(mounts)=&gun.hip_mounts else{return};
            let n=(mounts[0][3] as usize).saturating_sub(9);
            (ARMORY_SLOT+6,(n%4*448) as f64,(n/4*480) as f64,448.,480.)
        }else if let Some(a)=illustrated {
            (HIP_SHEET,a[0],a[1],a[2],a[3])
        }else{(ARMORY_SLOT+rect[0],rect[3+col*2] as f64,rect[1] as f64,rect[4+col*2] as f64,rect[2] as f64)};
        let width=if aim && dot {448.}else if aim {440.}else{gun.hip[0]};
        let height=width*sh/sw;
        let motion=if self.comfort&2==0 && p.reload<=0. {p.view_pose(gun,aim)}else{[0.,0.,0.,1.]};
        let [mx,my]=illustrated.map_or(gun.barrel[0],|a|[a[6],a[7]]);
        let gesture=(t*std::f64::consts::PI).sin();
        // The atlas already animates the hands. The legacy view_pose lowers
        // the entire image out of view during insertion, hiding those frames.
        let (mut x,mut y)=if aim && dot {(-224.,-128.)}else if aim {(-gun.ads[1]*width,-gun.ads[2]*height)}
            else if p.reload>0. {
                let slide=death_hand_lite_shell::arena::Player::reload_insert(t);
                let shift=if self.comfort&2==0 {slide}else{0.};
                (18.-mx*width-gesture*55.+shift,270.-height*0.77-gesture*height*0.15+shift)
            }else {(-width*0.5+(width*(0.5-mx)+18.)*(1.-p.ads)+motion[0],
                270.-height*0.77+motion[1]-p.ads*42.)};
        let pose=match col {2=>3,3=>4,_=>0};
        if dot && !aim && (p.ads<=0. || p.reload>0.) && let Some(mounts)=&gun.hip_mounts {
            let vw=540.*ratio;
            let mount=illustrated.map_or(mounts[pose],|a|[a[4],a[5],0.16,0.,0.]);
            let (dx,dy)=Self::hip_correction(mount,vw,[x+vw*0.5,y+270.,width,height],0.,1.);
            x+=dx;
            y+=dy;
        }
        if let Some(a)=illustrated && p.ads>0. && p.reload<=0. {
            let progress=(p.ads/0.5).min(1.);
            let pull=progress*progress*(3.-2.*progress);
            x-=(x+a[4]*width)*pull;
            y=(y-(y+a[5]*height)*pull).max(270.-height);
        }
        let origin=if aim {[0.,0.,0.]}else{[(x+mx*width)/(270.*ratio),-(y+my*height)/270.,0.]};
        unsafe{
            if live && p.reload<=0. && !game.tracers.is_empty(){self.barrel_traces(game,seat,p,w,h,origin);}
            self.piece(slot,[u,v,sw,sh],[x,y,width,height],ratio,1.);
            if col>=2 {
                let f=((t-0.11)*20.).clamp(0.,15.) as usize;
                let glove=ARMORY_SLOT+5;
                let (cw,ch)=((self.textures[glove].w/4) as f64,(self.textures[glove].h/4) as f64);
                let lift=((t-0.11)*std::f64::consts::PI/0.8).sin()*0.28;
                self.piece(glove,[(f%4) as f64*cw+2.,(f/4) as f64*ch+2.,cw-4.,ch-4.],
                    [x-width*0.07,y+height*(0.68-lift),width*0.61,height*0.62],ratio,1.);
            }
            if p.fire_flash>0. && p.reload<=0. && self.comfort&2==0 {self.flash_at(p.fire_flash,origin,ratio,aim);}
            if aim && dot {
                self.aim_dot(w,h);
            }else if dot && illustrated.is_none() {
                if let Some(mounts)=&gun.hip_mounts {
                    self.hip_optic(mounts[pose],[x,y,width,height],1.,1.,
                        |a,b|[a/(270.*ratio),-b/270.,0.]);
                }
            }
        }
    }

    unsafe fn barrel_traces(&mut self,game:&Match,seat:usize,p:&death_hand_lite_shell::arena::Player,w:i32,h:i32,a:[f64;3]){
        let (pos,fov,_)=self.peer_view;
        let (s,c)=p.yaw.sin_cos();
        self.batch.clear();
        for &(owner,level,_,gun,end) in &game.tracers{
            if owner!=seat || gun!=p.weapon{continue;}
            let (dx,dy)=(end[0]-pos[0],end[1]-pos[1]);
            let f=dx*c+dy*s;if f<=0.04{continue;}
            let b=[self.zoom*(dy*c-dx*s)/(f*(fov*0.5).tan()),self.zoom*((end[2]-p.eye())*2./f-p.pitch*2.),0.];
            let (x,y)=((b[0]-a[0])*w as f64,(b[1]-a[1])*h as f64);
            let len=x.hypot(y);if len<0.1{continue;}
            let (ox,oy)=(-y/len*1.5/w as f64,x/len*1.5/h as f64);
            let off=|p:[f64;3],k:f64|[p[0]+ox*k,p[1]+oy*k,0.];
            quad(&mut self.batch,[off(a,1.),off(b,1.),off(b,-1.),off(a,-1.)],FULL,level as i32,1.);
        }
        if !self.batch.is_empty(){unsafe{glUniform1i(self.kind,11);self.sprite.upload(&self.batch,true);self.sprite.draw();glUniform1i(self.kind,5);}}
    }
    unsafe fn beacon(&mut self, player:&death_hand_lite_shell::arena::Player, w:i32, h:i32,game:&Match,seat:usize,live:bool){
        let sprint=player.sprint_pose*(1.-player.ads);
        let sight=player.ads>0.53 && sprint<0.25 && player.reload<=0.;
        let reload=if player.reload>0. && player.reload_length>0. {1.-player.reload/player.reload_length}else{-1.};
        let firing=player.fire_flash>0.035;
        let frame=if reload>=0. {
            if !(0.19..0.86).contains(&reload){0}else if reload<0.5{4}else{5}
        }else if sight {2+firing as usize}else{firing as usize};
        if !unsafe{self.texture(BEACON_SLOT+frame,5)} {return;}
        let ratio=w.max(1) as f64/h.max(1) as f64;
        let [ax,ay]=match frame{2=>[258.,152.],3=>[257.,133.],_=>[159.,179.]};
        let [mx,my]=[[322.,279.],[306.,257.],[245.,288.],[245.,262.],[354.,204.],[320.,204.]][frame];
        let scale=if sight{1./551.}else{1./500.};
        let kick=(player.fire_flash/0.09).clamp(0.,1.).powi(2);
        let lift=if sight{0.}else{player.bob.sin()*5.+60.*sprint};
        let dip=if reload>=0.{22.*(reload*std::f64::consts::PI).sin()}else{0.};
        let insert=if self.comfort&2==0{death_hand_lite_shell::arena::Player::reload_insert(reload)}else{0.};
        let (s,c)=if sight{(0.,1.)}else{(kick*0.0244+insert*0.00244).sin_cos()};
        let screen=|x:f64,y:f64|{
            let (dx,dy)=(x-ax,y-ay);
            [2.*scale*(dx*c-dy*s+if sight {0.}else{17.+insert})/ratio,-2.*scale*(dx*s+dy*c+12.*kick+lift+dip),0.]
        };
        let rect=|out:&mut Vec<Vertex>,x,y,w,h,material|quad(out,[screen(x,y),screen(x+w,y),screen(x+w,y+h),screen(x,y+h)],FULL,material,1.);
        if live && reload<0. && !game.tracers.is_empty(){
            let uv=game.rules.weapons[player.weapon].barrel[firing as usize];
            let a=if sight{screen(ax,ay+12.)}else{screen(uv[0]*512.,uv[1]*512.)};
            unsafe{self.barrel_traces(game,seat,player,w,h,a);}
        }
        self.batch.clear();
        rect(&mut self.batch,0.,0.,512.,512.,0);
        unsafe{self.sprite.upload(&self.batch,true);self.sprite.draw();}
        let ammo=player.magazine_remaining().clamp(0,70);
        let digits=[63,6,91,79,102,109,125,7,127,111];
        let strokes=[[2.,0.,8.,2.],[10.,2.,2.,7.],[10.,11.,2.,7.],[2.,18.,8.,2.],[0.,11.,2.,7.],[0.,2.,2.,7.],[2.,9.,8.,2.]];
        self.batch.clear();
        rect(&mut self.batch,mx-17.,my-12.,34.,24.,0);
        for (i,digit) in [ammo/10,ammo%10].into_iter().enumerate(){
            for (segment,[x,y,w,h]) in strokes.into_iter().enumerate(){
                if digits[digit as usize] & (1<<segment)!=0 {
                    rect(&mut self.batch,mx-13.+i as f64*14.+x,my-10.+y,w,h,if ammo<11{2}else{1});
                }
            }
        }
        unsafe{glUniform1i(self.kind,7);self.sprite.upload(&self.batch,true);self.sprite.draw();}
    }

    unsafe fn draw_aircraft(&mut self,game:&Match){
        if game.aircraft().next().is_none(){return;}
        type Part=(i32,u8,[f64;11]);
        static PARTS:std::sync::OnceLock<Vec<Part>>=std::sync::OnceLock::new();
        let parts=PARTS.get_or_init(||include_str!("../../Client/content/lite_rotor.mesh").lines()
            .filter(|l|!l.is_empty()&&!l.starts_with('#')).map(|l|{
                let mut f=l.split_whitespace();
                let paint=f.next().unwrap();
                let joint=f.next().unwrap();
                let material=if matches!(joint,"lamp"|"beacon"){joint}else{paint};
                let m=["hull","glass","nose","tail","fin","skid","blade","lamp","beacon"].iter().position(|s|*s==material).unwrap();
                let rotates=match joint{"rotor"=>1,"fan"=>2,_=>0};
                let mut p=[0.;11];
                for v in &mut p[..6]{*v=f.next().unwrap().parse().unwrap();}
                if f.clone().next().is_some(){
                    for v in &mut p[6..]{*v=f.next().unwrap().parse().unwrap();}
                }else{p[6]=p[4];p[7]=p[5];p[9]=1.;}
                (m as i32,rotates,p)
            }).collect());
        self.batch.clear();
        let (fs,fc)=(game.seconds*24.).sin_cos();
        for (owner,xy,z,yaw) in game.aircraft(){
            let lit=game.air_light(owner,xy);
            for &(m,rotates,[x,y,h,a,b,c,front_b,front_c,rise,crown,sweep]) in parts {
            let (sn,cs)=(yaw+if rotates==1{game.seconds*18.}else{0.}).sin_cos();
            let corners=std::array::from_fn::<_,8,_>(|i|{
                let front=i&1!=0;let top=i&4!=0;
                let du=(if front{a}else{-a})+if top{sweep}else{0.};
                let dz=(if top{1.}else{-1.})*(if front{front_c}else{c})+if front{rise}else{0.};
                let (u,dz)=if rotates==2{(x+fc*du-fs*dz,fs*du+fc*dz)}else{(x+du,dz)};
                let v=y+(if i&2==0{-1.}else{1.})*(if front{front_b}else{b})*(if top{crown}else{1.});
                [xy[0]+cs*u-sn*v,xy[1]+sn*u+cs*v,z+h+dz]});
            for (f,idx) in [[0,1,3,2],[4,6,7,5],[0,4,5,1],[2,3,7,6],[0,2,6,4],[1,5,7,3]].into_iter().enumerate(){
                quad(&mut self.batch,idx.map(|i|corners[i]),FULL,m,
                    if m==8{if game.seconds%1.<0.2{1.}else{0.32}}
                    else if m==7{if lit{1.}else{0.36}}
                    else if f==1{1.}else if f==0{0.64}else{0.71+0.045*f as f64});
            }
        }}
        unsafe{glUniform1i(self.kind,12);self.sprite.upload(&self.batch,true);self.sprite.draw();}
    }
    unsafe fn team_markers(&mut self, game: &Match, seat: usize, pos: [f64;2], yaw: f64, eye:f64, pitch:f64) {
        let (_,fov,_) = self.peer_view;
        let (s,c) = yaw.sin_cos();
        let tangent=(fov*0.5).tan()/self.zoom;
        self.batch.clear();
        let dm=game.mode==Mode::Deathmatch;
        let actors = game.enemies.iter().enumerate().filter(|(_,e)| e.hp>0.&&!e.crew)
            .map(|(i,e)|(e.xy,0.,game.bot_team(i),e.hp/e.max_hp.max(1.),if dm{0.9}else{e.size},false))
            .chain(game.players.iter().enumerate().filter(|(i,p)| dm && *i!=seat && p.hp>0.)
                .map(|(i,p)|(p.xy,p.z,i,p.hp/100.,0.9,false)))
            .chain(game.hostile_air_bars(seat).map(|(xy,top,ratio)|(xy,top-0.65,usize::MAX,ratio,0.65,true)));
        for (at,z,team,ratio,body,air) in actors {
            let (x,y)=(at[0]-pos[0],at[1]-pos[1]);
            let depth=x*c+y*s;
            let side=y*c-x*s;
            if depth<=0.05 || depth>45. || side.abs()>depth*tangent || !game.actor_marker_visible(pos,at){continue;}
            let unit=depth/self.zoom;
            let horizon=eye+depth*pitch;
            if z>horizon+0.5*unit || z+body<horizon-0.5*unit{continue;}
            let ally=game.team_deathmatch&&team==seat;
            let size=unit*0.012;
            // Keep the marker inside the view for nearby actors and below the score strip.
            // Move just in front of the billboard; retain the world's depth test.
            let mut center=(z+body*0.96+size*1.55).clamp(horizon-0.44*unit,horizon+0.32*unit);
            if air {
                // Tail can rise above the cabin when seen from below. Clear its projected top.
                center=(z+body+pitch.max(0.)+0.04*unit).min(horizon+0.34*unit);
            }
            let advance=(depth*0.01).min(0.05);
            if !ally {
                let focus=side.abs()<=0.22+0.012*depth && horizon>=z-0.06 && horizon<=z+body+0.06;
                let half=(0.10_f64).clamp(unit*tangent*if focus{0.070}else{0.044},unit*tangent*0.14);
                let thick=unit*if focus{0.0055}else{0.004};
                let pt=|u:f64,v:f64,b:f64|[at[0]-s*u-c*(advance+b),at[1]+c*u-s*(advance+b),center+v];
                let end=-half+2.*half*ratio.clamp(0.035,1.);
                let mut bar=|l,r,b,t,offset,material|quad(&mut self.batch,[pt(l,b,offset),pt(r,b,offset),pt(r,t,offset),pt(l,t,offset)],FULL,material,1.);
                if focus {bar(-half-thick,half+thick,-thick*0.5,thick*2.5,-advance*0.4,4);}
                bar(-half-0.55*thick,half+0.55*thick,0.,thick*2.,0.,0);
                bar(-half,end,thick*0.35,thick*1.65,advance*0.4,3);
            }
            if !game.team_deathmatch || air {continue;}
            let center=center+size*2.25;
            for (scale,material) in [(1.3,0),(1.,if ally{1}else{2})] {
                let v=|x:f64,y:f64| Vertex::new([at[0]-s*x*size*scale-c*advance*(1.+0.2*material as f64),
                    at[1]+c*x*size*scale-s*advance*(1.+0.2*material as f64),center+y*size*scale],[0.,0.],material,1.);
                if ally {self.batch.extend([v(0.,1.),v(-1.,-0.8),v(1.,-0.8)]);}
                else {self.batch.extend([v(0.,1.),v(-1.,0.),v(0.,-1.),v(0.,1.),v(0.,-1.),v(1.,0.)]);}
            }
        }
        if !self.batch.is_empty() {
            unsafe {glUniform1i(self.kind,9);self.sprite.upload(&self.batch,true);self.sprite.draw();}
        }
    }

    #[cfg(windows)]
    pub(crate) unsafe fn overlay(&mut self, font:u32, w:i32, h:i32, vertices:&[[f32;7]]) {
        unsafe { self.draw_overlay(font, 15, w, h, vertices); }
    }

    // Lobby art shares the match context. Use the current scene's decoded dimensions.
    #[cfg(windows)]
    pub(crate) unsafe fn card(&mut self, slot:usize, w:i32, h:i32, bounds:[f32;4]) {
        unsafe { self.preview_frame(slot, w, h, bounds, 0, 1); }
    }

    #[cfg(windows)]
    pub(crate) unsafe fn preview_frame(&mut self, slot:usize, w:i32, h:i32, bounds:[f32;4], frame:usize, count:usize) {
        let tex=self.textures[slot];
        if tex.id==0 || w<=0 || h<=0 || frame>=count { return; }
        let [x,y,width,height]=bounds;
        let frame_width=tex.w as f32/count as f32;
        let scale=(width / frame_width).min(height / tex.h as f32);
        let dx=frame_width * scale / w as f32;
        let dy=tex.h as f32 * scale / h as f32;
        let cx=(2.*x+width)/w as f32-1.;
        let cy=1.-(2.*y+height)/h as f32;
        let v=|u:f32,t:f32|[cx+(2.*u-1.)*dx,cy-(2.*t-1.)*dy,0.,(frame as f32+u)/count as f32,t,0.,1.];
        let quad=[v(0.,0.),v(1.,0.),v(1.,1.),v(0.,0.),v(1.,1.),v(0.,1.)];
        unsafe { self.draw_overlay(tex.id,5,w,h,&quad); }
    }

    #[cfg(windows)]
    unsafe fn draw_overlay(&mut self, image:u32, kind:i32, w:i32, h:i32, vertices:&[[f32;7]]) {
        unsafe {
            glViewport(0,0,w,h);
            glUseProgram(self.program);
            glDisable(DEPTH_TEST);
            glEnable(BLEND);
            glBlendFunc(SRC_ALPHA,ONE_MINUS_SRC_ALPHA);
            glUniform1i(self.screen,1);
            glUniform1i(self.kind,kind);
            glActiveTexture(TEXTURE0);
            glBindTexture(TEXTURE_2D,image);
            self.batch.clear();
            self.batch.extend(vertices.iter().copied().map(Vertex));
            self.sprite.upload(&self.batch,true);
            self.sprite.draw();
        }
    }

    unsafe fn prepare_world(&mut self, game: &Match) {
        if self.dirty || self.door_mask != game.doors_open {
            unsafe {
                self.rebuild(game);
            }
        } else if self.scenery_revision != game.scenery_revision {
            unsafe {
                self.rebuild_fittings(game);
            }
        }
    }

    #[cfg(windows)]
    pub(crate) unsafe fn draw_single_view(&mut self, game: &Match, seat: usize, w: i32, h: i32) {
        unsafe {
            if seat == 0 { self.prepare_world(game); }
            glDisable(SCISSOR_TEST);
            glViewport(0, 0, w, h);
            self.view(game, seat, 0, w, h);
        }
    }

    pub(crate) unsafe fn draw(&mut self, game: &Match, w: i32, h: i32) {
        unsafe { self.prepare_world(game); }
        let seats = game.players.len() as i32;
        unsafe {
            glEnable(SCISSOR_TEST);
            for seat in 0..seats {
                let x = w * seat / seats;
                let width = w * (seat + 1) / seats - x;
                glViewport(x, 0, width, h);
                glScissor(x, 0, width, h);
                self.view(game, seat as usize, x, width, h);
            }
            glDisable(SCISSOR_TEST);
        }
    }
}

fn furniture_type(p: &death_hand_lite_shell::arena::Prop) -> usize {
    if p.flat {
        return 0;
    }
    let has = |keys: &[&str]| keys.iter().any(|v| p.key.contains(v));
    if has(&["chair", "stool"]) {
        2
    } else if has(&["desk", "table", "bench"]) {
        3
    } else if p.grounded || has(&["crate", "chest", "trunk", "pallet"]) {
        1
    } else {
        0
    }
}

#[cfg(windows)]
fn log_error(text: &[u8]) {
    eprintln!("GL: {}", String::from_utf8_lossy(text));
}

#[cfg(target_os = "android")]
fn log_error(text: &[u8]) {
    #[link(name = "log")]
    unsafe extern "C" {
        fn __android_log_write(priority: i32, tag: *const u8, text: *const u8) -> i32;
    }
    if let Ok(c) = std::ffi::CString::new(text) {
        unsafe {
            __android_log_write(6, b"DeathHandLite\0".as_ptr(), c.as_ptr().cast());
        }
    }
}
