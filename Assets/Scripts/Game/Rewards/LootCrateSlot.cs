using System;
using UnityEngine;
using TMPro;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Localization;
using RiseAndSwine.Saves;
using RiseAndSwine.SpineBake;
using RiseAndSwine.Store;
using RiseAndSwine.Ui;
using UnityEngine.Serialization;

namespace RiseAndSwine.Rewards
{
	public class LootCrateSlot : WPFMonoBehaviour
	{
		// The accessible crate is drawn larger; an inaccessible one sits
		// slightly higher.
		private const float AccessibleCrateScale = 1.2f;

		private const float InaccessibleCrateOffset = 0.1f;

		// Text wrap widths for Latin and Kanji text, in characters.
		private const int LatinWrapWidth = 8;

		private const int KanjiWrapWidth = 4;

		// The countdown labels refresh once a minute.
		private const float LabelRefreshInterval = 60f;

		private const float SecondsPerHour = 3600f;

		private const float SecondsPerMinute = 60f;

		// Snout coins per hour left to open a locked crate when the
		// configuration has no rate for its type, and the range the price is
		// clamped to.
		private const int FallbackHourlyRate = 15;

		private const float MinimumSnoutPrice = 2f;

		private const float MaximumSnoutPrice = 9999f;

		private void FindComponents()
		{
			if (m_areComponentsSet)
			{
				return;
			}
			m_lootCrateSlots = base.transform.parent.GetComponent<LootCrateSlots>();
			m_priceRoot = m_activeRoot.Find("Price");
			m_timeRoot = m_activeRoot.Find("Time");
			m_crateHolder = m_activeRoot.Find("Crate");
			Transform found = m_priceRoot.Find("Label");
			if (found != null)
			{
				m_priceLabels = found.GetComponentsInChildren<TextMeshPro>();
			}
			found = m_timeRoot.Find("Label");
			if (found != null)
			{
				m_timeLabels = found.GetComponentsInChildren<TextMeshPro>();
			}
			found = m_activeRoot.Find("Info");
			if (found != null)
			{
				m_activeInfoLabels = found.GetComponentsInChildren<TextMeshPro>();
			}
			found = m_timeRoot.Find("Lock");
			if (found != null)
			{
				m_lockIcon = found.GetComponent<Renderer>();
			}
			found = m_timeRoot.Find("Clock");
			if (found != null)
			{
				m_clockIcon = found.GetComponent<Renderer>();
			}
			m_areComponentsSet = true;
			ChangeState(LootCrateSlot.State.Empty);
		}

		private void OnDestroy()
		{
			if (Singleton<TimeManager>.IsInstantiated() && Singleton<TimeManager>.Instance.HasTimer(m_identifier))
			{
				Singleton<TimeManager>.Instance.Unsubscribe(m_identifier, new OnTimedOut(OnCrateUnlocked));
			}
		}

		private void ChangeState(State newState)
		{
			state = newState;
			if (state == LootCrateSlot.State.Empty)
			{
				m_crateType = LootCrateType.None;
			}
			m_activeRoot.gameObject.SetActive(state != LootCrateSlot.State.Empty);
			m_emptyRoot.gameObject.SetActive(state == LootCrateSlot.State.Empty);
			m_unlockedRoot.gameObject.SetActive(state == LootCrateSlot.State.Unlocked);
			m_priceRoot.gameObject.SetActive(state == LootCrateSlot.State.Locked);
			m_timeRoot.gameObject.SetActive(state != LootCrateSlot.State.Unlocked);
			m_lockIcon.enabled = (state == LootCrateSlot.State.Inactive);
			m_clockIcon.enabled = (state == LootCrateSlot.State.Locked);
			bool isAccessible = state == LootCrateSlot.State.Unlocked || state == LootCrateSlot.State.Inactive;
			m_crateHolder.transform.localScale = Vector3.one * ((!isAccessible) ? 1f : AccessibleCrateScale);
			m_crateHolder.transform.localPosition = Vector3.up * ((!isAccessible) ? InaccessibleCrateOffset : 0f);
			if (m_crateType != LootCrateType.None && m_crateHolder.childCount == 0 && state != LootCrateSlot.State.Empty)
			{
				GameObject crateObject = Instantiate<GameObject>(LootCrateSlots.GetCratePrefab(m_crateType));
				crateObject.transform.parent = m_crateHolder;
				crateObject.transform.localPosition = Vector3.zero;
				crateObject.transform.localScale = Vector3.one;
				crateObject.transform.localRotation = Quaternion.identity;
			}
			else if (m_crateHolder.childCount > 0 && state == LootCrateSlot.State.Empty)
			{
				for (int i = 0; i < m_crateHolder.childCount; i++)
				{
					Transform childTransform = m_crateHolder.GetChild(i);
					if (childTransform)
					{
						Destroy(childTransform.gameObject);
					}
				}
			}
			if (state == LootCrateSlot.State.Locked)
			{
				Localizer.LocaleParameters locale = Singleton<Localizer>.Instance.Resolve(m_openNowLocalization, null);
				TextMeshHelper.UpdateTextMeshes(m_activeInfoLabels, locale.translation, false);
				TextMeshHelper.Wrap(m_activeInfoLabels, (!TextMeshHelper.UsesKanjiCharacters()) ? LatinWrapWidth : KanjiWrapWidth);
			}
			else
			{
				TextMeshHelper.UpdateTextMeshes(m_activeInfoLabels, string.Empty, false);
			}
			UpdateLabels();
		}

		private void Update()
		{
			if (m_nextLabelUpdateTime <= Time.realtimeSinceStartup)
			{
				m_nextLabelUpdateTime = Time.realtimeSinceStartup + LabelRefreshInterval;
				UpdateLabels();
			}
		}

		private void UpdateLabels()
		{
			string timeText = LootCrateSlot.GetFormattedTimeFromSeconds((int)TimeLeftInSeconds());
			m_nextLabelUpdateTime = Time.realtimeSinceStartup + 1f;
			TextMeshHelper.UpdateTextMeshes(m_timeLabels, timeText, false);
			TextMeshHelper.UpdateTextMeshes(m_priceLabels, string.Format("{0} [snout]", LootCrateSlot.GetSnoutCoinPrice(m_crateType, TimeLeftInSeconds())), false);
			TextMeshSpriteIcons[] iconUpdaters = m_priceRoot.GetComponentsInChildren<TextMeshSpriteIcons>();
			if (iconUpdaters != null)
			{
				for (int i = 0; i < iconUpdaters.Length; i++)
				{
					iconUpdaters[i].UpdateIcons();
				}
			}
		}

		public static string GetFormattedTimeFromSeconds(int timeLeft)
		{
			int hours = Mathf.FloorToInt((float)timeLeft / SecondsPerHour);
			int minutes = Mathf.FloorToInt((float)timeLeft % SecondsPerHour / SecondsPerMinute);
			int seconds = Mathf.FloorToInt((float)timeLeft % SecondsPerMinute);
			string formatted = string.Empty;
			if (hours > 0 && minutes > 0)
			{
				formatted = string.Format("{0}h {1}m", hours, minutes);
			}
			else if (hours > 0)
			{
				formatted = string.Format("{0}h", hours);
			}
			else if (minutes > 0 && seconds > 0)
			{
				formatted = string.Format("{0}m {1}s", minutes, seconds);
			}
			else if (minutes > 0)
			{
				formatted = string.Format("{0}m", minutes);
			}
			else
			{
				formatted = string.Format("{0}s", seconds);
			}
			return formatted;
		}

		private float TimeLeftInSeconds()
		{
			if (!string.IsNullOrEmpty(m_identifier) && Singleton<TimeManager>.Instance.HasTimer(m_identifier))
			{
				return Mathf.Clamp(Singleton<TimeManager>.Instance.TimeLeft(m_identifier), 0f, float.MaxValue);
			}
			if (state == LootCrateSlot.State.Inactive)
			{
				return (float)LootCrateSlots.GetOpenTimeForCrate(m_crateType);
			}
			return 0f;
		}

		public bool IsOccupied()
		{
			return state != LootCrateSlot.State.Empty;
		}

		public void Initialize(bool isNew, int index, LootCrateType crateType)
		{
			FindComponents();
			m_index = index;
			m_crateType = crateType;
			m_identifier = LootCrateSlot.GetSlotIdentifier(index);
			m_hasTimer = false;
			if (isNew)
			{
				LootCrateSlots.AddLootCrateToSlot(index, crateType);
				ChangeState(LootCrateSlot.State.Inactive);
			}
			else
			{
				TryRecover();
			}
		}

		private void TryRecover()
		{
			string[] stateParts = GameProgress.GetString(m_identifier, string.Empty, GameProgress.Location.Local, null).Split(new char[]
			{
				','
			});
			if (stateParts != null && stateParts.Length >= 2 && UpdateSlotFromString(stateParts) && state == LootCrateSlot.State.Empty)
			{
				GameProgress.DeleteKey(m_identifier, GameProgress.Location.Local);
				return;
			}
			if (!Singleton<TimeManager>.Instance.Initialized)
			{
				Singleton<TimeManager>.Instance.OnInitialize += UpdateTimer;
			}
			else
			{
				UpdateTimer();
			}
		}

		private void UpdateTimer()
		{
			Singleton<TimeManager>.Instance.OnInitialize -= UpdateTimer;
			m_hasTimer = Singleton<TimeManager>.Instance.HasTimer(m_identifier);
			if (m_hasTimer)
			{
				Singleton<TimeManager>.Instance.Subscribe(m_identifier, new OnTimedOut(OnCrateUnlocked));
				GameProgress.SetString(m_identifier, LootCrateSlotValues.Slot(LootCrateSlotStateSaveNames.Of(LootCrateSlot.State.Locked), LootCrateSaveNames.Of(m_crateType)), GameProgress.Location.Local);
				ChangeState(LootCrateSlot.State.Locked);
			}
		}

		public void OpenCrate()
		{
			if (Singleton<TimeManager>.Instance.HasTimer(m_identifier))
			{
				Singleton<TimeManager>.Instance.RemoveTimer(m_identifier);
			}
			GameProgress.DeleteKey(m_identifier, GameProgress.Location.Local);
			LootCrate.SpawnLootCrateOpeningDialog(m_crateType, 1, WPFMonoBehaviour.s_hudCamera, null, new LootCrate.AnalyticData("Slot", m_unlockPrice.ToString(), LootCrate.AdWatched.NotApplicaple));
			ChangeState(LootCrateSlot.State.Empty);
			LootCrateSlots.InformCrateOpened(m_identifier, m_crateType);
		}

		private void OnCrateUnlocked(int secondsSinceDone)
		{
			if (GameProgress.HasKey(m_identifier, GameProgress.Location.Local, null))
			{
				GameProgress.SetString(m_identifier, LootCrateSlotValues.Slot(LootCrateSlotStateSaveNames.Of(LootCrateSlot.State.Unlocked), LootCrateSaveNames.Of(m_crateType)), GameProgress.Location.Local);
				ChangeState(LootCrateSlot.State.Unlocked);
			}
			LootCrateSlots.InformCrateUnlocked(m_identifier, m_crateType, m_unlockPrice);
		}

		private bool UpdateSlotFromString(string[] data)
		{
			try
			{
				m_crateType = LootCrateSaveNames.Parse(data[1]);
			}
			catch
			{
				m_crateType = LootCrateType.None;
			}
			State recoveredState = LootCrateSlot.State.Empty;
			try
			{
				recoveredState = LootCrateSlotStateSaveNames.Parse(data[0]);
			}
			catch
			{
				recoveredState = LootCrateSlot.State.Empty;
			}
			if (data.Length > 2 && data[2] == LootCrateSlotValues.NewMarker)
			{
				AppearAnimation();
				GameProgress.SetString(m_identifier, LootCrateSlotValues.Restored(data[0], data[1]), GameProgress.Location.Local);
			}
			if (m_crateType == LootCrateType.None)
			{
				recoveredState = LootCrateSlot.State.Empty;
			}
			ChangeState(recoveredState);
			return true;
		}

		public static int GetSnoutCoinPrice(LootCrateType crateType, float timeLeft)
		{
			string crateKey = crateType.ToString();
			int hourlyRate = 0;
			if (Singleton<GameConfigurationManager>.Instance.HasValue("lootcrate_open_hour_rates", crateKey))
			{
				hourlyRate = Singleton<GameConfigurationManager>.Instance.GetValue<int>("lootcrate_open_hour_rates", crateKey);
			}
			if (hourlyRate <= 0)
			{
				hourlyRate = FallbackHourlyRate;
			}
			return (int)Mathf.Clamp((float)hourlyRate * (timeLeft / SecondsPerHour), MinimumSnoutPrice, MaximumSnoutPrice);
		}

		public void OnSlotPressed()
		{
			if (Singleton<TimeManager>.Instance.CurrentEpochTime == 0)
			{
				return;
			}
			UnityEngine.Debug.LogWarning(string.Concat(new string[]
			{
				"[OnSlotPressed] ",
				m_index.ToString(),
				": state(",
				state.ToString(),
				")"
			}));
			if (state == LootCrateSlot.State.Inactive)
			{
				if (LootCrateSlots.IsUnlockingInProgress())
				{
					ShowPurchasePopup(UnlockLootCrateSlotDialog.UnlockType.PurchaseInactiveCrate);
				}
				else
				{
					ShowPurchasePopup(UnlockLootCrateSlotDialog.UnlockType.StartUnlocking);
				}
			}
			else if (state == LootCrateSlot.State.Locked)
			{
				ShowPurchasePopup(UnlockLootCrateSlotDialog.UnlockType.PurchaseLockedCrate);
			}
			else if (state == LootCrateSlot.State.Unlocked)
			{
				OpenCrate();
			}
		}

		private void ShowPurchasePopup(UnlockLootCrateSlotDialog.UnlockType unlockType)
		{
			m_unlockPrice = 0;
			int snoutPrice = LootCrateSlot.GetSnoutCoinPrice(m_crateType, TimeLeftInSeconds());
			m_lootCrateSlots.ShowUnlockDialog(m_crateType, snoutPrice, (int)TimeLeftInSeconds(), delegate
			{
				if (unlockType == UnlockLootCrateSlotDialog.UnlockType.StartUnlocking)
				{
					ActivateLootCrateSlot();
				}
				else if (GameProgress.UseSnoutCoins(snoutPrice))
				{
					m_unlockPrice = snoutPrice;
					Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.snoutCoinUse);
					SnoutButton.Instance.UpdateAmount(false);
					OnCrateUnlocked(0);
					OpenCrate();
				}
			}, unlockType);
		}

		private void ActivateLootCrateSlot()
		{
			int activationResult = LootCrateSlots.TryToActivateLootCrateAtSlot(m_index, m_crateType, new OnTimedOut(OnCrateUnlocked));
			if (activationResult != -1)
			{
				if (activationResult != 0)
				{
					if (activationResult == 1)
					{
						UpdateTimer();
					}
				}
				else
				{
					ChangeState(LootCrateSlot.State.Locked);
				}
			}
		}

		public static string GetSlotIdentifier(int index)
		{
			return ProgressKeys.LootCrateSlot(index);
		}

		private void AppearAnimation()
		{
			m_skeletonAnimation.transform.parent = transform.parent;
			transform.parent = m_animationRoot;
			m_skeletonAnimation.State.AddAnimation(0, "Intro1", false, 0f);
			m_skeletonAnimation.State.Update(Time.deltaTime);
		}

		[FormerlySerializedAs("openNowLocalization")]
		[SerializeField]
		private string m_openNowLocalization;

		[FormerlySerializedAs("activeTf")]
		[SerializeField]
		private Transform m_activeRoot;

		[FormerlySerializedAs("emptyTf")]
		[SerializeField]
		private Transform m_emptyRoot;

		[FormerlySerializedAs("unlockedTf")]
		[SerializeField]
		private Transform m_unlockedRoot;

		[FormerlySerializedAs("animationTf")]
		[SerializeField]
		private Transform m_animationRoot;

		[FormerlySerializedAs("skeletonAnimation")]
		[SerializeField]
		private SpineCompactPlayback m_skeletonAnimation;

		private Transform m_priceRoot;

		private Transform m_timeRoot;

		private Transform m_crateHolder;

		private Renderer m_lockIcon;

		private Renderer m_clockIcon;

		private TextMeshPro[] m_timeLabels;

		private TextMeshPro[] m_priceLabels;

		private TextMeshPro[] m_activeInfoLabels;

		private State state;

		private LootCrateType m_crateType = LootCrateType.None;

		private int m_index;

		private string m_identifier;

		private int m_unlockPrice;

		private LootCrateSlots m_lootCrateSlots;

		private float m_nextLabelUpdateTime;

		private bool m_areComponentsSet;

		private bool m_hasTimer;

		public enum State
		{
			Empty,
			Inactive,
			Locked,
			Unlocked
		}
	}
}
