using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using RiseAndSwine.ModLoader;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.TestTools;

namespace RiseAndSwine.ModLoader.EditorTests
{
	/// <summary>
	/// <c>EnterPlayMode</c> tests for data mod localization (I5 L4): the <c>slice</c> mod,
	/// built from the repository's mod workspace into a temporary save root, adds a key and
	/// overrides a vanilla text in a profile session; the same root without
	/// <c>active.json</c> shows only vanilla text; and a mod with a bad table blocks the
	/// session in stage 1.
	/// </summary>
	public sealed class ModLocalizationPlayTests
	{
		private const string SessionBackupPrefix = "RiseAndSwine.ModLoaderTests.LocalizationSessionBackup";
		private const string TempRootStateKey = "RiseAndSwine.ModLoaderTests.LocalizationTempRoot";
		private const string SupportTypeName = "RiseAndSwine.TestSupport.ModLoaderTestSupport, Assembly-CSharp";
		private const string BuilderTypeName = "RiseAndSwine.EditorTools.ModWorkspaceBuilder, Assembly-CSharp-Editor";
		private const string SliceId = "slice";
		private const string ProfileName = "slicetest";
		private const string NewKey = "slice:greeting";
		private const string OverriddenKey = "MI_LOADING";
		// The slice workspace's en-EN texts (Assets/Mods/slice/localization/en-EN.json).
		private const string SliceGreeting = "Hello from the slice mod.";
		private const string SliceLoading = "Loading the slice...";
		// The slice workspace's fr-FR text (Assets/Mods/slice/localization/fr-FR.json).
		private const string SliceGreetingFrench = "Bonjour du mod slice.";
		// The vanilla texts of MI_LOADING (Resources/localization/localization_data.bytes).
		private const string VanillaLoading = "Loading...";
		private const string VanillaLoadingFrench = "Chargement en cours\u2026";

		[UnityTearDown]
		public IEnumerator EnsureExitedPlayMode()
		{
			if (EditorApplication.isPlaying)
			{
				yield return new ExitPlayMode();
			}
			Cleanup();
		}

		[TearDown]
		public void TearDown()
		{
			if (!EditorApplication.isPlaying)
			{
				Cleanup();
			}
		}

		[UnityTest]
		public IEnumerator SliceTextsShowInItsProfileAndVanillaTextsOutsideIt()
		{
			string tempRoot = CreateTempRoot();
			string modDir = BuildSliceInto(ModProfileStore.GetModsDirectory(tempRoot));
			Assert.That(File.Exists(Path.Combine(modDir, ModLocalizationLoader.FolderName, "en-EN.json")), Is.True);
			Assert.That(File.Exists(Path.Combine(modDir, ModLocalizationLoader.FolderName, "fr-FR.json")), Is.True);
			Assert.That(ModProfileStore.CreateProfile(tempRoot, ProfileName, ModProfileCreationMode.Blank, "slice-install-id", new[] { SliceId }).IsSuccess, Is.True);
			Assert.That(ModProfileStore.SetActiveProfile(tempRoot, ProfileName).IsSuccess, Is.True);
			ConfigureSession(tempRoot);

			EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
			yield return new EnterPlayMode();

			ModSessionInfo session = ModLoaderRuntime.Session;
			Assert.That(session.Kind, Is.EqualTo(ModSessionKind.Profile), session.BlockMessage);
			Assert.That(session.LoadedModIds, Is.EqualTo(new[] { SliceId }));
			Assert.That(Resolve(NewKey, "en-EN"), Is.EqualTo(SliceGreeting));
			Assert.That(Resolve(OverriddenKey, "en-EN"), Is.EqualTo(SliceLoading));
			// French: the new key has French text; the override is English-only, so the
			// vanilla French text stays; German falls back to the mod's English text.
			Assert.That(ResolveIn(NewKey, "fr-FR"), Is.EqualTo(SliceGreetingFrench));
			Assert.That(ResolveIn(OverriddenKey, "fr-FR"), Is.EqualTo(VanillaLoadingFrench));
			Assert.That(ResolveIn(NewKey, "de-DE"), Is.EqualTo(SliceGreeting));
			yield return new ExitPlayMode();

			string activeRoot = SessionState.GetString(TempRootStateKey, string.Empty);
			Assert.That(ModProfileStore.ClearActiveProfile(activeRoot).IsSuccess, Is.True);
			EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
			yield return new EnterPlayMode();

			Assert.That(ModLoaderRuntime.Session.Kind, Is.EqualTo(ModSessionKind.Vanilla));
			Assert.That(Resolve(NewKey, "en-EN"), Is.EqualTo(NewKey));
			Assert.That(Resolve(OverriddenKey, "en-EN"), Is.EqualTo(VanillaLoading));
			Assert.That(ResolveIn(NewKey, "fr-FR"), Is.EqualTo(NewKey));
			Assert.That(ResolveIn(OverriddenKey, "fr-FR"), Is.EqualTo(VanillaLoadingFrench));
			yield return new ExitPlayMode();
		}

		[UnityTest]
		public IEnumerator InvalidTableBlocksTheSessionInStageOne()
		{
			string tempRoot = CreateTempRoot();
			string modDir = BuildSliceInto(ModProfileStore.GetModsDirectory(tempRoot));
			File.WriteAllText(Path.Combine(modDir, ModLocalizationLoader.FolderName, "en-EN.json"), "{\"NOT_A_VANILLA_KEY\": \"x\"}");
			Assert.That(ModProfileStore.CreateProfile(tempRoot, ProfileName, ModProfileCreationMode.Blank, "slice-install-id", new[] { SliceId }).IsSuccess, Is.True);
			Assert.That(ModProfileStore.SetActiveProfile(tempRoot, ProfileName).IsSuccess, Is.True);
			ConfigureSession(tempRoot);

			bool previousIgnore = LogAssert.ignoreFailingMessages;
			LogAssert.ignoreFailingMessages = true;
			try
			{
				EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
				yield return new EnterPlayMode();

				ModSessionInfo session = ModLoaderRuntime.Session;
				Assert.That(session.Kind, Is.EqualTo(ModSessionKind.Blocked));
				Assert.That(session.BlockReason, Is.EqualTo(ModSessionBlockReason.StageOneValidationFailed));
				Assert.That(session.BlockMessage, Does.Contain("NOT_A_VANILLA_KEY"));
				Assert.That(session.LoadedModIds, Is.Empty);
				Assert.That(Resolve(OverriddenKey, "en-EN"), Is.EqualTo(VanillaLoading));
				string activeRoot = SessionState.GetString(TempRootStateKey, string.Empty);
				Assert.That(File.Exists(Path.Combine(ModProfileStore.GetProfileDirectory(activeRoot, ProfileName), ModProfileStore.CrashMarkerFileName)), Is.False);
				yield return new ExitPlayMode();
			}
			finally
			{
				LogAssert.ignoreFailingMessages = previousIgnore;
			}
		}

		private static string Resolve(string textId, string localeName)
		{
			Type support = Type.GetType(SupportTypeName, throwOnError: true);
			return (string)support.GetMethod("ResolveLocalizedText").Invoke(null, new object[] { textId, localeName });
		}

		private static string ResolveIn(string textId, string localeId)
		{
			Type support = Type.GetType(SupportTypeName, throwOnError: true);
			return (string)support.GetMethod("ResolveLocalizedTextIn").Invoke(null, new object[] { textId, localeId });
		}

		private static string BuildSliceInto(string modsDirectory)
		{
			Type builder = Type.GetType(BuilderTypeName, throwOnError: true);
			string modDir = (string)builder.GetMethod("Build").Invoke(null, new object[] { SliceId, modsDirectory });
			TargetTheCurrentApi(modDir);
			return modDir;
		}

		// These tests are about localization, not API compatibility: the built copy asks
		// for the running API, so a breaking ModdingApi.Version bump that leaves the
		// workspace manifest behind does not fail them (the resolver tests cover the range).
		private static void TargetTheCurrentApi(string modDir)
		{
			string path = Path.Combine(modDir, ModManifest.ManifestFileName);
			ModManifestParseResult parsed = ModManifestParser.ParseFile(path, SliceId);
			Assert.That(parsed.IsSuccess, Is.True, parsed.ErrorMessage);
			string declared = "\"" + parsed.Manifest.Api.Raw + "\"";
			string json = File.ReadAllText(path);
			int at = json.IndexOf(declared, StringComparison.Ordinal);
			Assert.That(at, Is.GreaterThanOrEqualTo(0).And.EqualTo(json.LastIndexOf(declared, StringComparison.Ordinal)), "The slice manifest's API range must appear exactly once.");
			File.WriteAllText(path, json.Substring(0, at) + "\"^" + ModResolveOptions.CurrentApiVersion + "\"" + json.Substring(at + declared.Length));
		}

		private static string CreateTempRoot()
		{
			ModEditorAutomationSession.SaveSessionKeys(SessionBackupPrefix);
			string path = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "rs-modloader-l4-play-" + Guid.NewGuid().ToString("N")));
			Directory.CreateDirectory(path);
			SessionState.SetString(TempRootStateKey, path);
			return path;
		}

		private static void ConfigureSession(string rootPath)
		{
			SessionState.SetString(ModEditorAutomationSession.RootSessionStateKey, rootPath);
			SessionState.SetBool(ModEditorAutomationSession.AutomationSessionStateKey, false);
		}

		private static void Cleanup()
		{
			ModEditorAutomationSession.RestoreSessionKeys(SessionBackupPrefix);
			string tempRoot = SessionState.GetString(TempRootStateKey, string.Empty);
			SessionState.EraseString(TempRootStateKey);
			if (!string.IsNullOrEmpty(tempRoot) && Directory.Exists(tempRoot))
			{
				Directory.Delete(tempRoot, recursive: true);
			}
		}
	}
}
