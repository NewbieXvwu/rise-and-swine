#if UNITY_EDITOR
using System.Collections;
using NUnit.Framework;
using RiseAndSwine.Modding;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace RiseAndSwine.AnimationTests
{
	/// <summary>Checks the converted sandbox toggle against the legacy material alphas and transforms.</summary>
	public sealed class SandboxToggleParityTests
	{
		private const string PrefabPath = "Assets/Prefab/SandBox_Toggle.prefab";
		private const string ClipName = "Sandbox_Toggle";

		[UnityTest]
		public IEnumerator ConvertedToggleMatchesLegacyMaterialAlphasAndTransforms()
		{
			GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
			Assert.IsNotNull(prefab);
			System.Type databaseType = System.Type.GetType("RiseAndSwine.Ui.RuntimeSpriteDatabase, Assembly-CSharp", throwOnError: true);
			var database = new GameObject("SpriteDatabase").AddComponent(databaseType);
			GameObject converted = Object.Instantiate(prefab);
			GameObject legacy = Object.Instantiate(prefab);
			AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/AnimationClip/Sandbox_Toggle.anim");
			AnimationClip legacyClip = Object.Instantiate(clip);
			legacyClip.legacy = true;
			try
			{
				AnimationPlayback convertedPlayback = converted.GetComponentInChildren<AnimationPlayback>(true);
				Assert.IsNotNull(convertedPlayback);
				Animation animation = legacy.AddComponent<Animation>();
				AnimationPlayback legacyPlayback = legacy.GetComponentInChildren<AnimationPlayback>(true);
				Assert.IsNotNull(legacyPlayback);
				legacyPlayback.enabled = false;
				animation.playAutomatically = false;
				animation.AddClip(legacyClip, ClipName);
				animation.clip = legacyClip;
				Renderer[] convertedRenderers = Renderers(converted);
				Renderer[] legacyRenderers = Renderers(legacy);
				foreach (float time in new[] { 0.25f, 0.5f, 0.75f })
				{
					PlaybackState state = convertedPlayback[ClipName];
					Assert.IsNotNull(state);
					state.Enabled = true;
					state.Weight = 1f;
					state.Time = time;
					convertedPlayback.Sample();
					AnimationState legacyState = animation[ClipName];
					legacyState.enabled = true;
					legacyState.weight = 1f;
					legacyState.time = time;
					animation.Sample();
					yield return null;
					for (int i = 0; i < convertedRenderers.Length; i++)
					{
						Assert.AreEqual(legacyRenderers[i].material.color.a, convertedRenderers[i].material.color.a, 0.02f, "alpha " + i + " at " + time);
					}
					Assert.AreEqual(legacy.transform.localScale, converted.transform.localScale, "scale at " + time);
				}
			}
			finally
			{
				Object.Destroy(converted);
				Object.Destroy(legacy);
				Object.Destroy(legacyClip);
				Object.Destroy(database.gameObject);
			}
		}

		private static Renderer[] Renderers(GameObject root)
		{
			return new[]
			{
				root.transform.Find("Episode_Icon/Episode_Icon_unactive").GetComponent<Renderer>(),
				root.transform.Find("SandBox_Icon/SandBox_Icon_unactive").GetComponent<Renderer>(),
			};
		}
	}
}
#endif
