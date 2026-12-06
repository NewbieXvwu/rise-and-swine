using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

namespace RiseAndSwine.Tests.PlayModeSmoke
{
	/// <summary>
	/// Every domain reload in the Editor (each time Play mode starts) empties the
	/// game's static caches, and every Play mode session builds its UI and text
	/// objects again. Whatever one session made that cannot be unloaded afterwards
	/// stays until the Editor quits, and the integration Editor enters Play mode
	/// hundreds of times between restarts. The first session here makes those
	/// objects through the game's code and records them with every object they
	/// use that is not an asset (atlas textures, materials). The second only
	/// starts, so that its domain reload empties the caches. After it, with unused
	/// assets unloaded, none of the recorded objects may still exist.
	/// </summary>
	public sealed class PlayModeObjectLeakTests
	{
		private const string SupportTypeName = "RiseAndSwine.TestSupport.RuntimeObjectLeakTestSupport, Assembly-CSharp";
		private const string SessionKey = "RiseAndSwine.PlayModeObjectLeakTests.Session";
		private const string MadeKey = "RiseAndSwine.PlayModeObjectLeakTests.Made";
		private const int Sessions = 2;
		// Frames for the panel to lay out and draw its text.
		private const int DrawFrames = 3;

		// Entering and leaving Play mode reload the scripting domain. The test
		// runner then resumes this iterator at its last yield with its locals
		// lost, so the state crosses reloads in SessionState.
		[UnityTest]
		public IEnumerator RuntimeObjectsDoNotOutlivePlayMode()
		{
			SessionState.SetInt(SessionKey, 0);
			SessionState.EraseString(MadeKey);
			while (SessionState.GetInt(SessionKey, 0) < Sessions)
			{
				EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
				yield return new EnterPlayMode();

				if (SessionState.GetInt(SessionKey, 0) == 0)
				{
					Type support = Type.GetType(SupportTypeName, throwOnError: true);
					var objects = (UnityEngine.Object[])support.GetMethod("MakeRuntimeObjects").Invoke(null, null);
					for (int frame = 0; frame < DrawFrames; frame++)
					{
						yield return null;
					}
					SessionState.SetString(MadeKey, Record(objects));
				}
				yield return new ExitPlayMode();
				SessionState.SetInt(SessionKey, SessionState.GetInt(SessionKey, 0) + 1);
			}

			EditorUtility.UnloadUnusedAssetsImmediate();
			string made = SessionState.GetString(MadeKey, string.Empty);
			Assert.That(made, Is.Not.Empty, "The first Play mode session recorded no objects.");
			string left = StillLoaded(made);
			Assert.That(left, Is.Empty,
				"Objects made in Play mode survived a domain reload and unloading unused assets (type, name, hide flags):\n" + left);
		}

		[TearDown]
		public void EraseState()
		{
			SessionState.EraseInt(SessionKey);
			SessionState.EraseString(MadeKey);
		}

		// The made objects and the non-asset objects they use, one
		// "id<TAB>type 'name' (hide flags)" line each.
		private static string Record(UnityEngine.Object[] made)
		{
			var record = new StringBuilder();
			var seen = new HashSet<EntityId>();
			foreach (UnityEngine.Object item in EditorUtility.CollectDependencies(made))
			{
				if (item == null || EditorUtility.IsPersistent(item) || !seen.Add(item.GetEntityId()))
				{
					continue;
				}
				record.Append(EntityId.ToULong(item.GetEntityId()).ToString(CultureInfo.InvariantCulture)).Append('\t')
					.Append(item.GetType().FullName).Append(" '").Append(item.name).Append("' (").Append(item.hideFlags).Append(")\n");
			}
			return record.ToString();
		}

		private static string StillLoaded(string record)
		{
			var left = new StringBuilder();
			foreach (string line in record.Split('\n'))
			{
				int tab = line.IndexOf('\t');
				if (tab <= 0)
				{
					continue;
				}
				EntityId id = EntityId.FromULong(ulong.Parse(line.Substring(0, tab), CultureInfo.InvariantCulture));
				if (EditorUtility.EntityIdToObject(id) != null)
				{
					left.Append(line.Substring(tab + 1)).Append('\n');
				}
			}
			return left.ToString();
		}
	}
}
