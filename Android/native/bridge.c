#include <jni.h>
#include <stddef.h>
#include <stdint.h>
#include <stdlib.h>

extern int dh_load(const uint8_t *, size_t, const uint8_t *, size_t, int, int, int, int, int, int);
extern int dh_rules(const uint8_t *const *, const int *, int, uint8_t *, int);
extern size_t dh_textures(int, const uint8_t *, size_t, uint8_t *, size_t);
extern size_t dh_hit_markers(int *, size_t);
extern size_t dh_minimap(const uint8_t *, size_t, int *, size_t);
extern int dh_init(void);
extern void dh_tex(int, int, int, int);
extern void dh_input(int, float, float, float, float, int, float, float, float, float, float, int, int, int, float, float);
extern int dh_inventory(int, int *, int, int, float, float);
extern int dh_draw(int, int, float, int, int);
extern size_t dh_status(int, int *, size_t);
extern void dh_observed_hud(int, int *);
extern const char *dh_sound_names(void);
extern void dh_career(int,int,int *);
extern size_t dh_combat_details(int *,size_t);
extern void dh_radar(int *);
extern void dh_loadout(int,const int *);
extern void dh_mastery(int,int *);
extern void dh_bot_loadout(int,const int *);
extern void dh_bot_mastery(int,int *);
extern void dh_team_rules(int);
extern void dh_team_score(int *);
extern void dh_search_hud(int *);
extern void dh_match_feed(int *);
extern void dh_support(int, int *);
extern void dh_map_target(int,float,float);
extern void dh_prompt(int, char *, size_t);
extern int dh_actions(uint8_t *, size_t);
extern int64_t dh_earned_xp(int, int, int);
extern int dh_levels(const uint8_t *,size_t);
extern int64_t dh_progress(int64_t);
extern int dh_awards(int, int, int, int, int, int);
extern int dh_standings(int,int,int,int,int,int*,size_t);
extern int dh_board_order(int,int,const int*,size_t,int*);
extern int dh_gate(int,int,int,int,int,int,int);
extern int dh_select_bot(const int*,size_t,int,int,int,int*);
extern int dh_bot_identity(int,int,int);
extern int dh_player_kit(const int*,size_t,int,int*);
extern int dh_class_limit(int);
extern int64_t dh_economy(int,int64_t,int64_t,int64_t);
extern int dh_distribute(int64_t,int64_t,int64_t,int64_t,int64_t*,size_t);

#define JAVA(name) Java_com_melodiumhouse_deathhandlite_MainActivity_##name

JNIEXPORT jlong JNICALL JAVA(nativeEconomy)(JNIEnv *env,jclass cls,jint op,jlong x,jlong y,jlong z){
    return dh_economy(op,x,y,z);
}
JNIEXPORT jboolean JNICALL JAVA(nativeDistribute)(JNIEnv *env,jclass cls,jlong height,
        jlong minted,jlong pool,jlong due,jlongArray data) {
    if(!data)return JNI_FALSE;
    jsize n=(*env)->GetArrayLength(env,data);
    if(n<3)return JNI_FALSE;
    jlong *values=(*env)->GetLongArrayElements(env,data,NULL);
    if(!values)return JNI_FALSE;
    int ok=dh_distribute(height,minted,pool,due,values,n);
    (*env)->ReleaseLongArrayElements(env,data,values,ok?0:JNI_ABORT);
    return ok?JNI_TRUE:JNI_FALSE;
}

JNIEXPORT jint JNICALL JAVA(nativeGate)(JNIEnv *env,jclass cls,jint index,jint authored,jboolean beacon,jint legacy,jint levels,jint kind,jboolean side){
    (void)env; (void)cls;
    return dh_gate(index,authored,beacon,legacy,levels,kind,side);
}
JNIEXPORT jint JNICALL JAVA(nativeClassLimit)(JNIEnv *env,jclass cls,jint index){
    (void)env; (void)cls;
    return dh_class_limit(index);
}
JNIEXPORT jboolean JNICALL JAVA(nativePlayerKit)(JNIEnv *env,jclass cls,jintArray gates,jint level,jintArray kit){
    (void)cls;
    if(!gates || !kit || (*env)->GetArrayLength(env,kit)!=4)return JNI_FALSE;
    jsize n=(*env)->GetArrayLength(env,gates);
    if(n<1 || n>29)return JNI_FALSE;
    jint buf[29],result[4];
    (*env)->GetIntArrayRegion(env,gates,0,n,buf);
    if((*env)->ExceptionCheck(env))return JNI_FALSE;
    (*env)->GetIntArrayRegion(env,kit,0,4,result);
    if((*env)->ExceptionCheck(env) || !dh_player_kit(buf,n,level,result))return JNI_FALSE;
    (*env)->SetIntArrayRegion(env,kit,0,4,result);
    return !(*env)->ExceptionCheck(env);
}
JNIEXPORT jint JNICALL JAVA(nativeBotIdentity)(JNIEnv *env,jclass cls,jint mode,jint seed,jint slot){
    (void)env; (void)cls;
    return dh_bot_identity(mode,seed,slot);
}
JNIEXPORT jboolean JNICALL JAVA(nativeSelectBot)(JNIEnv *env,jclass cls,jintArray gates,jint level,jint slot,jint rotation,jintArray kit){
    (void)cls;
    if(!gates || !kit || (*env)->GetArrayLength(env,kit)<6)return JNI_FALSE;
    jsize n=(*env)->GetArrayLength(env,gates);
    if(n<1 || n>29)return JNI_FALSE;
    jint buf[29],result[6];
    (*env)->GetIntArrayRegion(env,gates,0,n,buf);
    if((*env)->ExceptionCheck(env) || !dh_select_bot(buf,n,level,slot,rotation,result))return JNI_FALSE;
    (*env)->SetIntArrayRegion(env,kit,0,6,result);
    return JNI_TRUE;
}

JNIEXPORT jint JNICALL JAVA(nativeBoardOrder)(JNIEnv *env, jclass cls, jint mode,
        jint seats, jintArray data, jintArray order) {
    (void)cls;
    if (!data || !order) return -1;
    jsize n = (*env)->GetArrayLength(env, data);
    if (n < 5 || n > 60 || n % 5 || (*env)->GetArrayLength(env, order) < n/5) return -1;
    jint rows[60], slots[12] = {0};
    (*env)->GetIntArrayRegion(env, data, 0, n, rows);
    if ((*env)->ExceptionCheck(env)) return -1;
    int tied = dh_board_order(mode, seats, rows, n/5, slots);
    if (tied >= 0) (*env)->SetIntArrayRegion(env, order, 0, n/5, slots);
    return tied;
}

JNIEXPORT jboolean JNICALL JAVA(nativeStandings)(JNIEnv *env, jclass cls, jint mode,
        jint seats, jboolean left, jint red, jint blue, jintArray rows) {
    (void)cls;
    if (!rows) return JNI_FALSE;
    jsize n=(*env)->GetArrayLength(env,rows);
    if(n<4 || n>48 || n%4) return JNI_FALSE;
    jint buf[48];
    (*env)->GetIntArrayRegion(env,rows,0,n,buf);
    if((*env)->ExceptionCheck(env) || !dh_standings(mode,seats,left,red,blue,buf,n/4)) return JNI_FALSE;
    (*env)->SetIntArrayRegion(env,rows,0,n,buf);
    return JNI_TRUE;
}

JNIEXPORT jintArray JNICALL JAVA(nativeHitMarkers)(JNIEnv *env, jclass cls) {
    (void)cls;
    jint words[512];
    const size_t capacity=sizeof(words)/sizeof(words[0]);
    size_t count=dh_hit_markers(words,capacity);
    if (count<5 || count>capacity) return NULL;
    jintArray result=(*env)->NewIntArray(env,(jsize)count);
    if (result) (*env)->SetIntArrayRegion(env,result,0,(jsize)count,words);
    return result;
}

JNIEXPORT jintArray JNICALL JAVA(nativeMinimap)(JNIEnv *env, jclass cls, jbyteArray scene) {
    (void)cls;
    if (!scene) return NULL;
    jsize n=(*env)->GetArrayLength(env,scene);
    if (n<1 || n>16777216) return NULL;
    jbyte *raw=(*env)->GetByteArrayElements(env,scene,NULL);
    if (!raw) return NULL;
    // Both scene formats store more than one byte per tile. Never read
    // unvalidated dimensions here or reserve a full map on the Java stack.
    size_t capacity=(size_t)(n<512*512 ? n : 512*512)+2;
    jint *pixels=calloc(capacity,sizeof(*pixels));
    size_t count=pixels ? dh_minimap((const uint8_t *)raw,n,pixels,capacity) : 0;
    (*env)->ReleaseByteArrayElements(env,scene,raw,JNI_ABORT);
    jintArray result=NULL;
    if (count>=3 && count<=capacity) {
        result=(*env)->NewIntArray(env,(jsize)count);
        if (result) (*env)->SetIntArrayRegion(env,result,0,(jsize)count,pixels);
    }
    free(pixels);
    return result;
}

JNIEXPORT jbyteArray JNICALL JAVA(nativeRules)(JNIEnv *env, jclass cls, jbyteArray authored,
        jbyteArray bunker, jbyteArray colditz, jbyteArray extras, jboolean dm) {
    (void)cls;
    jbyteArray input[]={authored,bunker,colditz,extras};
    const uint8_t *raw[4]={0};
    int sizes[4], capacity=4;
    uint8_t *output=NULL;
    jbyteArray result=NULL;
    for(int i=0;i<4;i++){
        if(!input[i]) goto done;
        sizes[i]=(*env)->GetArrayLength(env,input[i]);
        if(sizes[i]<1 || sizes[i]>1048576) goto done;
        capacity+=sizes[i];
        raw[i]=(const uint8_t *)(*env)->GetByteArrayElements(env,input[i],NULL);
        if(!raw[i]) goto done;
    }
    output=malloc(capacity);
    if(!output) goto done;
    int size=dh_rules(raw,sizes,dm,output,capacity);
    if(size>0 && size<=1048576) {
        result=(*env)->NewByteArray(env,size);
        if(result) (*env)->SetByteArrayRegion(env,result,0,size,(const jbyte *)output);
    }
done:
    free(output);
    for(int i=0;i<4;i++) if(raw[i])
        (*env)->ReleaseByteArrayElements(env,input[i],(jbyte *)raw[i],JNI_ABORT);
    return result;
}

JNIEXPORT jboolean JNICALL JAVA(nativeLoad)(JNIEnv *env, jclass cls, jbyteArray scene,
        jbyteArray rules, jint mode, jboolean split, jint bots, jint primary,jint seed,jboolean holiday) {
    (void)cls;
    if (!scene || !rules) return JNI_FALSE;
    size_t scene_len = (size_t)(*env)->GetArrayLength(env, scene);
    size_t rules_len = (size_t)(*env)->GetArrayLength(env, rules);
    if (!scene_len || scene_len > 16777216 || !rules_len || rules_len > 1048576) return JNI_FALSE;
    jbyte *s = (*env)->GetByteArrayElements(env, scene, NULL);
    if (!s) return JNI_FALSE;
    jbyte *r = (*env)->GetByteArrayElements(env, rules, NULL);
    int success = r && dh_load((const uint8_t *)s, scene_len, (const uint8_t *)r,
                              rules_len, mode, split, bots, primary,seed,holiday);
    if (r) (*env)->ReleaseByteArrayElements(env, rules, r, JNI_ABORT);
    (*env)->ReleaseByteArrayElements(env, scene, s, JNI_ABORT);
    return success ? JNI_TRUE : JNI_FALSE;
}

JNIEXPORT jbyteArray JNICALL JAVA(nativeTexturePlan)(JNIEnv *env, jclass cls, jint map, jbyteArray files) {
    (void)cls;
    if(!files) return NULL;
    jsize size=(*env)->GetArrayLength(env,files);
    if(size<1 || size>1048576) return NULL;
    jbyte *names=(*env)->GetByteArrayElements(env,files,NULL);
    if(!names) return NULL;
    const size_t capacity=65536;
    uint8_t *out=malloc(capacity);
    size_t n=out?dh_textures(map,(const uint8_t *)names,size,out,capacity):0;
    (*env)->ReleaseByteArrayElements(env,files,names,JNI_ABORT);
    jbyteArray result=n && n<=capacity?(*env)->NewByteArray(env,(jsize)n):NULL;
    if(result) (*env)->SetByteArrayRegion(env,result,0,(jsize)n,(const jbyte *)out);
    free(out);
    return result;
}

JNIEXPORT jboolean JNICALL JAVA(nativeInit)(JNIEnv *env, jclass cls) {
    (void)env; (void)cls;
    return dh_init() ? JNI_TRUE : JNI_FALSE;
}

JNIEXPORT void JNICALL JAVA(nativeTexture)(JNIEnv *env, jclass cls, jint slot, jint tex, jint w, jint h) {
    (void)env; (void)cls;
    dh_tex(slot, tex, w, h);
}

JNIEXPORT jint JNICALL JAVA(nativeInventory)(JNIEnv *env, jclass cls, jint seat, jintArray a, jint previous, jint turn, jfloat x, jfloat y) {
    (void)cls;
    jint out[194]={0};
    if (!a || (*env)->GetArrayLength(env,a)!=194) return -1;
    jint state=dh_inventory(seat,out,previous,turn,x,y);
    (*env)->SetIntArrayRegion(env,a,0,194,out);
    return state;
}

JNIEXPORT void JNICALL JAVA(nativeInput)(JNIEnv *env, jclass cls, jint seat, jfloat forward,
        jfloat strafe, jfloat yaw, jfloat pitch, jint bits, jfloat x, jfloat up, jfloat seconds,
        jfloat sensitivity, jfloat vertical, jboolean invert, jboolean toggle, jboolean reset,
        jfloat moveForward, jfloat moveSide) {
    (void)env; (void)cls;
    dh_input(seat, forward, strafe, yaw, pitch, bits, x, up, seconds, sensitivity, vertical, invert, toggle, reset, moveForward, moveSide);
}

JNIEXPORT jint JNICALL JAVA(nativeDraw)(JNIEnv *env, jclass cls, jint w, jint h, jfloat dt, jboolean paused,jint comfort) {
    (void)env; (void)cls;
    return dh_draw(w, h, dt, paused,comfort);
}

JNIEXPORT jstring JNICALL JAVA(nativeAudioNames)(JNIEnv *env, jclass cls) {
    (void)cls;
    return (*env)->NewStringUTF(env, dh_sound_names());
}

JNIEXPORT void JNICALL JAVA(nativeObservedHud)(JNIEnv *env, jclass cls, jint seat, jintArray target) {
    (void)cls;
    enum { LENGTH=36+3 };
    if(!target || (*env)->GetArrayLength(env,target)<LENGTH) return;
    jint out[LENGTH]={0};
    dh_observed_hud(seat,out);
    (*env)->SetIntArrayRegion(env,target,0,LENGTH,out);
}

JNIEXPORT void JNICALL JAVA(nativeStatus)(JNIEnv *env, jclass cls, jint seat, jintArray target) {
    (void)cls;
    // At most four layers per flag, one nearby shot and one ambient cue.
    enum { HUD=36, CAPACITY=HUD+1+34*4 };
    int out[CAPACITY] = {0};
    if (!target) return;
    int n=(*env)->GetArrayLength(env,target);
    if (n<26) return;
    int size=(int)dh_status(seat,out,n>=CAPACITY?CAPACITY:HUD);
    if (!size) size=HUD+1;
    (*env)->SetIntArrayRegion(env,target,0,n<size?n:size,(const jint *)out);
}
JNIEXPORT jint JNICALL JAVA(nativeLevels)(JNIEnv *env, jclass cls, jbyteArray data) {
    if(!data)return 0;
    jsize n=(*env)->GetArrayLength(env,data);
    if(n<=0||n>65536)return 0;
    jbyte *raw=(*env)->GetByteArrayElements(env,data,NULL);
    if(!raw)return 0;
    int count=dh_levels((const uint8_t *)raw,(size_t)n);
    (*env)->ReleaseByteArrayElements(env,data,raw,JNI_ABORT);
    return count;
}
JNIEXPORT jlong JNICALL JAVA(nativeProgress)(JNIEnv *env, jclass cls, jlong xp) {
    return dh_progress(xp);
}
JNIEXPORT jlong JNICALL JAVA(nativeEarnedXp)(JNIEnv *env, jclass cls, jint score, jint healed, jint contact) {
    return dh_earned_xp(score, healed, contact);
}
JNIEXPORT jint JNICALL JAVA(nativeAwards)(JNIEnv *env, jclass cls, jint mode, jint kills, jint heads, jint buys, jint wave, jboolean won) {
    return dh_awards(mode, kills, heads, buys, wave, won);
}
JNIEXPORT jint JNICALL JAVA(nativeDrainActions)(JNIEnv *env, jclass cls, jbyteArray target) {
    (void)cls;
    if (!target) return -1;
    jsize capacity = (*env)->GetArrayLength(env, target);
    jbyte *buffer = (*env)->GetByteArrayElements(env,target,NULL);
    if (!buffer) return -1;
    int result = dh_actions((uint8_t *)buffer,(size_t)capacity);
    (*env)->ReleaseByteArrayElements(env,target,buffer,0);
    return (jint)result;
}
enum { WEAPONS = 29, PLAYER_KIT = 11 + WEAPONS, BOT_KIT = 6 + WEAPONS, MASTERY = WEAPONS + 1 };
JNIEXPORT void JNICALL JAVA(nativeLoadout)(JNIEnv *env,jclass cls,jint seat,jintArray a){
    (void)cls;jint src[PLAYER_KIT];if(!a||(*env)->GetArrayLength(env,a)!=PLAYER_KIT)return;
    (*env)->GetIntArrayRegion(env,a,0,PLAYER_KIT,src);dh_loadout(seat,src);
}
JNIEXPORT void JNICALL JAVA(nativeMastery)(JNIEnv *env,jclass cls,jint seat,jintArray a){
    (void)cls;jint out[MASTERY]={0};if(!a||(*env)->GetArrayLength(env,a)!=MASTERY)return;
    dh_mastery(seat,out);(*env)->SetIntArrayRegion(env,a,0,MASTERY,out);
}
JNIEXPORT void JNICALL JAVA(nativeBotLoadout)(JNIEnv *env,jclass cls,jint slot,jintArray a){
    (void)cls;jint src[BOT_KIT];if(!a||(*env)->GetArrayLength(env,a)!=BOT_KIT)return;
    (*env)->GetIntArrayRegion(env,a,0,BOT_KIT,src);dh_bot_loadout(slot,src);
}
JNIEXPORT void JNICALL JAVA(nativeBotMastery)(JNIEnv *env,jclass cls,jint slot,jintArray a){
    (void)cls;jint out[MASTERY]={0};if(!a||(*env)->GetArrayLength(env,a)!=MASTERY)return;
    dh_bot_mastery(slot,out);(*env)->SetIntArrayRegion(env,a,0,MASTERY,out);
}
JNIEXPORT void JNICALL JAVA(nativeTeamRules)(JNIEnv *env,jclass cls,jint rule){
    (void)env;(void)cls;dh_team_rules(rule);
}
JNIEXPORT void JNICALL JAVA(nativeTeamScore)(JNIEnv *env,jclass cls,jintArray a){
    (void)cls;jint out[2]={0};if(!a||(*env)->GetArrayLength(env,a)!=2)return;
    dh_team_score(out);(*env)->SetIntArrayRegion(env,a,0,2,out);
}
JNIEXPORT void JNICALL JAVA(nativeMatchFeed)(JNIEnv *env,jclass cls,jintArray a){
    (void)cls;jint out[18]={0};if(!a||(*env)->GetArrayLength(env,a)!=18)return;
    dh_match_feed(out);(*env)->SetIntArrayRegion(env,a,0,18,out);
}
JNIEXPORT void JNICALL JAVA(nativeSearchHud)(JNIEnv *env,jclass cls,jintArray a){
    (void)cls;jint out[15]={0};if(!a||(*env)->GetArrayLength(env,a)!=15)return;
    dh_search_hud(out);(*env)->SetIntArrayRegion(env,a,0,15,out);
}

JNIEXPORT void JNICALL JAVA(nativeSupport)(JNIEnv *env,jclass cls,jint seat,jintArray a){
    (void)cls;jint out[33]={0};if(!a)return;
    jsize n=(*env)->GetArrayLength(env,a);if(n!=29&&n!=33)return;
    dh_support(seat,out);(*env)->SetIntArrayRegion(env,a,0,n,out);
}
JNIEXPORT void JNICALL JAVA(nativeMapTarget)(JNIEnv *env,jclass cls,jint seat,jfloat x,jfloat y){
    (void)env;(void)cls;dh_map_target(seat,x,y);
}

JNIEXPORT jboolean JNICALL JAVA(nativeCombatDetails)(JNIEnv *env,jclass cls,jintArray target){
    (void)cls;
    enum { COLUMNS=10, MAX_VALUES=12*COLUMNS };
    if(!target)return JNI_FALSE;
    int n=(*env)->GetArrayLength(env,target);
    if(n<=0||n>MAX_VALUES||n%COLUMNS)return JNI_FALSE;
    int out[MAX_VALUES];
    if(dh_combat_details(out,(size_t)n)!=(size_t)n/COLUMNS)return JNI_FALSE;
    (*env)->SetIntArrayRegion(env,target,0,n,(const jint *)out);
    return JNI_TRUE;
}
JNIEXPORT void JNICALL JAVA(nativeCareer)(JNIEnv *env,jclass cls,jint s1,jint s2,jintArray target){
    (void)cls;
    int out[44]={0};
    dh_career(s1,s2,out);
    if(target && (*env)->GetArrayLength(env,target)>=44)(*env)->SetIntArrayRegion(env,target,0,44,out);
}

JNIEXPORT void JNICALL JAVA(nativeRadar)(JNIEnv *env,jclass cls,jintArray target){
    (void)cls;int out[161]={0};
    if(!target||(*env)->GetArrayLength(env,target)<161)return;
    dh_radar(out);(*env)->SetIntArrayRegion(env,target,0,161,(const jint *)out);
}

JNIEXPORT jstring JNICALL JAVA(nativePrompt)(JNIEnv *env, jclass cls, jint seat) {
    (void)cls;
    char out[256] = {0};
    dh_prompt(seat, out, sizeof(out));
    return (*env)->NewStringUTF(env, out);
}
