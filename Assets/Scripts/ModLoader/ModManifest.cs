using System;
using System.Collections.Generic;

namespace RiseAndSwine.ModLoader
{
	/// <summary>
	/// A single required dependency entry declared in <c>mod.json</c>.
	/// </summary>
	public readonly struct ModDependency
	{
		/// <summary>Creates a dependency record.</summary>
		public ModDependency(string id, VersionRange range)
		{
			Id = id;
			Range = range;
		}

		/// <summary>Target mod ID.</summary>
		public string Id { get; }

		/// <summary>Allowed semantic version range of the dependency.</summary>
		public VersionRange Range { get; }
	}

	/// <summary>
	/// Validated in-memory model of a format-1 <c>mod.json</c> manifest.
	/// </summary>
	public sealed class ModManifest
	{
		/// <summary>Manifest format version supported by this loader.</summary>
		public const int SupportedFormat = 1;

		/// <summary>Maximum allowed size of <c>mod.json</c> in bytes (64 KiB).</summary>
		public const int MaxManifestBytes = 64 * 1024;

		/// <summary>Maximum allowed JSON nesting depth in <c>mod.json</c>.</summary>
		public const int MaxJsonDepth = 8;

		/// <summary>Maximum allowed length of a mod ID.</summary>
		public const int MaxIdLength = 64;

		/// <summary>Maximum allowed length of a mod display name.</summary>
		public const int MaxNameLength = 64;

		/// <summary>Maximum allowed length of a mod description.</summary>
		public const int MaxDescriptionLength = 1024;

		/// <summary>Maximum allowed number of entries in <c>authors</c>.</summary>
		public const int MaxAuthorsCount = 16;

		/// <summary>Namespace ID reserved exclusively for vanilla game content.</summary>
		public const string ReservedVanillaId = "rs";

		/// <summary>Expected manifest filename inside each mod directory.</summary>
		public const string ManifestFileName = "mod.json";

		internal ModManifest(
			int format,
			string id,
			SemVer version,
			string name,
			string description,
			IReadOnlyList<string> authors,
			VersionRange api,
			VersionRange? game,
			IReadOnlyList<ModDependency> dependencies,
			IReadOnlyDictionary<string, VersionRange> dependencyMap,
			IReadOnlyList<string> loadAfter,
			IReadOnlyList<string> bundles,
			IReadOnlyList<string> assemblies)
		{
			Format = format;
			Id = id;
			Version = version;
			Name = name;
			Description = description;
			Authors = authors;
			Api = api;
			Game = game;
			Dependencies = dependencies;
			DependencyMap = dependencyMap;
			LoadAfter = loadAfter;
			Bundles = bundles;
			Assemblies = assemblies;
		}

		/// <summary>Manifest format version.</summary>
		public int Format { get; }

		/// <summary>Unique mod ID (<c>[a-z0-9_]+</c>, 1..64 characters, never <c>rs</c>).</summary>
		public string Id { get; }

		/// <summary>Mod semantic version.</summary>
		public SemVer Version { get; }

		/// <summary>Display name (1..64 characters).</summary>
		public string Name { get; }

		/// <summary>Optional description (up to 1024 characters).</summary>
		public string Description { get; }

		/// <summary>Optional author list (up to 16 entries).</summary>
		public IReadOnlyList<string> Authors { get; }

		/// <summary>Required <c>RiseAndSwine.Modding</c> API version range.</summary>
		public VersionRange Api { get; }

		/// <summary>Optional game version range checked against <c>Application.version</c>.</summary>
		public VersionRange? Game { get; }

		/// <summary>Required dependencies sorted deterministically by dependency ID.</summary>
		public IReadOnlyList<ModDependency> Dependencies { get; }

		/// <summary>Lookup table of required dependencies by ID.</summary>
		public IReadOnlyDictionary<string, VersionRange> DependencyMap { get; }

		/// <summary>Soft ordering IDs; present mods in this list load before this mod.</summary>
		public IReadOnlyList<string> LoadAfter { get; }

		/// <summary>Base names of per-platform AssetBundles under <c>bundles/&lt;BuildTarget&gt;/</c>.</summary>
		public IReadOnlyList<string> Bundles { get; }

		/// <summary>Relative <c>.dll</c> assembly paths; non-empty marks a code mod.</summary>
		public IReadOnlyList<string> Assemblies { get; }

		/// <summary>True when <see cref="Assemblies" /> is non-empty.</summary>
		public bool DeclaresAssemblies => Assemblies.Count > 0;
	}

	/// <summary>
	/// Result of parsing and validating a <c>mod.json</c> manifest.
	/// </summary>
	public sealed class ModManifestParseResult
	{
		private ModManifestParseResult(
			bool isSuccess,
			ModManifest manifest,
			string modId,
			string displayName,
			ModDisableReasonKind errorKind,
			string errorMessage,
			IReadOnlyList<string> warnings)
		{
			IsSuccess = isSuccess;
			Manifest = manifest;
			ModId = modId;
			DisplayName = displayName;
			ErrorKind = errorKind;
			ErrorMessage = errorMessage;
			Warnings = warnings;
		}

		/// <summary>True when the manifest is valid format-1 JSON.</summary>
		public bool IsSuccess { get; }

		/// <summary>Parsed manifest when <see cref="IsSuccess" /> is true; otherwise null.</summary>
		public ModManifest Manifest { get; }

		/// <summary>Best-effort mod ID (or folder name fallback) for diagnostics.</summary>
		public string ModId { get; }

		/// <summary>Best-effort display name if readable before failure; otherwise null.</summary>
		public string DisplayName { get; }

		/// <summary>Failure category when <see cref="IsSuccess" /> is false.</summary>
		public ModDisableReasonKind ErrorKind { get; }

		/// <summary>Human-readable error reason when <see cref="IsSuccess" /> is false.</summary>
		public string ErrorMessage { get; }

		/// <summary>Non-fatal warnings such as unrecognized manifest fields.</summary>
		public IReadOnlyList<string> Warnings { get; }

		internal static ModManifestParseResult Success(ModManifest manifest, IReadOnlyList<string> warnings)
		{
			return new ModManifestParseResult(
				true,
				manifest,
				manifest.Id,
				manifest.Name,
				ModDisableReasonKind.None,
				null,
				warnings ?? Array.Empty<string>());
		}

		internal static ModManifestParseResult Failure(
			string modId,
			string displayName,
			ModDisableReasonKind errorKind,
			string errorMessage,
			IReadOnlyList<string> warnings = null)
		{
			return new ModManifestParseResult(
				false,
				null,
				modId,
				displayName,
				errorKind,
				errorMessage,
				warnings ?? Array.Empty<string>());
		}
	}
}
