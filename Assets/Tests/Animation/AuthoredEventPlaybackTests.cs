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
	/// <summary>Checks that animation events authored in clips reach their real receivers at the authored times.</summary>
	public sealed class AuthoredEventPlaybackTests
	{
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
			// The real LoadLevel below only stays harmless without a running game:
			// with a GameManager it loads LevelStub, which destroys this object
			// before the clip event fires. No test in this assembly may leave the
			// game running; the ones that boot it live in PlayModeSmoke. The type
			// is found by name because a test assembly cannot reference Assembly-CSharp.
			bool gameRunning = false;
			foreach (MonoBehaviour behaviour in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include))
			{
				if (behaviour.GetType().Name == "GameManager")
				{
					gameRunning = true;
					break;
				}
			}
			Assert.IsFalse(gameRunning, "An earlier test left the game running; tests that boot the game belong in PlayModeSmoke");
			Time.captureDeltaTime = 1f / 60f;
			var go = new GameObject("star");
			Type starType = Type.GetType("RiseAndSwine.Menus.StarLevelTransition, Assembly-CSharp", throwOnError: false);
			Assert.IsNotNull(starType, "StarLevelTransition type");
			Component star = go.AddComponent(starType);
			FieldInfo loading = starType.GetField("m_loading", BindingFlags.Instance | BindingFlags.NonPublic);
			Assert.IsNotNull(loading, "StarLevelTransition.m_loading");
			MethodInfo loadLevel = starType.GetMethod("LoadLevel", BindingFlags.Instance | BindingFlags.NonPublic);
			Assert.IsNotNull(loadLevel, "StarLevelTransition.LoadLevel");
			((MonoBehaviour)star).enabled = false;

			// The real body sets m_loading before it needs the running game. Assert
			// that effect; an empty or renamed body leaves the field false.
			loading.SetValue(star, false);
			try
			{
				loadLevel.Invoke(star, null);
			}
			catch (TargetInvocationException)
			{
				// GameManager is absent in this isolated test; the field is already set.
			}
			Assert.IsTrue((bool)loading.GetValue(star), "StarLevelTransition.LoadLevel must set its loading guard");

			AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/AnimationClip/StarLevelMapTransition.anim");
			Assert.IsNotNull(clip);
			AnimationPlayback playback = go.AddComponent<AnimationPlayback>();
			playback.AddClip(clip, "StarLevelMapTransition");
			playback.PlayAutomatically = false;
			// Keep the event's receiver call a no-op: the real LoadLevel would
			// otherwise enter the game flow.
			loading.SetValue(star, true);
			float start = Time.time;
			bool fired = false;
			float firedAt = 0f;
			playback.EventFired += (state, evt) =>
			{
				if (evt.FunctionName == "LoadLevel")
				{
					fired = true;
					firedAt = Time.time - start;
				}
			};
			playback.Play("StarLevelMapTransition");
			for (int i = 0; i < 310; i++)
			{
				yield return null;
			}
			Assert.IsTrue(fired, "LoadLevel must fire through EventFired");
			Assert.AreEqual(5.016667f, clip.length, 1e-4f);
			Assert.AreEqual(5.016667f, firedAt, 0.05f, "event time");
			UnityEngine.Object.DestroyImmediate(go);
			Time.captureDeltaTime = 0f;
		}
	}
}
