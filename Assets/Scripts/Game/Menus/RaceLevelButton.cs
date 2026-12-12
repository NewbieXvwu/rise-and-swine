using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using RiseAndSwine.Modding;
using UnityEngine;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Saves;
using RiseAndSwine.Store;
using RiseAndSwine.Ui;

namespace RiseAndSwine.Menus
{
	public class RaceLevelButton : MonoBehaviour
	{
		// A level shows three stars, and three coin slots sit beside them. A
		// best time is clamped to just under an hour and printed in
		// hundredths of a second.
		private const int StarCount = 3;
		private const float MaxBestTimeSeconds = 3599.99f;
		private const int MillisecondsPerCentisecond = 10;

		// The road hogs dialog sits this far toward the camera.
		private const float UnlockDialogDepth = 15f;

		private void Start()
		{
			bool previousLevelCleared = false;
			bool previousLevelUnlocked = false;
			bool levelUnlocked = GameProgress.GetRaceLevelUnlocked(m_raceLevelIdentifier) || GameProgress.AllLevelsUnlocked();
			bool contentLimited = LevelInfo.IsContentLimited(-1, m_levelNumber);
			int levelIndex = LevelRegistry.IndexOfIdentifier(LevelRegistry.Race, m_raceLevelIdentifier);
			if (levelIndex < 0)
			{
				// The button stays locked, as it always did; the miss is logged.
				Debug.LogError($"{nameof(RaceLevelButton)}: '{m_raceLevelIdentifier}' is not a race level.", this);
			}
			if (levelIndex > 0)
			{
				LevelDefinition previousLevel = LevelRegistry.LevelsOf(LevelRegistry.Race)[levelIndex - 1];
				int previousLevelStars = GameProgress.GetInt(ProgressKeys.LevelStars(previousLevel.SceneName()), 0, GameProgress.Location.Local, null);
				if (GameProgress.GetRaceLevelUnlocked(previousLevel.Identifier()) && previousLevelStars > 0)
				{
					previousLevelCleared = true;
				}
				if (GameProgress.GetRaceLevelUnlocked(previousLevel.Identifier()) || GameProgress.AllLevelsUnlocked())
				{
					previousLevelUnlocked = true;
				}
			}
			if (!Singleton<BuildCustomizationLoader>.Instance.IsOdyssey && previousLevelUnlocked && !levelUnlocked)
			{
				int cost = Singleton<VirtualCatalogManager>.Instance.GetProductPrice("road_hogs_level_unlock");
				AddRoadHogsUnlockDialog(GetComponent<Button>(), m_raceLevelIdentifier, cost, () => GameProgress.SnoutCoinCount() >= cost);
			}
			else if (!levelUnlocked)
			{
				if (!shake)
				{
					Debug.LogError("RaceLevelButton has no ButtonShake clip assigned.", this);
					return;
				}
				AnimationPlayback shakeAnimation = gameObject.AddComponent<AnimationPlayback>();
				shakeAnimation.AddClip(shake, shake.name);
				ButtonAnimation buttonAnimation = gameObject.AddComponent<ButtonAnimation>();
				buttonAnimation.PlayWholeAnimation = true;
				buttonAnimation.ActivateAnimationName = shake.name;
				gameObject.AddComponent<InactiveButton>();
			}
			if (!contentLimited && previousLevelCleared && !levelUnlocked)
			{
				GameProgress.SetRaceLevelUnlocked(m_raceLevelIdentifier, true);
			}
			if (contentLimited && (previousLevelCleared || previousLevelUnlocked))
			{
				contentLimited = false;
			}
			GameProgress.ButtonUnlockState buttonUnlockState = GameProgress.GetButtonUnlockState("RaceLevelButton_" + m_raceLevelIdentifier);
			if (levelUnlocked && buttonUnlockState == GameProgress.ButtonUnlockState.Locked && !contentLimited)
			{
				StartCoroutine(UnlockNowSequence());
			}
			// A button without a Lock child (R-1) cannot be locked.
			if ((levelUnlocked && !contentLimited) || !transform.Find("Lock"))
			{
				Button button = GetComponent<Button>();
				button.SetAction(button.ActionOf<RaceLevelSelectorAction>().Set(m_raceLevelSelector.gameObject.GetComponent<RaceLevelSelector>(), RaceLevelSelectorAction.Kind.LoadRaceLevel, m_raceLevelIdentifier));
				string sceneName = LevelRegistry.GetRequiredByIdentifier(LevelRegistry.Race, m_raceLevelIdentifier).SceneName();
				int collectedStars = GameProgress.GetInt(m_raceLevelSelector.FindLevelFile(m_raceLevelIdentifier) + "_stars", 0, GameProgress.Location.Local, null);
				bool firstCoinCollected = GameProgress.HasCollectedSnoutCoins(sceneName, 0);
				bool secondCoinCollected = GameProgress.HasCollectedSnoutCoins(sceneName, 1);
				bool thirdCoinCollected = GameProgress.HasCollectedSnoutCoins(sceneName, 2);
				GameObject[] starObjects = new GameObject[]
				{
					button.transform.Find("StarSet/Star1").gameObject,
					button.transform.Find("StarSet/Star2").gameObject,
					button.transform.Find("StarSet/Star3").gameObject,
					button.transform.Find("CoinSet/Star1").gameObject,
					button.transform.Find("CoinSet/Star2").gameObject,
					button.transform.Find("CoinSet/Star3").gameObject
				};
				int collectedCoins = 0;
				if (firstCoinCollected)
				{
					collectedCoins++;
				}
				if (secondCoinCollected)
				{
					collectedCoins++;
				}
				if (thirdCoinCollected)
				{
					collectedCoins++;
				}
				for (int starIndex = 0; starIndex < StarCount; starIndex++)
				{
					bool starCollected = starIndex + 1 <= collectedStars;
					bool useCoin = starIndex + 1 <= collectedCoins || Singleton<BuildCustomizationLoader>.Instance.IsOdyssey;
					starObjects[starIndex].SetActive(starCollected && !useCoin);
					starObjects[starIndex + StarCount].SetActive(starCollected && useCoin);
				}
				string levelSceneName = LevelRegistry.GetRequiredByIdentifier(LevelRegistry.Race, m_raceLevelIdentifier).SceneName();
				if (GameProgress.HasBestTime(levelSceneName))
				{
					float bestTimeSeconds = Mathf.Clamp(GameProgress.GetBestTime(levelSceneName), 0f, MaxBestTimeSeconds);
					TimeSpan timeSpan = TimeSpan.FromSeconds((double)bestTimeSeconds);
					transform.Find("BestTime").GetComponent<TextMeshPro>().text = string.Format("{0:D2}:{1:D2}.{2:D2}", timeSpan.Minutes, timeSpan.Seconds, timeSpan.Milliseconds / MillisecondsPerCentisecond);
					transform.Find("BestTime").gameObject.SetActive(true);
					transform.Find("TimeBG").gameObject.SetActive(true);
				}
			}
			else
			{
				transform.Find("StarSet").gameObject.SetActive(false);
				transform.Find("CoinSet").gameObject.SetActive(false);
				transform.Find("BestTime").gameObject.SetActive(false);
				transform.Find("TimeBG").gameObject.SetActive(false);
			}
		}

		private void AddRoadHogsUnlockDialog(Button button, string levelIdentifier, int price, Func<bool> requirements)
		{
			GameData gameData = Singleton<GameManager>.Instance.gameData;
			if (gameData.m_roadHogsUnlockDialog != null && gameData.m_genericButtonPrefab != null)
			{
				GameObject finger = transform.Find("Finger").gameObject;
				finger.GetComponent<Renderer>().enabled = true;
				GameObject dialogObject = Instantiate<GameObject>(gameData.m_roadHogsUnlockDialog);
				dialogObject.transform.position = new Vector3(0f, 0f, -UnlockDialogDepth);
				GameObject confirmButton = Instantiate<GameObject>(gameData.m_genericButtonPrefab);
				confirmButton.transform.parent = transform;
				confirmButton.transform.localPosition = Vector3.zero + new Vector3(0f, 0f, -1f);
				confirmButton.transform.localRotation = Quaternion.identity;
				confirmButton.GetComponent<BoxCollider>().size = base.gameObject.GetComponent<BoxCollider>().size;
				TextDialog dialog = dialogObject.GetComponent<TextDialog>();
				m_unlockDialog = dialog;
				button.SetAction(button.ActionOf<TextDialogAction>().Set(dialog, TextDialogAction.Kind.Open));
				Button confirm = confirmButton.GetComponent<Button>();
				confirm.SetAction(confirm.ActionOf<TextDialogAction>().Set(dialog, TextDialogAction.Kind.Open));
				dialog.ConfirmButtonText = string.Format("[snout] {0}", price);
				dialog.ShowConfirmEnabled = (() => true);
				dialog.Close();
				dialog.SetOnConfirm(delegate
				{
					if (!GameProgress.GetRaceLevelUnlocked(levelIdentifier) && requirements() && GameProgress.UseSnoutCoins(price))
					{
						GameProgress.SetRaceLevelUnlocked(levelIdentifier, true);
						GameProgress.SetButtonUnlockState("RaceLevelButton_" + levelIdentifier, GameProgress.ButtonUnlockState.Locked);
						Singleton<GameManager>.Instance.ReloadCurrentLevel(true);
						EventManager.Connect(new EventManager.OnEvent<LevelLoadedEvent>(DelayedPurchaseSound));
					}
					else if (!requirements())
					{
						dialog.Close();
						NotEnoughCoinsPopup.Show();
					}
					else
					{
						dialog.Close();
					}
				});
			}
		}

		private void DelayedPurchaseSound(LevelLoadedEvent data)
		{
			EventManager.Disconnect(new EventManager.OnEvent<LevelLoadedEvent>(DelayedPurchaseSound));
			Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.snoutCoinUse);
		}

		private IEnumerator UnlockNowSequence()
		{
			yield return null;
			GameProgress.UnlockButton("RaceLevelButton_" + m_raceLevelIdentifier);
			transform.Find("Lock").GetComponent<ButtonLock>().NotifyUnlocked();
			yield break;
		}

		public string m_raceLevelIdentifier;

		public int m_levelNumber;

		[SerializeField]
		private RaceLevelSelector m_raceLevelSelector;

		[SerializeField]
		private TextMeshPro m_starsText;

		[SerializeField]
		private AnimationClip shake;

		// The road hogs unlock dialog this button made for itself, for
		// UnlockDialog.
		private TextDialog m_unlockDialog;

		// Read by the PlayMode smoke test's SelectionButtonActionCheck, which
		// replays the MethodCaller.SetMethod calls this class made.
		internal RaceLevelSelector Selector => m_raceLevelSelector;

		internal TextDialog UnlockDialog => m_unlockDialog;
	}
}
