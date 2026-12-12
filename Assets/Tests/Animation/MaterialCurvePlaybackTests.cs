#if UNITY_EDITOR
using System.Collections;
using NUnit.Framework;
using RiseAndSwine.Modding;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace RiseAndSwine.AnimationTests
{
	/// <summary>Checks that a converted material curve fades a hat to the legacy colours.</summary>
	public sealed class MaterialCurvePlaybackTests
	{
		[UnityTest]
		public IEnumerator HatMaterialFadesToTheLegacyColours()
		{
			AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/AnimationClip/StarLevelMapTransition.anim");
			Material material = AssetDatabase.LoadAssetAtPath<Material>("Assets/Material/TransitionAtlas.mat");
			Assert.IsNotNull(clip, "StarLevelMapTransition");
			Assert.IsNotNull(material, "TransitionAtlas");
			var root = new GameObject("Hat");
			try
			{
				root.AddComponent<MeshRenderer>().sharedMaterial = material;
				AnimationPlayback playback = root.AddComponent<AnimationPlayback>();
				playback.AddClip(clip, "StarLevelMapTransition");
				using (var serialized = new SerializedObject(playback))
				{
					SerializedProperty curves = serialized.FindProperty("m_MaterialCurves");
					var bindings = new System.Collections.Generic.List<EditorCurveBinding>();
					foreach (EditorCurveBinding binding in AnimationUtility.GetCurveBindings(clip))
					{
						if (binding.type == typeof(Material))
						{
							bindings.Add(binding);
						}
					}
					curves.arraySize = bindings.Count;
					for (int i = 0; i < bindings.Count; i++)
					{
						SerializedProperty entry = curves.GetArrayElementAtIndex(i);
						entry.FindPropertyRelative("clip").stringValue = "StarLevelMapTransition";
						entry.FindPropertyRelative("path").stringValue = bindings[i].path;
						entry.FindPropertyRelative("property").stringValue = bindings[i].propertyName;
						entry.FindPropertyRelative("curve").animationCurveValue = AnimationUtility.GetEditorCurve(clip, bindings[i]);
					}
					serialized.ApplyModifiedPropertiesWithoutUndo();
				}
				Renderer renderer = root.GetComponent<Renderer>();
				PlaybackState state = playback["StarLevelMapTransition"];
				Assert.IsNotNull(state, "Hat state");
				state.Enabled = true;
				state.Weight = 1f;
				state.Time = 0f;
				playback.Sample();
				Color start = renderer.material.color;
				state.Time = 2f;
				playback.Sample();
				Color faded = renderer.material.color;
				Assert.AreEqual(1f, start.r, 1e-3f, "hat red at t=0");
				Assert.AreEqual(1f, start.g, 1e-3f, "hat green at t=0");
				Assert.AreEqual(1f, start.b, 1e-3f, "hat blue at t=0");
				Assert.AreEqual(0.863745f, faded.r, 1e-3f, "hat red at t=2");
				Assert.AreEqual(0.9474021f, faded.g, 1e-3f, "hat green at t=2");
				Assert.AreEqual(0.9172696f, faded.b, 1e-3f, "hat blue at t=2");
			}
			finally
			{
				UnityEngine.Object.DestroyImmediate(root);
			}
			yield return null;
		}
	}
}
#endif
