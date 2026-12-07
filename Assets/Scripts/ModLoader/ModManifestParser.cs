using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Newtonsoft.Json.Linq;

namespace RiseAndSwine.ModLoader
{
	/// <summary>
	/// Parses and validates <c>mod.json</c> manifests with strict size, depth,
	/// UTF-8, type, ID, SemVer range, and path checks.
	/// </summary>
	public static class ModManifestParser
	{
		private const string DllExtension = ".dll";

		private static readonly HashSet<string> s_knownFields = new HashSet<string>(StringComparer.Ordinal)
		{
			"format",
			"id",
			"version",
			"name",
			"description",
			"authors",
			"api",
			"game",
			"dependencies",
			"loadAfter",
			"bundles",
			"assemblies",
		};

		/// <summary>
		/// Reads and validates a <c>mod.json</c> file on disk, enforcing symlink,
		/// 64 KiB size, and strict UTF-8 bounds before parsing JSON.
		/// </summary>
		public static ModManifestParseResult ParseFile(string manifestPath, string expectedFolderName)
		{
			string attributionId = string.IsNullOrEmpty(expectedFolderName) ? manifestPath : expectedFolderName;
			if (string.IsNullOrWhiteSpace(manifestPath))
			{
				return ModManifestParseResult.Failure(
					attributionId,
					null,
					ModDisableReasonKind.ManifestReadError,
					"Manifest path must not be empty.");
			}

			if (!ModJsonReader.TryReadBoundedUtf8File(
				manifestPath,
				ModManifest.MaxManifestBytes,
				"Manifest",
				out string jsonText,
				out ModJsonReadFailure readFailure,
				out string readError))
			{
				return ModManifestParseResult.Failure(
					attributionId,
					null,
					MapJsonReadFailure(readFailure),
					readError);
			}

			return Parse(jsonText, expectedFolderName);
		}

		/// <summary>
		/// Parses and validates a <c>mod.json</c> string. When <paramref name="expectedFolderName" />
		/// is provided, failures are attributed to <paramref name="expectedFolderName" /> and <c>id</c>
		/// must match it ordinally.
		/// </summary>
		public static ModManifestParseResult Parse(string json, string expectedFolderName = null)
		{
			string folderFallback = string.IsNullOrEmpty(expectedFolderName) ? null : expectedFolderName;
			string initialAttribution = folderFallback ?? "<unknown>";
			if (!ModJsonReader.TryParseBoundedObject(
				json,
				ModManifest.MaxManifestBytes,
				ModManifest.MaxJsonDepth,
				"Manifest",
				out JObject root,
				out ModJsonReadFailure parseFailure,
				out string parseError))
			{
				return ModManifestParseResult.Failure(
					initialAttribution,
					null,
					MapJsonReadFailure(parseFailure),
					parseError);
			}

			string peekedId = PeekOptionalString(root, "id");
			string failureAttribution = folderFallback ?? peekedId ?? "<unknown>";
			string peekedName = PeekOptionalString(root, "name");
			List<string> warnings = ModJsonReader.CollectUnknownFieldWarnings(root, s_knownFields, "manifest");

			if (!TryParseFormat(root, failureAttribution, peekedId, peekedName, warnings, out int format, out ModManifestParseResult formatFailure))
			{
				return formatFailure;
			}

			if (!TryParseId(root, expectedFolderName, failureAttribution, peekedName, warnings, out string id, out ModManifestParseResult idFailure))
			{
				return idFailure;
			}

			if (!TryParseRequiredString(root, "version", failureAttribution, peekedName, warnings, out string versionText, out ModManifestParseResult versionFieldFailure))
			{
				return versionFieldFailure;
			}
			if (!SemVer.TryParse(versionText, out SemVer version, out string versionError))
			{
				return ModManifestParseResult.Failure(failureAttribution, peekedName, ModDisableReasonKind.InvalidVersion, "Invalid 'version': " + versionError, warnings);
			}

			if (!TryParseRequiredString(root, "name", failureAttribution, peekedName, warnings, out string name, out ModManifestParseResult nameFailure))
			{
				return nameFailure;
			}
			if (string.IsNullOrWhiteSpace(name))
			{
				return ModManifestParseResult.Failure(failureAttribution, peekedName, ModDisableReasonKind.InvalidFieldType, "Field 'name' must not be empty or whitespace.", warnings);
			}
			if (name.Length > ModManifest.MaxNameLength)
			{
				return ModManifestParseResult.Failure(
					failureAttribution,
					name,
					ModDisableReasonKind.FieldTooLong,
					"Field 'name' exceeds maximum length of " + ModManifest.MaxNameLength + " characters.",
					warnings);
			}

			string description = string.Empty;
			if (root.TryGetValue("description", StringComparison.Ordinal, out JToken descriptionToken))
			{
				if (descriptionToken.Type != JTokenType.String)
				{
					return ModManifestParseResult.Failure(failureAttribution, name, ModDisableReasonKind.InvalidFieldType, "Field 'description' must be a string.", warnings);
				}
				description = (string)descriptionToken;
				if (description.Length > ModManifest.MaxDescriptionLength)
				{
					return ModManifestParseResult.Failure(
						failureAttribution,
						name,
						ModDisableReasonKind.FieldTooLong,
						"Field 'description' exceeds maximum length of " + ModManifest.MaxDescriptionLength + " characters.",
						warnings);
				}
			}

			if (!TryParseAuthors(root, failureAttribution, name, warnings, out IReadOnlyList<string> authors, out ModManifestParseResult authorsFailure))
			{
				return authorsFailure;
			}

			if (!TryParseRequiredString(root, "api", failureAttribution, name, warnings, out string apiText, out ModManifestParseResult apiFieldFailure))
			{
				return apiFieldFailure;
			}
			if (!VersionRange.TryParse(apiText, out VersionRange apiRange, out string apiError))
			{
				return ModManifestParseResult.Failure(failureAttribution, name, ModDisableReasonKind.InvalidVersionRange, "Invalid 'api' range: " + apiError, warnings);
			}

			VersionRange? gameRange = null;
			if (root.TryGetValue("game", StringComparison.Ordinal, out JToken gameToken))
			{
				if (gameToken.Type != JTokenType.String)
				{
					return ModManifestParseResult.Failure(failureAttribution, name, ModDisableReasonKind.InvalidFieldType, "Field 'game' must be a string.", warnings);
				}
				string gameText = (string)gameToken;
				if (!VersionRange.TryParse(gameText, out VersionRange parsedGameRange, out string gameError))
				{
					return ModManifestParseResult.Failure(failureAttribution, name, ModDisableReasonKind.InvalidVersionRange, "Invalid 'game' range: " + gameError, warnings);
				}
				gameRange = parsedGameRange;
			}

			if (!TryParseDependencies(root, id, failureAttribution, name, warnings, out IReadOnlyList<ModDependency> dependencies, out IReadOnlyDictionary<string, VersionRange> dependencyMap, out ModManifestParseResult depFailure))
			{
				return depFailure;
			}

			if (!TryParseLoadAfter(root, id, failureAttribution, name, warnings, out IReadOnlyList<string> loadAfter, out ModManifestParseResult loadAfterFailure))
			{
				return loadAfterFailure;
			}

			if (!TryParseBundles(root, failureAttribution, name, warnings, out IReadOnlyList<string> bundles, out ModManifestParseResult bundlesFailure))
			{
				return bundlesFailure;
			}

			if (!TryParseAssemblies(root, failureAttribution, name, warnings, out IReadOnlyList<string> assemblies, out ModManifestParseResult assembliesFailure))
			{
				return assembliesFailure;
			}

			var manifest = new ModManifest(
				format,
				id,
				version,
				name,
				description,
				authors,
				apiRange,
				gameRange,
				dependencies,
				dependencyMap,
				loadAfter,
				bundles,
				assemblies);
			return ModManifestParseResult.Success(manifest, warnings);
		}

		/// <summary>
		/// Checks whether <paramref name="id" /> matches <c>[a-z0-9_]+</c> and has length 1..64.
		/// Does not check whether it equals the reserved <c>rs</c> ID.
		/// </summary>
		public static bool IsValidIdSyntax(string id)
		{
			if (string.IsNullOrEmpty(id) || id.Length > ModManifest.MaxIdLength)
			{
				return false;
			}
			for (int index = 0; index < id.Length; index++)
			{
				char ch = id[index];
				bool valid = (ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9') || ch == '_';
				if (!valid)
				{
					return false;
				}
			}
			return true;
		}

		private static ModDisableReasonKind MapJsonReadFailure(ModJsonReadFailure readFailure)
		{
			switch (readFailure)
			{
				case ModJsonReadFailure.SymlinkNotAllowed:
					return ModDisableReasonKind.SymlinkNotAllowed;
				case ModJsonReadFailure.TooLarge:
					return ModDisableReasonKind.ManifestTooLarge;
				case ModJsonReadFailure.TooDeep:
					return ModDisableReasonKind.JsonTooDeep;
				case ModJsonReadFailure.InvalidPath:
					return ModDisableReasonKind.InvalidPath;
				case ModJsonReadFailure.InvalidJson:
					return ModDisableReasonKind.InvalidJson;
				default:
					return ModDisableReasonKind.ManifestReadError;
			}
		}

		private static string PeekOptionalString(JObject root, string propertyName)
		{
			if (root.TryGetValue(propertyName, StringComparison.Ordinal, out JToken token) && token.Type == JTokenType.String)
			{
				return (string)token;
			}
			return null;
		}

		private static bool TryParseFormat(
			JObject root,
			string attributionId,
			string peekedId,
			string peekedName,
			List<string> warnings,
			out int format,
			out ModManifestParseResult failure)
		{
			failure = null;
			string idDetail = !string.IsNullOrEmpty(peekedId) && !string.Equals(peekedId, attributionId, StringComparison.Ordinal)
				? " (declared id '" + peekedId + "')"
				: string.Empty;

			if (!ModJsonReader.TryReadFormatVersion(
				root,
				ModManifest.SupportedFormat,
				"Manifest",
				idDetail,
				out format,
				out bool isTooNew,
				out bool isInvalidType,
				out string error))
			{
				ModDisableReasonKind kind = isTooNew
					? ModDisableReasonKind.FormatTooNew
					: (isInvalidType ? ModDisableReasonKind.InvalidFieldType : ModDisableReasonKind.FormatInvalid);
				failure = ModManifestParseResult.Failure(attributionId, peekedName, kind, error, warnings);
				return false;
			}
			return true;
		}

		private static bool TryParseId(
			JObject root,
			string expectedFolderName,
			string attributionId,
			string peekedName,
			List<string> warnings,
			out string id,
			out ModManifestParseResult failure)
		{
			id = null;
			failure = null;
			if (!root.TryGetValue("id", StringComparison.Ordinal, out JToken token))
			{
				failure = ModManifestParseResult.Failure(attributionId, peekedName, ModDisableReasonKind.MissingRequiredField, "Missing required field 'id'.", warnings);
				return false;
			}
			if (token.Type != JTokenType.String)
			{
				failure = ModManifestParseResult.Failure(attributionId, peekedName, ModDisableReasonKind.InvalidFieldType, "Field 'id' must be a string.", warnings);
				return false;
			}

			string candidate = (string)token;
			if (!IsValidIdSyntax(candidate))
			{
				string reason = string.IsNullOrEmpty(candidate) || candidate.Length > ModManifest.MaxIdLength
					? "Mod id '" + candidate + "' must be 1.." + ModManifest.MaxIdLength + " characters."
					: "Mod id '" + candidate + "' must match [a-z0-9_]+.";
				ModDisableReasonKind kind = candidate != null && candidate.Length > ModManifest.MaxIdLength
					? ModDisableReasonKind.FieldTooLong
					: ModDisableReasonKind.InvalidId;
				failure = ModManifestParseResult.Failure(attributionId, peekedName, kind, reason, warnings);
				return false;
			}

			if (candidate == ModManifest.ReservedVanillaId)
			{
				failure = ModManifestParseResult.Failure(attributionId, peekedName, ModDisableReasonKind.ReservedId, "Mod id 'rs' is reserved for vanilla content.", warnings);
				return false;
			}

			if (expectedFolderName != null && !string.Equals(candidate, expectedFolderName, StringComparison.Ordinal))
			{
				failure = ModManifestParseResult.Failure(
					attributionId,
					peekedName,
					ModDisableReasonKind.FolderNameMismatch,
					"Mod id '" + candidate + "' does not match folder name '" + expectedFolderName + "'.",
					warnings);
				return false;
			}

			id = candidate;
			return true;
		}

		private static bool TryParseRequiredString(
			JObject root,
			string fieldName,
			string attributionId,
			string displayName,
			List<string> warnings,
			out string stringValue,
			out ModManifestParseResult failure)
		{
			stringValue = null;
			failure = null;
			if (!root.TryGetValue(fieldName, StringComparison.Ordinal, out JToken token))
			{
				failure = ModManifestParseResult.Failure(attributionId, displayName, ModDisableReasonKind.MissingRequiredField, "Missing required field '" + fieldName + "'.", warnings);
				return false;
			}
			if (token.Type != JTokenType.String)
			{
				failure = ModManifestParseResult.Failure(attributionId, displayName, ModDisableReasonKind.InvalidFieldType, "Field '" + fieldName + "' must be a string.", warnings);
				return false;
			}
			stringValue = (string)token;
			return true;
		}

		private static bool TryParseAuthors(
			JObject root,
			string attributionId,
			string displayName,
			List<string> warnings,
			out IReadOnlyList<string> authors,
			out ModManifestParseResult failure)
		{
			failure = null;
			if (!root.TryGetValue("authors", StringComparison.Ordinal, out JToken token))
			{
				authors = Array.Empty<string>();
				return true;
			}
			if (token.Type != JTokenType.Array)
			{
				authors = null;
				failure = ModManifestParseResult.Failure(attributionId, displayName, ModDisableReasonKind.InvalidFieldType, "Field 'authors' must be an array of strings.", warnings);
				return false;
			}

			var array = (JArray)token;
			if (array.Count > ModManifest.MaxAuthorsCount)
			{
				authors = null;
				failure = ModManifestParseResult.Failure(
					attributionId,
					displayName,
					ModDisableReasonKind.FieldTooLong,
					"Field 'authors' exceeds maximum of " + ModManifest.MaxAuthorsCount + " entries.",
					warnings);
				return false;
			}

			var list = new List<string>(array.Count);
			for (int index = 0; index < array.Count; index++)
			{
				if (array[index].Type != JTokenType.String)
				{
					authors = null;
					failure = ModManifestParseResult.Failure(attributionId, displayName, ModDisableReasonKind.InvalidFieldType, "All entries in 'authors' must be strings.", warnings);
					return false;
				}
				string author = (string)array[index];
				if (string.IsNullOrWhiteSpace(author))
				{
					authors = null;
					failure = ModManifestParseResult.Failure(attributionId, displayName, ModDisableReasonKind.InvalidFieldType, "Author entries must not be empty.", warnings);
					return false;
				}
				list.Add(author);
			}

			authors = list;
			return true;
		}

		private static bool TryParseDependencies(
			JObject root,
			string modId,
			string attributionId,
			string displayName,
			List<string> warnings,
			out IReadOnlyList<ModDependency> dependencies,
			out IReadOnlyDictionary<string, VersionRange> dependencyMap,
			out ModManifestParseResult failure)
		{
			failure = null;
			if (!root.TryGetValue("dependencies", StringComparison.Ordinal, out JToken token))
			{
				dependencies = Array.Empty<ModDependency>();
				dependencyMap = new Dictionary<string, VersionRange>(StringComparer.Ordinal);
				return true;
			}
			if (token.Type != JTokenType.Object)
			{
				dependencies = null;
				dependencyMap = null;
				failure = ModManifestParseResult.Failure(attributionId, displayName, ModDisableReasonKind.InvalidFieldType, "Field 'dependencies' must be an object mapping mod IDs to version ranges.", warnings);
				return false;
			}

			var map = new Dictionary<string, VersionRange>(StringComparer.Ordinal);
			var list = new List<ModDependency>();
			var obj = (JObject)token;
			var properties = new List<JProperty>();
			foreach (JProperty property in obj.Properties())
			{
				properties.Add(property);
			}
			properties.Sort((left, right) => string.CompareOrdinal(left.Name, right.Name));

			for (int index = 0; index < properties.Count; index++)
			{
				JProperty property = properties[index];
				string depId = property.Name;
				if (!IsValidIdSyntax(depId))
				{
					dependencies = null;
					dependencyMap = null;
					failure = ModManifestParseResult.Failure(attributionId, displayName, ModDisableReasonKind.InvalidId, "Invalid dependency id '" + depId + "'.", warnings);
					return false;
				}
				if (depId == ModManifest.ReservedVanillaId)
				{
					dependencies = null;
					dependencyMap = null;
					failure = ModManifestParseResult.Failure(attributionId, displayName, ModDisableReasonKind.ReservedId, "Cannot depend on reserved vanilla id 'rs'; use the 'game' field instead.", warnings);
					return false;
				}
				if (string.Equals(depId, modId, StringComparison.Ordinal))
				{
					dependencies = null;
					dependencyMap = null;
					failure = ModManifestParseResult.Failure(attributionId, displayName, ModDisableReasonKind.InvalidId, "Mod '" + modId + "' cannot list itself in 'dependencies'.", warnings);
					return false;
				}
				if (property.Value.Type != JTokenType.String)
				{
					dependencies = null;
					dependencyMap = null;
					failure = ModManifestParseResult.Failure(attributionId, displayName, ModDisableReasonKind.InvalidFieldType, "Dependency '" + depId + "' version range must be a string.", warnings);
					return false;
				}

				string rangeText = (string)property.Value;
				if (!VersionRange.TryParse(rangeText, out VersionRange range, out string rangeError))
				{
					dependencies = null;
					dependencyMap = null;
					failure = ModManifestParseResult.Failure(attributionId, displayName, ModDisableReasonKind.InvalidVersionRange, "Invalid version range for dependency '" + depId + "': " + rangeError, warnings);
					return false;
				}

				map.Add(depId, range);
				list.Add(new ModDependency(depId, range));
			}

			dependencies = list;
			dependencyMap = map;
			return true;
		}

		private static bool TryParseLoadAfter(
			JObject root,
			string modId,
			string attributionId,
			string displayName,
			List<string> warnings,
			out IReadOnlyList<string> loadAfter,
			out ModManifestParseResult failure)
		{
			failure = null;
			if (!root.TryGetValue("loadAfter", StringComparison.Ordinal, out JToken token))
			{
				loadAfter = Array.Empty<string>();
				return true;
			}
			if (token.Type != JTokenType.Array)
			{
				loadAfter = null;
				failure = ModManifestParseResult.Failure(attributionId, displayName, ModDisableReasonKind.InvalidFieldType, "Field 'loadAfter' must be an array of mod IDs.", warnings);
				return false;
			}

			var array = (JArray)token;
			var seen = new HashSet<string>(StringComparer.Ordinal);
			var list = new List<string>(array.Count);
			for (int index = 0; index < array.Count; index++)
			{
				if (array[index].Type != JTokenType.String)
				{
					loadAfter = null;
					failure = ModManifestParseResult.Failure(attributionId, displayName, ModDisableReasonKind.InvalidFieldType, "All entries in 'loadAfter' must be strings.", warnings);
					return false;
				}

				string targetId = (string)array[index];
				if (!IsValidIdSyntax(targetId))
				{
					loadAfter = null;
					failure = ModManifestParseResult.Failure(attributionId, displayName, ModDisableReasonKind.InvalidId, "Invalid 'loadAfter' mod id '" + targetId + "'.", warnings);
					return false;
				}
				if (targetId == ModManifest.ReservedVanillaId)
				{
					loadAfter = null;
					failure = ModManifestParseResult.Failure(attributionId, displayName, ModDisableReasonKind.ReservedId, "Field 'loadAfter' cannot reference reserved vanilla id 'rs'.", warnings);
					return false;
				}
				if (string.Equals(targetId, modId, StringComparison.Ordinal))
				{
					loadAfter = null;
					failure = ModManifestParseResult.Failure(attributionId, displayName, ModDisableReasonKind.InvalidId, "Mod '" + modId + "' cannot list itself in 'loadAfter'.", warnings);
					return false;
				}
				if (seen.Add(targetId))
				{
					list.Add(targetId);
				}
			}

			loadAfter = list;
			return true;
		}

		private static bool TryParseBundles(
			JObject root,
			string attributionId,
			string displayName,
			List<string> warnings,
			out IReadOnlyList<string> bundles,
			out ModManifestParseResult failure)
		{
			failure = null;
			if (!root.TryGetValue("bundles", StringComparison.Ordinal, out JToken token))
			{
				bundles = Array.Empty<string>();
				return true;
			}
			if (token.Type != JTokenType.Array)
			{
				bundles = null;
				failure = ModManifestParseResult.Failure(attributionId, displayName, ModDisableReasonKind.InvalidFieldType, "Field 'bundles' must be an array of strings.", warnings);
				return false;
			}

			var array = (JArray)token;
			var list = new List<string>(array.Count);
			for (int index = 0; index < array.Count; index++)
			{
				if (array[index].Type != JTokenType.String)
				{
					bundles = null;
					failure = ModManifestParseResult.Failure(attributionId, displayName, ModDisableReasonKind.InvalidFieldType, "All entries in 'bundles' must be strings.", warnings);
					return false;
				}
				string bundleName = (string)array[index];
				if (!ModPathSafety.TryValidateBundleName(bundleName, out string pathError))
				{
					bundles = null;
					failure = ModManifestParseResult.Failure(attributionId, displayName, ModDisableReasonKind.InvalidPath, "Invalid bundle name: " + pathError, warnings);
					return false;
				}
				list.Add(bundleName);
			}

			bundles = list;
			return true;
		}

		private static bool TryParseAssemblies(
			JObject root,
			string attributionId,
			string displayName,
			List<string> warnings,
			out IReadOnlyList<string> assemblies,
			out ModManifestParseResult failure)
		{
			failure = null;
			if (!root.TryGetValue("assemblies", StringComparison.Ordinal, out JToken token))
			{
				assemblies = Array.Empty<string>();
				return true;
			}
			if (token.Type != JTokenType.Array)
			{
				assemblies = null;
				failure = ModManifestParseResult.Failure(attributionId, displayName, ModDisableReasonKind.InvalidFieldType, "Field 'assemblies' must be an array of strings.", warnings);
				return false;
			}

			var array = (JArray)token;
			var list = new List<string>(array.Count);
			for (int index = 0; index < array.Count; index++)
			{
				if (array[index].Type != JTokenType.String)
				{
					assemblies = null;
					failure = ModManifestParseResult.Failure(attributionId, displayName, ModDisableReasonKind.InvalidFieldType, "All entries in 'assemblies' must be strings.", warnings);
					return false;
				}
				string assemblyPath = (string)array[index];
				if (!ModPathSafety.TryValidateRelativePath(assemblyPath, out string[] segments, out string pathError))
				{
					assemblies = null;
					failure = ModManifestParseResult.Failure(attributionId, displayName, ModDisableReasonKind.InvalidPath, "Invalid assembly path: " + pathError, warnings);
					return false;
				}
				string fileName = segments[segments.Length - 1];
				if (!fileName.EndsWith(DllExtension, StringComparison.OrdinalIgnoreCase) || fileName.Length <= DllExtension.Length)
				{
					assemblies = null;
					failure = ModManifestParseResult.Failure(
						attributionId,
						displayName,
						ModDisableReasonKind.InvalidPath,
						"Assembly path '" + assemblyPath + "' must name a .dll file.",
						warnings);
					return false;
				}
				list.Add(assemblyPath);
			}

			assemblies = list;
			return true;
		}
	}
}
