using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using RiseAndSwine.ModLoader;

namespace RiseAndSwine.ModLoaderTests
{
	/// <summary>
	/// EditMode tests for <see cref="ModsPage" />: what the Mods page reads for each session
	/// kind and installed mod, and that every change it makes edits only <c>profiles/</c>
	/// and is reported as needing a restart.
	/// </summary>
	public sealed class ModsPageTests
	{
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
		public void VanillaPageWithoutModsCreatesNothing()
		{
			Directory.Delete(m_temp.ModsPath);

			ModsPageModel model = ModsPage.Read(Session(ModSessionKind.Vanilla), codeModsSupported: false, new RecordingModLog());

			Assert.That(model.Mods, Is.Empty);
			Assert.That(model.Profile, Is.Null);
			Assert.That(model.ProfileName, Is.EqualTo(ModsPage.DefaultProfileName));
			Assert.That(model.ModsOnAtNextStart, Is.False);
			Assert.That(model.RestartNeeded, Is.False);
			Assert.That(Directory.Exists(m_temp.ModsPath), Is.False);
			Assert.That(Directory.Exists(ModProfileStore.GetProfilesDirectory(m_temp.RootPath)), Is.False);
		}

		[Test]
		public void AutomationSessionHasNoPage()
		{
			Assert.That(ModsPage.Read(Session(ModSessionKind.Automation), false), Is.Null);
		}

		[Test]
		public void PageListsDataCodeAndBrokenModsSortedById()
		{
			m_temp.WriteModManifest("gamma", "{\"format\":1,\"id\":\"gamma\"}");
			string codeDir = m_temp.WriteModManifest("beta", Manifest("beta", "Beta"));
			File.WriteAllBytes(Path.Combine(codeDir, "Beta.dll"), new byte[] { 0 });
			m_temp.WriteModManifest("alpha", Manifest("alpha", "Alpha"));

			ModsPageModel model = ModsPage.Read(Session(ModSessionKind.Vanilla), codeModsSupported: false, new RecordingModLog());

			var ids = new List<string>();
			foreach (ModsPageEntry mod in model.Mods)
			{
				ids.Add(mod.Id);
			}
			Assert.That(ids, Is.EqualTo(new[] { "alpha", "beta", "gamma" }));
			Assert.That(model.Mods[0].Id, Is.EqualTo("alpha"));
			Assert.That(model.Mods[0].Name, Is.EqualTo("Alpha"));
			Assert.That(model.Mods[0].Version, Is.EqualTo("1.0.0"));
			Assert.That(model.Mods[0].IsCodeMod, Is.False);
			Assert.That(model.Mods[0].State, Is.EqualTo(ModEntryState.Off));
			Assert.That(model.Mods[1].Id, Is.EqualTo("beta"));
			Assert.That(model.Mods[1].IsCodeMod, Is.True);
			Assert.That(model.Mods[1].State, Is.EqualTo(ModEntryState.CodeNotSupported));
			Assert.That(model.Mods[2].Id, Is.EqualTo("gamma"));
			Assert.That(model.Mods[2].State, Is.EqualTo(ModEntryState.Broken));
			Assert.That(model.Mods[2].Reason, Is.Not.Null.And.Not.Empty);
		}

		[Test]
		public void TurningModsOnCreatesTheProfileAndNeedsARestart()
		{
			m_temp.WriteModManifest("alpha", Manifest("alpha", "Alpha"));

			ModProfileOperationResult on = ModsPage.TurnModsOn(m_temp.RootPath, ModsPage.DefaultProfileName, ModProfileCreationMode.Blank, "vanilla-id");
			Assert.That(on.IsSuccess, Is.True, on.ErrorMessage);
			ModsPageModel model = ModsPage.Read(Session(ModSessionKind.Vanilla), false, new RecordingModLog());
			Assert.That(model.ModsOnAtNextStart, Is.True);
			Assert.That(model.Profile, Is.Not.Null);
			Assert.That(model.Profile.CreationMode, Is.EqualTo(ModProfileCreationMode.Blank));
			Assert.That(model.RestartNeeded, Is.True);

			Assert.That(ModsPage.SetModEnabled(m_temp.RootPath, ModsPage.DefaultProfileName, "alpha", true).IsSuccess, Is.True);
			model = ModsPage.Read(Session(ModSessionKind.Vanilla), false, new RecordingModLog());
			Assert.That(model.Mods[0].IsEnabled, Is.True);
			Assert.That(model.Mods[0].State, Is.EqualTo(ModEntryState.On));

			// Turning mods on again keeps the existing profile and its mods.
			Assert.That(ModsPage.TurnModsOn(m_temp.RootPath, ModsPage.DefaultProfileName, ModProfileCreationMode.CopyFromVanilla, "vanilla-id").IsSuccess, Is.True);
			Assert.That(ModProfileStore.ReadProfile(m_temp.RootPath, ModsPage.DefaultProfileName).Profile.EnabledMods, Is.EqualTo(new[] { "alpha" }));
		}

		[Test]
		public void ProfileSessionNeedsARestartOnlyWhenTheNextStartDiffers()
		{
			m_temp.WriteModManifest("alpha", Manifest("alpha", "Alpha"));
			m_temp.WriteModManifest("delta", Manifest("delta", "Delta"));
			Assert.That(ModProfileStore.CreateProfile(m_temp.RootPath, "modded", ModProfileCreationMode.Blank, null, new[] { "alpha" }).IsSuccess, Is.True);
			Assert.That(ModProfileStore.SetActiveProfile(m_temp.RootPath, "modded").IsSuccess, Is.True);
			ModSessionInfo running = Session(ModSessionKind.Profile, "modded", new[] { "alpha" });

			Assert.That(ModsPage.Read(running, false, new RecordingModLog()).RestartNeeded, Is.False);

			Assert.That(ModsPage.SetModEnabled(m_temp.RootPath, "modded", "delta", true).IsSuccess, Is.True);
			Assert.That(ModsPage.Read(running, false, new RecordingModLog()).RestartNeeded, Is.True);

			Assert.That(ModsPage.SetModEnabled(m_temp.RootPath, "modded", "delta", false).IsSuccess, Is.True);
			Assert.That(ModsPage.Read(running, false, new RecordingModLog()).RestartNeeded, Is.False);

			Assert.That(ModsPage.TurnModsOff(m_temp.RootPath).IsSuccess, Is.True);
			ModsPageModel off = ModsPage.Read(running, false, new RecordingModLog());
			Assert.That(off.ModsOnAtNextStart, Is.False);
			Assert.That(off.RestartNeeded, Is.True);
			// The profile and its saves stay.
			Assert.That(Directory.Exists(ModProfileStore.GetProfileDirectory(m_temp.RootPath, "modded")), Is.True);
		}

		[Test]
		public void BlockedSessionAlwaysNeedsARestartAndTryAgainClearsTheMarker()
		{
			Assert.That(ModProfileStore.CreateProfile(m_temp.RootPath, "modded", ModProfileCreationMode.Blank, null).IsSuccess, Is.True);
			Assert.That(ModProfileStore.SetActiveProfile(m_temp.RootPath, "modded").IsSuccess, Is.True);
			string profileDir = ModProfileStore.GetProfileDirectory(m_temp.RootPath, "modded");
			Assert.That(ModProfileStore.TryWriteCrashMarker(profileDir, out string markerError), Is.True, markerError);

			ModsPageModel model = ModsPage.Read(Session(ModSessionKind.Blocked, "modded"), false, new RecordingModLog());
			Assert.That(model.RestartNeeded, Is.True);
			Assert.That(model.Profile, Is.Not.Null);

			Assert.That(ModsPage.TryAgain(m_temp.RootPath, "modded", out string error), Is.True, error);
			Assert.That(File.Exists(Path.Combine(profileDir, ModProfileStore.CrashMarkerFileName)), Is.False);
		}

		[Test]
		public void TurningModsBackOnClearsAnOldCrashMarker()
		{
			Assert.That(ModProfileStore.CreateProfile(m_temp.RootPath, "modded", ModProfileCreationMode.Blank, null).IsSuccess, Is.True);
			string profileDir = ModProfileStore.GetProfileDirectory(m_temp.RootPath, "modded");
			Assert.That(ModProfileStore.TryWriteCrashMarker(profileDir, out string markerError), Is.True, markerError);

			// "Turn mods off" on the blocked page, then mods turned on again later.
			Assert.That(ModsPage.TurnModsOff(m_temp.RootPath).IsSuccess, Is.True);
			Assert.That(File.Exists(Path.Combine(profileDir, ModProfileStore.CrashMarkerFileName)), Is.True);
			ModProfileOperationResult on = ModsPage.TurnModsOn(m_temp.RootPath, "modded", ModProfileCreationMode.Blank, null);

			Assert.That(on.IsSuccess, Is.True, on.ErrorMessage);
			Assert.That(File.Exists(Path.Combine(profileDir, ModProfileStore.CrashMarkerFileName)), Is.False);
			Assert.That(ModProfileStore.ReadActiveProfile(m_temp.RootPath).Exists, Is.True);
		}

		[Test]
		public void SetEnabledModsSortsDropsDuplicatesAndRejectsBadIds()
		{
			Assert.That(ModProfileStore.CreateProfile(m_temp.RootPath, "modded", ModProfileCreationMode.Blank, "keep-me").IsSuccess, Is.True);

			Assert.That(ModProfileStore.SetEnabledMods(m_temp.RootPath, "modded", new[] { "zeta", "alpha", "zeta" }).IsSuccess, Is.True);
			ModProfileConfig profile = ModProfileStore.ReadProfile(m_temp.RootPath, "modded").Profile;
			Assert.That(profile.EnabledMods, Is.EqualTo(new[] { "alpha", "zeta" }));
			Assert.That(profile.CreationMode, Is.EqualTo(ModProfileCreationMode.Blank));
			Assert.That(profile.InstallId, Is.Not.Null.And.Not.Empty);

			ModProfileOperationResult bad = ModProfileStore.SetEnabledMods(m_temp.RootPath, "modded", new[] { "Not Valid" });
			Assert.That(bad.IsSuccess, Is.False);
			Assert.That(ModProfileStore.ReadProfile(m_temp.RootPath, "modded").Profile.EnabledMods, Is.EqualTo(new[] { "alpha", "zeta" }));
			Assert.That(ModProfileStore.SetEnabledMods(m_temp.RootPath, "missing", new[] { "alpha" }).IsSuccess, Is.False);
		}

		private ModSessionInfo Session(ModSessionKind kind, string profileName = null, IReadOnlyList<string> loaded = null)
		{
			return new ModSessionInfo(
				kind,
				m_temp.RootPath,
				m_temp.RootPath,
				profileName,
				null,
				null,
				loaded ?? Array.Empty<string>(),
				null,
				false,
				ModSessionBlockReason.None,
				null,
				Array.Empty<string>());
		}

		private static string Manifest(string id, string name)
		{
			return "{\"format\":1,\"id\":\"" + id + "\",\"name\":\"" + name + "\",\"version\":\"1.0.0\",\"api\":\"^" + ModResolveOptions.CurrentApiVersion + "\"}\n";
		}
	}
}
