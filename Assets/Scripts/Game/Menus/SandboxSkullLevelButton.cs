using System;
using System.Collections.Generic;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Messages;
using RiseAndSwine.Saves;
using RiseAndSwine.Store;
using RiseAndSwine.Ui;
using TMPro;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	public class SandboxSkullLevelButton : MonoBehaviour
	{
		private void Start()
		{
			if (transform.parent != null)
			{
				m_sandboxSelector = transform.parent.GetComponent<SandboxSelector>();
			}
			starSet = transform.Find("StarSet");
			collectSet = transform.Find("Set");
			m_Limit = 10;
			bool isOdyssey = Singleton<BuildCustomizationLoader>.Instance.IsOdyssey;
			bool flag = false;
			string collectable = string.Empty;
			string arg = string.Empty;
			CollectableType collectableType = this.collectableType;
			if (collectableType != CollectableType.Skull)
			{
				if (collectableType == CollectableType.Statue)
				{
					flag = (GameProgress.SecretStatueCount() >= m_Limit || GameProgress.GetSandboxUnlocked(m_sandboxIdentifier));
					collectable = "Statues";
					arg = "[statue]";
				}
			}
			else
			{
				flag = (GameProgress.SecretSkullCount() >= m_Limit || GameProgress.GetSandboxUnlocked(m_sandboxIdentifier));
				collectable = "Skulls";
				arg = "[skull]";
			}
			GameProgress.ButtonUnlockState buttonUnlockState = GameProgress.GetButtonUnlockState("SandboxLevelButton_" + m_sandboxIdentifier);
			if (flag && buttonUnlockState == GameProgress.ButtonUnlockState.Locked && GetComponent<UnlockSandboxSequence>() == null)
			{
				gameObject.AddComponent<UnlockSandboxSequence>();
			}
			if (flag)
			{
				Button component = GetComponent<Button>();
				component.UseAction<SandboxSelectorAction>().Set(m_sandboxSelector.gameObject.GetComponent<SandboxSelector>(), SandboxSelectorAction.Kind.LoadSandboxLevel, m_sandboxIdentifier);
				if (collectSet != null)
				{
					collectSet.gameObject.SetActive(false);
				}
				if (starSet != null)
				{
					starSet.gameObject.SetActive(true);
				}
				string str = WPFMonoBehaviour.gameData.m_sandboxLevels.GetLevelData(m_sandboxIdentifier).m_starBoxCount.ToString();
				m_starsText.text = GameProgress.SandboxStarCount(m_sandboxSelector.FindLevelFile(m_sandboxIdentifier)).ToString() + "/" + str;
			}
			else
			{
				if (starSet != null)
				{
					starSet.gameObject.SetActive(false);
				}
				int num = 0;
				CollectableType collectableType2 = this.collectableType;
				if (collectableType2 != CollectableType.Skull)
				{
					if (collectableType2 == CollectableType.Statue)
					{
						num = GameProgress.SecretStatueCount();
					}
				}
				else
				{
					num = GameProgress.SecretSkullCount();
				}
				m_Text.text = string.Format("{0} {1}/{2}", arg, num, m_Limit);
				TextUpdatedMessage.Send(m_Text);
				if (isOdyssey)
				{
					TooltipInfo component2 = GetComponent<TooltipInfo>();
					if (component2 != null)
					{
						Button component3 = GetComponent<Button>();
						component3.UseAction<TooltipInfoAction>().Set(component2);
						component3.Lock(false);
					}
				}
				else
				{
					string id = (this.collectableType != CollectableType.Statue) ? "sandbox_unlock_skull_collectable" : "sandbox_unlock_statue_collectable";
					int num2 = Singleton<VirtualCatalogManager>.Instance.GetProductPrice(id);
					if (num2 <= 0)
					{
						num2 = 50;
					}
					int cost = (m_Limit - num) * num2;
					AddUnlockPopup(GetComponent<Button>(), m_sandboxIdentifier, collectable, num, m_Limit, cost, () => GameProgress.SnoutCoinCount() >= cost);
				}
			}
		}

		private void AddUnlockPopup(Button button, string levelName, string collectable, int collected, int required, int cost, Func<bool> requirements)
		{
			GameData gameData = Singleton<GameManager>.Instance.gameData;
			if (gameData.m_specialSandboxUnlockDialog != null && gameData.m_genericButtonPrefab != null)
			{
				GameObject gameObject = Instantiate<GameObject>(gameData.m_specialSandboxUnlockDialog);
				SpecialSandboxUnlockDialog dialog = gameObject.GetComponent<SpecialSandboxUnlockDialog>();
				gameObject.transform.position = new Vector3(0f, 0f, -10f);
				button.UseAction<SpecialSandboxUnlockDialogAction>().Set(dialog, SpecialSandboxUnlockDialogAction.Kind.Open);
				dialog.Type = ((!collectable.Equals("Skulls")) ? SpecialSandboxUnlockDialog.UnlockType.Statue : SpecialSandboxUnlockDialog.UnlockType.Skull);
				dialog.Collected = collected;
				dialog.Required = required;
				dialog.Cost = cost;
				dialog.ShowConfirmEnabled = (() => true);
				dialog.RebuildTexts();
				dialog.Close();
				CompactEpisodeTarget target = GetComponent<CompactEpisodeTarget>();
				dialog.SetOnConfirm(delegate
				{
					if (!GameProgress.GetSandboxUnlocked(levelName) && requirements() && GameProgress.UseSnoutCoins(cost))
					{
						GameProgress.SetSandboxUnlocked(levelName, true);
						GameProgress.SetButtonUnlockState("SandboxLevelButton_" + levelName, GameProgress.ButtonUnlockState.Locked);
						target.SetAsLastTarget();
						Singleton<GameManager>.Instance.ReloadCurrentLevel(true);
						EventManager.Connect(new EventManager.OnEvent<LevelLoadedEvent>(DelayedPurchaseSound));
						dialog.Close();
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
			if (collectSet != null)
			{
				string text = string.Format("[snout] {0}", cost);
				TextMeshPro[] componentsInChildren = collectSet.GetComponentsInChildren<TextMeshPro>();
				for (int i = 0; i < componentsInChildren.Length; i++)
				{
					componentsInChildren[i].text = text;
					TextMeshSpriteIcons.EnsureSpriteIcon(componentsInChildren[i]);
				}
			}
		}

		private void DelayedPurchaseSound(LevelLoadedEvent data)
		{
			EventManager.Disconnect(new EventManager.OnEvent<LevelLoadedEvent>(DelayedPurchaseSound));
			Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.snoutCoinUse);
		}

		[SerializeField]
		private CollectableType collectableType;

		public string m_sandboxIdentifier;

		[SerializeField]
		private SandboxSelector m_sandboxSelector;

		[SerializeField]
		private TextMeshPro m_starsText;

		[SerializeField]
		private TextMeshPro m_Text;

		[SerializeField]
		private int m_Limit;

		private Transform starSet;

		private Transform collectSet;

		// Read by the PlayMode smoke test's SelectionButtonActionCheck, which
		// replays the MethodCaller.SetMethod calls this class made.
		internal SandboxSelector Selector => m_sandboxSelector;

		internal CollectableType Collectable => collectableType;

		internal int Limit => m_Limit;
	}
}
