using System;
using UnityEngine;

public class DailyChallengeNextCrates : WPFMonoBehaviour
{
	private void Start()
	{
		if (!Singleton<DailyChallenge>.IsInstantiated())
		{
			return;
		}
		lootCrates = new GameObject("LootCrates").transform;
		lootCrates.transform.parent = base.transform;
		lootCrates.transform.localPosition = Vector3.zero;
		lootCrates.transform.localScale = Vector3.one;
		if (Singleton<DailyChallenge>.Instance.Initialized)
		{
			UpdateLootCrates();
			DailyChallenge instance = Singleton<DailyChallenge>.Instance;
			instance.OnDailyChallengeChanged = (Action)Delegate.Combine(instance.OnDailyChallengeChanged, new Action(UpdateLootCrates));
		}
		else
		{
			DailyChallenge instance2 = Singleton<DailyChallenge>.Instance;
			instance2.OnInitialize = (Action)Delegate.Combine(instance2.OnInitialize, new Action(delegate ()
			{
				UpdateLootCrates();
				DailyChallenge instance3 = Singleton<DailyChallenge>.Instance;
				instance3.OnDailyChallengeChanged = (Action)Delegate.Combine(instance3.OnDailyChallengeChanged, new Action(UpdateLootCrates));
			}));
		}
	}

	private void OnDestroy()
	{
		if (Singleton<DailyChallenge>.IsInstantiated())
		{
			DailyChallenge instance = Singleton<DailyChallenge>.Instance;
			instance.OnDailyChallengeChanged = (Action)Delegate.Remove(instance.OnDailyChallengeChanged, new Action(UpdateLootCrates));
		}
	}

	private void UpdateLootCrates()
	{
		for (int i = 0; i < lootCrates.childCount; i++)
		{
			UnityEngine.Object.Destroy(lootCrates.GetChild(i).gameObject);
		}
		for (int j = 0; j < cratePositions.Length; j++)
		{
			GameObject gameObject;
			GameObject gameObject2;
			switch (Singleton<DailyChallenge>.Instance.TomorrowsLootCrate(j))
			{
				case LootCrateType.Wood:
					gameObject = UnityEngine.Object.Instantiate<GameObject>(woodCrateSilhouette);
					gameObject2 = UnityEngine.Object.Instantiate<GameObject>(woodCratePrefab);
					break;
				case LootCrateType.Metal:
					gameObject = UnityEngine.Object.Instantiate<GameObject>(metalCrateSilhouette);
					gameObject2 = UnityEngine.Object.Instantiate<GameObject>(metalCratePrefab);
					break;
				case LootCrateType.Gold:
					gameObject = UnityEngine.Object.Instantiate<GameObject>(goldCrateSilhouette);
					gameObject2 = UnityEngine.Object.Instantiate<GameObject>(goldCratePrefab);
					break;
				case LootCrateType.Cardboard:
					gameObject = UnityEngine.Object.Instantiate<GameObject>(cardboardCrateSilhouette);
					gameObject2 = UnityEngine.Object.Instantiate<GameObject>(cardboardCratePrefab);
					break;
				case LootCrateType.Glass:
					gameObject = UnityEngine.Object.Instantiate<GameObject>(glassCrateSilhouette);
					gameObject2 = UnityEngine.Object.Instantiate<GameObject>(glassCratePrefab);
					break;
				case LootCrateType.Bronze:
					gameObject = UnityEngine.Object.Instantiate<GameObject>(bronzeCrateSilhouette);
					gameObject2 = UnityEngine.Object.Instantiate<GameObject>(bronzeCratePrefab);
					break;
				case LootCrateType.Marble:
					gameObject = UnityEngine.Object.Instantiate<GameObject>(marbleCrateSilhouette);
					gameObject2 = UnityEngine.Object.Instantiate<GameObject>(marbleCratePrefab);
					break;
				default:
					return;
			}
			gameObject.transform.parent = lootCrates;
			gameObject.transform.position = cratePositions[j].transform.position;
			gameObject.transform.localScale = cratePositions[j].transform.localScale;
			gameObject.transform.localRotation = cratePositions[j].transform.localRotation;
			gameObject.layer = base.gameObject.layer;
			gameObject.GetComponent<Renderer>().sortingLayerName = "Popup";
			gameObject2.transform.parent = lootCrates.transform;
			gameObject2.transform.localPosition = gameObject.transform.localPosition + new Vector3(0f, 0f, -0.1f);
			gameObject2.transform.localScale = cratePositions[j].transform.localScale;
			gameObject2.transform.localRotation = cratePositions[j].transform.localRotation;
			gameObject2.layer = base.gameObject.layer;
			gameObject2.GetComponent<Renderer>().sortingLayerName = "Popup";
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
