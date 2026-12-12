#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using NUnit.Framework;
using RiseAndSwine.Modding;
using UnityEngine;
using UnityEngine.TestTools;

namespace RiseAndSwine.AnimationTests
{
	/// <summary>Checks that the Toons eyes switch their renderers at the authored times.</summary>
	public sealed class ToonsEyesPlaybackTests
	{
		[UnityTest]
		public IEnumerator ToonsEyesTogglesItsRenderersAtTheAuthoredTimes()
		{
			GameObject prefab = Resources.Load<GameObject>("ui/toons");
			Assert.IsNotNull(prefab, "ui/toons");
			bool active = prefab.activeSelf;
			prefab.SetActive(false);
			GameObject root = Object.Instantiate(prefab);
			prefab.SetActive(active);
			root.SetActive(false);
			try
			{
				foreach (MonoBehaviour behaviour in root.GetComponentsInChildren<MonoBehaviour>(true))
				{
					if (behaviour.GetType().Name == "Sprite")
					{
						Object.DestroyImmediate(behaviour);
					}
				}
				root.SetActive(true);
				AnimationPlayback playback = root.GetComponentInChildren<AnimationPlayback>(true);
				Assert.IsNotNull(playback, "toons playback");
				playback.enabled = false;
				PlaybackState state = playback["ToonsEyes"];
				Assert.IsNotNull(state, "ToonsEyes state");
				state.Enabled = true;
				state.Weight = 1f;
				MeshRenderer[] renderers = root.GetComponentsInChildren<MeshRenderer>(true)
					.Where(renderer => renderer.name == "PupilLeft" || renderer.name == "PupilRight" || renderer.name == "White")
					.ToArray();
				Assert.AreEqual(3, renderers.Length, "eye renderers");
				foreach (float time in new[] { 1.99f, 2.0f, 2.26f })
				{
					state.Time = time;
					playback.Sample();
					bool expected = time != 2.0f;
					foreach (MeshRenderer renderer in renderers)
					{
						Assert.AreEqual(expected, renderer.enabled, renderer.name + " at " + time);
					}
				}
			}
			finally
			{
				Object.DestroyImmediate(root);
			}
			yield return null;
		}
	}
}
#endif
