using System;

namespace RiseAndSwine.Saves
{
	/// <summary>
	/// Marks a parameter that is a save key, or a part of one such as a timer id.
	/// tools/namecheck checks every argument passed to it: the argument must come
	/// from a key catalogue (ProgressKeys, SettingsKeys, PrefsKeys,
	/// ProgressTimerIds), from a [SaveKey] parameter of the calling method, from a
	/// [SaveKeySource] method, or from a local or private field that only ever
	/// holds such values. A key written anywhere else could change with a rename
	/// and silently lose the saved value.
	/// </summary>
	[AttributeUsage(AttributeTargets.Parameter)]
	public sealed class SaveKeyAttribute : Attribute
	{
	}
}
