using System;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;

// Runs the screenshot capture (ScreenshotCapture.cs) in Play mode, for a
// batch-mode Editor or a locked screen, where the player cannot draw. The
// capture composites offscreen there; see ScreenshotCapture for what that
// covers. tools/screenshots/capture.py drives it:
//
//   unity command script eval 'return CaptureInEditor.Start("/tmp/shots", "1920x1080", "^ui/", "");' --project-path <project>
//
// While it runs, the product name and bundle identifier are switched to ones
// of its own, so Play mode reads and writes its own save data, apart from the
// save data other Editors of this project and the capture player use. They
// are put back when Play mode ends.
[InitializeOnLoad]
public static class CaptureInEditor
{
	private const string SavedSettingsKey = "RS.CaptureInEditor.PlayerSettings";
	private const string AutomationSessionStateKey = "RiseAndSwine.ModLoader.Automation";
	private const string PrevAutomationKey = "RS.CaptureInEditor.PrevAutomation";

	static CaptureInEditor()
	{
		EditorApplication.playModeStateChanged += HandlePlayModeStateChanged;
		// A capture that ended in a domain reload outside Play mode.
		if (!EditorApplication.isPlayingOrWillChangePlaymode)
			RestorePlayerSettings();
	}

	public static bool IsRunning
	{
		get { return !string.IsNullOrEmpty(SessionState.GetString(SavedSettingsKey, string.Empty)); }
	}

	// size: "1920x1080"; filter: a regular expression over target ids, or
	// empty; extraArguments: more ScreenshotCapture arguments, space separated.
	public static string Start(string directory, string size, string filter, string extraArguments)
	{
		if (EditorApplication.isPlayingOrWillChangePlaymode)
			throw new InvalidOperationException("Leave Play mode before starting a capture.");

		string[] dimensions = size.Split('x');
		PlayModeWindow.SetCustomRenderingResolution(uint.Parse(dimensions[0]), uint.Parse(dimensions[1]), "Screenshot capture");

		string arguments = "-rs-capture\n" + directory + "\n-rs-capture-size\n" + size + "\n-rs-capture-fresh";
		if (!string.IsNullOrEmpty(filter))
			arguments += "\n-rs-capture-filter\n" + filter;
		if (!string.IsNullOrEmpty(extraArguments))
			arguments += "\n" + string.Join("\n", extraArguments.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries));
		Environment.SetEnvironmentVariable("RS_CAPTURE_ARGS", arguments);

		SwitchPlayerSettings();
		if (SessionState.GetInt(PrevAutomationKey, -1) < 0)
		{
			SessionState.SetInt(PrevAutomationKey, SessionState.GetBool(AutomationSessionStateKey, false) ? 1 : 0);
		}
		SessionState.SetBool(AutomationSessionStateKey, true);
		EditorSceneManager.OpenScene(EditorBuildSettings.scenes[0].path);
		EditorApplication.isPlaying = true;
		return "started";
	}

	private static void HandlePlayModeStateChanged(PlayModeStateChange change)
	{
		if (change == PlayModeStateChange.EnteredEditMode)
		{
			Environment.SetEnvironmentVariable("RS_CAPTURE_ARGS", null);
			RestorePlayerSettings();
		}
	}

	private static UnityEngine.Object PlayerSettingsObject()
	{
		return AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset")[0];
	}

	private static void SwitchPlayerSettings()
	{
		UnityEngine.Object playerSettings = PlayerSettingsObject();
		SessionState.SetString(SavedSettingsKey, EditorJsonUtility.ToJson(playerSettings));
		string identifier = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Standalone);
		// Apart from the capture player's too, so both can run at once.
		PlayerSettings.productName = CaptureBuild.ProductName + " (Editor)";
		PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Standalone, identifier + ".editor" + CaptureBuild.IdentifierSuffix);
	}

	private static void RestorePlayerSettings()
	{
		RestoreAutomationSessionState();
		string saved = SessionState.GetString(SavedSettingsKey, string.Empty);
		if (string.IsNullOrEmpty(saved))
			return;

		UnityEngine.Object playerSettings = PlayerSettingsObject();
		EditorJsonUtility.FromJsonOverwrite(saved, playerSettings);
		EditorUtility.SetDirty(playerSettings);
		AssetDatabase.SaveAssets();
		SessionState.EraseString(SavedSettingsKey);
	}

	private static void RestoreAutomationSessionState()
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
}
