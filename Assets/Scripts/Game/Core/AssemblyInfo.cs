using System.Runtime.CompilerServices;

// The capture harness (ScreenshotCapture) drives the game through internal
// test hooks (HatchManager.SkipOnlineLoginForTests,
// GameTime.CaptureRealtimeFrozen and others). Until the H4d split both are
// Assembly-CSharp and this names an assembly that does not exist yet; after
// it, the hooks stay internal instead of becoming public API that mods see.
[assembly: InternalsVisibleTo("RiseAndSwine.Desktop")]
