namespace RiseAndSwine.Modding
{
	/// <summary>
	/// The version of the stable modding API: the public and protected members
	/// of this assembly, the serialized fields of its Unity-serializable types
	/// and the values of its enums. While it is 0.x, a minor bump means a
	/// breaking change and a patch bump an addition; tools/namecheck checks
	/// the bump against a snapshot of the API (tools/namecheck/README.md).
	/// </summary>
	public static class ModdingApi
	{
		// A property, not a const: a const would be compiled into a mod, which
		// would then read the version it was built against.
		public static string Version => "0.2.2";
	}
}
