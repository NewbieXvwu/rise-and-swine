using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using RiseAndSwine.ModLoader;

namespace RiseAndSwine.ModLoaderTests
{
	/// <summary>
	/// EditMode tests covering <see cref="ModSessionCoordinator" /> and <see cref="ModLoaderRuntime" />:
	/// player CLI flags, untouched vanilla startup, automation/force-vanilla overrides,
	/// two-phase stage 1/2 ordering, premature save read fallback, blocked sessions,
	/// crash markers, and per-mod stage-2 isolation.
	/// </summary>
	public sealed class ModSessionCoordinatorTests
	{
		private const string CurrentGameVersion = "2.3.6";
		// The running API version: the BeginStartup cases resolve against it, so a
		// fixed fixture value would disable every mod at the next API bump.
		private static readonly SemVer s_apiVersion = ModResolveOptions.CurrentApiVersion;
		private static readonly SemVer s_gameVersion = new SemVer(2, 3, 6);

		private ModLoaderTestTempDir m_temp;

		[SetUp]
		public void SetUp()
		{
			m_temp = new ModLoaderTestTempDir();
		}

		[TearDown]
		public void TearDown()
		{
			if (m_temp != null)
			{
				m_temp.Dispose();
				m_temp = null;
			}
		}

		[Test]
		public void DeterminePlayerStartModeHandlesAutomationAndVanillaFlags()
		{
			Assert.That(ModSessionCoordinator.DeterminePlayerStartMode(Array.Empty<string>()), Is.EqualTo(ModSessionStartMode.AutoFromSaveRoot));
			Assert.That(ModSessionCoordinator.DeterminePlayerStartMode(new[] { "-batchmode" }), Is.EqualTo(ModSessionStartMode.AutoFromSaveRoot));
			Assert.That(ModSessionCoordinator.DeterminePlayerStartMode(new[] { "-rs-vanilla" }), Is.EqualTo(ModSessionStartMode.ForceVanilla));
			Assert.That(ModSessionCoordinator.DeterminePlayerStartMode(new[] { "-rs-sim-port", "47610" }), Is.EqualTo(ModSessionStartMode.Automation));
			Assert.That(ModSessionCoordinator.DeterminePlayerStartMode(new[] { "-rs-sim-port=47610" }), Is.EqualTo(ModSessionStartMode.Automation));
			Assert.That(ModSessionCoordinator.DeterminePlayerStartMode(new[] { "-rs-capture" }), Is.EqualTo(ModSessionStartMode.Automation));
			Assert.That(ModSessionCoordinator.DeterminePlayerStartMode(new[] { "-rsReplaySession" }), Is.EqualTo(ModSessionStartMode.Automation));
			Assert.That(ModSessionCoordinator.DeterminePlayerStartMode(new[] { "-rs-vanilla", "-rs-capture" }), Is.EqualTo(ModSessionStartMode.Automation));
		}

		[Test]
		public void VanillaSessionWithoutActiveJsonCreatesNoDirectoriesOrFiles()
		{
			string cleanRoot = Path.Combine(m_temp.RootPath, "clean_vanilla");
			Directory.CreateDirectory(cleanRoot);
			string progressPath = Path.Combine(cleanRoot, "Progress.dat");
			byte[] originalProgress = Encoding.UTF8.GetBytes("vanilla-progress");
			File.WriteAllBytes(progressPath, originalProgress);

			using (ModLoaderRuntime.OverrideSessionForTests(null, false))
			{
				var log = new RecordingModLog();
				ModLoaderRuntime.BeginStartup(cleanRoot, ModSessionStartMode.AutoFromSaveRoot, log: log);
				ModSessionInfo session = ModLoaderRuntime.Session;

				Assert.That(session.Kind, Is.EqualTo(ModSessionKind.Vanilla));
				Assert.That(session.SaveRoot, Is.EqualTo(cleanRoot));
				Assert.That(session.SaveDirectory, Is.EqualTo(cleanRoot));
				Assert.That(session.LoadedModIds, Is.Empty);
				Assert.That(ModLoaderRuntime.IsSaveDirectorySettled, Is.True);
				Assert.That(ModLoaderRuntime.TryGetSettledSaveDirectory(out string settled), Is.True);
				Assert.That(settled, Is.EqualTo(cleanRoot));
				Assert.That(Directory.Exists(ModProfileStore.GetProfilesDirectory(cleanRoot)), Is.False);
				Assert.That(Directory.Exists(ModProfileStore.GetModsDirectory(cleanRoot)), Is.False);
				CollectionAssert.AreEqual(originalProgress, File.ReadAllBytes(progressPath));
				Assert.That(log.Errors, Is.Empty);
			}
		}

		[Test]
		public void AutomationAndForceVanillaIgnoreCorruptActiveJsonAndMods()
		{
			m_temp.WriteFile("profiles/active.json", "{invalid-json");
			m_temp.WriteModManifest("mod_a", ValidManifestJson("mod_a", "Mod A"));

			using (ModLoaderRuntime.OverrideSessionForTests(null, false))
			{
				var log = new RecordingModLog();
				ModLoaderRuntime.BeginStartup(m_temp.RootPath, ModSessionStartMode.ForceVanilla, log: log);
				Assert.That(ModLoaderRuntime.Session.Kind, Is.EqualTo(ModSessionKind.Vanilla));
				Assert.That(ModLoaderRuntime.Session.SaveDirectory, Is.EqualTo(m_temp.RootPath));
				Assert.That(ModLoaderRuntime.Session.LoadedModIds, Is.Empty);
				Assert.That(Directory.Exists(ModProfileStore.GetBlockedDirectory(m_temp.RootPath)), Is.False);
				Assert.That(log.Errors, Is.Empty);

				ModLoaderRuntime.BeginStartup(m_temp.RootPath, ModSessionStartMode.Automation, log: log);
				Assert.That(ModLoaderRuntime.Session.Kind, Is.EqualTo(ModSessionKind.Automation));
				Assert.That(ModLoaderRuntime.Session.SaveDirectory, Is.EqualTo(m_temp.RootPath));
				Assert.That(ModLoaderRuntime.Session.LoadedModIds, Is.Empty);
				Assert.That(Directory.Exists(ModProfileStore.GetBlockedDirectory(m_temp.RootPath)), Is.False);
				Assert.That(log.Errors, Is.Empty);
			}
		}

		[Test]
		public void TwoPhaseLoadEnforcesStageOrderCrashMarkerAndPrematureFallback()
		{
			m_temp.WriteModManifest("mod_a", ValidManifestJson("mod_a", "Mod A"));
			m_temp.WriteModManifest("mod_b", ValidManifestJson("mod_b", "Mod B"));
			Assert.That(
				ModProfileStore.CreateProfile(
					m_temp.RootPath,
					"alpha",
					ModProfileCreationMode.Blank,
					null,
					new[] { "mod_a", "mod_b" }).IsSuccess,
				Is.True);
			Assert.That(ModProfileStore.SetActiveProfile(m_temp.RootPath, "alpha").IsSuccess, Is.True);

			string profileDir = ModProfileStore.GetProfileDirectory(m_temp.RootPath, "alpha");
			string markerPath = Path.Combine(profileDir, ModProfileStore.CrashMarkerFileName);
			string blockedDir = ModProfileStore.GetBlockedDirectory(m_temp.RootPath);

			var handler = new RecordingStageHandler((context, mod) =>
			{
				Assert.That(ModLoaderRuntime.IsSaveDirectorySettled, Is.False);
				Assert.That(ModLoaderRuntime.TryGetSettledSaveDirectory(out _), Is.False);
				Assert.That(File.Exists(markerPath), Is.False);
				Assert.That(ModLoaderRuntime.GetPrematureReadFallbackDirectory(context.SaveRoot), Is.EqualTo(blockedDir));
			}, (context, mod) =>
			{
				Assert.That(ModLoaderRuntime.IsSaveDirectorySettled, Is.True);
				Assert.That(ModLoaderRuntime.TryGetSettledSaveDirectory(out string settled), Is.True);
				Assert.That(settled, Is.EqualTo(profileDir));
				Assert.That(File.Exists(markerPath), Is.True);
			});

			using (ModLoaderRuntime.OverrideSessionForTests(null, false))
			{
				var log = new RecordingModLog();
				ModLoaderRuntime.BeginStartup(m_temp.RootPath, ModSessionStartMode.AutoFromSaveRoot, handler, log);
				ModSessionInfo runtimeSession = ModLoaderRuntime.Session;

				Assert.That(runtimeSession.Kind, Is.EqualTo(ModSessionKind.Profile), runtimeSession.BlockMessage);
				Assert.That(runtimeSession.ProfileName, Is.EqualTo("alpha"));
				Assert.That(runtimeSession.SaveDirectory, Is.EqualTo(profileDir));
				CollectionAssert.AreEqual(new[] { "mod_a", "mod_b" }, runtimeSession.LoadedModIds);
				Assert.That(handler.Events.ToArray(), Is.EqualTo(new[]
				{
					"stage1:mod_a",
					"stage1:mod_b",
					"stage2:mod_a",
					"stage2:mod_b",
				}));
				Assert.That(File.Exists(markerPath), Is.True);
				Assert.That(log.Errors, Is.Empty);

				ModLoaderRuntime.MarkMainMenuReached();
				Assert.That(File.Exists(markerPath), Is.False);
			}
		}

		[Test]
		public void StageHandlerFactoryRunsOnlyInAProfileSession()
		{
			int created = 0;
			Func<IModSessionStageHandler> factory = () =>
			{
				created++;
				return new RecordingStageHandler(null, null);
			};
			using (ModLoaderRuntime.OverrideSessionForTests(null, false))
			{
				// No active.json, forced vanilla, automation: the factory is never called.
				ModLoaderRuntime.BeginStartup(m_temp.RootPath, ModSessionStartMode.AutoFromSaveRoot, factory);
				Assert.That(ModLoaderRuntime.Session.Kind, Is.EqualTo(ModSessionKind.Vanilla));
				ModLoaderRuntime.BeginStartup(m_temp.RootPath, ModSessionStartMode.ForceVanilla, factory);
				ModLoaderRuntime.BeginStartup(m_temp.RootPath, ModSessionStartMode.Automation, factory);
				Assert.That(created, Is.EqualTo(0));

				m_temp.WriteModManifest("mod_a", ValidManifestJson("mod_a", "Mod A"));
				Assert.That(ModProfileStore.CreateProfile(m_temp.RootPath, "alpha", ModProfileCreationMode.Blank, null, new[] { "mod_a" }).IsSuccess, Is.True);
				Assert.That(ModProfileStore.SetActiveProfile(m_temp.RootPath, "alpha").IsSuccess, Is.True);
				ModLoaderRuntime.BeginStartup(m_temp.RootPath, ModSessionStartMode.AutoFromSaveRoot, factory);
				Assert.That(ModLoaderRuntime.Session.Kind, Is.EqualTo(ModSessionKind.Profile), ModLoaderRuntime.Session.BlockMessage);
				Assert.That(created, Is.EqualTo(1));
			}
		}

		[Test]
		public void StageOneFailureBlocksBeforeTouchingProfileAndClearsBlockedScratch()
		{
			m_temp.WriteModManifest("mod_a", ValidManifestJson("mod_a", "Mod A"));
			Assert.That(
				ModProfileStore.CreateProfile(
					m_temp.RootPath,
					"alpha",
					ModProfileCreationMode.Blank,
					null,
					new[] { "mod_a" }).IsSuccess,
				Is.True);
			Assert.That(ModProfileStore.SetActiveProfile(m_temp.RootPath, "alpha").IsSuccess, Is.True);

			string profileDir = ModProfileStore.GetProfileDirectory(m_temp.RootPath, "alpha");
			string profileSavePath = Path.Combine(profileDir, "Progress.dat");
			byte[] profileBytes = Encoding.UTF8.GetBytes("profile-untouched");
			File.WriteAllBytes(profileSavePath, profileBytes);

			string blockedDir = ModProfileStore.GetBlockedDirectory(m_temp.RootPath);
			Directory.CreateDirectory(blockedDir);
			File.WriteAllText(Path.Combine(blockedDir, "stale.txt"), "stale");

			var handler = new RecordingStageHandler(
				(context, mod) => throw new InvalidOperationException("simulated stage1 failure"),
				(_, _) => Assert.Fail("Stage 2 must not run after Stage 1 failure."));

			using (ModLoaderRuntime.OverrideSessionForTests(null, false))
			{
				var log = new RecordingModLog();
				ModLoaderRuntime.BeginStartup(m_temp.RootPath, ModSessionStartMode.AutoFromSaveRoot, handler, log);
				ModSessionInfo session = ModLoaderRuntime.Session;

				Assert.That(session.Kind, Is.EqualTo(ModSessionKind.Blocked));
				Assert.That(session.BlockReason, Is.EqualTo(ModSessionBlockReason.StageOneValidationFailed), session.BlockMessage);
				Assert.That(session.SaveDirectory, Is.EqualTo(blockedDir));
				Assert.That(session.LoadedModIds, Is.Empty);
				Assert.That(File.Exists(Path.Combine(profileDir, ModProfileStore.CrashMarkerFileName)), Is.False);
				CollectionAssert.AreEqual(profileBytes, File.ReadAllBytes(profileSavePath));
				Assert.That(File.Exists(Path.Combine(blockedDir, "stale.txt")), Is.False);
				Assert.That(log.Errors.Count, Is.EqualTo(1));
			}
		}

		[Test]
		public void CrashMarkerCorruptActiveJsonAndMissingEnabledModAllBlock()
		{
			string vanillaPath = Path.Combine(m_temp.RootPath, "Progress.dat");
			byte[] vanillaBytes = Encoding.UTF8.GetBytes("vanilla-keep");
			File.WriteAllBytes(vanillaPath, vanillaBytes);

			Assert.That(ModProfileStore.CreateProfile(m_temp.RootPath, "alpha", ModProfileCreationMode.Blank, null).IsSuccess, Is.True);
			Assert.That(ModProfileStore.SetActiveProfile(m_temp.RootPath, "alpha").IsSuccess, Is.True);

			string profileDir = ModProfileStore.GetProfileDirectory(m_temp.RootPath, "alpha");
			string blockedDir = ModProfileStore.GetBlockedDirectory(m_temp.RootPath);

			using (ModLoaderRuntime.OverrideSessionForTests(null, false))
			{
				var log = new RecordingModLog();
				ModLoaderRuntime.BeginStartup(m_temp.RootPath, ModSessionStartMode.AutoFromSaveRoot, log: log);
				Assert.That(ModLoaderRuntime.Session.Kind, Is.EqualTo(ModSessionKind.Profile));
				Assert.That(File.Exists(Path.Combine(profileDir, ModProfileStore.CrashMarkerFileName)), Is.True);

				// Reboot without clearing loading.marker simulates a crash during load.
				ModLoaderRuntime.BeginStartup(m_temp.RootPath, ModSessionStartMode.AutoFromSaveRoot, log: log);
				Assert.That(ModLoaderRuntime.Session.Kind, Is.EqualTo(ModSessionKind.Blocked));
				Assert.That(ModLoaderRuntime.Session.HadCrashMarker, Is.True);
				Assert.That(ModLoaderRuntime.Session.BlockReason, Is.EqualTo(ModSessionBlockReason.CrashMarkerPresent));
				Assert.That(ModLoaderRuntime.Session.SaveDirectory, Is.EqualTo(blockedDir));
				Assert.That(ModLoaderRuntime.Session.LoadedModIds, Is.Empty);

				// Clear crash marker and check invalid active.json blocks too.
				Assert.That(ModProfileStore.TryClearCrashMarker(profileDir, out _), Is.True);
				m_temp.WriteFile("profiles/active.json", "{\"format\":99,\"profile\":\"alpha\"}\n");
				ModLoaderRuntime.BeginStartup(m_temp.RootPath, ModSessionStartMode.AutoFromSaveRoot, log: log);
				Assert.That(ModLoaderRuntime.Session.Kind, Is.EqualTo(ModSessionKind.Blocked));
				Assert.That(ModLoaderRuntime.Session.BlockReason, Is.EqualTo(ModSessionBlockReason.ActiveProfileFormatTooNew));
				Assert.That(ModLoaderRuntime.Session.SaveDirectory, Is.EqualTo(blockedDir));

				// Valid active.json pointing to missing profile blocks.
				m_temp.WriteFile("profiles/active.json", "{\"format\":1,\"profile\":\"missing\"}\n");
				ModLoaderRuntime.BeginStartup(m_temp.RootPath, ModSessionStartMode.AutoFromSaveRoot, log: log);
				Assert.That(ModLoaderRuntime.Session.Kind, Is.EqualTo(ModSessionKind.Blocked));
				Assert.That(ModLoaderRuntime.Session.BlockReason, Is.EqualTo(ModSessionBlockReason.ProfileNotFound));

				// Enabled missing mod blocks into .blocked/.
				Assert.That(
					ModProfileStore.CreateProfile(
						m_temp.RootPath,
						"needs_mod",
						ModProfileCreationMode.Blank,
						null,
						new[] { "mod.missing" }).IsSuccess,
					Is.True);
				Assert.That(ModProfileStore.SetActiveProfile(m_temp.RootPath, "needs_mod").IsSuccess, Is.True);
				ModLoaderRuntime.BeginStartup(m_temp.RootPath, ModSessionStartMode.AutoFromSaveRoot, log: log);
				Assert.That(ModLoaderRuntime.Session.Kind, Is.EqualTo(ModSessionKind.Blocked));
				Assert.That(ModLoaderRuntime.Session.BlockReason, Is.EqualTo(ModSessionBlockReason.EnabledModInvalidOrDisabled));
			}

			CollectionAssert.AreEqual(vanillaBytes, File.ReadAllBytes(vanillaPath));
		}

		[Test]
		public void StageTwoPublishFailureIsolatesFailingModWithoutAbortingSession()
		{
			m_temp.WriteModManifest("mod_a", ValidManifestJson("mod_a", "Mod A"));
			m_temp.WriteModManifest("mod_b", ValidManifestJson("mod_b", "Mod B"));
			m_temp.WriteModManifest("mod_c", ValidManifestJson("mod_c", "Mod C"));
			Assert.That(
				ModProfileStore.CreateProfile(
					m_temp.RootPath,
					"alpha",
					ModProfileCreationMode.Blank,
					null,
					new[] { "mod_a", "mod_b", "mod_c" }).IsSuccess,
				Is.True);
			Assert.That(ModProfileStore.SetActiveProfile(m_temp.RootPath, "alpha").IsSuccess, Is.True);

			var handler = new RecordingStageHandler(null, (_, mod) =>
			{
				if (mod.Id == "mod_b")
				{
					throw new InvalidOperationException("stage2 boom");
				}
			});

			using (ModLoaderRuntime.OverrideSessionForTests(null, false))
			{
				var log = new RecordingModLog();
				ModSessionInfo session = ModSessionCoordinator.StartSession(
					m_temp.RootPath,
					ModSessionStartMode.AutoFromSaveRoot,
					handler,
					log,
					s_apiVersion,
					s_gameVersion,
					"osx",
					false);

				Assert.That(session.Kind, Is.EqualTo(ModSessionKind.Profile), session.BlockMessage);
				CollectionAssert.AreEqual(new[] { "mod_a", "mod_c" }, session.LoadedModIds);
				Assert.That(log.Errors.Count, Is.EqualTo(1));
				Assert.That(log.Errors[0].ModId, Is.EqualTo("mod_b"));
			}
		}

		[Test]
		public void StartupExceptionForcesBlockedSessionWithRecoveryHint()
		{
			string vanillaPath = m_temp.WriteFile("Progress.dat", "vanilla");
			byte[] vanillaBytes = File.ReadAllBytes(vanillaPath);
			string blockedDir = ModProfileStore.GetBlockedDirectory(m_temp.RootPath);

			using (ModLoaderRuntime.OverrideSessionForTests(null, false))
			{
				var log = new RecordingModLog();
				ModSessionInfo coordinatorBlocked = ModSessionCoordinator.StartSession(
					m_temp.RootPath,
					ModSessionStartMode.ForceVanilla,
					null,
					log,
					s_apiVersion,
					s_gameVersion,
					"osx",
					false,
					directory =>
					{
						if (directory == m_temp.RootPath)
						{
							throw new IOException("simulated settle failure");
						}
					});

				Assert.That(coordinatorBlocked.Kind, Is.EqualTo(ModSessionKind.Blocked));
				Assert.That(coordinatorBlocked.IsBlocked, Is.True);
				Assert.That(coordinatorBlocked.IsVanilla, Is.False);
				Assert.That(coordinatorBlocked.BlockReason, Is.EqualTo(ModSessionBlockReason.StartupFailed));
				Assert.That(coordinatorBlocked.SaveDirectory, Is.EqualTo(blockedDir));
				Assert.That(coordinatorBlocked.LoadedModIds, Is.Empty);
				Assert.That(coordinatorBlocked.BlockMessage, Does.Contain(ModProfileStore.ActiveProfileFileName));
				Assert.That(log.Errors, Is.Not.Empty);

				var beginStartupLog = new RecordingModLog();
				ModLoaderRuntime.BeginStartup(
					m_temp.RootPath,
					ModSessionStartMode.AutoFromSaveRoot,
					null,
					beginStartupLog,
					() => throw new IOException("simulated startup failure"));

				ModSessionInfo runtimeBlocked = ModLoaderRuntime.Session;
				Assert.That(ModLoaderRuntime.IsSaveDirectorySettled, Is.True);
				Assert.That(ModLoaderRuntime.TryGetSettledSaveDirectory(out string settledDir), Is.True);
				Assert.That(settledDir, Is.EqualTo(blockedDir));
				Assert.That(runtimeBlocked.Kind, Is.EqualTo(ModSessionKind.Blocked));
				Assert.That(runtimeBlocked.IsBlocked, Is.True);
				Assert.That(runtimeBlocked.IsVanilla, Is.False);
				Assert.That(runtimeBlocked.BlockReason, Is.EqualTo(ModSessionBlockReason.StartupFailed));
				Assert.That(runtimeBlocked.SaveDirectory, Is.EqualTo(blockedDir));
				Assert.That(runtimeBlocked.LoadedModIds, Is.Empty);
				Assert.That(runtimeBlocked.BlockMessage, Does.Contain(ModProfileStore.ActiveProfileFileName));
				Assert.That(beginStartupLog.Errors, Is.Not.Empty);
			}

			CollectionAssert.AreEqual(vanillaBytes, File.ReadAllBytes(vanillaPath));
		}

		private static string ValidManifestJson(string id, string name)
		{
			return "{\"format\":1,\"id\":\"" + id + "\",\"name\":\"" + name + "\",\"version\":\"1.0.0\","
				+ "\"gameVersion\":\"=" + CurrentGameVersion + "\",\"api\":\"^" + s_apiVersion + "\"}\n";
		}

		private sealed class RecordingStageHandler : IModSessionStageHandler
		{
			private readonly Action<ModSessionStageContext, ResolvedMod> m_stageOne;
			private readonly Action<ModSessionStageContext, ResolvedMod> m_stageTwo;

			public RecordingStageHandler(
				Action<ModSessionStageContext, ResolvedMod> stageOne,
				Action<ModSessionStageContext, ResolvedMod> stageTwo)
			{
				m_stageOne = stageOne;
				m_stageTwo = stageTwo;
			}

			public List<string> Events { get; } = new List<string>();

			public bool ValidateStageOne(ModSessionStageContext context, ResolvedMod mod, out string failureReason)
			{
				Events.Add("stage1:" + mod.Id);
				m_stageOne?.Invoke(context, mod);
				failureReason = null;
				return true;
			}

			public void PublishStageTwo(ModSessionStageContext context, ResolvedMod mod)
			{
				Events.Add("stage2:" + mod.Id);
				m_stageTwo?.Invoke(context, mod);
			}
		}
	}
}
