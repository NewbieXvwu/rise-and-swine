using System;
using RiseAndSwine.Core;
using RiseAndSwine.Saves;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Rewards
{
	public class MenuLootCrateSlotIndicator : MonoBehaviour
	{
		// The crate icon sits just in front of the slot.
		private const float IconInFront = 0.1f;

		private void Awake()
		{
			m_shine.SetActive(false);
		}

		private void Start()
		{
			if (Singleton<TimeManager>.IsInstantiated() && Singleton<TimeManager>.Instance.Initialized)
			{
				Check();
			}
			else
			{
				Singleton<TimeManager>.Instance.OnInitialize += Check;
			}
		}

		private void OnDestroy()
		{
			StopAllCoroutines();
			// TimeManager is persistent; without this a destroyed indicator (e.g.
			// after leaving the main menu before the clock synced) still got called.
			if (Singleton<TimeManager>.IsInstantiated())
			{
				Singleton<TimeManager>.Instance.OnInitialize -= Check;
			}
		}

		private void Check()
		{
			int crateIndex;
			if (AnyLootCrateCollectible(out crateIndex))
			{
				SpawnCrateIcon(GetLootCrateType(crateIndex));
			}
			else if (FindNextUnlock(out crateIndex))
			{
				SetTimer(crateIndex);
			}
		}

		private bool AnyLootCrateCollectible(out int index)
		{
			index = -1;
			for (int i = 0; i < m_slotCount; i++)
			{
				string slotIdentifier = LootCrateSlot.GetSlotIdentifier(i);
				if (GameProgress.HasKey(slotIdentifier, GameProgress.Location.Local, null))
				{
					string[] stateParts = GameProgress.GetString(slotIdentifier, string.Empty, GameProgress.Location.Local, null).Split(new char[]
					{
						','
					});
					if (stateParts.Length > 0 && LootCrateSlotStateSaveNames.IsExactly(stateParts[0], LootCrateSlot.State.Unlocked))
					{
						index = i;
						return true;
					}
					if (Singleton<TimeManager>.Instance.HasTimer(slotIdentifier) && Singleton<TimeManager>.Instance.TimeLeft(slotIdentifier) <= 0f)
					{
						index = i;
						return true;
					}
				}
			}
			return false;
		}

		private LootCrateType GetLootCrateType(int index)
		{
			string slotIdentifier = LootCrateSlot.GetSlotIdentifier(index);
			string[] stateParts = GameProgress.GetString(slotIdentifier, string.Empty, GameProgress.Location.Local, null).Split(new char[]
			{
				','
			});
			return LootCrateSaveNames.Parse(stateParts[1]);
		}

		private bool FindNextUnlock(out int index)
		{
			index = -1;
			float nearestUnlockTime = float.MaxValue;
			for (int i = 0; i < m_slotCount; i++)
			{
				string slotIdentifier = LootCrateSlot.GetSlotIdentifier(i);
				if (Singleton<TimeManager>.Instance.HasTimer(slotIdentifier) && Singleton<TimeManager>.Instance.TimeLeft(slotIdentifier) < nearestUnlockTime)
				{
					index = i;
					nearestUnlockTime = Singleton<TimeManager>.Instance.TimeLeft(slotIdentifier);
				}
			}
			return index >= 0;
		}

		private void SetTimer(int index)
		{
			string slotIdentifier = LootCrateSlot.GetSlotIdentifier(index);
			if (Singleton<TimeManager>.Instance.HasTimer(slotIdentifier))
			{
				float delay = Singleton<TimeManager>.Instance.TimeLeft(slotIdentifier);
				StartCoroutine(CoroutineRunner.DelayActionSequence(new Action(Check), delay, true));
			}
		}

		private void SpawnCrateIcon(LootCrateType type)
		{
			GameObject silhouette = LootCrateGraphicSpawner.CreateCrateSilhouette(type, transform, Vector3.zero, Vector3.one, Quaternion.identity);
			LayerHelper.SetLayer(silhouette, gameObject.layer, true);
			GameObject crateIcon = LootCrateGraphicSpawner.CreateCrateSmall(type, transform, Vector3.back * IconInFront, Vector3.one, Quaternion.identity);
			LayerHelper.SetLayer(crateIcon, gameObject.layer, true);
			m_shine.SetActive(true);
		}

		[FormerlySerializedAs("shine")]
		[SerializeField]
		private GameObject m_shine;

		[FormerlySerializedAs("slotCount")]
		[SerializeField]
		private int m_slotCount;
	}
}
