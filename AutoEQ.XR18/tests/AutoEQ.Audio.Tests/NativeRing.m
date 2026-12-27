#import <AudioToolbox/AudioToolbox.h>
#include <assert.h>

// Substitute only the hardware render call in this standalone test binary.
static OSStatus fixture(AudioUnit unit, AudioUnitRenderActionFlags *flags,
    const AudioTimeStamp *time, UInt32 bus, UInt32 frames, AudioBufferList *list) {
    assert(bus == 1 && list->mNumberBuffers == 1);
    assert(list->mBuffers[0].mNumberChannels == 18);
    float *data = list->mBuffers[0].mData;
    for (int i=0; i<frames; i++) data[i*18+15] = time->mSampleTime+i;
    return noErr;
}
#define AudioUnitRender fixture
#import "../../src/AutoEQ.Audio/Capture.m"

int main(void) {
    Capture *c = calloc(1,sizeof(Capture));
    AudioTimeStamp t = {.mFlags=kAudioTimeStampSampleTimeValid};
    AudioUnitRenderActionFlags flags = 0;
    unsigned dropped;
    float data[32*N];
    for (int round=0; round<3; round++) {
        int start = t.mSampleTime;
        for (int i=0; i<Slots+1; i++) {
            receive(c,&flags,&t,1,32,NULL);
            t.mSampleTime += 32;
        }
        assert(ae_read(c,data,1,&dropped) == -2);
        for (int i=0; i<Slots; i++) {
            assert(ae_read(c,data,32*N,&dropped)==32);
            assert(dropped == round+1);
            for (int j=0; j<32; j++) assert(data[j*N+15] == start+i*32+j);
        }
        assert(ae_read(c,data,32*N,&dropped)==0);
    }
    t.mSampleTime++;
    receive(c,&flags,&t,1,32,NULL);
    assert(ae_read(c,data,32*N,&dropped)==-1);
    assert(atomic_load(&c->error)==-1009);
    ae_close(c);
    c = calloc(1,sizeof(Capture));
    c->signal = calloc(StimulusFrames,sizeof(float));
    c->ports[0]=6; c->portCount=1;
    for (int i=0;i<32;i++) c->signal[i] = .001f;
    AudioBufferList list = {1,{{N,sizeof(data),data}}};
    atomic_store(&c->captured,32);
    play(c,&flags,&t,0,32,&list);
    for (int i=0;i<32*N;i++) assert(data[i] == (i%N == 6 ? .001f : 0));
    c->ports[1]=2;
    c->ports[2]=17;
    c->portCount=3;
    c->position=0;
    for (int i=0;i<32;i++) c->signal[i] = .0001f*i;
    play(c,&flags,&t,0,32,&list);
    for (int i=0;i<32*N;i++)
        assert(data[i] == ((i%N==6 || i%N==2 || i%N==17) ? c->signal[i/N] : 0));
    ae_stop(c);
    play(c,&flags,&t,0,32,&list);
    for (int i=0;i<32*N;i++) assert(data[i] == 0);
    atomic_store(&c->stopped,false);
    atomic_store(&c->dropped,1);
    c->position=0;
    play(c,&flags,&t,0,32,&list);
    assert(c->position==0);
    atomic_store(&c->dropped,0);
    atomic_store(&c->captured,40000);
    play(c,&flags,&t,0,32,&list);
    assert(atomic_load(&c->error)==-1012);
    ae_close(c);
    puts("Native ring and output tests passed");
}
