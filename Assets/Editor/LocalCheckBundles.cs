using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using RiseAndSwine.EditorTools;
using UnityEditor;
using UnityEngine;

namespace RiseAndSwine.LocalCheck
{
	/// <summary>
	/// The asset bundles staged in StreamingAssets/AssetBundles for the local
	/// Unity check (tools/ci/local-unity-check.sh), which calls these through
	/// `unity command script eval` after the tree under test has compiled.
	/// Git ignores the staged bundles, so they stay from one checkout to the next,
	/// and a bundle binds each MonoScript by assembly, namespace and class name:
	/// bundles built for another tree load with missing scripts, which looks like
	/// a physics regression. tools/ci/staged_bundles.py keeps the key of the staged
	/// set and the cache of earlier sets.
	/// </summary>
	public static class LocalCheckBundles
	{
		// Bump it when what the key covers or how Rebuild builds changes.
		private const int Format = 1;

		// A hash of what the staged bundles are built from: the identity of every
		// runtime script, the assets of every bundle with everything they depend
		// on, the code that builds them, the Unity version and the build target.
		// A change to a script's code alone does not change it, unless a bundled
		// asset depends on that script.
		public static string Key()
		{
			BuildTarget target = EditorUserBuildSettings.activeBuildTarget;
			var text = new StringBuilder();
			text.Append("format ").Append(Format).Append('\n');
			text.Append("unity ").Append(Application.unityVersion).Append('\n');
			text.Append("target ").Append(target).Append('\n');

			var scripts = new SortedSet<string>(StringComparer.Ordinal);
			foreach (MonoScript script in MonoImporter.GetAllRuntimeMonoScripts())
			{
				Type type = script.GetClass();
				// A script without a class still goes into a bundle that uses it.
				scripts.Add(type == null
					? "no class: " + AssetDatabase.GetAssetPath(script) + " " + script.name
					: type.Assembly.GetName().Name + " " + type.FullName);
			}
			foreach (string script in scripts)
				text.Append("script ").Append(script).Append('\n');

			var assets = new List<string>();
			foreach (string bundle in AssetDatabase.GetAllAssetBundleNames().OrderBy(name => name, StringComparer.Ordinal))
			{
				foreach (string path in AssetDatabase.GetAssetPathsFromAssetBundle(bundle).OrderBy(path => path, StringComparer.Ordinal))
				{
					text.Append("bundle ").Append(bundle).Append(' ').Append(path).Append('\n');
					assets.Add(path);
				}
			}
			// GetAssetDependencyHash covers an asset's file, import settings and
			// importer, not what it references, so every dependency is listed.
			foreach (string path in AssetDatabase.GetDependencies(assets.ToArray(), true).Distinct().OrderBy(path => path, StringComparer.Ordinal))
				text.Append("input ").Append(path).Append(' ').Append(AssetDatabase.GetAssetDependencyHash(path)).Append('\n');

			foreach (string name in new[] { nameof(CreateAssetBundles), nameof(ReleaseBuildSteps) })
			{
				// Throws when the file has moved, so the check fails instead of
				// leaving the build code out of the key.
				byte[] source = File.ReadAllBytes(Path.Combine("Assets", "Editor", name + ".cs"));
				text.Append("builder ").Append(name).Append(' ').Append(Hex(source)).Append('\n');
			}

			return Hex(Encoding.UTF8.GetBytes(text.ToString()));
		}

		// Builds every bundle from scratch, as the Assets > Build AssetBundles menu
		// does on a fresh Library, and stages it. The incremental build is not
		// used: whether it rebuilds a bundle whose scripts only changed assembly
		// or namespace has not been checked, and a full build takes seconds.
		// staged_bundles.py has emptied the staged folder first, so no bundle the
		// tree no longer has stays behind.
		public static string Rebuild()
		{
			BuildTarget target = EditorUserBuildSettings.activeBuildTarget;
			string output = Path.GetFullPath(Path.Combine("Library", "AssetBundles", target.ToString()));
			if (Directory.Exists(output))
				Directory.Delete(output, true);
			ReleaseBuildSteps.StageAssetBundles(target, output);
			return "staged for " + target;
		}

		private static string Hex(byte[] data)
		{
			using (var sha = SHA256.Create())
				return string.Concat(sha.ComputeHash(data).Select(b => b.ToString("x2")));
		}
	}
}
