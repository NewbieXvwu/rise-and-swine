using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.Rewards
{
	public class LootCrateGraphicSpawner : WPFMonoBehaviour
	{
		private static LootCrateGraphicSpawner Instance
		{
			get
			{
				if (LootCrateGraphicSpawner.s_instance == null)
				{
					GameObject spawnerObject = Instantiate<GameObject>(WPFMonoBehaviour.gameData.m_lootCrateGraphicsSpawner);
					LootCrateGraphicSpawner.s_instance = spawnerObject.GetComponent<LootCrateGraphicSpawner>();
				}
				return LootCrateGraphicSpawner.s_instance;
			}
		}

		public static GameObject CreateCrate(LootCrateType type, Transform parent, Vector3 localPosition, Vector3 localScale, Quaternion localRotation)
		{
			if (LootCrateGraphicSpawner.Instance == null)
			{
				return null;
			}
			GameObject cratePrefab;
			switch (type)
			{
				case LootCrateType.Wood:
					cratePrefab = LootCrateGraphicSpawner.Instance.woodCrate;
					break;
				case LootCrateType.Metal:
					cratePrefab = LootCrateGraphicSpawner.Instance.metalCrate;
					break;
				case LootCrateType.Gold:
					cratePrefab = LootCrateGraphicSpawner.Instance.goldCrate;
					break;
				case LootCrateType.Cardboard:
					cratePrefab = LootCrateGraphicSpawner.Instance.cardboardCrate;
					break;
				case LootCrateType.Glass:
					cratePrefab = LootCrateGraphicSpawner.Instance.glassCrate;
					break;
				case LootCrateType.Bronze:
					cratePrefab = LootCrateGraphicSpawner.Instance.bronzeCrate;
					break;
				case LootCrateType.Marble:
					cratePrefab = LootCrateGraphicSpawner.Instance.marbleCrate;
					break;
				default:
					return null;
			}
			return LootCrateGraphicSpawner.CreateObject(cratePrefab, parent, localPosition, localScale, localRotation);
		}

		public static GameObject CreateCrateSmall(LootCrateType type, Transform parent, Vector3 localPosition, Vector3 localScale, Quaternion localRotation)
		{
			if (LootCrateGraphicSpawner.Instance == null)
			{
				return null;
			}
			GameObject cratePrefab;
			switch (type)
			{
				case LootCrateType.Wood:
					cratePrefab = LootCrateGraphicSpawner.Instance.woodCrateSmall;
					break;
				case LootCrateType.Metal:
					cratePrefab = LootCrateGraphicSpawner.Instance.metalCrateSmall;
					break;
				case LootCrateType.Gold:
					cratePrefab = LootCrateGraphicSpawner.Instance.goldCrateSmall;
					break;
				case LootCrateType.Cardboard:
					cratePrefab = LootCrateGraphicSpawner.Instance.cardboardCrateSmall;
					break;
				case LootCrateType.Glass:
					cratePrefab = LootCrateGraphicSpawner.Instance.glassCrateSmall;
					break;
				case LootCrateType.Bronze:
					cratePrefab = LootCrateGraphicSpawner.Instance.bronzeCrateSmall;
					break;
				case LootCrateType.Marble:
					cratePrefab = LootCrateGraphicSpawner.Instance.marbleCrateSmall;
					break;
				default:
					return null;
			}
			return LootCrateGraphicSpawner.CreateObject(cratePrefab, parent, localPosition, localScale, localRotation);
		}

		public static GameObject CreateCrateSilhouette(LootCrateType type, Transform parent, Vector3 localPosition, Vector3 localScale, Quaternion localRotation)
		{
			if (LootCrateGraphicSpawner.Instance == null)
			{
				return null;
			}
			GameObject cratePrefab;
			switch (type)
			{
				case LootCrateType.Wood:
					cratePrefab = LootCrateGraphicSpawner.Instance.woodCrateSilhouette;
					break;
				case LootCrateType.Metal:
					cratePrefab = LootCrateGraphicSpawner.Instance.metalCrateSilhouette;
					break;
				case LootCrateType.Gold:
					cratePrefab = LootCrateGraphicSpawner.Instance.goldCrateSilhouette;
					break;
				case LootCrateType.Cardboard:
					cratePrefab = LootCrateGraphicSpawner.Instance.cardboardCrateSilhouette;
					break;
				case LootCrateType.Glass:
					cratePrefab = LootCrateGraphicSpawner.Instance.glassCrateSilhouette;
					break;
				case LootCrateType.Bronze:
					cratePrefab = LootCrateGraphicSpawner.Instance.bronzeCrateSilhouette;
					break;
				case LootCrateType.Marble:
					cratePrefab = LootCrateGraphicSpawner.Instance.marbleCrateSilhouette;
					break;
				default:
					return null;
			}
			return LootCrateGraphicSpawner.CreateObject(cratePrefab, parent, localPosition, localScale, localRotation);
		}

		private static GameObject CreateObject(GameObject prefab, Transform parent, Vector3 localPosition, Vector3 localScale, Quaternion localRotation)
		{
			GameObject instance = Instantiate<GameObject>(prefab);
			instance.transform.parent = parent;
			instance.transform.localPosition = localPosition;
			instance.transform.localRotation = localRotation;
			instance.transform.localScale = localScale;
			return instance;
		}

		private static LootCrateGraphicSpawner s_instance;

		[SerializeField]
		private GameObject woodCrate;

		[SerializeField]
		private GameObject metalCrate;

		[SerializeField]
		private GameObject goldCrate;

		[SerializeField]
		private GameObject cardboardCrate;

		[SerializeField]
		private GameObject glassCrate;

		[SerializeField]
		private GameObject bronzeCrate;

		[SerializeField]
		private GameObject marbleCrate;

		[SerializeField]
		private GameObject woodCrateSmall;

		[SerializeField]
		private GameObject metalCrateSmall;

		[SerializeField]
		private GameObject goldCrateSmall;

		[SerializeField]
		private GameObject cardboardCrateSmall;

		[SerializeField]
		private GameObject glassCrateSmall;

		[SerializeField]
		private GameObject bronzeCrateSmall;

		[SerializeField]
		private GameObject marbleCrateSmall;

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
	}
}
