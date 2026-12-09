#if UNITY_EDITOR
using System.Collections;
using NUnit.Framework;
using RiseAndSwine.Modding;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

/// <summary>Checks the converted mask clip against values sampled from the legacy one.</summary>
// The mask clip moves the mask root and fades its Visualization material.
// The expected values were sampled from the legacy Animation component on all
// six prefabs before the cutover; every mask shares the same clip and layout.
public sealed class MaskSampleTests
{
	private static readonly string[] Paths =
	{
		"Assets/Prefab/DemonMask.prefab",
		"Assets/Prefab/DraculaMask.prefab",
		"Assets/Prefab/IndyHat.prefab",
		"Assets/Prefab/JasonMask.prefab",
		"Assets/Prefab/LecterMask.prefab",
		"Assets/Prefab/MummyMask.prefab",
	};

	private static readonly float[] Times = { 0f, 0.2916667f, 0.5833333f, 0.875f, 1.1666667f };

	private static readonly float[][] Expected =
	{
		new[] { 0f, 0f, -0.2f, 0f, 0f, 0f, -1f, 1f, 1f, 1f, 1f },
		new[] { 1.026429f, 0.5257122f, -0.2f, 0f, 0f, -0.626575768f, -0.779360533f, 0.972655058f, 0.973726f, 0.9709892f, 0.9716357f },
		new[] { 1.37515378f, 1.05599284f, -0.2f, 0f, 0f, -0.9985642f, 0.0535686351f, 0.923529744f, 0.9255669f, 0.9203611f, 0.925658941f },
		new[] { 1.24386561f, 1.68234539f, -0.2f, 0f, 0f, -0.434087753f, 0.9008706f, 0.631104648f, 0.6329378f, 0.628253341f, 0.6452638f },
		new[] { 2f, 2.40000033f, -0.2f, 0f, 0f, 8.742278E-08f, 1f, 4.172325E-07f, 4.76837158E-07f, 2.98023224E-07f, 3.57627869E-07f },
	};

	[Test]
	public void MasksUsePlaybackAndKeepTheirClip()
	{
		foreach (string path in Paths)
		{
			GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
			Assert.IsNotNull(prefab, path);
			Assert.IsNull(prefab.GetComponent<Animation>(), path + " still has a legacy Animation");
			AnimationPlayback playback = prefab.GetComponent<AnimationPlayback>();
			Assert.IsNotNull(playback, path + " has no AnimationPlayback");
			Assert.IsNotNull(playback.GetClip("HalloweenMaskFlyAway"), path + " has no mask clip");
			Assert.IsFalse(playback.GetClip("HalloweenMaskFlyAway").legacy, path + " clip is still legacy");
		}
	}

	[UnityTest]
	public IEnumerator MaskSampleMatchesLegacy()
	{
		foreach (string path in Paths)
		{
			GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
			bool active = prefab.activeSelf;
			prefab.SetActive(false);
			GameObject go;
			try
			{
				go = Object.Instantiate(prefab);
			}
			finally
			{
				prefab.SetActive(active);
			}
			go.SetActive(false);
			foreach (MonoBehaviour behaviour in go.GetComponentsInChildren<MonoBehaviour>(true))
			{
				string name = behaviour.GetType().Name;
				if (name == "Sprite")
				{
					Object.DestroyImmediate(behaviour);
				}
				else if (name == "PigMask" || name == "PigHat")
				{
					behaviour.enabled = false;
				}
			}
			go.SetActive(true);
			try
			{
				AnimationPlayback playback = go.GetComponent<AnimationPlayback>();
				PlaybackState state = playback["HalloweenMaskFlyAway"];
				MeshRenderer renderer = go.transform.Find("Visualization").GetComponent<MeshRenderer>();
				for (int i = 0; i < Times.Length; i++)
				{
					state.Enabled = true;
					state.Time = Times[i];
					state.Weight = 1f;
					playback.Sample();
					float[] expected = Expected[i];
					Vector3 position = go.transform.localPosition;
					Quaternion rotation = go.transform.localRotation;
					Color color = renderer.material.color;
					Assert.AreEqual(expected[0], position.x, 1e-5f, path + " x at " + Times[i]);
					Assert.AreEqual(expected[1], position.y, 1e-5f, path + " y at " + Times[i]);
					Assert.AreEqual(expected[2], position.z, 1e-5f, path + " z at " + Times[i]);
					Assert.AreEqual(expected[3], rotation.x, 1e-5f, path + " rotation x at " + Times[i]);
					Assert.AreEqual(expected[4], rotation.y, 1e-5f, path + " rotation y at " + Times[i]);
					Assert.AreEqual(expected[5], rotation.z, 1e-5f, path + " rotation z at " + Times[i]);
					Assert.AreEqual(expected[6], rotation.w, 1e-5f, path + " rotation w at " + Times[i]);
					Assert.AreEqual(expected[7], color.r, 1e-5f, path + " color r at " + Times[i]);
					Assert.AreEqual(expected[8], color.g, 1e-5f, path + " color g at " + Times[i]);
					Assert.AreEqual(expected[9], color.b, 1e-5f, path + " color b at " + Times[i]);
					Assert.AreEqual(expected[10], color.a, 1e-5f, path + " color a at " + Times[i]);
				}
			}
			finally
			{
				Object.DestroyImmediate(go);
			}
			yield return null;
		}
	}
}
#endif
