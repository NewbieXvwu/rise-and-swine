using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using RiseAndSwine.ModLoader;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

namespace RiseAndSwine.Tests.PlayModeSmoke
{
	/// <summary>Checks closing an initialized loot wheel while its scene is torn down.</summary>
	public sealed class WheelTeardownTests
	{
		private const string PrevAutomationKey = "RiseAndSwine.WheelTeardownTests.PrevAutomation";

		// A test that stops before its finally still puts the wheel trace's
		// profile back (End only restores once) and the automation state.
		[TearDown]
		public void CleanupSessionState()
		{
			try
			{
				Type.GetType("RiseAndSwine.TestSupport.WheelTraceTestSupport, Assembly-CSharp", throwOnError: true).GetMethod("End").Invoke(null, null);
			}
			finally
			{
				ModEditorAutomationSession.RestoreAutomation(PrevAutomationKey);
			}
		}

		[UnityTest]
		public IEnumerator ClosingTheInitializedWheelDuringTeardown()
		{
			ModEditorAutomationSession.BeginAutomation(PrevAutomationKey);
			EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
			yield return new EnterPlayMode();

			Type support = Type.GetType("RiseAndSwine.TestSupport.WheelTraceTestSupport, Assembly-CSharp", throwOnError: true);
			string directory = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Library", "WheelTrace", "Teardown"));
			support.GetMethod("Begin").Invoke(null, new object[] { Path.Combine(directory, "Profile"), Path.Combine(directory, "trace.txt"), 1 });
			try
			{
				var popupReady = support.GetProperty("PopupReady");
				var finished = support.GetProperty("Finished");
				while (!(bool)popupReady.GetValue(null) && !(bool)finished.GetValue(null))
				{
					yield return null;
				}
				Assert.That(popupReady.GetValue(null), Is.True, (string)support.GetProperty("Failure").GetValue(null));
				yield return (IEnumerator)support.GetMethod("CloseWheelDuringTeardown").Invoke(null, null);
			}
			finally
			{
				support.GetMethod("End").Invoke(null, null);
			}

			yield return new ExitPlayMode();
		}
	}
}
