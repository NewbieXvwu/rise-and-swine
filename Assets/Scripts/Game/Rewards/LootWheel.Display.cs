using System;
using System.Collections.Generic;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Parts;
using RiseAndSwine.Saves;
using RiseAndSwine.SpineBake;
using RiseAndSwine.Store;
using RiseAndSwine.Ui;
using TMPro;
using UnityEngine;
using Sprite = RiseAndSwine.Ui.Sprite;
using UnityEngine.Serialization;

namespace RiseAndSwine.Rewards
{
	public partial class LootWheel
	{
		private GameObject InstantiateRewardImage(Transform root, LootWheelRewards.LootWheelReward reward)
		{
			GameObject label = root.parent.Find("Label").gameObject;
			LootWheelRewards.RewardType type = reward.Type;
			GameObject rewardObject;
			if (type != LootWheelRewards.RewardType.Part)
			{
				if (type != LootWheelRewards.RewardType.Scrap)
				{
					return null;
				}
				label.SetActive(true);
				const float scrapAmountLabelVerticalOffset = -0.05f;
				const float scrapAmountLabelDepthOffset = -0.1f;
				const float scrapAmountLabelScale = 0.08f;
				rewardObject = Instantiate<GameObject>(m_scrapIconPrefab);
				GameObject amountLabel = Instantiate<GameObject>(m_genericTextPrefab);
				amountLabel.transform.parent = label.transform;
				amountLabel.transform.localPosition = Vector3.zero;
				amountLabel.transform.position += new Vector3(0f, scrapAmountLabelVerticalOffset, scrapAmountLabelDepthOffset);
				amountLabel.transform.localScale = new Vector3(scrapAmountLabelScale, scrapAmountLabelScale, 1f);
				TextMeshPro[] textMeshes = amountLabel.GetComponentsInChildren<TextMeshPro>();
				for (int i = 0; i < textMeshes.Length; i++)
				{
					WorldTextLayout layout = textMeshes[i].GetComponent<WorldTextLayout>();
					layout.Alignment = TextAlignment.Center;
					layout.Anchor = TextAnchor.MiddleCenter;
					textMeshes[i].text = reward.Amount.ToString();
				}
				SetLayer(amountLabel, base.gameObject.layer);
				SetSortingLayer(amountLabel, "Popup");
				SetOrderInLayer(amountLabel, 0);
			}
			else
			{
				rewardObject = Instantiate<GameObject>(reward.PartReward.m_constructionIconSprite.gameObject);
				label.SetActive(false);
			}
			rewardObject.transform.parent = root;
			rewardObject.transform.localPosition = Vector3.zero;
			SetSortingLayer(rewardObject, "Popup");
			SetLayer(rewardObject, base.gameObject.layer);
			SetOrderInLayer(rewardObject, 0);
			return rewardObject;
		}

		private void SetSpinText(int currentSpins)
		{
			bool isFreeSpin = currentSpins <= 0;
			m_spinText.SetActive(isFreeSpin);
			m_spinAgainText.SetActive(!isFreeSpin);
		}

		private void SetPriceToButton(int price)
		{
			if (price <= 0)
			{
				m_popup.ResetSpinButtonTextMaterials();
				m_popup.SpinButtonText = "TEXT_FREE";
				m_popup.RefreshSpinButtonTranslation();
			}
			else
			{
				m_popup.SpinButtonText = string.Format("[snout] {0}", price);
			}
		}

		private void SetStarsEnabled(BasePart.PartTier tier, bool enabled, Action OnAnimationEnd)
		{
			if (tier != BasePart.PartTier.Epic)
			{
				if (tier != BasePart.PartTier.Rare)
				{
					if (tier == BasePart.PartTier.Common)
					{
						SetStarEnabled(m_commonPartStarsRoot, enabled, OnAnimationEnd);
					}
				}
				else
				{
					SetStarEnabled(m_rarePartStarsRoot, enabled, OnAnimationEnd);
				}
			}
			else
			{
				SetStarEnabled(m_epicPartStarsRoot, enabled, OnAnimationEnd);
			}
		}

		private void SetCheckMark(BasePart.PartTier tier, bool enabled)
		{
			if (tier != BasePart.PartTier.Epic)
			{
				if (tier != BasePart.PartTier.Rare)
				{
					if (tier == BasePart.PartTier.Common)
					{
						SetCheckMark(m_commonPartStarsRoot.parent, enabled);
					}
				}
				else
				{
					SetCheckMark(m_rarePartStarsRoot.parent, enabled);
				}
			}
			else
			{
				SetCheckMark(m_epicPartStarsRoot.parent, enabled);
			}
		}

		private void SetStarEnabled(Transform starRoot, bool enabled, Action OnAnimationEnd)
		{
			starRoot.Find("Star").gameObject.SetActive(enabled);
			if (enabled)
			{
				Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.lootWheelStarExplosion);
				m_onStarAnimationEnd += OnAnimationEnd;
				SpineCompactPlayback starAnimation = starRoot.gameObject.GetComponentInChildren<SpineCompactPlayback>();
				starAnimation.State.AddAnimation(0, m_starAnimationName, false, 0f);
			}
		}

		private void OnStarAnimationComplete(SpineCompactAnimationState state, int trackIndex, int loopCount)
		{
			if (m_onStarAnimationEnd != null)
			{
				m_onStarAnimationEnd();
				m_onStarAnimationEnd = null;
			}
		}

		private void SetCheckMark(Transform root, bool enabled)
		{
			root.Find("Checked").gameObject.SetActive(enabled);
		}

		private void SetSortingLayer(GameObject go, string layer)
		{
			Renderer[] renderers = go.GetComponentsInChildren<Renderer>();
			for (int i = 0; i < renderers.Length; i++)
			{
				renderers[i].sortingLayerName = layer;
			}
		}

		private void SetOrderInLayer(GameObject go, int order)
		{
			Renderer[] renderers = go.GetComponentsInChildren<Renderer>();
			for (int i = 0; i < renderers.Length; i++)
			{
				renderers[i].sortingOrder = order;
			}
		}

		private void SetLayer(GameObject go, int layer)
		{
			go.layer = layer;
			for (int i = 0; i < go.transform.childCount; i++)
			{
				SetLayer(go.transform.GetChild(i).gameObject, layer);
			}
		}
	}
}
