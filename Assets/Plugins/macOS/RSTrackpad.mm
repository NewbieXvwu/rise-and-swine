// Rise and Swine - macOS trackpad bridge (pinch-to-zoom, scroll phases, backing scale).
//
// Unity's legacy Input Manager only exposes a single scroll vector. It hides the
// pinch gesture, whether a scroll came from a trackpad (precise deltas) or a
// notched wheel, and whether the event is part of the inertial "momentum" tail.
// This plugin installs an NSEvent local monitor and accumulates that information
// until C# polls it once per frame (TrackpadInput.cs). Events are passed through
// unchanged, so Unity keeps receiving them as before.
//
// Build safety: IL2CPP compiles this loose file into GameAssembly on macOS. To
// stay independent of which frameworks that library links against and of
// whether the file is compiled as Objective-C++ or plain C++, the code only uses
// libSystem: every Objective-C class, selector and objc_msgSend is resolved at
// run time through dlsym, and the event handler block is a hand-built global
// block (Clang Block ABI). No Objective-C syntax, no framework symbols.

#if defined(__APPLE__)

#include <dlfcn.h>
#include <stdint.h>
#include <stddef.h>

namespace
{
    typedef void* RSId;
    typedef void* RSSel;

    // NSEventType values and the derived NSEventMask bits (AppKit, NSEvent.h).
    const uint64_t kEventTypeScrollWheel = 22;
    const uint64_t kEventTypeMagnify = 30;
    const uint64_t kEventMaskScrollWheel = 1ULL << kEventTypeScrollWheel;
    const uint64_t kEventMaskMagnify = 1ULL << kEventTypeMagnify;

    // NSEventPhaseBegan.
    const uint64_t kEventPhaseBegan = 1;

    // Clang Block ABI (https://clang.llvm.org/docs/Block-ABI-Apple.html).
    const int kBlockIsGlobal = 1 << 28;
    const int kBlockHasSignature = 1 << 30;

    struct BlockDescriptor
    {
        unsigned long reserved;
        unsigned long size;
        const char* signature;
    };

    struct BlockLiteral
    {
        void* isa;
        int flags;
        int reserved;
        void* invoke;
        BlockDescriptor* descriptor;
    };

    RSId (*s_getClass)(const char*) = 0;
    RSSel (*s_registerName)(const char*) = 0;
    void* s_msgSend = 0;

    RSSel s_selType = 0;
    RSSel s_selScrollingDeltaX = 0;
    RSSel s_selScrollingDeltaY = 0;
    RSSel s_selHasPreciseDeltas = 0;
    RSSel s_selPhase = 0;
    RSSel s_selMomentumPhase = 0;
    RSSel s_selMagnification = 0;

    bool s_installTried = false;
    bool s_installed = false;
    RSId s_monitor = 0;

    // Accumulated since the last poll. Only touched on the main thread: AppKit
    // delivers local-monitor callbacks on the main thread, and Unity's player
    // loop (and therefore the C# poll) also runs on the main thread on macOS.
    double s_scrollX = 0.0;
    double s_scrollY = 0.0;
    double s_magnification = 0.0;
    bool s_precise = false;
    bool s_momentum = false;
    bool s_hadScroll = false;
    int s_gestureSerial = 0;

    uint64_t SendUInt(RSId obj, RSSel sel)
    {
        return ((uint64_t (*)(RSId, RSSel))s_msgSend)(obj, sel);
    }

    double SendDouble(RSId obj, RSSel sel)
    {
        return ((double (*)(RSId, RSSel))s_msgSend)(obj, sel);
    }

    bool SendBool(RSId obj, RSSel sel)
    {
        return ((unsigned char (*)(RSId, RSSel))s_msgSend)(obj, sel) != 0;
    }

    RSId SendId(RSId obj, RSSel sel)
    {
        return ((RSId (*)(RSId, RSSel))s_msgSend)(obj, sel);
    }

    RSId HandleEvent(BlockLiteral*, RSId event)
    {
        if (event == 0)
        {
            return event;
        }
        uint64_t type = SendUInt(event, s_selType);
        if (type == kEventTypeMagnify)
        {
            s_magnification += SendDouble(event, s_selMagnification);
        }
        else if (type == kEventTypeScrollWheel)
        {
            bool precise = SendBool(event, s_selHasPreciseDeltas);
            uint64_t phase = SendUInt(event, s_selPhase);
            uint64_t momentumPhase = SendUInt(event, s_selMomentumPhase);
            if ((phase & kEventPhaseBegan) != 0)
            {
                s_gestureSerial++;
            }
            double dx = SendDouble(event, s_selScrollingDeltaX);
            double dy = SendDouble(event, s_selScrollingDeltaY);
            if (precise)
            {
                // Precise deltas are in points; ~10 points correspond to one
                // classic "line" (what NSEvent.deltaY reports for the same move).
                dx *= 0.1;
                dy *= 0.1;
            }
            s_scrollX += dx;
            s_scrollY += dy;
            s_precise = precise;
            s_momentum = momentumPhase != 0;
            s_hadScroll = true;
        }
        // Return the event unchanged so Unity still receives it.
        return event;
    }

    BlockDescriptor s_blockDescriptor = { 0, sizeof(BlockLiteral), "@16@?0@8" };
    BlockLiteral s_block = { 0, kBlockIsGlobal | kBlockHasSignature, 0, (void*)&HandleEvent, &s_blockDescriptor };

    bool ResolveRuntime()
    {
        s_getClass = (RSId (*)(const char*))dlsym(RTLD_DEFAULT, "objc_getClass");
        s_registerName = (RSSel (*)(const char*))dlsym(RTLD_DEFAULT, "sel_registerName");
        s_msgSend = dlsym(RTLD_DEFAULT, "objc_msgSend");
        void* globalBlockIsa = dlsym(RTLD_DEFAULT, "_NSConcreteGlobalBlock");
        if (s_getClass == 0 || s_registerName == 0 || s_msgSend == 0 || globalBlockIsa == 0)
        {
            return false;
        }
        s_block.isa = globalBlockIsa;
        s_selType = s_registerName("type");
        s_selScrollingDeltaX = s_registerName("scrollingDeltaX");
        s_selScrollingDeltaY = s_registerName("scrollingDeltaY");
        s_selHasPreciseDeltas = s_registerName("hasPreciseScrollingDeltas");
        s_selPhase = s_registerName("phase");
        s_selMomentumPhase = s_registerName("momentumPhase");
        s_selMagnification = s_registerName("magnification");
        return true;
    }

    void Install()
    {
        if (s_installTried)
        {
            return;
        }
        s_installTried = true;
        if (!ResolveRuntime())
        {
            return;
        }
        RSId eventClass = s_getClass("NSEvent");
        if (eventClass == 0)
        {
            return;
        }
        RSSel addMonitor = s_registerName("addLocalMonitorForEventsMatchingMask:handler:");
        RSId monitor = ((RSId (*)(RSId, RSSel, uint64_t, void*))s_msgSend)(eventClass, addMonitor, kEventMaskScrollWheel | kEventMaskMagnify, &s_block);
        if (monitor == 0)
        {
            return;
        }
        s_monitor = SendId(monitor, s_registerName("retain"));
        s_installed = true;
    }

    double QueryBackingScale()
    {
        if (!s_installed)
        {
            return 0.0;
        }
        RSSel backingScaleFactor = s_registerName("backingScaleFactor");
        RSId app = 0;
        RSId appClass = s_getClass("NSApplication");
        if (appClass != 0)
        {
            app = SendId(appClass, s_registerName("sharedApplication"));
        }
        if (app != 0)
        {
            // Messaging nil returns 0, so missing windows simply fall through.
            RSId window = SendId(app, s_registerName("keyWindow"));
            if (window == 0)
            {
                window = SendId(app, s_registerName("mainWindow"));
            }
            if (window != 0)
            {
                double scale = SendDouble(window, backingScaleFactor);
                if (scale > 0.0)
                {
                    return scale;
                }
            }
        }
        RSId screenClass = s_getClass("NSScreen");
        if (screenClass != 0)
        {
            RSId screen = SendId(screenClass, s_registerName("mainScreen"));
            if (screen != 0)
            {
                return SendDouble(screen, backingScaleFactor);
            }
        }
        return 0.0;
    }
}

extern "C"
{
    // Layout of the 8 floats written by RS_Trackpad_Poll:
    //  [0] scroll X since last poll (lines, Cocoa sign: + = towards left/top content)
    //  [1] scroll Y since last poll
    //  [2] 1 if the latest scroll event had precise (trackpad / Magic Mouse) deltas
    //  [3] 1 if the latest scroll event belongs to the inertial momentum phase
    //  [4] gesture serial, incremented whenever a new two-finger scroll begins
    //  [5] pinch magnification since last poll (+ = fingers spreading)
    //  [6] backing scale factor of the game window (0 if unknown)
    //  [7] 1 if the monitor is installed
    void RS_Trackpad_Poll(float* data)
    {
        Install();
        if (data == 0)
        {
            return;
        }
        data[0] = (float)s_scrollX;
        data[1] = (float)s_scrollY;
        data[2] = s_precise ? 1.0f : 0.0f;
        data[3] = (s_hadScroll && s_momentum) ? 1.0f : 0.0f;
        data[4] = (float)s_gestureSerial;
        data[5] = (float)s_magnification;
        data[6] = (float)QueryBackingScale();
        data[7] = s_installed ? 1.0f : 0.0f;
        s_scrollX = 0.0;
        s_scrollY = 0.0;
        s_magnification = 0.0;
        s_hadScroll = false;
    }
}

#endif
