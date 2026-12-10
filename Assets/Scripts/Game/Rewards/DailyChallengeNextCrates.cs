using System;
using RiseAndSwine.Core;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Rewards
{
	public class DailyChallengeNextCrates : WPFMonoBehaviour
	{
		// The crate is drawn just in front of its silhouette.
		private const float CrateInFront = 0.1f;

		private void Start()
		{
			if (!Singleton<DailyChallenge>.IsInstantiated())
			{
				return;
			}
			m_lootCrates = new GameObject("LootCrates").transform;
			m_lootCrates.transform.parent = transform;
			m_lootCrates.transform.localPosition = Vector3.zero;
			m_lootCrates.transform.localScale = Vector3.one;
			if (Singleton<DailyChallenge>.Instance.Initialized)
			{
				UpdateLootCrates();
				DailyChallenge dailyChallenge = Singleton<DailyChallenge>.Instance;
				dailyChallenge.OnDailyChallengeChanged += new Action(UpdateLootCrates);
			}
			else
			{
				DailyChallenge dailyChallengeForEvents = Singleton<DailyChallenge>.Instance;
				dailyChallengeForEvents.OnInitialize += new Action(delegate ()
				{
					UpdateLootCrates();
					DailyChallenge dailyChallengeInCallback = Singleton<DailyChallenge>.Instance;
					dailyChallengeInCallback.OnDailyChallengeChanged += new Action(UpdateLootCrates);
				});
			}
		}

		private void OnDestroy()
		{
			if (Singleton<DailyChallenge>.IsInstantiated())
			{
				DailyChallenge dailyChallenge = Singleton<DailyChallenge>.Instance;
				dailyChallenge.OnDailyChallengeChanged -= new Action(UpdateLootCrates);
			}
		}

		private void UpdateLootCrates()
		{
			for (int i = 0; i < m_lootCrates.childCount; i++)
			{
				Destroy(m_lootCrates.GetChild(i).gameObject);
			}
			for (int j = 0; j < m_cratePositions.Length; j++)
			{
				GameObject silhouette;
				GameObject crate;
				switch (Singleton<DailyChallenge>.Instance.TomorrowsLootCrate(j))
				{
					case LootCrateType.Wood:
						silhouette = Instantiate<GameObject>(m_woodCrateSilhouette);
						crate = Instantiate<GameObject>(m_woodCratePrefab);
						break;
					case LootCrateType.Metal:
						silhouette = Instantiate<GameObject>(m_metalCrateSilhouette);
						crate = Instantiate<GameObject>(m_metalCratePrefab);
						break;
					case LootCrateType.Gold:
						silhouette = Instantiate<GameObject>(m_goldCrateSilhouette);
						crate = Instantiate<GameObject>(m_goldCratePrefab);
						break;
					case LootCrateType.Cardboard:
						silhouette = Instantiate<GameObject>(m_cardboardCrateSilhouette);
						crate = Instantiate<GameObject>(m_cardboardCratePrefab);
						break;
					case LootCrateType.Glass:
						silhouette = Instantiate<GameObject>(m_glassCrateSilhouette);
						crate = Instantiate<GameObject>(m_glassCratePrefab);
						break;
					case LootCrateType.Bronze:
						silhouette = Instantiate<GameObject>(m_bronzeCrateSilhouette);
						crate = Instantiate<GameObject>(m_bronzeCratePrefab);
						break;
					case LootCrateType.Marble:
						silhouette = Instantiate<GameObject>(m_marbleCrateSilhouette);
						crate = Instantiate<GameObject>(m_marbleCratePrefab);
						break;
					default:
						return;
				}
				silhouette.transform.parent = m_lootCrates;
				silhouette.transform.position = m_cratePositions[j].transform.position;
				silhouette.transform.localScale = m_cratePositions[j].transform.localScale;
				silhouette.transform.localRotation = m_cratePositions[j].transform.localRotation;
				silhouette.layer = base.gameObject.layer;
				silhouette.GetComponent<Renderer>().sortingLayerName = "Popup";
				crate.transform.parent = m_lootCrates.transform;
				crate.transform.localPosition = silhouette.transform.localPosition + new Vector3(0f, 0f, -CrateInFront);
				crate.transform.localScale = m_cratePositions[j].transform.localScale;
				crate.transform.localRotation = m_cratePositions[j].transform.localRotation;
				crate.layer = base.gameObject.layer;
				crate.GetComponent<Renderer>().sortingLayerName = "Popup";
			}
		}

		[FormerlySerializedAs("cratePositions")]
		[SerializeField]
		private GameObject[] m_cratePositions;

		[FormerlySerializedAs("woodCratePrefab")]
		[SerializeField]
		private GameObject m_woodCratePrefab;

		[FormerlySerializedAs("metalCratePrefab")]
		[SerializeField]
		private GameObject m_metalCratePrefab;

		[FormerlySerializedAs("goldCratePrefab")]
		[SerializeField]
		private GameObject m_goldCratePrefab;

		[FormerlySerializedAs("cardboardCratePrefab")]
		[SerializeField]
		private GameObject m_cardboardCratePrefab;

		[FormerlySerializedAs("glassCratePrefab")]
		[SerializeField]
		private GameObject m_glassCratePrefab;

		[FormerlySerializedAs("bronzeCratePrefab")]
		[SerializeField]
		private GameObject m_bronzeCratePrefab;

		[FormerlySerializedAs("marbleCratePrefab")]
		[SerializeField]
		private GameObject m_marbleCratePrefab;

		[FormerlySerializedAs("woodCrateSilhouette")]
		[SerializeField]
		private GameObject m_woodCrateSilhouette;

		[FormerlySerializedAs("metalCrateSilhouette")]
		[SerializeField]
		private GameObject m_metalCrateSilhouette;

		[FormerlySerializedAs("goldCrateSilhouette")]
		[SerializeField]
		private GameObject m_goldCrateSilhouette;

		[FormerlySerializedAs("cardboardCrateSilhouette")]
		[SerializeField]
		private GameObject m_cardboardCrateSilhouette;

		[FormerlySerializedAs("glassCrateSilhouette")]
		[SerializeField]
		private GameObject m_glassCrateSilhouette;

		[FormerlySerializedAs("bronzeCrateSilhouette")]
		[SerializeField]
		private GameObject m_bronzeCrateSilhouette;

		[FormerlySerializedAs("marbleCrateSilhouette")]
		[SerializeField]
		private GameObject m_marbleCrateSilhouette;

		private Transform m_lootCrates;
	}
}
