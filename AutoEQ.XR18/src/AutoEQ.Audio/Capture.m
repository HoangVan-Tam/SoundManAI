#import <Foundation/Foundation.h>
#import <AVFoundation/AVFoundation.h>
#include <AudioToolbox/AudioToolbox.h>
#include <CoreAudio/CoreAudio.h>
#include <stdatomic.h>

static OSStatus property(AudioObjectID id, UInt32 key, UInt32 scope, void *out, UInt32 size) {
    AudioObjectPropertyAddress p = { key, scope, 0 };
    return AudioObjectGetPropertyData(id, &p, 0, NULL, &size, out);
}
#define GLOBAL kAudioObjectPropertyScopeGlobal
#define GET(id,key,x) property(id,key,GLOBAL,&x,sizeof(x))

static NSString *label(AudioDeviceID device, UInt32 key) {
    CFStringRef value = NULL;
    if (GET(device,key,value)) return @"";
    return CFBridgingRelease(value) ?: @"";
}

static int channels(AudioDeviceID device, UInt32 scope) {
    AudioObjectPropertyAddress p = { kAudioDevicePropertyStreamConfiguration, scope, 0 };
    UInt32 size;
    if (AudioObjectGetPropertyDataSize(device,&p,0,NULL,&size)) return 0;
    AudioBufferList *list = malloc(size);
    int count = 0;
    if (list && !AudioObjectGetPropertyData(device,&p,0,NULL,&size,list))
        for (int i=0; i<list->mNumberBuffers; i++) count += list->mBuffers[i].mNumberChannels;
    free(list);
    return count;
}

char *ae_devices(void) {
    @autoreleasepool {
        AudioObjectPropertyAddress p = { kAudioHardwarePropertyDevices, GLOBAL, 0 };
        UInt32 size;
        if (AudioObjectGetPropertyDataSize(kAudioObjectSystemObject,&p,0,NULL,&size)) return NULL;
        NSMutableData *ids = [NSMutableData dataWithLength:size];
        if (size && AudioObjectGetPropertyData(kAudioObjectSystemObject,&p,0,NULL,&size,ids.mutableBytes)) return NULL;
        NSMutableArray *result = [NSMutableArray array];
        for (unsigned i=0; i<size/sizeof(AudioDeviceID); i++) {
            AudioDeviceID d = ((AudioDeviceID *)ids.bytes)[i];
            UInt32 transport = 0;
            Float64 rate = 0;
            if (GET(d,kAudioDevicePropertyTransportType,transport) || transport != kAudioDeviceTransportTypeUSB) continue;
            GET(d,kAudioDevicePropertyNominalSampleRate,rate);
            int inputs = channels(d,kAudioDevicePropertyScopeInput);
            if (!inputs) continue;
            [result addObject:@{@"Id":@(d), @"Uid":label(d,kAudioDevicePropertyDeviceUID),
                @"Name":label(d,kAudioObjectPropertyName), @"Rate":@(rate), @"Inputs":@(inputs),
                @"Outputs":@(channels(d,kAudioDevicePropertyScopeOutput))}];
        }
        NSData *json = [NSJSONSerialization dataWithJSONObject:result options:0 error:nil];
        return json ? strndup(json.bytes,json.length) : NULL;
    }
}

int ae_permission(int request) {
    @autoreleasepool {
        AVAuthorizationStatus s = [AVCaptureDevice authorizationStatusForMediaType:AVMediaTypeAudio];
        if (s == AVAuthorizationStatusAuthorized) return 1;
        if (s != AVAuthorizationStatusNotDetermined) return -1;
        if (request && ![NSBundle.mainBundle objectForInfoDictionaryKey:@"NSMicrophoneUsageDescription"]) return -2;
        if (request) [AVCaptureDevice requestAccessForMediaType:AVMediaTypeAudio completionHandler:^(BOOL granted){}];
        return 0;
    }
}

enum { N = 18, Frames = 8192, Slots = 16 };
typedef struct {
    AudioUnit unit;
    float *signal;
    unsigned position, ports[3], portCount, mic, reference;
    _Atomic unsigned captured;
    _Atomic bool stopped;
    AudioDeviceID device;
    _Atomic unsigned write, read, dropped;
    _Atomic int error;
    bool timed;
    Float64 expected;
    struct { UInt32 count; float data[Frames*N]; } blocks[Slots];
    float scratch[Frames*N];
} Capture;

// One real-time producer. Render even on overflow so the HAL input stays drained.
static OSStatus receive(void *ctx, AudioUnitRenderActionFlags *flags, const AudioTimeStamp *time,
                        UInt32 bus, UInt32 frames, AudioBufferList *unused) {
    Capture *c = ctx;
    if (frames > Frames) { atomic_store(&c->error,-1001); return noErr; }
    if (time->mFlags & kAudioTimeStampSampleTimeValid) {
        if (c->timed && time->mSampleTime != c->expected) atomic_store(&c->error,-1009);
        c->expected = time->mSampleTime + frames;
        c->timed = true;
    } else c->timed = false;
    unsigned w = atomic_load(&c->write);
    bool full = w - atomic_load(&c->read) >= Slots;
    float *dest = full ? c->scratch : c->blocks[w%Slots].data;
    UInt32 bytes = frames*N*sizeof(float);
    AudioBufferList list = {1, {{N, bytes, dest}}};
    OSStatus err = AudioUnitRender(c->unit, flags, time, 1, frames, &list);
    if (err || list.mBuffers[0].mDataByteSize != bytes) atomic_store(&c->error,err ?: -1002);
    else if (full) atomic_fetch_add(&c->dropped,1);
    else {
        if (c->signal) {
            for (unsigned i=0; i<frames; i++) {
                float x = dest[i*N+c->reference], y = dest[i*N+c->mic];
                if (!isfinite(x) || !isfinite(y) || fabsf(x)>=.98f || fabsf(y)>=.98f) {
                    atomic_store(&c->error,-1010);
                    return noErr;
                }
            }
            atomic_fetch_add(&c->captured,frames);
        }
        c->blocks[w%Slots].count = frames;
        atomic_store(&c->write,w+1);
    }
    return noErr;
}

enum { StimulusFrames = 11*48000 };
void ae_stop(Capture *c) { atomic_store(&c->stopped,true); }

static OSStatus play(void *ctx, AudioUnitRenderActionFlags *flags, const AudioTimeStamp *time,
                     UInt32 bus, UInt32 frames, AudioBufferList *list) {
    Capture *c = ctx;
    for (unsigned i=0;i<list->mNumberBuffers;i++)
        memset(list->mBuffers[i].mData,0,list->mBuffers[i].mDataByteSize);
    if (list->mNumberBuffers != 1 || list->mBuffers[0].mNumberChannels != N ||
        list->mBuffers[0].mDataByteSize != frames*N*sizeof(float)) {
        atomic_store(&c->error,-1011);
        return noErr;
    }
    unsigned captured = atomic_load(&c->captured);
    if (!captured || atomic_load(&c->stopped) || atomic_load(&c->error) || atomic_load(&c->dropped))
        return noErr;
    if (c->position > captured + Frames || captured > c->position + 2*Frames) {
        atomic_store(&c->error,-1012);
        return noErr;
    }
    float *dest = list->mBuffers[0].mData;
    for (unsigned i=0;i<frames && c->position<StimulusFrames;i++) {
        float sample = c->signal[c->position++];
        for (unsigned j=0;j<c->portCount;j++) dest[i*N+c->ports[j]] = sample;
    }
    return noErr;
}

int ae_read(Capture *c, float *dest, int capacity, unsigned *dropped) {
    *dropped = atomic_load(&c->dropped);
    if (atomic_load(&c->error)) return -1;
    unsigned r = atomic_load(&c->read);
    if (r == atomic_load(&c->write)) return 0;
    int frames = c->blocks[r%Slots].count;
    if (capacity < frames*N) return -2;
    memcpy(dest,c->blocks[r%Slots].data,frames*N*sizeof(float));
    atomic_store(&c->read,r+1);
    return frames;
}

int ae_health(Capture *c) {
    UInt32 alive = 0;
    Float64 rate = 0;
    if (GET(c->device,kAudioDevicePropertyDeviceIsAlive,alive) || !alive) return -1003;
    if (GET(c->device,kAudioDevicePropertyNominalSampleRate,rate) || rate != 48000) return -1004;
    if (channels(c->device,kAudioDevicePropertyScopeInput) != N) return -1005;
    return atomic_load(&c->error);
}

void ae_close(Capture *c) {
    if (c->unit) {
        AudioOutputUnitStop(c->unit);
        AudioUnitUninitialize(c->unit);
        AudioComponentInstanceDispose(c->unit);
    }
    free(c->signal);
    free(c);
}

#define CHECK(expr) do { status = (expr); if (status) goto fail; } while(0)
#define SET(key,scope,bus,x) CHECK(AudioUnitSetProperty(c->unit,key,scope,bus,&x,sizeof(x)))
static int start(AudioDeviceID device, const char *uid, Capture **out,
                 const float *signal, unsigned mask, unsigned mic, unsigned reference) {
    @autoreleasepool {
        if (!uid || !*uid || strcmp(label(device,kAudioDevicePropertyDeviceUID).UTF8String,uid)) return -1006;
        Capture *c = calloc(1,sizeof(Capture));
        if (!c) return -1007;
        c->device = device;
        if (signal) {
            if (!mask || mask>>N || __builtin_popcount(mask)>3 || mic>=N || reference>=N || mic==reference ||
                channels(device,kAudioDevicePropertyScopeOutput)!=N) { ae_close(c); return -1011; }
            c->signal = malloc(StimulusFrames*sizeof(float));
            if (!c->signal) { ae_close(c); return -1007; }
            for (unsigned i=0;i<StimulusFrames;i++) {
                if (!isfinite(signal[i]) || fabsf(signal[i])>.031623f) { ae_close(c); return -1011; }
                c->signal[i] = signal[i];
            }
            for (unsigned i=0;i<N;i++) if (mask & (1u<<i)) c->ports[c->portCount++]=i;
            c->reference = reference;
            c->mic = mic;
        }
        OSStatus status;
        CHECK(ae_health(c));
        AudioComponentDescription desc = {kAudioUnitType_Output,kAudioUnitSubType_HALOutput,kAudioUnitManufacturer_Apple,0,0};
        AudioComponent component = AudioComponentFindNext(NULL,&desc);
        if (!component) { status = -1008; goto fail; }
        CHECK(AudioComponentInstanceNew(component,&c->unit));
        UInt32 on = 1, off = signal ? 1 : 0;
        SET(kAudioOutputUnitProperty_EnableIO,kAudioUnitScope_Input,1,on);
        SET(kAudioOutputUnitProperty_EnableIO,kAudioUnitScope_Output,0,off);
        SET(kAudioOutputUnitProperty_CurrentDevice,kAudioUnitScope_Global,0,device);
        // HAL converts its hardware layout into one interleaved Float32 client stream.
        AudioStreamBasicDescription fmt = {48000,kAudioFormatLinearPCM,kAudioFormatFlagsNativeFloatPacked,
            N*sizeof(float),1,N*sizeof(float),N,32,0};
        SET(kAudioUnitProperty_StreamFormat,kAudioUnitScope_Output,1,fmt);
        AURenderCallbackStruct cb = {receive,c};
        SET(kAudioOutputUnitProperty_SetInputCallback,kAudioUnitScope_Global,0,cb);
        if (signal) {
            SET(kAudioUnitProperty_StreamFormat,kAudioUnitScope_Input,0,fmt);
            AURenderCallbackStruct render = {play,c};
            SET(kAudioUnitProperty_SetRenderCallback,kAudioUnitScope_Input,0,render);
        }
        CHECK(AudioUnitInitialize(c->unit));
        CHECK(ae_health(c));
        CHECK(AudioOutputUnitStart(c->unit));
        *out = c;
        return 0;
    fail:
        ae_close(c);
        return status;
    }
}

int ae_open(AudioDeviceID device, const char *uid, Capture **out) {
    return start(device,uid,out,NULL,0,0,0);
}

int ae_measure_mask(AudioDeviceID device, const char *uid, Capture **out, const float *signal,
               int length, int mask, int mic, int reference) {
    if (!signal || length != StimulusFrames) return -1011;
    return start(device,uid,out,signal,mask,mic,reference);
}
