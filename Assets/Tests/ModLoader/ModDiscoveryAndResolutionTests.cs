using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using NUnit.Framework;
using RiseAndSwine.ModLoader;
using UnityEngine;
using UnityEngine.TestTools;

namespace RiseAndSwine.ModLoaderTests
{
	/// <summary>
	/// EditMode disk-fixture tests covering every manifest, scan, symlink,
	/// capability, dependency, cycle, and ordering rule in L1. Each test runs in
	/// an isolated temporary directory and deletes it on exit.
	/// </summary>
	public sealed class ModDiscoveryAndResolutionTests
	{
		private const string Platform = "StandaloneOSX";
		private const int DepthOverLimit = 9;
		private const int ManifestBytesOverLimit = ModManifest.MaxManifestBytes + 1;
		private const int ExpectedPermutationCount = 24;
		// A fixture version, not ModdingApi.Version: every case passes it explicitly
		// and its manifests ask for "^0.1.0", so the resolver rules are tested apart
		// from the API bumps. ModSessionCoordinatorTests resolves against the real one.
		private static readonly SemVer s_currentApi = new SemVer(0, 1, 0);
		private static readonly SemVer s_currentGame = new SemVer(2, 3, 6);
		private static readonly byte[] s_utf8Bom = { 0xEF, 0xBB, 0xBF };
		private static readonly byte[] s_invalidUtf8Bytes = { 0x7B, 0x22, 0x69, 0x64, 0x22, 0x3A, 0x22, 0xFF, 0xFE, 0x22, 0x7D };
		private static readonly byte[] s_utf16LeBom = { 0xFF, 0xFE };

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
		public void CapabilitiesDefaultCodeModsToFalseAndSupportScopedOverride()
		{
			Assert.That(ModLoaderCapabilities.CodeMods, Is.False);
			using (ModLoaderCapabilities.OverrideCodeModsForTests(true))
			{
				Assert.That(ModLoaderCapabilities.CodeMods, Is.True);
			}
			Assert.That(ModLoaderCapabilities.CodeMods, Is.False);
		}

		[Test]
		public void MissingModsDirectoryReturnsEmptyWithoutCreatingDirectories()
		{
			string missingModsPath = Path.Combine(m_temp.RootPath, "uncreated_mods");
			Assert.That(Directory.Exists(missingModsPath), Is.False);

			ModDiscoveryResult discovery = ModDiscovery.Scan(missingModsPath);
			ModResolutionResult resolution = ModResolver.Resolve(
				discovery,
				DefaultOptions(codeMods: false, enabledModIds: Array.Empty<string>()));

			Assert.That(Directory.Exists(missingModsPath), Is.False);
			Assert.That(discovery.Mods, Is.Empty);
			Assert.That(resolution.LoadOrder, Is.Empty);
			Assert.That(resolution.AllMods, Is.Empty);
		}

		[Test]
		public void RejectsBadModId()
		{
			m_temp.WriteModManifest("bad-id", ManifestJson("bad-id", "Bad Id"));
			LogAssert.Expect(LogType.Error, new Regex(@"\[ModLoader\] bad-id:"));

			ModResolutionResult result = ScanAndResolve();
			Assert.That(result.LoadOrder, Is.Empty);
			AssertSingleDisabled(result, "bad-id", ModDisableReasonKind.InvalidId);
		}

		[Test]
		public void RejectsReservedRsId()
		{
			m_temp.WriteModManifest("rs", ManifestJson("rs", "Vanilla Spoof"));
			LogAssert.Expect(LogType.Error, new Regex(@"\[ModLoader\] rs:.*reserved"));

			ModResolutionResult result = ScanAndResolve();
			Assert.That(result.LoadOrder, Is.Empty);
			AssertSingleDisabled(result, "rs", ModDisableReasonKind.ReservedId);
		}

		[Test]
		public void RejectsFolderNameMismatchAndAttributesFailureToFolderName()
		{
			m_temp.WriteModManifest("FolderMismatch", ManifestJson("foldermismatch", "Folder Mismatch"));
			LogAssert.Expect(LogType.Error, new Regex(@"\[ModLoader\] FolderMismatch:.*folder name"));
			LogAssert.Expect(LogType.Error, new Regex(@"\[ModLoader\] foldermismatch:.*not installed"));

			ModResolutionResult result = ScanAndResolve(enabledModIds: new[] { "FolderMismatch", "foldermismatch" });
			Assert.That(result.LoadOrder, Is.Empty);
			AssertSingleDisabled(result, "FolderMismatch", ModDisableReasonKind.FolderNameMismatch);
			CollectionAssert.AreEqual(new[] { "foldermismatch" }, result.MissingEnabledIds);
		}

		[Test]
		public void AttributesFailureToFolderNameWithoutCollidingWithRealModId()
		{
			m_temp.WriteModManifest("copy", @"{
				""format"": 2,
				""id"": ""realmod"",
				""name"": ""Real Mod v2""
			}");
			m_temp.WriteModManifest("realmod", ManifestJson("realmod", "Real Mod"));

			LogAssert.Expect(LogType.Error, new Regex(@"\[ModLoader\] copy:.*declared id 'realmod'.*updating the game"));

			ModDiscoveryResult scan = ModDiscovery.Scan(m_temp.ModsPath);
			ModResolutionResult result = ModResolver.Resolve(scan, DefaultOptions(codeMods: false, enabledModIds: new[] { "realmod" }));

			CollectionAssert.AreEqual(new[] { "realmod" }, ExtractIds(result.LoadOrder));
			AssertDisabled(result, "copy", ModDisableReasonKind.FormatTooNew);
		}

		[Test]
		public void RejectsManifestFileTooLong()
		{
			string padding = new string('x', ManifestBytesOverLimit);
			string hugeJson = "{\"format\":1,\"id\":\"too_long\",\"version\":\"1.0.0\",\"name\":\"Too Long\",\"api\":\"^0.1.0\",\"extra\":\"" + padding + "\"}";
			m_temp.WriteModManifest("too_long", hugeJson);
			LogAssert.Expect(LogType.Error, new Regex(@"\[ModLoader\] too_long:.*maximum size"));

			ModResolutionResult result = ScanAndResolve();
			Assert.That(result.LoadOrder, Is.Empty);
			AssertSingleDisabled(result, "too_long", ModDisableReasonKind.ManifestTooLarge);
		}

		[Test]
		public void RejectsInvalidUtf8AndUtf16WhileAcceptingUtf8Bom()
		{
			m_temp.WriteRawModManifestBytes("bad_utf8", s_invalidUtf8Bytes);

			byte[] utf16Bytes = CombineBytes(s_utf16LeBom, Encoding.Unicode.GetBytes(ManifestJson("bad_utf16", "UTF16")));
			m_temp.WriteRawModManifestBytes("bad_utf16", utf16Bytes);

			byte[] bomUtf8Bytes = CombineBytes(s_utf8Bom, Encoding.UTF8.GetBytes(ManifestJson("good_bom", "Good BOM")));
			m_temp.WriteRawModManifestBytes("good_bom", bomUtf8Bytes);

			// ModDiscovery sorts folders ordinally ('1' < '8'), so bad_utf16 logs before bad_utf8.
			LogAssert.Expect(LogType.Error, new Regex(@"\[ModLoader\] bad_utf16: Manifest file .* is not valid UTF-8"));
			LogAssert.Expect(LogType.Error, new Regex(@"\[ModLoader\] bad_utf8: Manifest file .* is not valid UTF-8"));

			ModResolutionResult result = ScanAndResolve(enabledModIds: new[] { "good_bom" });
			CollectionAssert.AreEqual(new[] { "good_bom" }, ExtractIds(result.LoadOrder));
			AssertDisabled(result, "bad_utf8", ModDisableReasonKind.InvalidJson);
			AssertDisabled(result, "bad_utf16", ModDisableReasonKind.InvalidJson);
		}

		[Test]
		public void RejectsJsonTooDeep()
		{
			var builder = new StringBuilder();
			builder.Append("{\"format\":1,\"id\":\"too_deep\",\"version\":\"1.0.0\",\"name\":\"Too Deep\",\"api\":\"^0.1.0\",\"extra\":");
			for (int level = 2; level <= DepthOverLimit; level++)
			{
				builder.Append("{\"n\":");
			}
			builder.Append("1");
			for (int level = 2; level <= DepthOverLimit; level++)
			{
				builder.Append("}");
			}
			builder.Append("}");

			m_temp.WriteModManifest("too_deep", builder.ToString());
			LogAssert.Expect(LogType.Error, new Regex(@"\[ModLoader\] too_deep:.*MaxDepth"));

			ModResolutionResult result = ScanAndResolve();
			Assert.That(result.LoadOrder, Is.Empty);
			AssertSingleDisabled(result, "too_deep", ModDisableReasonKind.JsonTooDeep);
		}

		[Test]
		public void RejectsDotDotTraversalAndIllegalPathCharactersWithoutAbortingScan()
		{
			m_temp.WriteModManifest("traversal", @"{
				""format"": 1,
				""id"": ""traversal"",
				""version"": ""1.0.0"",
				""name"": ""Traversal"",
				""api"": ""^0.1.0"",
				""bundles"": [""../escape""]
			}");
			m_temp.WriteModManifest("bad_chars", @"{
				""format"": 1,
				""id"": ""bad_chars"",
				""version"": ""1.0.0"",
				""name"": ""Bad Chars"",
				""api"": ""^0.1.0"",
				""bundles"": [""a|b""]
			}");
			m_temp.WriteModManifest("valid_sibling", ManifestJson("valid_sibling", "Valid Sibling"));

			LogAssert.Expect(LogType.Error, new Regex(@"\[ModLoader\] bad_chars:.*illegal character"));
			LogAssert.Expect(LogType.Error, new Regex(@"\[ModLoader\] traversal:.*invalid segment '\.\.'"));

			ModDiscoveryResult discovery = ModDiscovery.Scan(m_temp.ModsPath);
			ModResolutionResult result = ModResolver.Resolve(
				discovery,
				DefaultOptions(codeMods: false, enabledModIds: new[] { "valid_sibling" }));
			CollectionAssert.AreEqual(new[] { "valid_sibling" }, ExtractIds(result.LoadOrder));
			AssertDisabled(result, "bad_chars", ModDisableReasonKind.InvalidPath);
			AssertDisabled(result, "traversal", ModDisableReasonKind.InvalidPath);

			using (var secondTemp = new ModLoaderTestTempDir())
			{
				secondTemp.WriteModManifest("asm_traversal", @"{
					""format"": 1,
					""id"": ""asm_traversal"",
					""version"": ""1.0.0"",
					""name"": ""Asm Traversal"",
					""api"": ""^0.1.0"",
					""assemblies"": [""sub/../../evil.dll""]
				}");
				LogAssert.Expect(LogType.Error, new Regex(@"\[ModLoader\] asm_traversal:.*invalid segment '\.\.'"));

				ModDiscoveryResult asmScan = ModDiscovery.Scan(secondTemp.ModsPath);
				ModResolutionResult asmResult = ModResolver.Resolve(asmScan, DefaultOptions(codeMods: false, enabledModIds: Array.Empty<string>()));
				Assert.That(asmResult.LoadOrder, Is.Empty);
				AssertSingleDisabled(asmResult, "asm_traversal", ModDisableReasonKind.InvalidPath);
			}

			string modDir = Path.Combine(m_temp.ModsPath, "traversal");
			Assert.That(
				ModPathSafety.TryResolveInsideMod(modDir, "localization/../../secret.json", out _, out ModDisableReasonKind failKind, out _),
				Is.False);
			Assert.That(failKind, Is.EqualTo(ModDisableReasonKind.InvalidPath));

			Assert.That(
				ModPathSafety.TryResolveInsideMod(modDir, "localization/bad|name.json", out _, out ModDisableReasonKind pipeKind, out _),
				Is.False);
			Assert.That(pipeKind, Is.EqualTo(ModDisableReasonKind.InvalidPath));
		}

		[Test]
		public void ReportsFoldersWithoutModJsonAndDetectsUnzippedOneLevelTooDeep()
		{
			Directory.CreateDirectory(Path.Combine(m_temp.ModsPath, "empty_folder"));
			m_temp.WriteFile(
				Path.Combine("mods", "BigWheels-1.2", "bigwheels", "mod.json"),
				ManifestJson("bigwheels", "Big Wheels"));
			m_temp.WriteFile(
				Path.Combine("mods", "multi_nested", "mod_a", "mod.json"),
				ManifestJson("mod_a", "Mod A"));
			m_temp.WriteFile(
				Path.Combine("mods", "multi_nested", "mod_b", "mod.json"),
				ManifestJson("mod_b", "Mod B"));
			m_temp.WriteFile(Path.Combine("mods", ".DS_Store"), "stray-file");

			LogAssert.Expect(LogType.Error, new Regex(@"\[ModLoader\] BigWheels-1\.2:.*BigWheels-1\.2/bigwheels/"));
			LogAssert.Expect(LogType.Error, new Regex(@"\[ModLoader\] empty_folder: Missing 'mod\.json'"));
			LogAssert.Expect(LogType.Error, new Regex(@"\[ModLoader\] multi_nested: Missing 'mod\.json'"));

			ModDiscoveryResult scan = ModDiscovery.Scan(m_temp.ModsPath);
			ModResolutionResult result = ModResolver.Resolve(
				scan,
				DefaultOptions(codeMods: false, enabledModIds: Array.Empty<string>()));

			Assert.That(result.LoadOrder, Is.Empty);
			ResolvedMod tooDeep = AssertDisabled(result, "BigWheels-1.2", ModDisableReasonKind.ManifestReadError);
			Assert.That(tooDeep.DisableReason, Does.Contain("BigWheels-1.2/bigwheels/"));
			AssertDisabled(result, "empty_folder", ModDisableReasonKind.ManifestReadError);
			ResolvedMod multi = AssertDisabled(result, "multi_nested", ModDisableReasonKind.ManifestReadError);
			Assert.That(multi.DisableReason, Does.Not.Contain("mod_a"));
		}

		[Test]
		public void RejectsSymlinksAtAnyLevelIncludingDanglingAndManifestAndAssembly()
		{
			string externalModDir = Path.Combine(m_temp.RootPath, "external_mod");
			Directory.CreateDirectory(externalModDir);
			File.WriteAllText(Path.Combine(externalModDir, "mod.json"), ManifestJson("sym_dir", "Sym Dir"));
			m_temp.CreateSymlink(Path.Combine("mods", "sym_dir"), externalModDir, isDirectory: true);

			LogAssert.Expect(LogType.Error, new Regex(@"\[ModLoader\] sym_dir:.*symbolic link"));

			ModResolutionResult dirResult = ScanAndResolve();
			Assert.That(dirResult.LoadOrder, Is.Empty);
			AssertSingleDisabled(dirResult, "sym_dir", ModDisableReasonKind.SymlinkNotAllowed);

			using (var bundleTemp = new ModLoaderTestTempDir())
			{
				string outsideFile = bundleTemp.WriteFile("outside_bundle.unity3d", "bundle-bytes");
				bundleTemp.WriteModManifest("sym_file", @"{
					""format"": 1,
					""id"": ""sym_file"",
					""version"": ""1.0.0"",
					""name"": ""Sym File"",
					""api"": ""^0.1.0"",
					""bundles"": [""pack""]
				}");
				bundleTemp.CreateSymlink(Path.Combine("mods", "sym_file", "bundles", Platform, "pack"), outsideFile, isDirectory: false);

				LogAssert.Expect(LogType.Error, new Regex(@"\[ModLoader\] sym_file:.*Symbolic link"));

				ModDiscoveryResult scan = ModDiscovery.Scan(bundleTemp.ModsPath);
				ModResolutionResult fileResult = ModResolver.Resolve(
					scan,
					DefaultOptions(codeMods: false, enabledModIds: new[] { "sym_file" }));
				Assert.That(fileResult.LoadOrder, Is.Empty);
				Assert.That(fileResult.MissingEnabledIds, Is.Empty);
				AssertSingleDisabled(fileResult, "sym_file", ModDisableReasonKind.SymlinkNotAllowed);
			}

			using (var manifestTemp = new ModLoaderTestTempDir())
			{
				string outsideManifest = manifestTemp.WriteFile("outside_mod.json", ManifestJson("sym_manifest", "Sym Manifest"));
				manifestTemp.CreateSymlink(Path.Combine("mods", "sym_manifest", "mod.json"), outsideManifest, isDirectory: false);
				manifestTemp.CreateSymlink(Path.Combine("mods", "dangling_mod"), Path.Combine(manifestTemp.RootPath, "missing_target"), isDirectory: true);

				LogAssert.Expect(LogType.Error, new Regex(@"\[ModLoader\] dangling_mod:.*symbolic link"));
				LogAssert.Expect(LogType.Error, new Regex(@"\[ModLoader\] sym_manifest:.*symbolic link"));

				ModDiscoveryResult scan = ModDiscovery.Scan(manifestTemp.ModsPath);
				ModResolutionResult res = ModResolver.Resolve(
					scan,
					DefaultOptions(codeMods: false, enabledModIds: Array.Empty<string>()));
				Assert.That(res.LoadOrder, Is.Empty);
				AssertDisabled(res, "dangling_mod", ModDisableReasonKind.SymlinkNotAllowed);
				AssertDisabled(res, "sym_manifest", ModDisableReasonKind.SymlinkNotAllowed);
			}

			using (var asmTemp = new ModLoaderTestTempDir())
			{
				string outsideDll = asmTemp.WriteFile("outside.dll", "dll-bytes");
				asmTemp.WriteModManifest("sym_asm", @"{
					""format"": 1,
					""id"": ""sym_asm"",
					""version"": ""1.0.0"",
					""name"": ""Sym Asm"",
					""api"": ""^0.1.0"",
					""assemblies"": [""Mod.dll""]
				}");
				asmTemp.CreateSymlink(Path.Combine("mods", "sym_asm", "Mod.dll"), outsideDll, isDirectory: false);

				LogAssert.Expect(LogType.Error, new Regex(@"\[ModLoader\] sym_asm:.*Symbolic link"));

				ModDiscoveryResult scan = ModDiscovery.Scan(asmTemp.ModsPath);
				ModResolutionResult res = ModResolver.Resolve(
					scan,
					DefaultOptions(codeMods: false, enabledModIds: new[] { "sym_asm" }));
				Assert.That(res.LoadOrder, Is.Empty);
				Assert.That(res.MissingEnabledIds, Is.Empty);
				AssertSingleDisabled(res, "sym_asm", ModDisableReasonKind.SymlinkNotAllowed);
			}
		}

		[Test]
		public void RejectsFormatTooNewWithUpdateGameMessage()
		{
			m_temp.WriteModManifest("future_mod", @"{
				""format"": 2,
				""id"": ""future_mod"",
				""name"": ""Future Mod"",
				""newFieldInFormat2"": { ""flag"": true }
			}");
			LogAssert.Expect(LogType.Error, new Regex(@"\[ModLoader\] future_mod:.*updating the game"));

			ModResolutionResult result = ScanAndResolve();
			Assert.That(result.LoadOrder, Is.Empty);
			AssertSingleDisabled(result, "future_mod", ModDisableReasonKind.FormatTooNew);
			Assert.That(result.AllMods[0].DisableReason, Does.Contain("updating the game"));
		}

		[Test]
		public void DisablesModWithMissingDependency()
		{
			m_temp.WriteModManifest("consumer", @"{
				""format"": 1,
				""id"": ""consumer"",
				""version"": ""1.0.0"",
				""name"": ""Consumer"",
				""api"": ""^0.1.0"",
				""dependencies"": { ""missing_lib"": ""^1.0.0"" }
			}");
			LogAssert.Expect(LogType.Error, new Regex(@"\[ModLoader\] consumer:.*missing_lib"));

			ModResolutionResult result = ScanAndResolve(enabledModIds: new[] { "consumer" });
			Assert.That(result.LoadOrder, Is.Empty);
			AssertSingleDisabled(result, "consumer", ModDisableReasonKind.MissingDependency);
		}

		[Test]
		public void DisablesModsOnDependencyApiAndGameVersionMismatch()
		{
			m_temp.WriteModManifest("api_mismatch", @"{
				""format"": 1,
				""id"": ""api_mismatch"",
				""version"": ""1.0.0"",
				""name"": ""API Mismatch"",
				""api"": ""^0.2.0""
			}");
			m_temp.WriteModManifest("dep_provider", ManifestJson("dep_provider", "Provider", "1.4.0"));
			m_temp.WriteModManifest("dep_mismatch", @"{
				""format"": 1,
				""id"": ""dep_mismatch"",
				""version"": ""1.0.0"",
				""name"": ""Dep Mismatch"",
				""api"": ""^0.1.0"",
				""dependencies"": { ""dep_provider"": ""^2.0.0"" }
			}");
			m_temp.WriteModManifest("game_mismatch", @"{
				""format"": 1,
				""id"": ""game_mismatch"",
				""version"": ""1.0.0"",
				""name"": ""Game Mismatch"",
				""api"": ""^0.1.0"",
				""game"": "">=3.0.0""
			}");

			LogAssert.Expect(LogType.Error, new Regex(@"\[ModLoader\] api_mismatch:.*Modding API"));
			LogAssert.Expect(LogType.Error, new Regex(@"\[ModLoader\] game_mismatch:.*game version"));
			LogAssert.Expect(LogType.Error, new Regex(@"\[ModLoader\] dep_mismatch:.*dep_provider"));

			ModResolutionResult result = ScanAndResolve(enabledModIds: new[] { "api_mismatch", "dep_provider", "dep_mismatch", "game_mismatch" });
			Assert.That(result.LoadOrder.Count, Is.EqualTo(1));
			Assert.That(result.LoadOrder[0].Id, Is.EqualTo("dep_provider"));
			AssertDisabled(result, "api_mismatch", ModDisableReasonKind.ApiVersionMismatch);
			AssertDisabled(result, "game_mismatch", ModDisableReasonKind.GameVersionMismatch);
			AssertDisabled(result, "dep_mismatch", ModDisableReasonKind.DependencyVersionMismatch);
		}

		[Test]
		public void DisablesCycleAndHardDependantsWhileKeepingSoftLoadAfter()
		{
			m_temp.WriteModManifest("alpha", @"{
				""format"": 1,
				""id"": ""alpha"",
				""version"": ""1.0.0"",
				""name"": ""Alpha"",
				""api"": ""^0.1.0"",
				""dependencies"": { ""beta"": ""^1.0.0"" }
			}");
			m_temp.WriteModManifest("beta", @"{
				""format"": 1,
				""id"": ""beta"",
				""version"": ""1.0.0"",
				""name"": ""Beta"",
				""api"": ""^0.1.0"",
				""loadAfter"": [""alpha""]
			}");
			m_temp.WriteModManifest("gamma", @"{
				""format"": 1,
				""id"": ""gamma"",
				""version"": ""1.0.0"",
				""name"": ""Gamma"",
				""api"": ""^0.1.0"",
				""dependencies"": { ""alpha"": ""^1.0.0"" }
			}");
			m_temp.WriteModManifest("delta", @"{
				""format"": 1,
				""id"": ""delta"",
				""version"": ""1.0.0"",
				""name"": ""Delta"",
				""api"": ""^0.1.0"",
				""loadAfter"": [""alpha""]
			}");

			LogAssert.Expect(LogType.Error, new Regex(@"\[ModLoader\] alpha:.*cycle"));
			LogAssert.Expect(LogType.Error, new Regex(@"\[ModLoader\] beta:.*cycle"));
			LogAssert.Expect(LogType.Error, new Regex(@"\[ModLoader\] gamma:.*alpha"));

			ModResolutionResult result = ScanAndResolve(enabledModIds: new[] { "alpha", "beta", "gamma", "delta" });
			Assert.That(result.LoadOrder.Count, Is.EqualTo(1));
			Assert.That(result.LoadOrder[0].Id, Is.EqualTo("delta"));
			AssertDisabled(result, "alpha", ModDisableReasonKind.DependencyCycle);
			AssertDisabled(result, "beta", ModDisableReasonKind.DependencyCycle);
			AssertDisabled(result, "gamma", ModDisableReasonKind.DependencyDisabled);
		}

		[Test]
		public void RejectsSelfLoadAfterAsManifestErrorNotCycleAndDisablesThreeNodeCycle()
		{
			m_temp.WriteModManifest("self_after", @"{
				""format"": 1,
				""id"": ""self_after"",
				""version"": ""1.0.0"",
				""name"": ""Self After"",
				""api"": ""^0.1.0"",
				""loadAfter"": [""self_after""]
			}");
			m_temp.WriteModManifest("tri_a", @"{
				""format"": 1,
				""id"": ""tri_a"",
				""version"": ""1.0.0"",
				""name"": ""Tri A"",
				""api"": ""^0.1.0"",
				""dependencies"": { ""tri_b"": ""^1.0.0"" }
			}");
			m_temp.WriteModManifest("tri_b", @"{
				""format"": 1,
				""id"": ""tri_b"",
				""version"": ""1.0.0"",
				""name"": ""Tri B"",
				""api"": ""^0.1.0"",
				""dependencies"": { ""tri_c"": ""^1.0.0"" }
			}");
			m_temp.WriteModManifest("tri_c", @"{
				""format"": 1,
				""id"": ""tri_c"",
				""version"": ""1.0.0"",
				""name"": ""Tri C"",
				""api"": ""^0.1.0"",
				""loadAfter"": [""tri_a""]
			}");

			LogAssert.Expect(LogType.Error, new Regex(@"\[ModLoader\] self_after:.*loadAfter"));
			LogAssert.Expect(LogType.Error, new Regex(@"\[ModLoader\] tri_a:.*cycle"));
			LogAssert.Expect(LogType.Error, new Regex(@"\[ModLoader\] tri_b:.*cycle"));
			LogAssert.Expect(LogType.Error, new Regex(@"\[ModLoader\] tri_c:.*cycle"));

			ModResolutionResult result = ScanAndResolve(enabledModIds: new[] { "tri_a", "tri_b", "tri_c" });
			Assert.That(result.LoadOrder, Is.Empty);
			AssertDisabled(result, "self_after", ModDisableReasonKind.InvalidId);
			AssertDisabled(result, "tri_a", ModDisableReasonKind.DependencyCycle);
			AssertDisabled(result, "tri_b", ModDisableReasonKind.DependencyCycle);
			AssertDisabled(result, "tri_c", ModDisableReasonKind.DependencyCycle);
		}

		[Test]
		public void IgnoresAbsentLoadAfterAndOrdersPresentLoadAfter()
		{
			m_temp.WriteModManifest("first_mod", @"{
				""format"": 1,
				""id"": ""first_mod"",
				""version"": ""1.0.0"",
				""name"": ""First"",
				""api"": ""^0.1.0"",
				""loadAfter"": [""missing_mod""]
			}");
			m_temp.WriteModManifest("aaa_second", @"{
				""format"": 1,
				""id"": ""aaa_second"",
				""version"": ""1.0.0"",
				""name"": ""Second"",
				""api"": ""^0.1.0"",
				""loadAfter"": [""first_mod"", ""also_absent""]
			}");

			ModResolutionResult result = ScanAndResolve(enabledModIds: new[] { "first_mod", "aaa_second" });
			CollectionAssert.AreEqual(
				new[] { "first_mod", "aaa_second" },
				ExtractIds(result.LoadOrder));
		}

		[Test]
		public void DisablesCodeModAndDependantsWhenCodeModsUnsupportedAndAllowsWhenOverridden()
		{
			m_temp.WriteModManifest("code_lib", @"{
				""format"": 1,
				""id"": ""code_lib"",
				""version"": ""1.0.0"",
				""name"": ""Code Lib"",
				""api"": ""^0.1.0"",
				""assemblies"": [""CodeLib.dll""]
			}");
			string expectedDllPath = m_temp.WriteFile(Path.Combine("mods", "code_lib", "CodeLib.dll"), "placeholder");

			m_temp.WriteModManifest("data_consumer", @"{
				""format"": 1,
				""id"": ""data_consumer"",
				""version"": ""1.0.0"",
				""name"": ""Data Consumer"",
				""api"": ""^0.1.0"",
				""dependencies"": { ""code_lib"": ""^1.0.0"" }
			}");

			m_temp.WriteModManifest("sneaky_dll", ManifestJson("sneaky_dll", "Sneaky Dll"));
			m_temp.WriteFile(Path.Combine("mods", "sneaky_dll", "Extra.dll"), "placeholder");

			LogAssert.Expect(LogType.Error, new Regex(@"\[ModLoader\] code_lib:.*Code mods cannot be loaded"));
			LogAssert.Expect(LogType.Error, new Regex(@"\[ModLoader\] sneaky_dll:.*Code mods cannot be loaded"));
			LogAssert.Expect(LogType.Error, new Regex(@"\[ModLoader\] data_consumer:.*code_lib.*Code mods cannot be loaded"));

			string[] enabled = { "code_lib", "data_consumer", "sneaky_dll" };
			ModDiscoveryResult discovery = ModDiscovery.Scan(m_temp.ModsPath);
			ModResolutionResult blocked = ModResolver.Resolve(
				discovery,
				DefaultOptions(codeMods: ModLoaderCapabilities.CodeMods, enabledModIds: enabled));
			Assert.That(blocked.LoadOrder, Is.Empty);
			AssertDisabled(blocked, "code_lib", ModDisableReasonKind.CodeModsNotSupported);
			AssertDisabled(blocked, "sneaky_dll", ModDisableReasonKind.CodeModsNotSupported);
			ResolvedMod consumer = AssertDisabled(blocked, "data_consumer", ModDisableReasonKind.DependencyDisabled);
			Assert.That(consumer.DisableReason, Does.Contain("code_lib"));
			Assert.That(consumer.DisableReason, Does.Contain("Code mods cannot be loaded"));

			using (ModLoaderCapabilities.OverrideCodeModsForTests(true))
			{
				ModResolutionResult allowed = ModResolver.Resolve(
					discovery,
					DefaultOptions(codeMods: ModLoaderCapabilities.CodeMods, enabledModIds: enabled));
				CollectionAssert.AreEqual(
					new[] { "code_lib", "data_consumer", "sneaky_dll" },
					ExtractIds(allowed.LoadOrder));
				CollectionAssert.AreEqual(
					new[] { Path.GetFullPath(expectedDllPath) },
					allowed.LoadOrder[0].ResolvedAssemblyPaths);
			}
		}

		[Test]
		public void DisablesModWhenBundleMissingForCurrentPlatformAndResolvesWhenPresent()
		{
			m_temp.WriteModManifest("bundled", @"{
				""format"": 1,
				""id"": ""bundled"",
				""version"": ""1.0.0"",
				""name"": ""Bundled"",
				""api"": ""^0.1.0"",
				""bundles"": [""wheels""]
			}");
			string winBundlePath = m_temp.WriteFile(Path.Combine("mods", "bundled", "bundles", "StandaloneWindows64", "wheels"), "win-bundle");

			LogAssert.Expect(LogType.Error, new Regex(@"\[ModLoader\] bundled:.*StandaloneOSX"));
			ModDiscoveryResult discovery = ModDiscovery.Scan(m_temp.ModsPath);
			ModResolutionResult missingOnMac = ModResolver.Resolve(
				discovery,
				DefaultOptions(codeMods: false, bundleTarget: Platform, enabledModIds: new[] { "bundled" }));
			Assert.That(missingOnMac.LoadOrder, Is.Empty);
			ResolvedMod disabled = AssertDisabled(missingOnMac, "bundled", ModDisableReasonKind.MissingBundle);
			Assert.That(disabled.DisableReason, Does.Contain(Platform));

			ModResolutionResult presentOnWin = ModResolver.Resolve(
				discovery,
				DefaultOptions(codeMods: false, bundleTarget: "StandaloneWindows64", enabledModIds: new[] { "bundled" }));
			CollectionAssert.AreEqual(new[] { "bundled" }, ExtractIds(presentOnWin.LoadOrder));
			CollectionAssert.AreEqual(
				new[] { Path.GetFullPath(winBundlePath) },
				presentOnWin.LoadOrder[0].ResolvedBundlePaths);
		}

		[Test]
		public void DisablesCodeModWithMissingAssemblyWhenCodeModsSupported()
		{
			m_temp.WriteModManifest("missing_dll_mod", @"{
				""format"": 1,
				""id"": ""missing_dll_mod"",
				""version"": ""1.0.0"",
				""name"": ""Missing Dll"",
				""api"": ""^0.1.0"",
				""assemblies"": [""DoesNotExist.dll""]
			}");

			LogAssert.Expect(LogType.Error, new Regex(@"\[ModLoader\] missing_dll_mod:.*Missing assembly"));

			using (ModLoaderCapabilities.OverrideCodeModsForTests(true))
			{
				ModResolutionResult result = ScanAndResolve(codeMods: ModLoaderCapabilities.CodeMods, enabledModIds: new[] { "missing_dll_mod" });
				Assert.That(result.LoadOrder, Is.Empty);
				AssertSingleDisabled(result, "missing_dll_mod", ModDisableReasonKind.MissingAssembly);
			}
		}

		[Test]
		public void RequiresExplicitEnabledModIdsAndDisablesAllWhenEmpty()
		{
			m_temp.WriteModManifest("disabled_lib", ManifestJson("disabled_lib", "Disabled Lib"));
			m_temp.WriteModManifest("enabled_ok", ManifestJson("enabled_ok", "Enabled Ok"));
			m_temp.WriteModManifest("needs_disabled", @"{
				""format"": 1,
				""id"": ""needs_disabled"",
				""version"": ""1.0.0"",
				""name"": ""Needs Disabled"",
				""api"": ""^0.1.0"",
				""dependencies"": { ""disabled_lib"": ""^1.0.0"" }
			}");

			Assert.Throws<ArgumentNullException>(() =>
				new ModResolveOptions(s_currentApi, s_currentGame, Platform, false, null));

			ModDiscoveryResult discovery = ModDiscovery.Scan(m_temp.ModsPath);
			ModResolutionResult noneEnabled = ModResolver.Resolve(
				discovery,
				DefaultOptions(codeMods: false, enabledModIds: Array.Empty<string>()));
			Assert.That(noneEnabled.LoadOrder, Is.Empty);
			AssertDisabled(noneEnabled, "disabled_lib", ModDisableReasonKind.NotEnabled);
			AssertDisabled(noneEnabled, "enabled_ok", ModDisableReasonKind.NotEnabled);
			AssertDisabled(noneEnabled, "needs_disabled", ModDisableReasonKind.NotEnabled);

			LogAssert.Expect(LogType.Error, new Regex(@"\[ModLoader\] ghost_mod:.*not installed"));
			LogAssert.Expect(LogType.Error, new Regex(@"\[ModLoader\] needs_disabled:.*disabled_lib"));

			var options = new ModResolveOptions(
				s_currentApi,
				s_currentGame,
				Platform,
				codeModsSupported: false,
				enabledModIds: new[] { "enabled_ok", "needs_disabled", "ghost_mod" });
			ModResolutionResult result = ModResolver.Resolve(discovery, options);

			CollectionAssert.AreEqual(new[] { "enabled_ok" }, ExtractIds(result.LoadOrder));
			CollectionAssert.AreEqual(new[] { "ghost_mod" }, result.MissingEnabledIds);
			AssertDisabled(result, "disabled_lib", ModDisableReasonKind.NotEnabled);
			AssertDisabled(result, "needs_disabled", ModDisableReasonKind.DependencyDisabled);
		}

		[Test]
		public void ResolutionOrderIsIndependentOfInputEnumerationOrder()
		{
			m_temp.WriteModManifest("z_base", ManifestJson("z_base", "Base"));
			m_temp.WriteModManifest("b_mid", @"{
				""format"": 1,
				""id"": ""b_mid"",
				""version"": ""1.0.0"",
				""name"": ""Mid B"",
				""api"": ""^0.1.0"",
				""dependencies"": { ""z_base"": ""^1.0.0"" }
			}");
			m_temp.WriteModManifest("a_mid", @"{
				""format"": 1,
				""id"": ""a_mid"",
				""version"": ""1.0.0"",
				""name"": ""Mid A"",
				""api"": ""^0.1.0"",
				""loadAfter"": [""z_base""]
			}");
			m_temp.WriteModManifest("c_top", @"{
				""format"": 1,
				""id"": ""c_top"",
				""version"": ""1.0.0"",
				""name"": ""Top C"",
				""api"": ""^0.1.0"",
				""dependencies"": { ""b_mid"": ""^1.0.0"" },
				""loadAfter"": [""a_mid""]
			}");

			var silentLog = new RecordingModLog();
			ModDiscoveryResult discovery = ModDiscovery.Scan(m_temp.ModsPath, silentLog);
			Assert.That(silentLog.Errors, Is.Empty);

			string[] expectedOrder = { "z_base", "a_mid", "b_mid", "c_top" };
			var baseline = ModResolver.Resolve(
				discovery.Mods,
				DefaultOptions(codeMods: false, enabledModIds: expectedOrder, log: silentLog));
			CollectionAssert.AreEqual(expectedOrder, ExtractIds(baseline.LoadOrder));

			int permutationCount = 0;
			foreach (List<DiscoveredMod> permutation in Permute(discovery.Mods))
			{
				permutationCount++;
				ModResolutionResult resolved = ModResolver.Resolve(
					permutation,
					DefaultOptions(codeMods: false, enabledModIds: expectedOrder, log: silentLog));
				CollectionAssert.AreEqual(expectedOrder, ExtractIds(resolved.LoadOrder));
			}
			Assert.That(permutationCount, Is.EqualTo(ExpectedPermutationCount));
		}

		private ModResolutionResult ScanAndResolve(
			bool codeMods = false,
			IReadOnlyCollection<string> enabledModIds = null)
		{
			ModDiscoveryResult discovery = ModDiscovery.Scan(m_temp.ModsPath);
			return ModResolver.Resolve(
				discovery,
				DefaultOptions(codeMods, enabledModIds: enabledModIds ?? Array.Empty<string>()));
		}

		private static ModResolveOptions DefaultOptions(
			bool codeMods,
			IReadOnlyCollection<string> enabledModIds,
			string bundleTarget = Platform,
			IModLog log = null)
		{
			return new ModResolveOptions(
				s_currentApi,
				s_currentGame,
				bundleTarget,
				codeMods,
				enabledModIds,
				log: log);
		}

		private static byte[] CombineBytes(byte[] prefix, byte[] body)
		{
			var combined = new byte[prefix.Length + body.Length];
			Buffer.BlockCopy(prefix, 0, combined, 0, prefix.Length);
			Buffer.BlockCopy(body, 0, combined, prefix.Length, body.Length);
			return combined;
		}

		private static string ManifestJson(string id, string name, string version = "1.0.0")
		{
			return "{\"format\":1,\"id\":\"" + id + "\",\"version\":\"" + version + "\",\"name\":\"" + name + "\",\"api\":\"^0.1.0\"}";
		}

		private static void AssertSingleDisabled(ModResolutionResult result, string modId, ModDisableReasonKind expectedKind)
		{
			Assert.That(result.AllMods.Count, Is.EqualTo(1));
			AssertDisabled(result, modId, expectedKind);
		}

		private static ResolvedMod AssertDisabled(ModResolutionResult result, string modId, ModDisableReasonKind expectedKind)
		{
			for (int index = 0; index < result.AllMods.Count; index++)
			{
				ResolvedMod mod = result.AllMods[index];
				if (mod.Id == modId)
				{
					Assert.That(mod.IsDisabled, Is.True, "Expected mod '" + modId + "' to be disabled.");
					Assert.That(mod.DisableReasonKind, Is.EqualTo(expectedKind), "Unexpected disable kind for '" + modId + "': " + mod.DisableReason);
					Assert.That(mod.DisableReason, Is.Not.Null.And.Not.Empty);
					return mod;
				}
			}
			Assert.Fail("Mod '" + modId + "' was not found in AllMods.");
			return null;
		}

		private static string[] ExtractIds(IReadOnlyList<ResolvedMod> mods)
		{
			var ids = new string[mods.Count];
			for (int index = 0; index < mods.Count; index++)
			{
				ids[index] = mods[index].Id;
			}
			return ids;
		}

		private static IEnumerable<List<T>> Permute<T>(IReadOnlyList<T> source)
		{
			var items = new List<T>(source);
			return PermuteRange(items, 0);
		}

		private static IEnumerable<List<T>> PermuteRange<T>(List<T> items, int startIndex)
		{
			if (startIndex >= items.Count - 1)
			{
				yield return new List<T>(items);
				yield break;
			}

			for (int index = startIndex; index < items.Count; index++)
			{
				Swap(items, startIndex, index);
				foreach (List<T> permutation in PermuteRange(items, startIndex + 1))
				{
					yield return permutation;
				}
				Swap(items, startIndex, index);
			}
		}

		private static void Swap<T>(List<T> items, int left, int right)
		{
			T temp = items[left];
			items[left] = items[right];
			items[right] = temp;
		}
	}
}
