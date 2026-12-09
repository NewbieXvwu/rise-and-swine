using System;
using System.Collections.Generic;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Saves;
using RiseAndSwine.Ui;
using UnityEngine;
using GridLayout = RiseAndSwine.Ui.GridLayout;
using UnityEngine.Serialization;

namespace RiseAndSwine.Rewards
{
	public class LootCrateSlots : MonoBehaviour
	{
		// Default unlock times of each crate type, in hours, used when the
		// app config sets none.
		private const float WoodUnlockHours = 8f;

		private const float MetalUnlockHours = 24f;

		private const float GoldUnlockHours = 48f;

		private const float GlassUnlockHours = 4f;

		private const float BronzeUnlockHours = 16f;

		private const float MarbleUnlockHours = 28f;

		// Unlock time of any other crate type.
		private const float OtherUnlockHours = 72f;

		// Number of crate slots unless the prefab sets another.
		private const int DefaultSlotCount = 4;

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			LootCrateSlots.SlotsAvailable = 0;
			LootCrateSlots.s_overflowCrateType = LootCrateType.None;
			LootCrateSlots.s_instance = null;
		}

		public static int SlotsAvailable { get; private set; }

		private void Awake()
		{
			LootCrateSlots.s_instance = this;
			List<LootCrateSlot> createdSlots = new List<LootCrateSlot>();
			for (int i = 0; i < m_slotCount; i++)
			{
				GameObject slotObject = Instantiate<GameObject>(m_lootCrateSlotPrefab);
				if (slotObject != null)
				{
					slotObject.name = string.Format("Slot{0}", i + 1);
					slotObject.transform.parent = transform;
					LootCrateSlot slot = slotObject.GetComponent<LootCrateSlot>();
					slot.Initialize(false, i, LootCrateType.None);
					createdSlots.Add(slot);
				}
			}
			m_slots = createdSlots.ToArray();
			LootCrateSlots.SlotsAvailable = m_slots.Length;
			GridLayout gridLayout = GetComponent<GridLayout>();
			gridLayout.UpdateLayout();
			if (m_slotsFullBubble != null)
			{
				m_slotsFullBubble.transform.position = m_slots[m_slotCount - 1].transform.position;
			}
			ShowFullBubble(LootCrateSlots.AreSlotsFull());
			if (LootCrateSlots.s_overflowCrateType != LootCrateType.None)
			{
				LootCrateType overflowType = LootCrateSlots.s_overflowCrateType;
				m_unlockCrateSlotDialog = ShowNoFreeSlotsDialog(overflowType, delegate
				{
					if (m_unlockCrateSlotDialog != null && GameProgress.UseSnoutCoins(m_unlockCrateSlotDialog.SnoutCoinPrice))
					{
						Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.snoutCoinUse);
						LootCrate.SpawnLootCrateOpeningDialog(overflowType, 1, WPFMonoBehaviour.hudCamera, null, new LootCrate.AnalyticData("CakeRaceOverflowUnlock", m_unlockCrateSlotDialog.SnoutCoinPrice.ToString(), LootCrate.AdWatched.NotApplicaple));
						SendLootCrateUnlockedFlurryEvent(overflowType, m_unlockCrateSlotDialog.SnoutCoinPrice, "overflow");
					}
				});
				LootCrateSlots.s_overflowCrateType = LootCrateType.None;
			}
		}

		private void OnDestroy()
		{
			LootCrateSlots.s_instance = null;
		}

		public bool IsPopUpOpen()
		{
			return m_unlockCrateSlotDialog != null;
		}

		public void ShowFullBubble(bool show)
		{
			if (m_slotsFullBubble != null)
			{
				m_slotsFullBubble.SetActive(show);
			}
		}

		public static GameObject GetCratePrefab(LootCrateType crateType)
		{
			GameObject[] crateIcons = WPFMonoBehaviour.gameData.m_lootCrateLargeIcons.ToArray();
			if (crateType >= LootCrateType.Wood && crateType < (LootCrateType)crateIcons.Length)
			{
				return crateIcons[(int)crateType];
			}
			return null;
		}

		public void ShowUnlockDialog(LootCrateType crateType, int price, int timeLeft, TextDialog.OnConfirm onConfirm, UnlockLootCrateSlotDialog.UnlockType unlockType)
		{
			if (Singleton<BuildCustomizationLoader>.Instance.IsOdyssey)
			{
				return;
			}
			if (m_unlockCrateSlotDialogPrefab == null)
			{
				return;
			}
			if (m_unlockCrateSlotDialog == null)
			{
				m_unlockCrateSlotDialog = Instantiate<GameObject>(m_unlockCrateSlotDialogPrefab).GetComponent<UnlockLootCrateSlotDialog>();
			}
			m_unlockCrateSlotDialog.Open();
			m_unlockCrateSlotDialog.SetInfoLabel(unlockType);
			m_unlockCrateSlotDialog.SetOnConfirm(onConfirm);
			m_unlockCrateSlotDialog.InitPopup(price, timeLeft, LootCrateSlots.GetCratePrefab(crateType), crateType);
		}

		public UnlockLootCrateSlotDialog ShowNoFreeSlotsDialog(LootCrateType crateType, TextDialog.OnConfirm onConfirm)
		{
			if (WPFMonoBehaviour.gameData.m_noFreeCrateSlotsPopup == null)
			{
				return null;
			}
			UnlockLootCrateSlotDialog dialog = Instantiate<GameObject>(WPFMonoBehaviour.gameData.m_noFreeCrateSlotsPopup).GetComponent<UnlockLootCrateSlotDialog>();
			dialog.Open();
			dialog.SetOnConfirm(onConfirm);
			int openTime = LootCrateSlots.GetOpenTimeForCrate(crateType);
			dialog.InitPopup(LootCrateSlot.GetSnoutCoinPrice(crateType, (float)openTime), openTime, LootCrateSlots.GetCratePrefab(crateType), crateType);
			return dialog;
		}

		public static bool AreSlotsFull()
		{
			for (int i = 0; i < LootCrateSlots.SlotsAvailable; i++)
			{
				if (!LootCrateSlots.IsSlotOccupied(i))
				{
					return false;
				}
			}
			return true;
		}

		public static void AddLootCrateToFreeSlot(LootCrateType crateType)
		{
			for (int i = 0; i < LootCrateSlots.SlotsAvailable; i++)
			{
				if (!LootCrateSlots.IsSlotOccupied(i))
				{
					LootCrateSlots.AddLootCrateToSlot(i, crateType);
					int addedCount = GameProgress.GetInt(ProgressKeys.LootCratesAddedToSlots, 0, GameProgress.Location.Local, null);
					GameProgress.SetInt(ProgressKeys.LootCratesAddedToSlots, ++addedCount, GameProgress.Location.Local);
					if (LootCrateSlots.s_instance != null)
					{
						LootCrateSlots.s_instance.ShowFullBubble(LootCrateSlots.AreSlotsFull());
					}
					return;
				}
			}
			LootCrateSlots.s_overflowCrateType = crateType;
		}

		public static void AddLootCrateToSlot(int index, LootCrateType crateType)
		{
			string slotIdentifier = LootCrateSlot.GetSlotIdentifier(index);
			GameProgress.SetString(slotIdentifier, LootCrateSlotValues.NewSlot(LootCrateSlotStateSaveNames.Of(LootCrateSlot.State.Inactive), LootCrateSaveNames.Of(crateType)), GameProgress.Location.Local);
		}

		public static int TryToActivateLootCrateAtSlot(int index, LootCrateType crateType, OnTimedOut onCrateUnlocked)
		{
			if (LootCrateSlots.IsUnlockingInProgress())
			{
				return -1;
			}
			string slotIdentifier = LootCrateSlot.GetSlotIdentifier(index);
			GameProgress.SetString(slotIdentifier, LootCrateSlotValues.Slot(LootCrateSlotStateSaveNames.Of(LootCrateSlot.State.Locked), LootCrateSaveNames.Of(crateType)), GameProgress.Location.Local);
			if (!Singleton<TimeManager>.Instance.HasTimer(slotIdentifier))
			{
				DateTime openTime = Singleton<TimeManager>.Instance.CurrentTime.AddSeconds((double)LootCrateSlots.GetOpenTimeForCrate(crateType));
				Singleton<TimeManager>.Instance.CreateTimer(slotIdentifier, openTime, onCrateUnlocked);
				GameProgress.SetString(ProgressKeys.LootCrateSlotOpening, slotIdentifier, GameProgress.Location.Local);
				if (LootCrateSlots.s_instance != null)
				{
					LootCrateSlots.s_instance.ShowFullBubble(LootCrateSlots.AreSlotsFull());
				}
				return 0;
			}
			return 1;
		}

		public static bool IsUnlockingInProgress()
		{
			return GameProgress.HasKey(ProgressKeys.LootCrateSlotOpening, GameProgress.Location.Local, null);
		}

		public static void InformCrateUnlocked(string identifier, LootCrateType crateType, int snoutCoinCost = 0)
		{
			if (GameProgress.GetString(ProgressKeys.LootCrateSlotOpening, string.Empty, GameProgress.Location.Local, null).Equals(identifier))
			{
				GameProgress.DeleteKey(ProgressKeys.LootCrateSlotOpening, GameProgress.Location.Local);
			}
			if (LootCrateSlots.s_instance != null)
			{
				LootCrateSlots.s_instance.SendLootCrateUnlockedFlurryEvent(crateType, snoutCoinCost, "default");
			}
		}

		private void SendLootCrateUnlockedFlurryEvent(LootCrateType crateType, int snoutCoinCost, string unlockType)
		{
			int unlockedCount = GameProgress.GetInt(ProgressKeys.LootCratesUnlockedFromSlots, 0, GameProgress.Location.Local, null);
			GameProgress.SetInt(ProgressKeys.LootCratesUnlockedFromSlots, ++unlockedCount, GameProgress.Location.Local);
		}

		public static void InformCrateOpened(string identifier, LootCrateType crateType)
		{
			if (LootCrateSlots.s_instance != null)
			{
				LootCrateSlots.s_instance.ShowFullBubble(LootCrateSlots.AreSlotsFull());
			}
		}

		public static int GetOpenTimeForCrate(LootCrateType crateType)
		{
			string configKey = crateType.ToString();
			if (Singleton<GameConfigurationManager>.Instance.HasValue("lootcrate_open_times", configKey))
			{
				int configuredTime = Singleton<GameConfigurationManager>.Instance.GetValue<int>("lootcrate_open_times", configKey);
				if (configuredTime > 0)
				{
					return configuredTime;
				}
			}
			switch (crateType)
			{
				case LootCrateType.Wood:
					return LootCrateSlots.HoursToSeconds(WoodUnlockHours);
				case LootCrateType.Metal:
					return LootCrateSlots.HoursToSeconds(MetalUnlockHours);
				case LootCrateType.Gold:
					return LootCrateSlots.HoursToSeconds(GoldUnlockHours);
				case LootCrateType.Cardboard:
					return LootCrateSlots.HoursToSeconds(2f);
				case LootCrateType.Glass:
					return LootCrateSlots.HoursToSeconds(GlassUnlockHours);
				case LootCrateType.Bronze:
					return LootCrateSlots.HoursToSeconds(BronzeUnlockHours);
				case LootCrateType.Marble:
					return LootCrateSlots.HoursToSeconds(MarbleUnlockHours);
				default:
					return LootCrateSlots.HoursToSeconds(OtherUnlockHours);
			}
		}

		private static int HoursToSeconds(float hours)
		{
			const float secondsPerHour = 3600f;
			return Mathf.FloorToInt(secondsPerHour * hours);
		}

		private static bool IsSlotOccupied(int index)
		{
			string slotIdentifier = LootCrateSlot.GetSlotIdentifier(index);
			return GameProgress.HasKey(slotIdentifier, GameProgress.Location.Local, null);
		}

		[FormerlySerializedAs("lootCrateSlotPrefab")]
		[SerializeField]
		private GameObject m_lootCrateSlotPrefab;

		[FormerlySerializedAs("slotCount")]
		[SerializeField]
		private int m_slotCount = DefaultSlotCount;

		[FormerlySerializedAs("unlockCrateSlotDialogPrefab")]
		[SerializeField]
		private GameObject m_unlockCrateSlotDialogPrefab;

		[FormerlySerializedAs("slotsFullBubble")]
		[SerializeField]
		private GameObject m_slotsFullBubble;

		private UnlockLootCrateSlotDialog m_unlockCrateSlotDialog;

		private LootCrateSlot[] m_slots;

		private static LootCrateType s_overflowCrateType = LootCrateType.None;

		private static LootCrateSlots s_instance;

	}
}
