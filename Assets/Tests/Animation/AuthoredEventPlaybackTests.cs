using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using RiseAndSwine.Modding;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class AuthoredEventPlaybackTests
{
	private sealed class LoadLevelProbe : MonoBehaviour
	{
		public bool Called;

		public float StartedAt;

		public float CalledAt;

		public void LoadLevel()
		{
			Called = true;
			CalledAt = Time.time - StartedAt;
		}
	}

	private static GameObject InstantiateWithoutSprites(GameObject prefab)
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
			if (component.GetType().Name == "SpriteAnimation")
			{
				UnityEngine.Object.DestroyImmediate(component);
			}
		}
		foreach (MonoBehaviour component in go.GetComponentsInChildren<MonoBehaviour>(true))
		{
			string name = component.GetType().Name;
			if (name == "Sprite" || name == "Button")
			{
				UnityEngine.Object.DestroyImmediate(component);
			}
		}
		go.SetActive(true);
		return go;
	}

	[UnityTest]
	public IEnumerator CrossPromotionOverlayDismissesThroughTheRealReceiver()
	{
		Time.captureDeltaTime = 1f / 60f;
		GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefab/CrossPromotionOverlay.prefab");
		Assert.IsNotNull(prefab);
		GameObject go = InstantiateWithoutSprites(prefab);
		MonoBehaviour overlay = null;
		foreach (MonoBehaviour component in go.GetComponents<MonoBehaviour>())
		{
			if (component.GetType().Name == "CrossPromotionOverlay")
			{
				overlay = component;
				break;
			}
		}
		Assert.IsNotNull(overlay, "CrossPromotionOverlay receiver");
		// The overlay's Update needs the localization and build singletons; the
		// event receiver itself does not.
		overlay.enabled = false;

		AnimationPlayback playback = go.GetComponent<AnimationPlayback>();
		Assert.IsNotNull(playback);
		playback.PlayAutomatically = false;
		playback.Stop();
		float start = Time.time;
		bool fired = false;
		float firedAt = 0f;
		playback.EventFired += (state, evt) =>
		{
			if (evt.FunctionName == "DismissDialog")
			{
				fired = true;
				firedAt = Time.time - start;
			}
		};
		playback.Play("CrossPromotionOverlayFadeOut");
		for (int i = 0; i < 25; i++)
		{
			yield return null;
		}
		Assert.IsTrue(fired, "DismissDialog must fire through EventFired");
		Assert.IsFalse(go.activeSelf, "the real DismissDialog must deactivate the overlay");
		Assert.AreEqual(0.25f, firedAt, 0.05f, "event time");
		UnityEngine.Object.DestroyImmediate(go);
		Time.captureDeltaTime = 0f;
	}

	[UnityTest]
	public IEnumerator StarLevelTransitionLoadLevelFiresAtTheAuthoredTime()
	{
		Time.captureDeltaTime = 1f / 60f;
		var go = new GameObject("star");
		LoadLevelProbe probe = go.AddComponent<LoadLevelProbe>();
		probe.StartedAt = Time.time;
		Type starType = Type.GetType("StarLevelTransition, Assembly-CSharp", throwOnError: false);
		Assert.IsNotNull(starType, "StarLevelTransition type");
		Component star = go.AddComponent(starType);
		FieldInfo loading = starType.GetField("m_loading", BindingFlags.Instance | BindingFlags.NonPublic);
		Assert.IsNotNull(loading, "StarLevelTransition.m_loading");
		// Keep the real receiver on the object but make its body a no-op; the
		// real LoadLevel otherwise needs a running game to change scenes.
		loading.SetValue(star, true);
		((MonoBehaviour)star).enabled = false;

		AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/AnimationClip/StarLevelMapTransition.anim");
		Assert.IsNotNull(clip);
		AnimationPlayback playback = go.AddComponent<AnimationPlayback>();
		playback.AddClip(clip, "StarLevelMapTransition");
		playback.PlayAutomatically = false;
		bool fired = false;
		float firedAt = 0f;
		playback.EventFired += (state, evt) =>
		{
			if (evt.FunctionName == "LoadLevel")
			{
				fired = true;
				firedAt = Time.time - probe.StartedAt;
			}
		};
		playback.Play("StarLevelMapTransition");
		for (int i = 0; i < 310; i++)
		{
			yield return null;
		}
		Assert.IsTrue(fired, "LoadLevel must fire through EventFired");
		Assert.IsTrue(probe.Called, "the receiver on the object must be called");
		Assert.AreEqual(5.016667f, clip.length, 1e-4f);
		Assert.AreEqual(5.016667f, firedAt, 0.05f, "event time");
		Assert.AreEqual(5.016667f, probe.CalledAt, 0.05f, "receiver time");
		UnityEngine.Object.DestroyImmediate(go);
		Time.captureDeltaTime = 0f;
	}
}
