using System;
using System.Collections;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Parts;
using RiseAndSwine.SpineBake;
using RiseAndSwine.Store;
using UnityEngine;

namespace RiseAndSwine.Rewards
{
	public class LootRewardElement : MonoBehaviour
	{
		public Transform IconRoot
		{
			get
			{
				return iconRoot;
			}
		}

		public bool IsDuplicatePart
		{
			get
			{
				return isDuplicatePart;
			}
			set
			{
				isDuplicatePart = value;
			}
		}

		public ParticleSystem BlingEffect
		{
			get
			{
				return blingEffect;
			}
		}

		public BasePart.PartTier Tier
		{
			get
			{
				return tier;
			}
		}

		private void Awake()
		{
			skeletonAnimation = GetComponentInChildren<SpineCompactPlayback>();
		}

		private IEnumerator WaitForOpening()
		{
			float waitTimeLeft = 1f;
			while (waitTimeLeft > 0f)
			{
				waitTimeLeft -= GameTime.RealTimeDelta;
				yield return null;
			}
			while (transform.parent.localPosition.magnitude > 0.1f)
			{
				yield return null;
			}
			if (onRewardOpened != null)
			{
				onRewardOpened();
			}
			if (openingEffect != null)
			{
				waitTimeLeft = 0.5f;
				while (waitTimeLeft > 0f)
				{
					waitTimeLeft -= GameTime.RealTimeDelta;
					yield return null;
				}
				GameObject go = Instantiate<GameObject>(openingEffect, transform.position, Quaternion.identity);
				go.transform.parent = transform.parent;
				go.transform.localScale = Vector3.one;
				go.transform.localPosition = Vector3.right * 1.5f - Vector3.forward * 2f;
				openingEffectAnimation = go.GetComponentInChildren<SpineCompactPlayback>();
				if (openingEffectAnimation != null)
				{
					openingEffectAnimation.State.End += OnEffectAnimationEnd;
					openingEffectAnimation.State.SetAnimation(0, "Intro1", false);
					openingEffectAnimation.State.AddAnimation(0, "Outro", false, 0f);
				}
			}
			PlayJumpAnimation();
			yield break;
		}

		private void OnEffectAnimationEnd(SpineCompactAnimationState state, int trackIndex)
		{
			if (openingEffectAnimation != null && state.ToString().Equals("Outro"))
			{
				openingEffectAnimation.State.End -= OnEffectAnimationEnd;
				Destroy(openingEffectAnimation.transform.parent.gameObject);
			}
		}

		private void OnOpenStart()
		{
			if (parentButton != null)
			{
				LootCrateButton openingButton = parentButton;
				openingButton.onOpeningStart -= new Action(OnOpenStart);
			}
			StartCoroutine(WaitForOpening());
		}

		public void InitElement(LootCrateButton button)
		{
			parentButton = button;
			LootCrateButton subscribedButton = parentButton;
			subscribedButton.onOpeningStart += new Action(OnOpenStart);
		}

		private void PlayJumpAnimation()
		{
			if (tier == BasePart.PartTier.Regular || tier == BasePart.PartTier.Common)
			{
				return;
			}
			if (tier == BasePart.PartTier.Rare)
			{
				skeletonAnimation.State.AddAnimation(0, "Rare_Item", false, 0f);
			}
			if (tier == BasePart.PartTier.Epic)
			{
				skeletonAnimation.State.AddAnimation(0, "Epic_Item", false, 0f);
			}
			waitingAnimation = isDuplicatePart;
			skeletonAnimation.State.End += OnJumpAnimationEnd;
		}

		private void OnJumpAnimationEnd(SpineCompactAnimationState state, int trackIndex)
		{
			waitingAnimation = false;
			skeletonAnimation.State.End -= OnJumpAnimationEnd;
		}

		public void PlayScrapAnimation()
		{
			if (skeletonAnimation != null)
			{
				skeletonAnimation.State.SetAnimation(0, "Scrap1", false);
			}
			ScrapButton.Instance.AddParticles(gameObject, 10, 1f, 0f);
			StartCoroutine(DelaySalvageSound());
		}

		private IEnumerator DelaySalvageSound()
		{
			float waitTime = 0.85f;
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
			while (waitingAnimation)
			{
				yield return null;
			}
			yield break;
		}

		[SerializeField]
		private Transform iconRoot;

		private bool isDuplicatePart;

		[SerializeField]
		private GameObject openingEffect;

		private LootCrateButton parentButton;

		[SerializeField]
		private ParticleSystem blingEffect;

		[SerializeField]
		private BasePart.PartTier tier;

		public Action onRewardOpened;

		private bool waitingAnimation;

		private SpineCompactPlayback skeletonAnimation;

		private SpineCompactPlayback openingEffectAnimation;
	}
}
