using System;

namespace RiseAndSwine.Saves
{
	/// <summary>
	/// Marks a method that returns keys the save recorded itself, such as the
	/// timer ids GameProgress.GetTimerIds reads back. tools/namecheck accepts its
	/// result, and the elements of it, wherever a [SaveKey] argument is expected.
	/// </summary>
	[AttributeUsage(AttributeTargets.Method)]
	public sealed class SaveKeySourceAttribute : Attribute
	{
	}
}
