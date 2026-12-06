using System;
using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.Rewards
{
	public class DailyChallengeNextCrates : WPFMonoBehaviour
	{
		private void Start()
		{
			if (!Singleton<DailyChallenge>.IsInstantiated())
			{
				return;
			}
			lootCrates = new GameObject("LootCrates").transform;
			lootCrates.transform.parent = transform;
			lootCrates.transform.localPosition = Vector3.zero;
			lootCrates.transform.localScale = Vector3.one;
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
			for (int i = 0; i < lootCrates.childCount; i++)
			{
				Destroy(lootCrates.GetChild(i).gameObject);
			}
			for (int j = 0; j < cratePositions.Length; j++)
			{
				GameObject silhouette;
				GameObject crate;
				switch (Singleton<DailyChallenge>.Instance.TomorrowsLootCrate(j))
				{
					case LootCrateType.Wood:
						silhouette = Instantiate<GameObject>(woodCrateSilhouette);
						crate = Instantiate<GameObject>(woodCratePrefab);
						break;
					case LootCrateType.Metal:
						silhouette = Instantiate<GameObject>(metalCrateSilhouette);
						crate = Instantiate<GameObject>(metalCratePrefab);
						break;
					case LootCrateType.Gold:
						silhouette = Instantiate<GameObject>(goldCrateSilhouette);
						crate = Instantiate<GameObject>(goldCratePrefab);
						break;
					case LootCrateType.Cardboard:
						silhouette = Instantiate<GameObject>(cardboardCrateSilhouette);
						crate = Instantiate<GameObject>(cardboardCratePrefab);
						break;
					case LootCrateType.Glass:
						silhouette = Instantiate<GameObject>(glassCrateSilhouette);
						crate = Instantiate<GameObject>(glassCratePrefab);
						break;
					case LootCrateType.Bronze:
						silhouette = Instantiate<GameObject>(bronzeCrateSilhouette);
						crate = Instantiate<GameObject>(bronzeCratePrefab);
						break;
					case LootCrateType.Marble:
						silhouette = Instantiate<GameObject>(marbleCrateSilhouette);
						crate = Instantiate<GameObject>(marbleCratePrefab);
						break;
					default:
						return;
				}
				silhouette.transform.parent = lootCrates;
				silhouette.transform.position = cratePositions[j].transform.position;
				silhouette.transform.localScale = cratePositions[j].transform.localScale;
				silhouette.transform.localRotation = cratePositions[j].transform.localRotation;
				silhouette.layer = base.gameObject.layer;
				silhouette.GetComponent<Renderer>().sortingLayerName = "Popup";
				crate.transform.parent = lootCrates.transform;
				crate.transform.localPosition = silhouette.transform.localPosition + new Vector3(0f, 0f, -0.1f);
				crate.transform.localScale = cratePositions[j].transform.localScale;
				crate.transform.localRotation = cratePositions[j].transform.localRotation;
				crate.layer = base.gameObject.layer;
				crate.GetComponent<Renderer>().sortingLayerName = "Popup";
			}
		}

		[SerializeField]
		private GameObject[] cratePositions;

		[SerializeField]
		private GameObject woodCratePrefab;

		[SerializeField]
		private GameObject metalCratePrefab;

		[SerializeField]
		private GameObject goldCratePrefab;

		[SerializeField]
		private GameObject cardboardCratePrefab;

		[SerializeField]
		private GameObject glassCratePrefab;

		[SerializeField]
		private GameObject bronzeCratePrefab;

		[SerializeField]
		private GameObject marbleCratePrefab;

		[SerializeField]
		private GameObject woodCrateSilhouette;

		[SerializeField]
		private GameObject metalCrateSilhouette;

		[SerializeField]
		private GameObject goldCrateSilhouette;

		[SerializeField]
		private GameObject cardboardCrateSilhouette;

		[SerializeField]
		private GameObject glassCrateSilhouette;

		[SerializeField]
		private GameObject bronzeCrateSilhouette;

		[SerializeField]
		private GameObject marbleCrateSilhouette;

		private Transform lootCrates;
	}
}
