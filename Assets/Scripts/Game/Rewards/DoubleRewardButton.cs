using System.Collections;
using RiseAndSwine.Core;
using RiseAndSwine.Localization;
using RiseAndSwine.Menus;
using RiseAndSwine.Saves;
using RiseAndSwine.SpineBake;
using RiseAndSwine.Store;
using TMPro;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Rewards
{
	public class DoubleRewardButton : WPFMonoBehaviour
	{
		public LevelComplete LevelComplete
		{
			get
			{
				return levelComplete;
			}
			set
			{
				levelComplete = value;
			}
		}

		private void Awake()
		{
			enabledIcon = transform.Find("Button/EnabledIcon").gameObject;
			disabledIcon = transform.Find("Button/DisabledIcon").gameObject;
			texts = transform.Find("Button/Texts").gameObject;
			button = transform.Find("Button/Button").gameObject;
			snoutCoins = transform.Find("Button/SnoutCoins").gameObject;
			colliders = GetComponentsInChildren<Collider>();
			SetRewardText(snoutCoins.transform);
			Disable();
		}

		private void Start()
		{
			Localize(texts.transform);
		}

		private void Localize(Transform texts)
		{
			if (texts == null)
			{
				return;
			}
			TextMeshPro[] componentsInChildren = texts.GetComponentsInChildren<TextMeshPro>();
			for (int i = 0; i < componentsInChildren.Length; i++)
			{
				TextMeshLocale component = componentsInChildren[i].GetComponent<TextMeshLocale>();
				if (!(component == null))
				{
					component.RefreshTranslation(componentsInChildren[i].text);
					component.enabled = false;
					componentsInChildren[i].text = string.Format(componentsInChildren[i].text, Singleton<DoubleRewardManager>.Instance.FormattedRewardTime);
					Wrap(componentsInChildren[i]);
				}
			}
		}

		private void SetRewardText(Transform texts)
		{
			TextMeshPro[] componentsInChildren = texts.GetComponentsInChildren<TextMeshPro>();
			string text = string.Format("+{0}", Singleton<DoubleRewardManager>.Instance.RewardCoins);
			for (int i = 0; i < componentsInChildren.Length; i++)
			{
				componentsInChildren[i].text = text;
			}
		}

		private void Wrap(TextMeshPro target)
		{
			if (TextMeshHelper.UsesKanjiCharacters())
			{
				TextMeshHelper.Wrap(target, maxKanjiCharactersInLine, false);
			}
			else
			{
				TextMeshHelper.Wrap(target, maxCharacterInLine, false);
			}
		}

		public void Show()
		{
			Enable();
		}

		private void Enable()
		{
			for (int i = 0; i < colliders.Length; i++)
			{
				colliders[i].enabled = false;
			}
			if (Singleton<DoubleRewardManager>.Instance.HasDoubleReward || !Singleton<DoubleRewardManager>.Instance.CanClaimReward)
			{
				Disable();
				return;
			}
			StartCoroutine(ShowAnimation());
		}

		public void ClaimDoubleReward()
		{
			if (!Singleton<DoubleRewardManager>.Instance.ClaimReward())
			{
				Disable();
				return;
			}
			int value = Singleton<GameConfigurationManager>.Instance.GetValue<int>("level_complete_snout_reward", "One");
			int challengeTwoReward = Singleton<GameConfigurationManager>.Instance.GetValue<int>("level_complete_snout_reward", "Two");
			int challengeThreeReward = Singleton<GameConfigurationManager>.Instance.GetValue<int>("level_complete_snout_reward", "Three");
			int totalCoins = 0;
			totalCoins += Singleton<DoubleRewardManager>.Instance.RewardCoins;
			SnoutButton.Instance.AddParticles(gameObject, Singleton<DoubleRewardManager>.Instance.RewardCoins, 0f, 0f);
			if (levelComplete && (levelComplete.CoinsCollectedNow & LevelComplete.CoinsCollected.Challenge1) == LevelComplete.CoinsCollected.Challenge1)
			{
				SnoutButton.Instance.AddParticles(starOne, value, 0f, 0f);
				totalCoins += value;
			}
			if (levelComplete && (levelComplete.CoinsCollectedNow & LevelComplete.CoinsCollected.Challenge2) == LevelComplete.CoinsCollected.Challenge2)
			{
				SnoutButton.Instance.AddParticles(starTwo, challengeTwoReward, 0f, 0f);
				totalCoins += challengeTwoReward;
			}
			if (levelComplete && (levelComplete.CoinsCollectedNow & LevelComplete.CoinsCollected.Challenge3) == LevelComplete.CoinsCollected.Challenge3)
			{
				SnoutButton.Instance.AddParticles(starThree, challengeThreeReward, 0f, 0f);
				totalCoins += challengeThreeReward;
			}
			GameProgress.AddSnoutCoins(totalCoins);
			Disable();
		}

		private void Disable()
		{
			SetRenderers(texts, false);
			SetRenderers(enabledIcon, false);
			SetRenderers(snoutCoins, false);
			SetRenderers(disabledIcon, false);
			SetRenderers(button, false);
			for (int i = 0; i < colliders.Length; i++)
			{
				colliders[i].enabled = false;
			}
		}

		private void SetRenderers(GameObject target, bool mode)
		{
			if (target == null)
			{
				return;
			}
			Renderer[] componentsInChildren = target.GetComponentsInChildren<Renderer>();
			for (int i = 0; i < componentsInChildren.Length; i++)
			{
				componentsInChildren[i].enabled = mode;
			}
		}

		private IEnumerator ShowAnimation()
		{
			if (sklAnimation != null)
			{
				sklAnimation.State.SetAnimation(0, "Intro1", false);
			}
			yield return null;
			SetRenderers(texts, true);
			SetRenderers(enabledIcon, true);
			SetRenderers(snoutCoins, true);
			SetRenderers(disabledIcon, false);
			SetRenderers(button, true);
			for (int i = 0; i < colliders.Length; i++)
			{
				colliders[i].enabled = true;
			}
			yield break;
		}

		[SerializeField]
		private GameObject starOne;

		[SerializeField]
		private GameObject starTwo;

		[SerializeField]
		private GameObject starThree;

		[SerializeField]
		[FormerlySerializedAs("animation")]
		private SpineCompactPlayback sklAnimation;

		[SerializeField]
		private int maxCharacterInLine;

		[SerializeField]
		private int maxKanjiCharactersInLine;

		[SerializeField]
		private GameObject unlockGo;

		private Collider[] colliders;

		private GameObject enabledIcon;

		private GameObject disabledIcon;

		private GameObject texts;

		private GameObject button;

		private GameObject snoutCoins;

		private LevelComplete levelComplete;
	}
}
