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

namespace RiseAndSwine.Rewards
{
	public class LootCrateSlot : WPFMonoBehaviour
	{
		private void FindComponents()
		{
			if (areComponentsSet)
			{
				return;
			}
			lootCrateSlots = base.transform.parent.GetComponent<LootCrateSlots>();
			priceTf = activeTf.Find("Price");
			timeTf = activeTf.Find("Time");
			crateHolder = activeTf.Find("Crate");
			Transform found = priceTf.Find("Label");
			if (found != null)
			{
				priceLabel = found.GetComponentsInChildren<TextMeshPro>();
			}
			found = timeTf.Find("Label");
			if (found != null)
			{
				timeLabel = found.GetComponentsInChildren<TextMeshPro>();
			}
			found = activeTf.Find("Info");
			if (found != null)
			{
				activeInfoLabel = found.GetComponentsInChildren<TextMeshPro>();
			}
			found = timeTf.Find("Lock");
			if (found != null)
			{
				lockIcon = found.GetComponent<Renderer>();
			}
			found = timeTf.Find("Clock");
			if (found != null)
			{
				clockIcon = found.GetComponent<Renderer>();
			}
			areComponentsSet = true;
			ChangeState(LootCrateSlot.State.Empty);
		}

		private void OnDestroy()
		{
			if (Singleton<TimeManager>.IsInstantiated() && Singleton<TimeManager>.Instance.HasTimer(identifier))
			{
				Singleton<TimeManager>.Instance.Unsubscribe(identifier, new OnTimedOut(OnCrateUnlocked));
			}
		}

		private void ChangeState(State newState)
		{
			state = newState;
			if (state == LootCrateSlot.State.Empty)
			{
				crateType = LootCrateType.None;
			}
			activeTf.gameObject.SetActive(state != LootCrateSlot.State.Empty);
			emptyTf.gameObject.SetActive(state == LootCrateSlot.State.Empty);
			unlockedTf.gameObject.SetActive(state == LootCrateSlot.State.Unlocked);
			priceTf.gameObject.SetActive(state == LootCrateSlot.State.Locked);
			timeTf.gameObject.SetActive(state != LootCrateSlot.State.Unlocked);
			lockIcon.enabled = (state == LootCrateSlot.State.Inactive);
			clockIcon.enabled = (state == LootCrateSlot.State.Locked);
			bool isAccessible = state == LootCrateSlot.State.Unlocked || state == LootCrateSlot.State.Inactive;
			crateHolder.transform.localScale = Vector3.one * ((!isAccessible) ? 1f : 1.2f);
			crateHolder.transform.localPosition = Vector3.up * ((!isAccessible) ? 0.1f : 0f);
			if (crateType != LootCrateType.None && crateHolder.childCount == 0 && state != LootCrateSlot.State.Empty)
			{
				GameObject crateObject = Instantiate<GameObject>(LootCrateSlots.GetCratePrefab(crateType));
				crateObject.transform.parent = crateHolder;
				crateObject.transform.localPosition = Vector3.zero;
				crateObject.transform.localScale = Vector3.one;
				crateObject.transform.localRotation = Quaternion.identity;
			}
			else if (crateHolder.childCount > 0 && state == LootCrateSlot.State.Empty)
			{
				for (int i = 0; i < crateHolder.childCount; i++)
				{
					Transform childTransform = crateHolder.GetChild(i);
					if (childTransform)
					{
						Destroy(childTransform.gameObject);
					}
				}
			}
			if (state == LootCrateSlot.State.Locked)
			{
				Localizer.LocaleParameters locale = Singleton<Localizer>.Instance.Resolve(openNowLocalization, null);
				TextMeshHelper.UpdateTextMeshes(activeInfoLabel, locale.translation, false);
				TextMeshHelper.Wrap(activeInfoLabel, (!TextMeshHelper.UsesKanjiCharacters()) ? 8 : 4);
			}
			else
			{
				TextMeshHelper.UpdateTextMeshes(activeInfoLabel, string.Empty, false);
			}
			UpdateLabels();
		}

		private void Update()
		{
			if (nextLabelUpdateTime <= Time.realtimeSinceStartup)
			{
				nextLabelUpdateTime = Time.realtimeSinceStartup + 60f;
				UpdateLabels();
			}
		}

		private void UpdateLabels()
		{
			string timeText = LootCrateSlot.GetFormattedTimeFromSeconds((int)TimeLeftInSeconds());
			nextLabelUpdateTime = Time.realtimeSinceStartup + 1f;
			TextMeshHelper.UpdateTextMeshes(timeLabel, timeText, false);
			TextMeshHelper.UpdateTextMeshes(priceLabel, string.Format("{0} [snout]", LootCrateSlot.GetSnoutCoinPrice(crateType, TimeLeftInSeconds())), false);
			TextMeshSpriteIcons[] iconUpdaters = priceTf.GetComponentsInChildren<TextMeshSpriteIcons>();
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
			int hours = Mathf.FloorToInt((float)timeLeft / 3600f);
			int minutes = Mathf.FloorToInt((float)timeLeft % 3600f / 60f);
			int seconds = Mathf.FloorToInt((float)timeLeft % 60f);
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
			if (!string.IsNullOrEmpty(identifier) && Singleton<TimeManager>.Instance.HasTimer(identifier))
			{
				return Mathf.Clamp(Singleton<TimeManager>.Instance.TimeLeft(identifier), 0f, float.MaxValue);
			}
			if (state == LootCrateSlot.State.Inactive)
			{
				return (float)LootCrateSlots.GetOpenTimeForCrate(crateType);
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
			this.index = index;
			this.crateType = crateType;
			identifier = LootCrateSlot.GetSlotIdentifier(index);
			hasTimer = false;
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
			string[] stateParts = GameProgress.GetString(identifier, string.Empty, GameProgress.Location.Local, null).Split(new char[]
			{
				','
			});
			if (stateParts != null && stateParts.Length >= 2 && UpdateSlotFromString(stateParts) && state == LootCrateSlot.State.Empty)
			{
				GameProgress.DeleteKey(identifier, GameProgress.Location.Local);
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
			hasTimer = Singleton<TimeManager>.Instance.HasTimer(identifier);
			if (hasTimer)
			{
				Singleton<TimeManager>.Instance.Subscribe(identifier, new OnTimedOut(OnCrateUnlocked));
				GameProgress.SetString(identifier, string.Format("{0},{1}", LootCrateSlot.State.Locked.ToString(), crateType.ToString()), GameProgress.Location.Local);
				ChangeState(LootCrateSlot.State.Locked);
			}
		}

		public void OpenCrate()
		{
			if (Singleton<TimeManager>.Instance.HasTimer(identifier))
			{
				Singleton<TimeManager>.Instance.RemoveTimer(identifier);
			}
			GameProgress.DeleteKey(identifier, GameProgress.Location.Local);
			LootCrate.SpawnLootCrateOpeningDialog(crateType, 1, WPFMonoBehaviour.s_hudCamera, null, new LootCrate.AnalyticData("Slot", unlockPrice.ToString(), LootCrate.AdWatched.NotApplicaple));
			ChangeState(LootCrateSlot.State.Empty);
			LootCrateSlots.InformCrateOpened(identifier, crateType);
		}

		private void OnCrateUnlocked(int secondsSinceDone)
		{
			if (GameProgress.HasKey(identifier, GameProgress.Location.Local, null))
			{
				GameProgress.SetString(identifier, string.Format("{0},{1}", LootCrateSlot.State.Unlocked.ToString(), crateType.ToString()), GameProgress.Location.Local);
				ChangeState(LootCrateSlot.State.Unlocked);
			}
			LootCrateSlots.InformCrateUnlocked(identifier, crateType, unlockPrice);
		}

		private bool UpdateSlotFromString(string[] data)
		{
			try
			{
				crateType = (LootCrateType)Enum.Parse(typeof(LootCrateType), data[1], true);
			}
			catch
			{
				crateType = LootCrateType.None;
			}
			State recoveredState = LootCrateSlot.State.Empty;
			try
			{
				recoveredState = (State)Enum.Parse(typeof(State), data[0], true);
			}
			catch
			{
				recoveredState = LootCrateSlot.State.Empty;
			}
			if (data.Length > 2 && data[2] == "new")
			{
				AppearAnimation();
				GameProgress.SetString(identifier, string.Format("{0},{1}", data[0], data[1]), GameProgress.Location.Local);
			}
			if (crateType == LootCrateType.None)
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
				hourlyRate = 15;
			}
			return (int)Mathf.Clamp((float)hourlyRate * (timeLeft / 3600f), 2f, 9999f);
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
				index.ToString(),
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
			unlockPrice = 0;
			int snoutPrice = LootCrateSlot.GetSnoutCoinPrice(crateType, TimeLeftInSeconds());
			lootCrateSlots.ShowUnlockDialog(crateType, snoutPrice, (int)TimeLeftInSeconds(), delegate
			{
				if (unlockType == UnlockLootCrateSlotDialog.UnlockType.StartUnlocking)
				{
					ActivateLootCrateSlot();
				}
				else if (GameProgress.UseSnoutCoins(snoutPrice))
				{
					unlockPrice = snoutPrice;
					Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.snoutCoinUse);
					SnoutButton.Instance.UpdateAmount(false);
					OnCrateUnlocked(0);
					OpenCrate();
				}
			}, unlockType);
		}

		private void ActivateLootCrateSlot()
		{
			int activationResult = LootCrateSlots.TryToActivateLootCrateAtSlot(index, crateType, new OnTimedOut(OnCrateUnlocked));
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
			return string.Format("LootCrateSlot_{0}", index);
		}

		private void AppearAnimation()
		{
			skeletonAnimation.transform.parent = transform.parent;
			transform.parent = animationTf;
			skeletonAnimation.State.AddAnimation(0, "Intro1", false, 0f);
			skeletonAnimation.State.Update(Time.deltaTime);
		}

		[SerializeField]
		private string openNowLocalization;

		[SerializeField]
		private Transform activeTf;

		[SerializeField]
		private Transform emptyTf;

		[SerializeField]
		private Transform unlockedTf;

		[SerializeField]
		private Transform animationTf;

		[SerializeField]
		private SpineCompactPlayback skeletonAnimation;

		private Transform priceTf;

		private Transform timeTf;

		private Transform crateHolder;

		private Renderer lockIcon;

		private Renderer clockIcon;

		private TextMeshPro[] timeLabel;

		private TextMeshPro[] priceLabel;

		private TextMeshPro[] activeInfoLabel;

		private State state;

		private LootCrateType crateType = LootCrateType.None;

		private int index;

		private string identifier;

		private int unlockPrice;

		private LootCrateSlots lootCrateSlots;

		private float nextLabelUpdateTime;

		private bool areComponentsSet;

		private bool hasTimer;

		public enum State
		{
			Empty,
			Inactive,
			Locked,
			Unlocked
		}
	}
}
