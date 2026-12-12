#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using RiseAndSwine.Modding;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace RiseAndSwine.AnimationTests
{
	/// <summary>Checks that the batch 2 conversions sample, reverse and stop as the legacy animations did.</summary>
	public sealed class LegacyBatch2SamplingTests
	{
		private static readonly (string Asset, string[] Clips)[] Cases =
		{
			("Assets/Prefab/PartBox.prefab", new[] { "BringInPartBox", "BringOutPartBox" }),
			("Assets/Prefab/InGameBuildMenu.prefab", new[] { "ToolBoxButton", "ToolBoxButtonSlide", "SchematicsButtonSlide" }),
			("Assets/Prefab/RewardPopup.prefab", new[] { "RewardShow", "RewardClaim" }),
		};

		[UnityTest]
		public IEnumerator ConvertedGraphSamplesLikeLegacy()
		{
			foreach ((string asset, string[] clips) in Cases)
			{
				foreach (string clipName in clips)
				{
					AnimationClip modern = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/AnimationClip/" + clipName + ".anim");
					AnimationClip original = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/Tests/AnimationEditor/LegacyBatch2Originals/" + clipName + ".anim");
					Assert.IsNotNull(modern, clipName);
					Assert.IsNotNull(original, clipName + " original");
					var parent = new GameObject("On");
					parent.SetActive(false);
					GameObject converted = Instantiate(asset, parent.transform, clipName, out AnimationPlayback playback);
					GameObject legacy = Instantiate(asset, parent.transform, clipName, out _, legacy: true);
					Transform legacyTarget = legacy.transform.Find(RelativePath(playback.transform, converted.transform));
					Assert.IsNotNull(legacyTarget, asset + " legacy target");
					Animation animation = legacyTarget.gameObject.AddComponent<Animation>();
					animation.playAutomatically = false;
					animation.AddClip(original, clipName);
					animation.clip = original;
					animation.Play();
					GameObject database = NewSpriteDatabase();
				parent.SetActive(true);
					foreach (float time in new[] { 0.25f, 0.5f, 0.75f })
					{
						PlaybackState state = playback[clipName];
						Assert.IsNotNull(state, clipName);
						Assert.IsTrue(playback.Play(clipName), clipName);
						state.Enabled = true;
						Assert.Greater(state.Weight, 0f, "fresh state weight");
						state.Time = time;
						playback.Sample();
						AnimationState legacyState = animation[clipName];
						legacyState.enabled = true;
						legacyState.time = time;
						animation.Sample();
						Compare(converted.transform, legacy.transform, asset + "/" + clipName + " at " + time);
					}
					Object.DestroyImmediate(converted);
					Object.DestroyImmediate(legacy);
					Object.DestroyImmediate(parent);
					Object.DestroyImmediate(database);
					yield return null;
				}
			}
			foreach (string clipName in new[] { "PartAppear", "PartboxCollect" })
			{
				AnimationClip modern = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/AnimationClip/" + clipName + ".anim");
				AnimationClip original = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/Tests/AnimationEditor/LegacyBatch2Originals/" + clipName + ".anim");
				Assert.IsNotNull(modern, clipName);
				Assert.IsNotNull(original, clipName + " original");
				GameObject converted = Build(modern, out AnimationPlayback playback);
				GameObject legacy = Build(modern, out _);
				Animation animation = legacy.AddComponent<Animation>();
				animation.playAutomatically = false;
				animation.AddClip(original, clipName);
				animation.clip = original;
				animation.Play();
				foreach (float time in new[] { 0.25f, 0.5f, 0.75f })
				{
					PlaybackState state = playback[clipName];
					Assert.IsTrue(playback.Play(clipName), clipName);
					state.Enabled = true;
					state.Time = time;
					playback.Sample();
					AnimationState legacyState = animation[clipName];
					legacyState.enabled = true;
					legacyState.time = time;
					animation.Sample();
					Compare(converted.transform, legacy.transform, clipName + " at " + time);
				}
				Object.DestroyImmediate(converted);
				Object.DestroyImmediate(legacy);
				yield return null;
			}
		}

		[UnityTest]
		public IEnumerator ReversePlaybackMatchesLegacy()
		{
			foreach (string clipName in new[] { "ToolBoxButtonSlide", "SchematicsButtonSlide" })
			{
				AnimationClip modern = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/AnimationClip/" + clipName + ".anim");
				AnimationClip original = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/Tests/AnimationEditor/LegacyBatch2Originals/" + clipName + ".anim");
				Assert.IsNotNull(modern, clipName);
				Assert.IsNotNull(original, clipName + " original");
				var parent = new GameObject("On");
				parent.SetActive(false);
				GameObject converted = Instantiate("Assets/Prefab/InGameBuildMenu.prefab", parent.transform, clipName, out AnimationPlayback playback);
				GameObject legacy = Instantiate("Assets/Prefab/InGameBuildMenu.prefab", parent.transform, clipName, out _, legacy: true);
				Transform legacyTarget = legacy.transform.Find(RelativePath(playback.transform, converted.transform));
				Animation animation = legacyTarget.gameObject.AddComponent<Animation>();
				animation.playAutomatically = false;
				animation.AddClip(original, clipName);
				animation.clip = original;
				animation.Play();
				PlaybackState state = playback[clipName];
				Assert.IsTrue(playback.Play(clipName), clipName);
				state.Enabled = true;
				state.Speed = -1f;
				state.Time = state.Length;
				playback.Sample();
				AnimationState legacyState = animation[clipName];
				legacyState.enabled = true;
				legacyState.speed = -1f;
				legacyState.time = legacyState.length;
				animation.Sample();
				Compare(converted.transform, legacy.transform, clipName + " reverse");
				float before = state.Time;
				yield return null;
				System.Reflection.MethodInfo tick = typeof(AnimationPlayback).GetMethod("Tick", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
				Assert.IsNotNull(tick, "Tick");
				tick.Invoke(playback, new object[] { 0.1f });
				Assert.Less(state.Time, before, clipName + " reverse must advance time");
				state.Time = 0.001f;
				tick.Invoke(playback, new object[] { 0.1f });
				Assert.IsFalse(playback.IsPlaying, clipName + " reverse must stop at zero");
				Object.DestroyImmediate(converted);
				Object.DestroyImmediate(legacy);
				Object.DestroyImmediate(parent);
				yield return null;
			}
		}

		[UnityTest]
		public IEnumerator IsPlayingTurnsFalseWhenPlaybackCompletes()
		{
			var go = new GameObject("playback");
			try
			{
				AnimationPlayback playback = go.AddComponent<AnimationPlayback>();
				var clip = new AnimationClip { name = "one-shot", legacy = false };
				AnimationCurve curve = AnimationCurve.Linear(0f, 0f, 1f, 1f);
				clip.SetCurve("", typeof(Transform), "localPosition.x", curve);
				playback.AddClip(clip, clip.name);
				Assert.IsTrue(playback.Play(clip.name), "Play");
				Assert.IsTrue(playback.IsPlaying, "playing after Play");
				yield return null;
				System.Reflection.MethodInfo tick = typeof(AnimationPlayback).GetMethod("Tick", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
				Assert.IsNotNull(tick, "Tick");
				tick.Invoke(playback, new object[] { 1.1f });
				Assert.IsFalse(playback.IsPlaying, "IsPlaying must turn false on the completing frame");
			}
			finally
			{
				Object.DestroyImmediate(go);
			}
		}

		private static GameObject Build(AnimationClip clip, out AnimationPlayback playback)
		{
			var root = new GameObject(clip.name);
			var seen = new HashSet<string>();
			foreach (EditorCurveBinding binding in AnimationUtility.GetCurveBindings(clip))
			{
				if (string.IsNullOrEmpty(binding.path) || !seen.Add(binding.path))
				{
					continue;
				}
				Transform parent = root.transform;
				foreach (string part in binding.path.Split('/'))
				{
					Transform child = parent.Find(part);
					if (!child)
					{
						child = new GameObject(part).transform;
						child.SetParent(parent, false);
					}
					parent = child;
				}
			}
			playback = root.AddComponent<AnimationPlayback>();
			playback.AddClip(clip, clip.name);
			return root;
		}

		[UnityTest]
		public IEnumerator ToolboxReopensOnThePlaybackStopFrame()
		{
			string settingsPath = System.IO.Path.GetTempFileName();
			object previousProgress = UseNewProgress(settingsPath);
			Time.captureDeltaTime = 0.02f;
			System.Type toolboxType = System.Type.GetType("RiseAndSwine.Construction.ToolboxButton, Assembly-CSharp", throwOnError: true);
			var parent = new GameObject("On");
			parent.SetActive(false);
			GameObject instance = Instantiate("Assets/Prefab/InGameBuildMenu.prefab", parent.transform, "ToolBoxButton", out AnimationPlayback playback, keep: toolboxType);
			GameObject database = null;
			try
			{
				database = NewSpriteDatabase();
				parent.SetActive(true);
				Component toolbox = instance.GetComponentInChildren(toolboxType, true);
				Assert.IsNotNull(toolbox, "ToolboxButton");
				var type = toolbox.GetType();
				var toggleList = (List<GameObject>)type.GetField("m_toggleList", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public).GetValue(toolbox);
				foreach (GameObject toggle in toggleList)
				{
					toggle.SetActive(false);
				}
				type.GetField("m_powerupTutorialShown", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(toolbox, true);
				type.GetMethod("OnPressed", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public).Invoke(toolbox, null);
				Assert.IsTrue(playback.IsPlaying, "OnPressed must start playback");
				type.GetField("isButtonOut", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(toolbox, false);
				bool wasPlaying = true;
				for (int frame = 0; frame < 200; frame++)
				{
					bool playing = playback.IsPlaying;
					if (wasPlaying && !playing)
					{
						foreach (GameObject toggle in toggleList)
						{
							Assert.IsTrue(toggle.activeSelf, "the stop frame must reopen the toggle list");
						}
						yield break;
					}
					wasPlaying = playing;
					yield return null;
				}
				Assert.Fail("playback never stopped");
			}
			finally
			{
				Time.captureDeltaTime = 0f;
				Object.DestroyImmediate(instance);
				Object.DestroyImmediate(parent);
				if (database != null)
				{
					Object.DestroyImmediate(database);
				}
				SetProgress(previousProgress);
				System.IO.File.Delete(settingsPath);
			}
		}

		// The tests of this assembly share one Play session: a sprite database
		// (DontDestroyOnLoad in its Awake) or progress left behind would be found
		// by the tests that sort after these ones, so each test removes its own.
		private static GameObject NewSpriteDatabase()
		{
			var database = new GameObject("SpriteDatabase");
			database.AddComponent(System.Type.GetType("RiseAndSwine.Ui.RuntimeSpriteDatabase, Assembly-CSharp", throwOnError: true));
			return database;
		}

		// Points GameProgress at the progress of a new settings file, and
		// returns the data it held before.
		private static object UseNewProgress(string settingsPath)
		{
			System.Type settingsType = System.Type.GetType("RiseAndSwine.Saves.SettingsData, Assembly-CSharp", throwOnError: true);
			return SetProgress(System.Activator.CreateInstance(settingsType, settingsPath, false, string.Empty));
		}

		private static object SetProgress(object data)
		{
			System.Type progressType = System.Type.GetType("RiseAndSwine.Saves.GameProgress, Assembly-CSharp", throwOnError: true);
			System.Reflection.FieldInfo field = progressType.GetField("m_data", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
			object previous = field.GetValue(null);
			field.SetValue(null, data);
			return previous;
		}

		private static GameObject Instantiate(string asset, Transform parent, string clipName, out AnimationPlayback playback, bool legacy = false, System.Type keep = null)
		{
			GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(asset);
			Assert.IsNotNull(prefab, asset);
			GameObject instance = Object.Instantiate(prefab, parent);
			StripBehaviours(instance, legacy ? null : keep);
			playback = legacy ? null : FindClip(instance, clipName);
			if (!legacy)
			{
				Assert.IsNotNull(playback, asset + " playback");
			}
			return instance;
		}

		private static void StripBehaviours(GameObject root, System.Type keep)
		{
			var behaviours = new List<MonoBehaviour>(root.GetComponentsInChildren<MonoBehaviour>(true));
			bool removed;
			do
			{
				removed = false;
				for (int i = behaviours.Count - 1; i >= 0; i--)
				{
					MonoBehaviour behaviour = behaviours[i];
					if (!behaviour || behaviour is AnimationPlayback || (keep != null && keep.IsInstanceOfType(behaviour)) || RequiresRemaining(behaviour, behaviours))
					{
						continue;
					}
					Object.DestroyImmediate(behaviour);
					behaviours.RemoveAt(i);
					removed = true;
				}
			}
			while (removed);
		}

		private static bool RequiresRemaining(MonoBehaviour behaviour, List<MonoBehaviour> behaviours)
		{
			System.Type type = behaviour.GetType();
			foreach (MonoBehaviour other in behaviours)
			{
				if (!other || other == behaviour)
				{
					continue;
				}
				foreach (RequireComponent requirement in other.GetType().GetCustomAttributes(typeof(RequireComponent), true))
				{
					if ((requirement.m_Type0 != null && requirement.m_Type0.IsAssignableFrom(type))
						|| (requirement.m_Type1 != null && requirement.m_Type1.IsAssignableFrom(type))
						|| (requirement.m_Type2 != null && requirement.m_Type2.IsAssignableFrom(type)))
					{
						return true;
					}
				}
			}
			return false;
		}

		private static AnimationPlayback FindClip(GameObject root, string clipName)
		{
			foreach (AnimationPlayback playback in root.GetComponentsInChildren<AnimationPlayback>(true))
			{
				if (playback[clipName] != null)
				{
					return playback;
				}
			}
			return null;
		}

		private static string RelativePath(Transform target, Transform root)
		{
			var parts = new List<string>();
			for (Transform current = target; current && current != root; current = current.parent)
			{
				parts.Add(current.name);
			}
			parts.Reverse();
			return string.Join("/", parts);
		}

		private static void Compare(Transform converted, Transform legacy, string context)
		{
			// Both engines evaluate the same curves through different transform backends;
			// observed float rounding is below 1e-5, so a larger delta is a parity break.
			Assert.Less(Vector3.Distance(converted.localPosition, legacy.localPosition), 0.00001f, context + " position");
			Assert.Less(Quaternion.Angle(converted.localRotation, legacy.localRotation), 0.001f, context + " rotation");
			Assert.Less(Vector3.Distance(converted.localScale, legacy.localScale), 0.00001f, context + " scale");
			Assert.AreEqual(converted.childCount, legacy.childCount, context + " children");
			for (int i = 0; i < converted.childCount; i++)
			{
				Assert.AreEqual(converted.GetChild(i).name, legacy.GetChild(i).name, context + " child name");
				Compare(converted.GetChild(i), legacy.GetChild(i), context + "/" + converted.GetChild(i).name);
			}
		}
	}
	#endif

}
