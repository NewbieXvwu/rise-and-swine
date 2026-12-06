using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class WheelTeardownTests
{
	private const string AutomationSessionStateKey = "RiseAndSwine.ModLoader.Automation";
	private const string PrevAutomationKey = "RiseAndSwine.WheelTeardownTests.PrevAutomation";

	[TearDown]
	public void CleanupSessionState()
	{
		int previous = SessionState.GetInt(PrevAutomationKey, -1);
		if (previous < 0)
		{
			return;
		}
		if (previous == 0)
		{
			SessionState.EraseBool(AutomationSessionStateKey);
		}
		else
		{
			SessionState.SetBool(AutomationSessionStateKey, true);
		}
		SessionState.EraseInt(PrevAutomationKey);
	}

	[UnityTest]
	public IEnumerator ClosingTheInitializedWheelDuringTeardown()
	{
		if (SessionState.GetInt(PrevAutomationKey, -1) < 0)
		{
			SessionState.SetInt(PrevAutomationKey, SessionState.GetBool(AutomationSessionStateKey, false) ? 1 : 0);
		}
		SessionState.SetBool(AutomationSessionStateKey, true);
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
