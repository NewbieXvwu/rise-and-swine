using System;
using System.Collections;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Parts;
using RiseAndSwine.SpineBake;
using RiseAndSwine.Store;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Rewards
{
	public class LootRewardElement : MonoBehaviour
	{
		// The element counts as settled once it is this close to its parent.
		private const float SettleDistance = 0.1f;

		// The opening effect sits this far to the right of the element.
		private const float OpeningEffectOffset = 1.5f;

		private const int ScrapParticleCount = 10;

		private const float SalvageSoundDelay = 0.85f;

		public Transform IconRoot
		{
			get
			{
				return m_iconRoot;
			}
		}

		public bool IsDuplicatePart
		{
			get
			{
				return m_isDuplicatePart;
			}
			set
			{
				m_isDuplicatePart = value;
			}
		}

		public ParticleSystem BlingEffect
		{
			get
			{
				return m_blingEffect;
			}
		}

		public BasePart.PartTier Tier
		{
			get
			{
				return m_tier;
			}
		}

		private void Awake()
		{
			m_skeletonAnimation = GetComponentInChildren<SpineCompactPlayback>();
		}

		private IEnumerator WaitForOpening()
		{
			float waitTimeLeft = 1f;
			while (waitTimeLeft > 0f)
			{
				waitTimeLeft -= GameTime.RealTimeDelta;
				yield return null;
			}
			while (transform.parent.localPosition.magnitude > SettleDistance)
			{
				yield return null;
			}
			if (RewardOpened != null)
			{
				RewardOpened();
			}
			if (m_openingEffect != null)
			{
				waitTimeLeft = 0.5f;
				while (waitTimeLeft > 0f)
				{
					waitTimeLeft -= GameTime.RealTimeDelta;
					yield return null;
				}
				GameObject go = Instantiate<GameObject>(m_openingEffect, transform.position, Quaternion.identity);
				go.transform.parent = transform.parent;
				go.transform.localScale = Vector3.one;
				go.transform.localPosition = Vector3.right * OpeningEffectOffset - Vector3.forward * 2f;
				m_openingEffectAnimation = go.GetComponentInChildren<SpineCompactPlayback>();
				if (m_openingEffectAnimation != null)
				{
					m_openingEffectAnimation.State.End += OnEffectAnimationEnd;
					m_openingEffectAnimation.State.SetAnimation(0, "Intro1", false);
					m_openingEffectAnimation.State.AddAnimation(0, "Outro", false, 0f);
				}
			}
			PlayJumpAnimation();
			yield break;
		}

		private void OnEffectAnimationEnd(SpineCompactAnimationState state, int trackIndex)
		{
			if (m_openingEffectAnimation != null && state.ToString().Equals("Outro"))
			{
				m_openingEffectAnimation.State.End -= OnEffectAnimationEnd;
				Destroy(m_openingEffectAnimation.transform.parent.gameObject);
			}
		}

		private void OnOpenStart()
		{
			if (m_parentButton != null)
			{
				LootCrateButton openingButton = m_parentButton;
				openingButton.OpeningStarted -= new Action(OnOpenStart);
			}
			StartCoroutine(WaitForOpening());
		}

		public void InitElement(LootCrateButton button)
		{
			m_parentButton = button;
			LootCrateButton subscribedButton = m_parentButton;
			subscribedButton.OpeningStarted += new Action(OnOpenStart);
		}

		private void PlayJumpAnimation()
		{
			if (m_tier == BasePart.PartTier.Regular || m_tier == BasePart.PartTier.Common)
			{
				return;
			}
			if (m_tier == BasePart.PartTier.Rare)
			{
				m_skeletonAnimation.State.AddAnimation(0, "Rare_Item", false, 0f);
			}
			if (m_tier == BasePart.PartTier.Epic)
			{
				m_skeletonAnimation.State.AddAnimation(0, "Epic_Item", false, 0f);
			}
			m_waitingAnimation = m_isDuplicatePart;
			m_skeletonAnimation.State.End += OnJumpAnimationEnd;
		}

		private void OnJumpAnimationEnd(SpineCompactAnimationState state, int trackIndex)
		{
			m_waitingAnimation = false;
			m_skeletonAnimation.State.End -= OnJumpAnimationEnd;
		}

		public void PlayScrapAnimation()
		{
			if (m_skeletonAnimation != null)
			{
				m_skeletonAnimation.State.SetAnimation(0, "Scrap1", false);
			}
			ScrapButton.Instance.AddParticles(gameObject, ScrapParticleCount, 1f, 0f);
			StartCoroutine(DelaySalvageSound());
		}

		private IEnumerator DelaySalvageSound()
		{
			float waitTime = SalvageSoundDelay;
			while (waitTime > 0f)
			{
				waitTime -= GameTime.RealTimeDelta;
				yield return null;
			}
			Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.salvagePart);
			yield break;
		}

		public IEnumerator WaitJumpAnimation()
		{
			while (m_waitingAnimation)
			{
				yield return null;
			}
			yield break;
		}

		[FormerlySerializedAs("iconRoot")]
		[SerializeField]
		private Transform m_iconRoot;

		private bool m_isDuplicatePart;

		[FormerlySerializedAs("openingEffect")]
		[SerializeField]
		private GameObject m_openingEffect;

		private LootCrateButton m_parentButton;

		[FormerlySerializedAs("blingEffect")]
		[SerializeField]
		private ParticleSystem m_blingEffect;

		[FormerlySerializedAs("tier")]
		[SerializeField]
		private BasePart.PartTier m_tier;

		public event Action RewardOpened;

		private bool m_waitingAnimation;

		private SpineCompactPlayback m_skeletonAnimation;

		private SpineCompactPlayback m_openingEffectAnimation;
	}
}
