#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using RiseAndSwine.Modding;
using UnityEditor;
using UnityEngine;

public sealed class AnimationPlaybackConverterParityTests
{
	private const string Fixture = "Assets/Tests/AnimationEditor/ConverterParityFixture.prefab";
	private const string GuardFixture = "Assets/Tests/AnimationEditor/ConverterGuardFixture.prefab";
	private const string MaterialFixture = "Assets/Tests/AnimationEditor/ConverterMaterialFixture.prefab";
	private const string MaterialClip = "Assets/Tests/AnimationEditor/ConverterMaterialClip.anim";
	private const string ParityClip = "Assets/Tests/AnimationEditor/ConverterParityClip.anim";
	private const string ReferenceSource = "Assets/Tests/AnimationEditor/ConverterReferenceSource.prefab";
	private const string ReferenceProbe = "Assets/Tests/AnimationEditor/ConverterReferenceProbe.prefab";
	private const string RerunClip = "Assets/Tests/AnimationEditor/ConverterRerunClip.anim";
	private const string RerunPrefab = "Assets/Tests/AnimationEditor/ConverterRerunPrefab.prefab";

	[Test]
	public void ConverterCopiesDisabledPlaybackAndRendererCurves()
	{
		AssetDatabase.DeleteAsset(Fixture);
		AssetDatabase.DeleteAsset(ParityClip);
		var clip = new AnimationClip { name = "ConverterParity", legacy = true };
		AnimationUtility.SetEditorCurve(clip, new EditorCurveBinding { path = "PupilLeft", type = typeof(MeshRenderer), propertyName = "m_Enabled" },
			AnimationCurve.Linear(0f, 1f, 1f, 0f));
		AnimationUtility.SetEditorCurve(clip, new EditorCurveBinding { path = "", type = typeof(Animation), propertyName = "m_Enabled" },
			AnimationCurve.Linear(0f, 1f, 1f, 0f));
		AssetDatabase.CreateAsset(clip, ParityClip);
		var source = new GameObject("parity");
		Animation sourceAnimation = source.AddComponent<Animation>();
		sourceAnimation.AddClip(clip, clip.name);
		sourceAnimation.clip = clip;
		sourceAnimation.playAutomatically = true;
		sourceAnimation.enabled = false;
		PrefabUtility.SaveAsPrefabAsset(source, Fixture);
		UnityEngine.Object.DestroyImmediate(source);
		AssetDatabase.ImportAsset(Fixture);
		GameObject before = AssetDatabase.LoadAssetAtPath<GameObject>(Fixture);
		Assert.IsNotNull(before, "fixture loaded");
		Assert.AreEqual(1, before.GetComponentsInChildren<Animation>(true).Length, "fixture animation");
		object report = null;
		try
		{
			report = Convert(Fixture);
			Assert.Greater(Field<int>(report, report.GetType().GetField("Converted", BindingFlags.Public | BindingFlags.Instance)), 0, report.ToString());
			GameObject root = AssetDatabase.LoadAssetAtPath<GameObject>(Fixture);
			AnimationPlayback playback = root.GetComponentInChildren<AnimationPlayback>(true);
			Assert.IsNotNull(playback, "converted playback");
			Assert.IsFalse(playback.enabled, "legacy m_Enabled 0 must survive");
			using (var serialized = new SerializedObject(playback))
			{
				Assert.IsTrue(serialized.FindProperty("m_PlayAutomatically").boolValue, "legacy autoplay");
				SerializedProperty curves = serialized.FindProperty("m_MaterialCurves");
				Assert.Greater(curves.arraySize, 0, "renderer curves");
				bool enabled = false;
				for (int i = 0; i < curves.arraySize; i++)
				{
					if (curves.GetArrayElementAtIndex(i).FindPropertyRelative("property").stringValue == "m_Enabled")
					{
						enabled = true;
					}
				}
				Assert.IsTrue(enabled, "ToonsEyes m_Enabled curves must be copied");
				SerializedProperty playbackCurves = serialized.FindProperty("m_PlaybackCurves");
				Assert.AreEqual(1, playbackCurves.arraySize, "Animation.m_Enabled curve");
				Assert.AreEqual("m_Enabled", playbackCurves.GetArrayElementAtIndex(0).FindPropertyRelative("property").stringValue);
			}
			PlaybackState state = playback.GetState(playback.Clip);
			state.Enabled = true;
			state.Weight = 1f;
			state.Time = 0f;
			playback.Sample();
			Assert.IsTrue(playback.enabled, "time 0 must enable the playback");
			state.Time = 1f;
			playback.Sample();
			Assert.IsFalse(playback.enabled, "time 1 must disable the playback");
			playback.enabled = true;
			state.Weight = 0f;
			state.Time = 1f;
			playback.Sample();
			Assert.IsTrue(playback.enabled, "a zero-weight state must not apply m_Enabled");
		}
		finally
		{
			if (report != null)
			{
				FieldInfo copied = report.GetType().GetField("ClipsCopied", BindingFlags.Public | BindingFlags.Instance);
				foreach (string copy in Field<List<string>>(report, copied))
				{
					AssetDatabase.DeleteAsset(copy);
				}
			}
			AssetDatabase.DeleteAsset(Fixture);
			AssetDatabase.DeleteAsset(ParityClip);
		}
	}

	[Test]
	public void ConverterCopiesMaterialCurvesOnMeshRenderer()
	{
		AssetDatabase.DeleteAsset(MaterialFixture);
		AssetDatabase.DeleteAsset(MaterialClip);
		var clip = new AnimationClip { name = "ConverterMaterial", legacy = true };
		AnimationUtility.SetEditorCurve(clip, new EditorCurveBinding { path = "", type = typeof(MeshRenderer), propertyName = "material._Color.g" },
			AnimationCurve.Linear(0f, 1f, 1f, 0f));
		AssetDatabase.CreateAsset(clip, MaterialClip);
		var go = new GameObject("material");
		go.AddComponent<MeshRenderer>();
		Animation animation = go.AddComponent<Animation>();
		animation.AddClip(clip, clip.name);
		animation.clip = clip;
		try
		{
			Assert.IsNotNull(PrefabUtility.SaveAsPrefabAsset(go, MaterialFixture), "save material fixture");
			object report = Convert(MaterialFixture);
			Assert.Greater(Field<int>(report, report.GetType().GetField("Converted", BindingFlags.Public | BindingFlags.Instance)), 0, report.ToString());
			GameObject root = AssetDatabase.LoadAssetAtPath<GameObject>(MaterialFixture);
			AnimationPlayback playback = root.GetComponentInChildren<AnimationPlayback>(true);
			Assert.IsNotNull(playback, "material playback");
			using (var serialized = new SerializedObject(playback))
			{
				SerializedProperty curves = serialized.FindProperty("m_MaterialCurves");
				bool found = false;
				for (int i = 0; i < curves.arraySize; i++)
				{
					if (curves.GetArrayElementAtIndex(i).FindPropertyRelative("property").stringValue == "_Color.g")
					{
						found = true;
					}
				}
				Assert.IsTrue(found, "MeshRenderer material._Color curves must be copied");
			}
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(go);
			AssetDatabase.DeleteAsset(MaterialFixture);
			AssetDatabase.DeleteAsset(MaterialClip);
		}
	}

	[Test]
	public void RerunFlipsClipsOnAlreadyConvertedOwners()
	{
		AssetDatabase.DeleteAsset(RerunClip);
		AssetDatabase.DeleteAsset(RerunPrefab);
		var clip = new AnimationClip { name = "Rerun", legacy = true };
		clip.SetCurve("", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0f, 0f, 1f, 1f));
		AssetDatabase.CreateAsset(clip, RerunClip);
		var go = new GameObject("rerun");
		try
		{
			Animation animation = go.AddComponent<Animation>();
			animation.AddClip(clip, clip.name);
			animation.clip = clip;
			Assert.IsNotNull(PrefabUtility.SaveAsPrefabAsset(go, RerunPrefab), "rerun fixture");
			object first = Convert(RerunPrefab);
			Assert.Greater(Field<int>(first, first.GetType().GetField("Converted", BindingFlags.Public | BindingFlags.Instance)), 0, first.ToString());
			clip.legacy = true;
			EditorUtility.SetDirty(clip);
			AssetDatabase.SaveAssets();
			object second = Convert(RerunPrefab);
			Assert.AreEqual(0, Field<int>(second, second.GetType().GetField("Converted", BindingFlags.Public | BindingFlags.Instance)), second.ToString());
			Assert.IsFalse(clip.legacy, "a rerun must flip clips owned by already-saved playbacks");
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(go);
			AssetDatabase.DeleteAsset(RerunPrefab);
			AssetDatabase.DeleteAsset(RerunClip);
		}
	}

	[Test]
	public void ConverterRefusesRemainingSerializedAnimationReference()
	{
		AssetDatabase.DeleteAsset(ReferenceSource);
		AssetDatabase.DeleteAsset(ReferenceProbe);
		var source = new GameObject("source");
		source.AddComponent<Animation>();
		var probe = new GameObject("probe");
		probe.AddComponent(Type.GetType("AnimationHandler, Assembly-CSharp", throwOnError: true));
		try
		{
			GameObject sourcePrefab = PrefabUtility.SaveAsPrefabAsset(source, ReferenceSource);
			GameObject probePrefab = PrefabUtility.SaveAsPrefabAsset(probe, ReferenceProbe);
			Assert.IsNotNull(sourcePrefab, "source fixture");
			Assert.IsNotNull(probePrefab, "probe fixture");
			using (var serialized = new SerializedObject(probePrefab.GetComponent(Type.GetType("AnimationHandler, Assembly-CSharp", throwOnError: true))))
			{
				SerializedProperty states = serialized.FindProperty("m_states");
				states.arraySize = 1;
				SerializedProperty animations = states.GetArrayElementAtIndex(0).FindPropertyRelative("animations");
				animations.arraySize = 1;
				animations.GetArrayElementAtIndex(0).FindPropertyRelative("animation").objectReferenceValue = sourcePrefab.GetComponent<Animation>();
				serialized.ApplyModifiedPropertiesWithoutUndo();
			}
			PrefabUtility.SavePrefabAsset(probePrefab);
			object report = Convert(ReferenceSource);
			Assert.AreEqual(0, Field<int>(report, report.GetType().GetField("Converted", BindingFlags.Public | BindingFlags.Instance)), report.ToString());
			Assert.That(Field<List<string>>(report, report.GetType().GetField("Skipped", BindingFlags.Public | BindingFlags.Instance)).Any(line => line.Contains("serialized reference")), Is.True, report.ToString());
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(source);
			UnityEngine.Object.DestroyImmediate(probe);
			AssetDatabase.DeleteAsset(ReferenceSource);
			AssetDatabase.DeleteAsset(ReferenceProbe);
		}
	}

	[Test]
	public void ConverterRefusesOwnerWithRemainingLegacyConsumer()
	{
		AssetDatabase.DeleteAsset(GuardFixture);
		var go = new GameObject("guard");
		go.AddComponent<Animation>();
		go.AddComponent(Type.GetType("PlayOnEnable, Assembly-CSharp", throwOnError: true));
		try
		{
			Assert.IsNotNull(PrefabUtility.SaveAsPrefabAsset(go, GuardFixture), "save guard fixture");
			GameObject saved = AssetDatabase.LoadAssetAtPath<GameObject>(GuardFixture);
			Assert.IsTrue(saved.GetComponents<MonoBehaviour>().Any(component => component.GetType().Name == "PlayOnEnable"), "guard component saved");
			Type converter = Type.GetType("AnimationPlaybackConverter, Assembly-CSharp-Editor", throwOnError: true);
			object report = Convert(GuardFixture);
			Assert.AreEqual(0, Field<int>(report, report.GetType().GetField("Converted", BindingFlags.Public | BindingFlags.Instance)), report.ToString());
			Assert.That(Field<List<string>>(report, report.GetType().GetField("Skipped", BindingFlags.Public | BindingFlags.Instance)).Any(line => line.Contains("PlayOnEnable")), Is.True, report.ToString());
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(go);
			AssetDatabase.DeleteAsset(GuardFixture);
		}
	}

	private static object Convert(string path)
	{
		Type converter = Type.GetType("AnimationPlaybackConverter, Assembly-CSharp-Editor", throwOnError: true);
		MethodInfo method = converter.GetMethod("ConvertPrefab", BindingFlags.Public | BindingFlags.Static);
		Assert.IsNotNull(method, "ConvertPrefab");
		return method.Invoke(null, new object[] { path });
	}

	private static T Field<T>(object target, FieldInfo field)
	{
		Assert.IsNotNull(field, target.GetType().Name + " field");
		return (T)field.GetValue(target);
	}
}
#endif
