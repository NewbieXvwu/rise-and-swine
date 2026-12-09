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
				return m_levelComplete;
			}
			set
			{
				m_levelComplete = value;
			}
		}

		private void Awake()
		{
			m_enabledIcon = transform.Find("Button/EnabledIcon").gameObject;
			m_disabledIcon = transform.Find("Button/DisabledIcon").gameObject;
			m_texts = transform.Find("Button/Texts").gameObject;
			m_button = transform.Find("Button/Button").gameObject;
			m_snoutCoins = transform.Find("Button/SnoutCoins").gameObject;
			m_colliders = GetComponentsInChildren<Collider>();
			SetRewardText(m_snoutCoins.transform);
			Disable();
		}

		private void Start()
		{
			Localize(m_texts.transform);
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
				TextMeshHelper.Wrap(target, m_maxKanjiCharactersInLine, false);
			}
			else
			{
				TextMeshHelper.Wrap(target, m_maxCharacterInLine, false);
			}
		}

		public void Show()
		{
			Enable();
		}

		private void Enable()
		{
			for (int i = 0; i < m_colliders.Length; i++)
			{
				m_colliders[i].enabled = false;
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
			if (m_levelComplete && (m_levelComplete.CoinsCollectedNow & LevelComplete.CoinsCollected.Challenge1) == LevelComplete.CoinsCollected.Challenge1)
			{
				SnoutButton.Instance.AddParticles(m_starOne, value, 0f, 0f);
				totalCoins += value;
			}
			if (m_levelComplete && (m_levelComplete.CoinsCollectedNow & LevelComplete.CoinsCollected.Challenge2) == LevelComplete.CoinsCollected.Challenge2)
			{
				SnoutButton.Instance.AddParticles(m_starTwo, challengeTwoReward, 0f, 0f);
				totalCoins += challengeTwoReward;
			}
			if (m_levelComplete && (m_levelComplete.CoinsCollectedNow & LevelComplete.CoinsCollected.Challenge3) == LevelComplete.CoinsCollected.Challenge3)
			{
				SnoutButton.Instance.AddParticles(m_starThree, challengeThreeReward, 0f, 0f);
				totalCoins += challengeThreeReward;
			}
			GameProgress.AddSnoutCoins(totalCoins);
			Disable();
		}

		private void Disable()
		{
			SetRenderers(m_texts, false);
			SetRenderers(m_enabledIcon, false);
			SetRenderers(m_snoutCoins, false);
			SetRenderers(m_disabledIcon, false);
			SetRenderers(m_button, false);
			for (int i = 0; i < m_colliders.Length; i++)
			{
				m_colliders[i].enabled = false;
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
			if (m_skeletonAnimation != null)
			{
				m_skeletonAnimation.State.SetAnimation(0, "Intro1", false);
			}
			yield return null;
			SetRenderers(m_texts, true);
			SetRenderers(m_enabledIcon, true);
			SetRenderers(m_snoutCoins, true);
			SetRenderers(m_disabledIcon, false);
			SetRenderers(m_button, true);
			for (int i = 0; i < m_colliders.Length; i++)
			{
				m_colliders[i].enabled = true;
			}
			yield break;
		}

		[FormerlySerializedAs("starOne")]
		[SerializeField]
		private GameObject m_starOne;

		[FormerlySerializedAs("starTwo")]
		[SerializeField]
		private GameObject m_starTwo;

		[FormerlySerializedAs("starThree")]
		[SerializeField]
		private GameObject m_starThree;

		[FormerlySerializedAs("sklAnimation")]
		[SerializeField]
		[FormerlySerializedAs("animation")]
		private SpineCompactPlayback m_skeletonAnimation;

		[FormerlySerializedAs("maxCharacterInLine")]
		[SerializeField]
		private int m_maxCharacterInLine;

		[FormerlySerializedAs("maxKanjiCharactersInLine")]
		[SerializeField]
		private int m_maxKanjiCharactersInLine;

		[FormerlySerializedAs("unlockGo")]
		[SerializeField]
		private GameObject m_unlockObject;

		private Collider[] m_colliders;

		private GameObject m_enabledIcon;

		private GameObject m_disabledIcon;

		private GameObject m_texts;

		private GameObject m_button;

		private GameObject m_snoutCoins;

		private LevelComplete m_levelComplete;
	}
}
