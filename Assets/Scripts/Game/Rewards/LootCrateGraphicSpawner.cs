using RiseAndSwine.Core;
using UnityEngine;
using UnityEngine.Serialization;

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
					cratePrefab = LootCrateGraphicSpawner.Instance.m_woodCrate;
					break;
				case LootCrateType.Metal:
					cratePrefab = LootCrateGraphicSpawner.Instance.m_metalCrate;
					break;
				case LootCrateType.Gold:
					cratePrefab = LootCrateGraphicSpawner.Instance.m_goldCrate;
					break;
				case LootCrateType.Cardboard:
					cratePrefab = LootCrateGraphicSpawner.Instance.m_cardboardCrate;
					break;
				case LootCrateType.Glass:
					cratePrefab = LootCrateGraphicSpawner.Instance.m_glassCrate;
					break;
				case LootCrateType.Bronze:
					cratePrefab = LootCrateGraphicSpawner.Instance.m_bronzeCrate;
					break;
				case LootCrateType.Marble:
					cratePrefab = LootCrateGraphicSpawner.Instance.m_marbleCrate;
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
					cratePrefab = LootCrateGraphicSpawner.Instance.m_woodCrateSmall;
					break;
				case LootCrateType.Metal:
					cratePrefab = LootCrateGraphicSpawner.Instance.m_metalCrateSmall;
					break;
				case LootCrateType.Gold:
					cratePrefab = LootCrateGraphicSpawner.Instance.m_goldCrateSmall;
					break;
				case LootCrateType.Cardboard:
					cratePrefab = LootCrateGraphicSpawner.Instance.m_cardboardCrateSmall;
					break;
				case LootCrateType.Glass:
					cratePrefab = LootCrateGraphicSpawner.Instance.m_glassCrateSmall;
					break;
				case LootCrateType.Bronze:
					cratePrefab = LootCrateGraphicSpawner.Instance.m_bronzeCrateSmall;
					break;
				case LootCrateType.Marble:
					cratePrefab = LootCrateGraphicSpawner.Instance.m_marbleCrateSmall;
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
					cratePrefab = LootCrateGraphicSpawner.Instance.m_woodCrateSilhouette;
					break;
				case LootCrateType.Metal:
					cratePrefab = LootCrateGraphicSpawner.Instance.m_metalCrateSilhouette;
					break;
				case LootCrateType.Gold:
					cratePrefab = LootCrateGraphicSpawner.Instance.m_goldCrateSilhouette;
					break;
				case LootCrateType.Cardboard:
					cratePrefab = LootCrateGraphicSpawner.Instance.m_cardboardCrateSilhouette;
					break;
				case LootCrateType.Glass:
					cratePrefab = LootCrateGraphicSpawner.Instance.m_glassCrateSilhouette;
					break;
				case LootCrateType.Bronze:
					cratePrefab = LootCrateGraphicSpawner.Instance.m_bronzeCrateSilhouette;
					break;
				case LootCrateType.Marble:
					cratePrefab = LootCrateGraphicSpawner.Instance.m_marbleCrateSilhouette;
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

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			LootCrateGraphicSpawner.s_instance = null;
		}

		private static LootCrateGraphicSpawner s_instance;

		[FormerlySerializedAs("woodCrate")]
		[SerializeField]
		private GameObject m_woodCrate;

		[FormerlySerializedAs("metalCrate")]
		[SerializeField]
		private GameObject m_metalCrate;

		[FormerlySerializedAs("goldCrate")]
		[SerializeField]
		private GameObject m_goldCrate;

		[FormerlySerializedAs("cardboardCrate")]
		[SerializeField]
		private GameObject m_cardboardCrate;

		[FormerlySerializedAs("glassCrate")]
		[SerializeField]
		private GameObject m_glassCrate;

		[FormerlySerializedAs("bronzeCrate")]
		[SerializeField]
		private GameObject m_bronzeCrate;

		[FormerlySerializedAs("marbleCrate")]
		[SerializeField]
		private GameObject m_marbleCrate;

		[FormerlySerializedAs("woodCrateSmall")]
		[SerializeField]
		private GameObject m_woodCrateSmall;

		[FormerlySerializedAs("metalCrateSmall")]
		[SerializeField]
		private GameObject m_metalCrateSmall;

		[FormerlySerializedAs("goldCrateSmall")]
		[SerializeField]
		private GameObject m_goldCrateSmall;

		[FormerlySerializedAs("cardboardCrateSmall")]
		[SerializeField]
		private GameObject m_cardboardCrateSmall;

		[FormerlySerializedAs("glassCrateSmall")]
		[SerializeField]
		private GameObject m_glassCrateSmall;

		[FormerlySerializedAs("bronzeCrateSmall")]
		[SerializeField]
		private GameObject m_bronzeCrateSmall;

		[FormerlySerializedAs("marbleCrateSmall")]
		[SerializeField]
		private GameObject m_marbleCrateSmall;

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
	}
}
