using System.Collections;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Modding;
using UnityEngine;

namespace RiseAndSwine.Parts
{
	public class PigMask : MonoBehaviour
	{
		// How often the mask checks whether its pig has started moving.
		private const float PollSeconds = 0.1f;

		// Time the fly-away animation plays before the mask is destroyed.
		private const float FlyAwaySeconds = 1.2f;

		private void Start()
		{
			if (transform.childCount > 0)
			{
				m_mask = transform.GetChild(0).gameObject;
			}
			if (m_mask == null && Singleton<GameManager>.IsInstantiated() && Singleton<GameManager>.Instance.GetGameState() == GameManager.GameState.Level && Singleton<GameManager>.Instance.CurrentEpisodeLabel.Equals("5"))
			{
				m_mask = Instantiate<GameObject>(m_masks[UnityEngine.Random.Range(0, m_masks.Length)], transform.position, transform.rotation);
				m_mask.transform.parent = transform;
			}
			if (m_mask != null && WPFMonoBehaviour.levelManager && WPFMonoBehaviour.levelManager.gameState == LevelManager.GameState.Running)
			{
				StartCoroutine(FlyAway());
			}
		}

		private IEnumerator FlyAway()
		{
			while (WPFMonoBehaviour.levelManager.TimeElapsed <= 0f)
			{
				yield return new WaitForSeconds(PollSeconds);
			}
			Vector3 lastPos = transform.position;
			float lastTime = Time.time;
			for (; ; )
			{
				yield return new WaitForSeconds(PollSeconds);
				float now = Time.time;
				float delta = now - lastTime;
				float curSpeed = Vector3.Distance(transform.position, lastPos) / delta;
				if (curSpeed > m_speedThreshold)
				{
					break;
				}
				lastPos = transform.position;
				lastTime = now;
			}
			Transform vis = m_mask.transform.Find("Visualization");
			Quaternion visRot = vis.rotation;
			transform.parent = null;
			transform.localRotation = Quaternion.identity;
			vis.rotation = visRot;
			AnimationPlayback playback = m_mask.GetComponent<AnimationPlayback>();
			if (playback)
			{
				playback.Play();
			}
			yield return new WaitForSeconds(FlyAwaySeconds);
			Destroy(gameObject);
			yield break;
		}

		[SerializeField]
		private GameObject[] m_masks;

		[SerializeField]
		private float m_speedThreshold = 1f;

		private GameObject m_mask;
	}
}
