#if UNITY_EDITOR
using System;
using System.Collections;
using NUnit.Framework;
using RiseAndSwine.Modding;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace RiseAndSwine.AnimationTests
{
	/// <summary>Checks the converted bird prefabs and that their animations sample as the legacy ones did.</summary>
	public sealed class BirdSampleTests
	{
		// The real prefabs need the game's sprite database in Awake/Start, which a
		// unit test does not have. Instantiate them inactive, drop the two sprite
		// components, and keep the Bird/AnimationHandler behaviour we want to test.
		private static GameObject InstantiateForTest(GameObject prefab)
		{
			bool active = prefab.activeSelf;
			prefab.SetActive(false);
			GameObject go;
			try
			{
				go = UnityEngine.Object.Instantiate(prefab);
			}
			finally
			{
				prefab.SetActive(active);
			}
			foreach (MonoBehaviour component in go.GetComponentsInChildren<MonoBehaviour>(true))
			{
				string name = component.GetType().Name;
				if (name == "SpriteAnimation")
				{
					UnityEngine.Object.DestroyImmediate(component);
				}
			}
			foreach (MonoBehaviour component in go.GetComponentsInChildren<MonoBehaviour>(true))
			{
				string name = component.GetType().Name;
				if (name == "Sprite")
				{
					UnityEngine.Object.DestroyImmediate(component);
				}
				else if (name == "Bird" || name == "FaceRotation")
				{
					component.enabled = false;
				}
			}
			go.SetActive(true);
			return go;
		}

		private static readonly string[] Paths =
		{
			"Assets/Prefab/Bird_Blue.prefab",
			"Assets/Prefab/Bird_Red.prefab",
			"Assets/Prefab/Bird_Yellow.prefab",
		};

		[Test]
		public void ConvertedPrefabsHavePlaybackAndNoLegacyAnimation()
		{
			foreach (string path in Paths)
			{
				GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
				Assert.IsNotNull(prefab, path);
				Assert.IsNull(prefab.GetComponent<Animation>(), path + " still has a legacy Animation on the root");
				Assert.IsNotNull(prefab.GetComponent<AnimationPlayback>(), path + " has no AnimationPlayback on the root");
				Assert.IsNull(prefab.GetComponentInChildren<Animation>(true), path + " still has a legacy Animation");
				AnimationPlayback[] playbacks = prefab.GetComponentsInChildren<AnimationPlayback>(true);
				Assert.AreEqual(2, playbacks.Length, path + " should have the visualization and root playback components");
				foreach (AnimationPlayback playback in playbacks)
				{
					Assert.IsTrue(HasSampleClip(playback), path + " has an empty playback");
				}
			}
		}

		[Test]
		public void DestroyedClipDoesNotSatisfyPrefabCheck()
		{
			var root = new GameObject("BirdSampleClip");
			root.SetActive(false);
			var clip = new AnimationClip();
			try
			{
				AnimationPlayback playback = root.AddComponent<AnimationPlayback>();
				playback.AddClip(clip, "JumpToSlingshot");
				UnityEngine.Object.DestroyImmediate(clip);

				Assert.AreSame(clip, playback.GetClip("JumpToSlingshot"));
				Assert.IsTrue(clip == null);
				Assert.IsFalse(HasSampleClip(playback));
			}
			finally
			{
				UnityEngine.Object.DestroyImmediate(root);
				if (clip != null)
				{
					UnityEngine.Object.DestroyImmediate(clip);
				}
			}
		}

		private static bool HasSampleClip(AnimationPlayback playback)
		{
			return playback.GetClip("JumpToSlingshot") != null || playback.GetClip("BirdNormal") != null;
		}

		[UnityTest]
		public IEnumerator JumpToSlingshotMatchesLegacySample()
		{
			int[][][] expected =
			{
				BirdSampleBaseline.Blue,
				BirdSampleBaseline.Red,
				BirdSampleBaseline.Yellow,
			};
			for (int p = 0; p < Paths.Length; p++)
			{
				GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Paths[p]);
				GameObject go = InstantiateForTest(prefab);
				AnimationPlayback playback = go.GetComponent<AnimationPlayback>();
				Assert.IsNotNull(playback, Paths[p]);
				PlaybackState state = playback["JumpToSlingshot"];
				Assert.IsNotNull(state, Paths[p] + " has no JumpToSlingshot state");
				Assert.AreEqual(0.5f, state.Length, 1e-6f, Paths[p] + " clip length");
				for (int i = 0; i < BirdSampleBaseline.Times.Length; i++)
				{
					state.Enabled = true;
					state.Time = BirdSampleBaseline.Times[i];
					state.Weight = 1f;
					playback.Sample();
					state.Enabled = false;
					Vector3 position = go.transform.position;
					Assert.AreEqual(expected[p][i][0], BitConverter.SingleToInt32Bits(position.x), Paths[p] + " x at " + BirdSampleBaseline.Times[i]);
					Assert.AreEqual(expected[p][i][1], BitConverter.SingleToInt32Bits(position.y), Paths[p] + " y at " + BirdSampleBaseline.Times[i]);
					Assert.AreEqual(expected[p][i][2], BitConverter.SingleToInt32Bits(position.z), Paths[p] + " z at " + BirdSampleBaseline.Times[i]);
				}
				UnityEngine.Object.DestroyImmediate(go);
				yield return null;
			}
		}

		[UnityTest]
		public IEnumerator AnimationHandlerCrossFadesTheVisualization()
		{
			Time.captureDeltaTime = 1f / 60f;
			GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Paths[1]);
			GameObject go = InstantiateForTest(prefab);
			MonoBehaviour handler = null;
			foreach (MonoBehaviour component in go.GetComponents<MonoBehaviour>())
			{
				if (component.GetType().Name == "AnimationHandler")
				{
					handler = component;
					break;
				}
			}
			Assert.IsNotNull(handler, "Bird_Red has no AnimationHandler");
			// Play() would also drive the removed SpriteAnimation; OnPlay is the
			// animation-only half of the same path.
			var play = handler.GetType().GetMethod("OnPlay", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
			Assert.IsNotNull(play, "AnimationHandler.OnPlay(string)");
			AnimationPlayback visualization = null;
			foreach (AnimationPlayback playback in go.GetComponentsInChildren<AnimationPlayback>(true))
			{
				if (playback.GetClip("BirdSleep2") && playback.GetClip("BirdNormal"))
				{
					visualization = playback;
					break;
				}
			}
			Assert.IsNotNull(visualization, "no visualization playback");
			play.Invoke(handler, new object[] { "Sleep" });
			for (int i = 0; i < 50; i++)
			{
				yield return null;
			}
			Assert.Greater(visualization["BirdSleep2"].Weight, 0.9f, "sleep weight");
			Assert.Less(visualization["BirdNormal"].Weight, 0.1f, "normal weight after sleep");
			play.Invoke(handler, new object[] { "Normal" });
			for (int i = 0; i < 10; i++)
			{
				yield return null;
			}
			Assert.Greater(visualization["BirdNormal"].Weight, 0.5f, "normal weight after cross-fade");
			UnityEngine.Object.DestroyImmediate(go);
			Time.captureDeltaTime = 0f;
		}
	}
}
#endif
