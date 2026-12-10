using System;
using System.Collections.Generic;
using System.IO;
using RiseAndSwine.Modding;
using UnityEngine;

namespace RiseAndSwine.ModLoader
{
	/// <summary>
	/// Configuration supplied to <see cref="ModResolver.Resolve" /> describing the
	/// active API version, game version, platform target, capabilities, and enabled IDs.
	/// </summary>
	public sealed class ModResolveOptions
	{
		/// <summary>
		/// The running game's modding API version, parsed from <see cref="ModdingApi.Version" />;
		/// <see cref="ForCurrentRuntime" /> uses it when no version is passed.
		/// </summary>
		public static readonly SemVer CurrentApiVersion = SemVer.Parse(ModdingApi.Version);

		/// <summary>
		/// Creates resolution options with explicit runtime parameters.
		/// <paramref name="enabledModIds" /> is required so callers cannot accidentally enable
		/// every installed mod; pass an empty collection when no mods are enabled.
		/// </summary>
		public ModResolveOptions(
			SemVer apiVersion,
			SemVer? gameVersion,
			string bundleTarget,
			bool codeModsSupported,
			IReadOnlyCollection<string> enabledModIds,
			IModLog log = null)
		{
			if (enabledModIds == null)
			{
				throw new ArgumentNullException(nameof(enabledModIds), "Enabled mod IDs must be provided explicitly (use an empty collection for none).");
			}
			ApiVersion = apiVersion;
			GameVersion = gameVersion;
			BundleTarget = string.IsNullOrEmpty(bundleTarget)
				? ModLoaderCapabilities.CurrentBundleTarget
				: bundleTarget;
			CodeModsSupported = codeModsSupported;
			EnabledModIds = enabledModIds;
			Log = log ?? UnityModLog.Default;
		}

		/// <summary>Current <c>RiseAndSwine.Modding</c> API semantic version.</summary>
		public SemVer ApiVersion { get; }

		/// <summary>Current game version (typically parsed from <c>Application.version</c>).</summary>
		public SemVer? GameVersion { get; }

		/// <summary>Unity BuildTarget directory name used to locate platform AssetBundles.</summary>
		public string BundleTarget { get; }

		/// <summary>Whether code mods can be loaded in the current build.</summary>
		public bool CodeModsSupported { get; }

		/// <summary>
		/// Required set of enabled mod IDs from the active profile. An empty collection
		/// marks every installed mod as disabled (<see cref="ModDisableReasonKind.NotEnabled" />).
		/// </summary>
		public IReadOnlyCollection<string> EnabledModIds { get; }

		/// <summary>Logger for newly discovered resolution errors.</summary>
		public IModLog Log { get; }

		/// <summary>
		/// Builds options using <see cref="Application.version" /> and
		/// <see cref="ModLoaderCapabilities" /> for the active runtime.
		/// </summary>
		public static ModResolveOptions ForCurrentRuntime(
			IReadOnlyCollection<string> enabledModIds,
			SemVer? apiVersion = null,
			IModLog log = null)
		{
			SemVer? gameVersion = SemVer.TryParse(Application.version, out SemVer parsedGameVersion)
				? parsedGameVersion
				: (SemVer?)null;
			return new ModResolveOptions(
				apiVersion ?? CurrentApiVersion,
				gameVersion,
				ModLoaderCapabilities.CurrentBundleTarget,
				ModLoaderCapabilities.CodeMods,
				enabledModIds,
				log);
		}
	}

	/// <summary>
	/// Final resolution outcome for one discovered mod, either loadable in
	/// <see cref="ModResolutionResult.LoadOrder" /> or disabled with its first reason.
	/// </summary>
	public sealed class ResolvedMod
	{
		internal ResolvedMod(
			DiscoveredMod discovered,
			bool isLoaded,
			ModDisableReasonKind disableReasonKind,
			string disableReason,
			IReadOnlyList<string> resolvedBundlePaths,
			IReadOnlyList<string> resolvedAssemblyPaths)
		{
			Discovered = discovered;
			IsLoaded = isLoaded;
			DisableReasonKind = disableReasonKind;
			DisableReason = disableReason;
			ResolvedBundlePaths = resolvedBundlePaths ?? Array.Empty<string>();
			ResolvedAssemblyPaths = resolvedAssemblyPaths ?? Array.Empty<string>();
		}

		/// <summary>Underlying discovered mod record.</summary>
		public DiscoveredMod Discovered { get; }

		/// <summary>Mod ID (or folder name attribution on failed discovery).</summary>
		public string Id => Discovered.Id;

		/// <summary>Validated manifest when available; otherwise null.</summary>
		public ModManifest Manifest => Discovered.Manifest;

		/// <summary>True when this mod passed all checks and sits in <see cref="ModResolutionResult.LoadOrder" />.</summary>
		public bool IsLoaded { get; }

		/// <summary>True when <see cref="IsLoaded" /> is false.</summary>
		public bool IsDisabled => !IsLoaded;

		/// <summary>First reason category explaining why this mod was disabled, or <see cref="ModDisableReasonKind.None" />.</summary>
		public ModDisableReasonKind DisableReasonKind { get; }

		/// <summary>First human-readable reason explaining why this mod was disabled, or null when loaded.</summary>
		public string DisableReason { get; }

		/// <summary>
		/// Platform bundle paths verified for <see cref="ModResolveOptions.BundleTarget" /> when
		/// <see cref="IsLoaded" /> is true. L4/L5 must still re-check with
		/// <see cref="ModPathSafety.TryResolveInsideMod" /> immediately before opening files (TOCTOU).
		/// </summary>
		public IReadOnlyList<string> ResolvedBundlePaths { get; }

		/// <summary>
		/// Assembly paths verified when <see cref="IsLoaded" /> is true and code mods are supported.
		/// C1 must still re-check with <see cref="ModPathSafety.TryResolveInsideMod" /> immediately before loading.
		/// </summary>
		public IReadOnlyList<string> ResolvedAssemblyPaths { get; }
	}

	/// <summary>
	/// Deterministic dependency resolution and topological load order for a set of mods.
	/// </summary>
	public sealed class ModResolutionResult
	{
		internal ModResolutionResult(
			IReadOnlyList<ResolvedMod> loadOrder,
			IReadOnlyList<ResolvedMod> allMods,
			IReadOnlyList<string> missingEnabledIds)
		{
			LoadOrder = loadOrder;
			AllMods = allMods;
			MissingEnabledIds = missingEnabledIds;
		}

		/// <summary>Loadable mods sorted topologically with ordinal ID tie-breaking.</summary>
		public IReadOnlyList<ResolvedMod> LoadOrder { get; }

		/// <summary>All discovered mods (both loaded and disabled) sorted deterministically by ID/folder.</summary>
		public IReadOnlyList<ResolvedMod> AllMods { get; }

		/// <summary>Mod IDs requested in <see cref="ModResolveOptions.EnabledModIds" /> that are not installed.</summary>
		public IReadOnlyList<string> MissingEnabledIds { get; }
	}

	/// <summary>
	/// Filters discovered mods for compatibility and capabilities, propagates dependency
	/// failures, removes dependency/<c>loadAfter</c> cycles, and produces a deterministic
	/// topological load order independent of filesystem enumeration order.
	/// </summary>
	public static class ModResolver
	{
		private sealed class ModState
		{
			public readonly DiscoveredMod Discovered;
			public bool Active;
			public ModDisableReasonKind DisableKind;
			public string DisableReason;
			public IReadOnlyList<string> ResolvedBundlePaths = Array.Empty<string>();
			public IReadOnlyList<string> ResolvedAssemblyPaths = Array.Empty<string>();

			public ModState(DiscoveredMod discovered)
			{
				Discovered = discovered;
				if (!discovered.IsValid)
				{
					Active = false;
					DisableKind = discovered.ErrorKind;
					DisableReason = discovered.ErrorMessage;
				}
				else
				{
					Active = true;
					DisableKind = ModDisableReasonKind.None;
					DisableReason = null;
				}
			}
		}

		/// <summary>
		/// Resolves and orders the mods from <paramref name="discovery" /> using <paramref name="options" />.
		/// </summary>
		public static ModResolutionResult Resolve(ModDiscoveryResult discovery, ModResolveOptions options)
		{
			if (discovery == null)
			{
				throw new ArgumentNullException(nameof(discovery));
			}
			return Resolve(discovery.Mods, options);
		}

		/// <summary>
		/// Resolves and orders an arbitrary enumeration of <see cref="DiscoveredMod" /> entries
		/// deterministically regardless of input order.
		/// </summary>
		public static ModResolutionResult Resolve(IReadOnlyList<DiscoveredMod> discoveredMods, ModResolveOptions options)
		{
			if (discoveredMods == null)
			{
				throw new ArgumentNullException(nameof(discoveredMods));
			}
			if (options == null)
			{
				throw new ArgumentNullException(nameof(options));
			}

			IModLog log = options.Log ?? UnityModLog.Default;

			var states = new List<ModState>(discoveredMods.Count);
			for (int index = 0; index < discoveredMods.Count; index++)
			{
				states.Add(new ModState(discoveredMods[index]));
			}

			// Canonicalize input order up front so every step (including duplicate detection,
			// dependency failure attribution, and logging) is invariant to enumeration order.
			states.Sort((left, right) =>
			{
				int idCompare = string.CompareOrdinal(left.Discovered.Id, right.Discovered.Id);
				return idCompare != 0
					? idCompare
					: string.CompareOrdinal(left.Discovered.FolderName, right.Discovered.FolderName);
			});

			var byId = new Dictionary<string, ModState>(StringComparer.Ordinal);
			var discoveredIds = new HashSet<string>(StringComparer.Ordinal);
			for (int index = 0; index < states.Count; index++)
			{
				ModState state = states[index];
				discoveredIds.Add(state.Discovered.Id);
				if (!state.Active)
				{
					continue;
				}
				string id = state.Discovered.Id;
				if (byId.ContainsKey(id))
				{
					Disable(state, ModDisableReasonKind.DuplicateId, "Duplicate mod id '" + id + "' in folder '" + state.Discovered.FolderName + "'.", log);
					continue;
				}
				byId.Add(id, state);
			}

			// Defensive fallback to empty ("none") if an options subclass or custom instance supplied null.
			var enabledSet = options.EnabledModIds != null
				? new HashSet<string>(options.EnabledModIds, StringComparer.Ordinal)
				: new HashSet<string>(StringComparer.Ordinal);
			var sortedEnabled = new List<string>(enabledSet);
			sortedEnabled.Sort(StringComparer.Ordinal);
			var missingEnabledIds = new List<string>();
			for (int index = 0; index < sortedEnabled.Count; index++)
			{
				string enabledId = sortedEnabled[index];
				if (!discoveredIds.Contains(enabledId))
				{
					missingEnabledIds.Add(enabledId);
					log.LogError(enabledId, "Enabled mod '" + enabledId + "' is not installed.");
				}
			}

			for (int index = 0; index < states.Count; index++)
			{
				ModState state = states[index];
				if (!state.Active)
				{
					continue;
				}

				if (!enabledSet.Contains(state.Discovered.Id))
				{
					// Unchecked mods in a profile are disabled by choice, not an error log.
					state.Active = false;
					state.DisableKind = ModDisableReasonKind.NotEnabled;
					state.DisableReason = "Mod is disabled in the active profile.";
					continue;
				}

				EvaluateCompatibility(state, options, log);
			}

			PropagateDependencyFailures(states, byId, log);
			RemoveCyclesAndPropagate(states, byId, log);

			List<ModState> orderedStates = TopologicalSort(states, byId);
			var loadOrder = new List<ResolvedMod>(orderedStates.Count);
			var resolvedByState = new Dictionary<ModState, ResolvedMod>();
			for (int index = 0; index < orderedStates.Count; index++)
			{
				ModState state = orderedStates[index];
				var resolved = new ResolvedMod(
					state.Discovered,
					true,
					ModDisableReasonKind.None,
					null,
					state.ResolvedBundlePaths,
					state.ResolvedAssemblyPaths);
				loadOrder.Add(resolved);
				resolvedByState[state] = resolved;
			}

			var allMods = new List<ResolvedMod>(states.Count);
			for (int index = 0; index < states.Count; index++)
			{
				ModState state = states[index];
				// A mod that was not resolved is listed with its disable reason.
				if (resolvedByState.TryGetValue(state, out ResolvedMod loaded))
				{
					allMods.Add(loaded);
				}
				else
				{
					allMods.Add(new ResolvedMod(
						state.Discovered,
						false,
						state.DisableKind,
						state.DisableReason,
						Array.Empty<string>(),
						Array.Empty<string>()));
				}
			}

			return new ModResolutionResult(loadOrder, allMods, missingEnabledIds);
		}

		private static void EvaluateCompatibility(ModState state, ModResolveOptions options, IModLog log)
		{
			ModManifest manifest = state.Discovered.Manifest;
			if (!manifest.Api.IsSatisfiedBy(options.ApiVersion))
			{
				Disable(
					state,
					ModDisableReasonKind.ApiVersionMismatch,
					"Requires Modding API '" + manifest.Api.Raw + "', but current version is '" + options.ApiVersion + "'.",
					log);
				return;
			}

			if (manifest.Game.HasValue)
			{
				if (!options.GameVersion.HasValue)
				{
					Disable(
						state,
						ModDisableReasonKind.GameVersionMismatch,
						"Requires game version '" + manifest.Game.Value.Raw + "', but current game version is unavailable.",
						log);
					return;
				}
				if (!manifest.Game.Value.IsSatisfiedBy(options.GameVersion.Value))
				{
					Disable(
						state,
						ModDisableReasonKind.GameVersionMismatch,
						"Requires game version '" + manifest.Game.Value.Raw + "', but current version is '" + options.GameVersion.Value + "'.",
						log);
					return;
				}
			}

			if (state.Discovered.IsCodeMod && !options.CodeModsSupported)
			{
				Disable(
					state,
					ModDisableReasonKind.CodeModsNotSupported,
					"Code mods cannot be loaded in this build.",
					log);
				return;
			}

			string directoryPath = state.Discovered.DirectoryPath;
			if (!string.IsNullOrEmpty(directoryPath))
			{
				var bundlePaths = new List<string>(manifest.Bundles.Count);
				for (int bundleIndex = 0; bundleIndex < manifest.Bundles.Count; bundleIndex++)
				{
					string bundleName = manifest.Bundles[bundleIndex];
					if (!ModPathSafety.TryValidateBundleName(bundleName, out string bundleNameError))
					{
						Disable(state, ModDisableReasonKind.InvalidPath, "Invalid bundle name: " + bundleNameError, log);
						return;
					}
					string relativeBundle = "bundles/" + options.BundleTarget + "/" + bundleName;
					if (!ModPathSafety.TryResolveInsideMod(
						directoryPath,
						relativeBundle,
						out string resolvedBundlePath,
						out ModDisableReasonKind pathFailKind,
						out string pathError))
					{
						Disable(state, pathFailKind, pathError, log);
						return;
					}
					if (!File.Exists(resolvedBundlePath))
					{
						Disable(
							state,
							ModDisableReasonKind.MissingBundle,
							"Missing asset bundle '" + bundleName + "' for platform '" + options.BundleTarget + "'.",
							log);
						return;
					}
					bundlePaths.Add(resolvedBundlePath);
				}
				state.ResolvedBundlePaths = bundlePaths;

				if (options.CodeModsSupported)
				{
					var assemblyPaths = new List<string>(manifest.Assemblies.Count);
					for (int asmIndex = 0; asmIndex < manifest.Assemblies.Count; asmIndex++)
					{
						string assemblyRelative = manifest.Assemblies[asmIndex];
						if (!ModPathSafety.TryResolveInsideMod(
							directoryPath,
							assemblyRelative,
							out string resolvedAssemblyPath,
							out ModDisableReasonKind pathFailKind,
							out string pathError))
						{
							Disable(state, pathFailKind, pathError, log);
							return;
						}
						if (!File.Exists(resolvedAssemblyPath))
						{
							Disable(
								state,
								ModDisableReasonKind.MissingAssembly,
								"Missing assembly file '" + assemblyRelative + "'.",
								log);
							return;
						}
						assemblyPaths.Add(resolvedAssemblyPath);
					}
					state.ResolvedAssemblyPaths = assemblyPaths;
				}
			}
		}

		private static void PropagateDependencyFailures(
			List<ModState> states,
			Dictionary<string, ModState> byId,
			IModLog log)
		{
			bool changed;
			do
			{
				changed = false;
				for (int index = 0; index < states.Count; index++)
				{
					ModState state = states[index];
					if (!state.Active)
					{
						continue;
					}

					IReadOnlyList<ModDependency> dependencies = state.Discovered.Manifest.Dependencies;
					for (int depIndex = 0; depIndex < dependencies.Count; depIndex++)
					{
						ModDependency dependency = dependencies[depIndex];
						if (!byId.TryGetValue(dependency.Id, out ModState target))
						{
							// Disable records the reason in the load log and the Mods page.
							Disable(
								state,
								ModDisableReasonKind.MissingDependency,
								"Missing required dependency '" + dependency.Id + "'.",
								log);
							changed = true;
							break;
						}

						if (!target.Active)
						{
							Disable(
								state,
								ModDisableReasonKind.DependencyDisabled,
								"Dependency '" + dependency.Id + "' is disabled: " + target.DisableReason,
								log);
							changed = true;
							break;
						}

						if (!dependency.Range.IsSatisfiedBy(target.Discovered.Manifest.Version))
						{
							Disable(
								state,
								ModDisableReasonKind.DependencyVersionMismatch,
								"Dependency '" + dependency.Id + "' version '" + target.Discovered.Manifest.Version + "' does not satisfy '" + dependency.Range.Raw + "'.",
								log);
							changed = true;
							break;
						}
					}
				}
			}
			while (changed);
		}

		private static void RemoveCyclesAndPropagate(
			List<ModState> states,
			Dictionary<string, ModState> byId,
			IModLog log)
		{
			List<string> activeIds = CollectActiveIds(states);
			if (activeIds.Count == 0)
			{
				return;
			}

			Dictionary<string, List<string>> outgoing = BuildSortedOutgoingGraph(activeIds, byId);
			List<List<string>> sccs = FindStronglyConnectedComponents(activeIds, outgoing);

			var cycleDisableReasons = new Dictionary<string, string>(StringComparer.Ordinal);
			for (int sccIndex = 0; sccIndex < sccs.Count; sccIndex++)
			{
				List<string> component = sccs[sccIndex];
				bool isCycle = component.Count > 1
					|| (component.Count == 1 && outgoing[component[0]].Contains(component[0]));
				if (!isCycle)
				{
					continue;
				}

				component.Sort(StringComparer.Ordinal);
				string cycleSummary = "Dependency or loadAfter cycle involving: " + string.Join(", ", component) + ".";
				for (int memberIndex = 0; memberIndex < component.Count; memberIndex++)
				{
					cycleDisableReasons[component[memberIndex]] = cycleSummary;
				}
			}

			if (cycleDisableReasons.Count == 0)
			{
				return;
			}

			for (int index = 0; index < activeIds.Count; index++)
			{
				string id = activeIds[index];
				// Only the mods on a cycle have a reason.
				if (cycleDisableReasons.TryGetValue(id, out string reason))
				{
					Disable(byId[id], ModDisableReasonKind.DependencyCycle, reason, log);
				}
			}

			// Hard dependencies on mods disabled by a cycle must also be disabled;
			// soft loadAfter edges targeting disabled cycle mods simply drop out.
			PropagateDependencyFailures(states, byId, log);
		}

		private static List<ModState> TopologicalSort(List<ModState> states, Dictionary<string, ModState> byId)
		{
			List<string> activeIds = CollectActiveIds(states);
			Dictionary<string, List<string>> outgoing = BuildSortedOutgoingGraph(activeIds, byId);

			var indegree = new Dictionary<string, int>(activeIds.Count, StringComparer.Ordinal);
			for (int index = 0; index < activeIds.Count; index++)
			{
				indegree[activeIds[index]] = 0;
			}

			for (int index = 0; index < activeIds.Count; index++)
			{
				string fromId = activeIds[index];
				List<string> targets = outgoing[fromId];
				for (int targetIndex = 0; targetIndex < targets.Count; targetIndex++)
				{
					indegree[targets[targetIndex]]++;
				}
			}

			var ready = new SortedSet<string>(StringComparer.Ordinal);
			for (int index = 0; index < activeIds.Count; index++)
			{
				string id = activeIds[index];
				if (indegree[id] == 0)
				{
					ready.Add(id);
				}
			}

			var ordered = new List<ModState>(activeIds.Count);
			while (ready.Count > 0)
			{
				string nextId = ready.Min;
				ready.Remove(nextId);
				ordered.Add(byId[nextId]);

				List<string> targets = outgoing[nextId];
				for (int targetIndex = 0; targetIndex < targets.Count; targetIndex++)
				{
					string targetId = targets[targetIndex];
					int remaining = indegree[targetId] - 1;
					indegree[targetId] = remaining;
					if (remaining == 0)
					{
						ready.Add(targetId);
					}
				}
			}

			return ordered;
		}

		private static List<string> CollectActiveIds(List<ModState> states)
		{
			var activeIds = new List<string>();
			for (int index = 0; index < states.Count; index++)
			{
				if (states[index].Active)
				{
					activeIds.Add(states[index].Discovered.Id);
				}
			}
			activeIds.Sort(StringComparer.Ordinal);
			return activeIds;
		}

		private static Dictionary<string, List<string>> BuildSortedOutgoingGraph(
			List<string> activeIds,
			Dictionary<string, ModState> byId)
		{
			var activeSet = new HashSet<string>(activeIds, StringComparer.Ordinal);
			var edgeSets = new Dictionary<string, HashSet<string>>(activeIds.Count, StringComparer.Ordinal);
			for (int index = 0; index < activeIds.Count; index++)
			{
				edgeSets[activeIds[index]] = new HashSet<string>(StringComparer.Ordinal);
			}

			for (int index = 0; index < activeIds.Count; index++)
			{
				string modId = activeIds[index];
				ModManifest manifest = byId[modId].Discovered.Manifest;

				for (int depIndex = 0; depIndex < manifest.Dependencies.Count; depIndex++)
				{
					string depId = manifest.Dependencies[depIndex].Id;
					if (activeSet.Contains(depId))
					{
						edgeSets[depId].Add(modId);
					}
				}

				for (int afterIndex = 0; afterIndex < manifest.LoadAfter.Count; afterIndex++)
				{
					string afterId = manifest.LoadAfter[afterIndex];
					if (activeSet.Contains(afterId))
					{
						edgeSets[afterId].Add(modId);
					}
				}
			}

			var sortedGraph = new Dictionary<string, List<string>>(activeIds.Count, StringComparer.Ordinal);
			for (int index = 0; index < activeIds.Count; index++)
			{
				string id = activeIds[index];
				var list = new List<string>(edgeSets[id]);
				list.Sort(StringComparer.Ordinal);
				sortedGraph[id] = list;
			}
			return sortedGraph;
		}

		private static List<List<string>> FindStronglyConnectedComponents(
			List<string> vertices,
			Dictionary<string, List<string>> outgoing)
		{
			var discoveryIndex = new Dictionary<string, int>(vertices.Count, StringComparer.Ordinal);
			var lowLink = new Dictionary<string, int>(vertices.Count, StringComparer.Ordinal);
			var onStack = new HashSet<string>(StringComparer.Ordinal);
			var stack = new Stack<string>();
			var components = new List<List<string>>();
			int nextIndex = 0;

			void Visit(string vertex)
			{
				discoveryIndex[vertex] = nextIndex;
				lowLink[vertex] = nextIndex;
				nextIndex++;
				stack.Push(vertex);
				onStack.Add(vertex);

				List<string> neighbors = outgoing[vertex];
				for (int neighborIndex = 0; neighborIndex < neighbors.Count; neighborIndex++)
				{
					string neighbor = neighbors[neighborIndex];
					if (!discoveryIndex.ContainsKey(neighbor))
					{
						Visit(neighbor);
						if (lowLink[neighbor] < lowLink[vertex])
						{
							lowLink[vertex] = lowLink[neighbor];
						}
					}
					else if (onStack.Contains(neighbor))
					{
						if (discoveryIndex[neighbor] < lowLink[vertex])
						{
							lowLink[vertex] = discoveryIndex[neighbor];
						}
					}
				}

				if (lowLink[vertex] == discoveryIndex[vertex])
				{
					var component = new List<string>();
					while (true)
					{
						string popped = stack.Pop();
						onStack.Remove(popped);
						component.Add(popped);
						if (popped == vertex)
						{
							break;
						}
					}
					components.Add(component);
				}
			}

			for (int index = 0; index < vertices.Count; index++)
			{
				string vertex = vertices[index];
				if (!discoveryIndex.ContainsKey(vertex))
				{
					Visit(vertex);
				}
			}

			return components;
		}

		private static void Disable(ModState state, ModDisableReasonKind kind, string reason, IModLog log)
		{
			if (!state.Active)
			{
				return;
			}
			state.Active = false;
			state.DisableKind = kind;
			state.DisableReason = reason;
			log.LogError(state.Discovered.Id, reason);
		}
	}
}
