using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace RiseAndSwine.PlayModeSmokeTests
{
	/// <summary>
	/// TextMeshLocale's owned LocalizationReloaded subscription (owner-scoped
	/// event subscriptions note). The test assembly cannot reference
	/// Assembly-CSharp, so the check lives in the editor-only
	/// TextMeshLocaleTestSupport class and runs here through reflection. It
	/// needs no booted game, but runs alongside the smoke tests that leave one.
	/// </summary>
	[PrebuildSetup(typeof(PlayModeSmokeAutomationSetup))]
	[PostBuildCleanup(typeof(PlayModeSmokeAutomationSetup))]
	public sealed class TextMeshLocaleTests
	{
		private static readonly Type s_support = Type.GetType("RiseAndSwine.TestSupport.TextMeshLocaleTestSupport, Assembly-CSharp", throwOnError: true);

		// A text that RefreshTranslation initialised on an inactive object and
		// that was destroyed without ever being active used to throw on the
		// next language change, which left the texts after it untranslated.
		[UnityTest]
		[Timeout(60_000)]
		public IEnumerator TextDestroyedWithoutEverBeingActiveMissesTheNextLanguageChange()
		{
			MethodInfo check = s_support.GetMethod("CheckTextNeverActive", BindingFlags.Public | BindingFlags.Static);
			Assert.That(check, Is.Not.Null);
			var errors = new List<string>();
			yield return (IEnumerator)check.Invoke(null, new object[] { errors });
			Assert.That(errors, Is.Empty, string.Join("\n", errors));
		}
	}
}
