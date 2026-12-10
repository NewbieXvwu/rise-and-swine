using System.Collections;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Rewards
{
	public class SnoutCoinSingle : WPFMonoBehaviour
	{
		// Shorter delays start the coin at once.
		private const float MinDelay = 0.01f;

		// The coin grows from this scale.
		private const float StartScale = 0.01f;

		public static void Spawn(Vector3 position, float delay = 0f)
		{
			if (SnoutCoinSingle.s_snoutCoinSinglePrefab == null)
			{
				SnoutCoinSingle.s_snoutCoinSinglePrefab = Resources.Load<GameObject>("UI/SnoutCoinSingle");
			}
			if (SnoutCoinSingle.s_snoutCoinSinglePrefab == null)
			{
				return;
			}
			if (delay > MinDelay)
			{
				CoroutineRunner.Instance.StartCoroutine(SnoutCoinSingle.SpawnDelay(position, delay));
				return;
			}
			Instantiate<GameObject>(SnoutCoinSingle.s_snoutCoinSinglePrefab, position, Quaternion.identity);
		}

		private static IEnumerator SpawnDelay(Vector3 position, float delay)
		{
			yield return new WaitForSeconds(delay);
			SnoutCoinSingle.Spawn(position, 0f);
			yield break;
		}

		private void Start()
		{
			Singleton<AudioManager>.Instance.SpawnOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.snoutCoinHit, Vector3.zero);
		}

		private void Update()
		{
			m_lifeTime -= Time.deltaTime;
			transform.position += Vector3.up * m_speed * Time.deltaTime;
			transform.localScale = Vector3.Lerp(Vector3.one * StartScale, Vector3.one, Mathf.Clamp01(m_lifeTime * 2f));
			if (m_lifeTime <= 0f)
			{
				Destroy(gameObject);
			}
		}

		private static GameObject s_snoutCoinSinglePrefab;

		[FormerlySerializedAs("lifeTime")]
		[SerializeField]
		private float m_lifeTime = 2f;

		[FormerlySerializedAs("speed")]
		[SerializeField]
		private float m_speed = 2f;
	}
}
