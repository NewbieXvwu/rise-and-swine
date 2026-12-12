#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using RiseAndSwine.Modding;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace RiseAndSwine.AnimationTests
{
	/// <summary>Checks the pig mask's detach animation end to end.</summary>
	// End-to-end mask path: PigHat.Detaching plays the converted mask through the
	// normal player loop (not Sample), the clip runs past its end, and the pig
	// root with the attached mask is destroyed after the 1.2 s delay.
	public sealed class MaskPlaybackTests
	{
		private const string MaskPath = "Assets/Prefab/DemonMask.prefab";

		[UnityTest]
		public IEnumerator MaskPlaysPastTheEndAndTheAttachmentIsDestroyed()
		{
			Time.captureDeltaTime = 1f / 60f;
			GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(MaskPath);
			Assert.IsNotNull(prefab, MaskPath);
			GameObject pig = new GameObject("PigHatProbe");
			GameObject mask = null;
			try
			{
				bool active = prefab.activeSelf;
				prefab.SetActive(false);
				try
				{
					mask = UnityEngine.Object.Instantiate(prefab, pig.transform, false);
				}
				finally
				{
					prefab.SetActive(active);
				}
				mask.SetActive(false);
				foreach (MonoBehaviour behaviour in mask.GetComponentsInChildren<MonoBehaviour>(true))
				{
					if (behaviour.GetType().Name == "Sprite")
					{
						UnityEngine.Object.DestroyImmediate(behaviour);
					}
				}
				mask.SetActive(true);
				Type pigHatType = Type.GetType("RiseAndSwine.Parts.PigHat, Assembly-CSharp", throwOnError: true);
				MonoBehaviour pigHat = (MonoBehaviour)pig.AddComponent(pigHatType);
				pigHat.enabled = false;
				SetField(pigHat, pigHatType.GetField("m_transform", BindingFlags.Instance | BindingFlags.NonPublic), pig.transform);
				SetField(pigHat, pigHatType.GetField("m_hat", BindingFlags.Instance | BindingFlags.NonPublic), mask);
				MethodInfo detaching = pigHatType.GetMethod("Detaching", BindingFlags.Instance | BindingFlags.NonPublic);
				Assert.IsNotNull(detaching, "PigHat.Detaching");
				detaching.Invoke(pigHat, null);

				for (int i = 0; i < 71; i++)
				{
					yield return null;
				}
				Assert.IsTrue(mask, "the mask must survive until the 1.2 s delay ends");
				AnimationPlayback playback = mask.GetComponent<AnimationPlayback>();
				PlaybackState state = playback["HalloweenMaskFlyAway"];
				Assert.IsNotNull(state, "mask state");
				Assert.IsFalse(state.Enabled, "the once clip must have completed by 1.18 s");
				MeshRenderer renderer = mask.transform.Find("Visualization").GetComponent<MeshRenderer>();
				Material material = renderer.material;
				Color color = material.color;
				Vector3 position = mask.transform.localPosition;
				Assert.Less(color.a, 0.05f, "the mask must be faded out at the end");
				Assert.AreEqual(2f, position.x, 0.05f, "final x");
				Assert.AreEqual(2.4f, position.y, 0.05f, "final y");
				Assert.AreEqual(-0.2f, position.z, 0.05f, "final z");

				for (int i = 0; i < 8; i++)
				{
					yield return null;
				}
				Assert.IsFalse(pig, "PigHat must destroy the pig after the 1.2 s delay");
				Assert.IsFalse(mask, "the attached mask must be destroyed with the pig");
				Assert.IsTrue(material, "the material instance is left to Unity, matching legacy");
			}
			finally
			{
				if (pig)
				{
					UnityEngine.Object.DestroyImmediate(pig);
				}
				Time.captureDeltaTime = 0f;
			}
		}

		private static void SetField(object target, FieldInfo field, object value)
		{
			Assert.IsNotNull(field, target.GetType().Name + " field");
			field.SetValue(target, value);
		}
	}
}
#endif
