#if UNITY_EDITOR
using System;
using NUnit.Framework;

namespace RiseAndSwine.Tests.Messages
{
	/// <summary>
	/// PullButton was the last SendMessage of a stored method name; a pull
	/// now calls the press action on the button. The check lives with the
	/// game scripts (TestSupport), which a test assembly cannot reference, so
	/// it is called through reflection.
	/// </summary>
	public sealed class PullButtonActionTests
	{
		[Test]
		public void APullCallsItsActionOnceAfterItStopsDragging()
		{
			Type check = Type.GetType("RiseAndSwine.TestSupport.PullButtonActionCheck, Assembly-CSharp", throwOnError: true);
			string error = (string)check.GetMethod("Run").Invoke(null, null);
			Assert.IsNull(error, error);
		}
	}
}
#endif
