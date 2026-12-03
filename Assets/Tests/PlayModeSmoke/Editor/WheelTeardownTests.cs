using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class WheelTeardownTests
{
	[UnityTest]
	public IEnumerator ClosingTheOpenWheelAfterItsDependenciesAreDestroyedLogsNoErrors()
	{
		EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
		yield return new EnterPlayMode();

		Type support = Type.GetType("WheelTraceTestSupport, Assembly-CSharp", throwOnError: true);
		string directory = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Library", "WheelTrace", "Teardown"));
		support.GetMethod("Begin").Invoke(null, new object[] { Path.Combine(directory, "Profile"), Path.Combine(directory, "trace.txt"), 1 });
		try
		{
			var popupOpen = support.GetProperty("PopupOpen");
			var finished = support.GetProperty("Finished");
			while (!(bool)popupOpen.GetValue(null) && !(bool)finished.GetValue(null))
			{
				yield return null;
			}
			Assert.That(popupOpen.GetValue(null), Is.True, (string)support.GetProperty("Failure").GetValue(null));
			support.GetMethod("CloseWithDestroyedWheelDependencies").Invoke(null, null);
		}
		finally
		{
			support.GetMethod("End").Invoke(null, null);
		}

		yield return new ExitPlayMode();
	}
}
