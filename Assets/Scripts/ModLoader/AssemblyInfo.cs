using System.Runtime.CompilerServices;

// The game: Assembly-CSharp until the H4d split, RiseAndSwine.Game after it
// (ModLoaderBootstrap, InstallId and the test support use internal members).
// The first line goes in a follow-up after the split, so that the split's IL
// proof sees no attribute change here.
[assembly: InternalsVisibleTo("Assembly-CSharp")]
[assembly: InternalsVisibleTo("RiseAndSwine.Game")]
[assembly: InternalsVisibleTo("RiseAndSwine.ModLoaderTests")]
[assembly: InternalsVisibleTo("RiseAndSwine.ModLoader.EditorTests")]
