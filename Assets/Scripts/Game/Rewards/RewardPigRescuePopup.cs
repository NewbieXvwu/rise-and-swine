using System.Collections;
using TMPro;
using RiseAndSwine.Modding;
using UnityEngine;
using RiseAndSwine.Saves;

namespace RiseAndSwine.Rewards
{
	public class RewardPigRescuePopup : MonoBehaviour
	{
		private static RewardType CurrentRewardType
		{
			get
			{
				return (RewardType)GameProgress.GetInt(ProgressKeys.PigRescueRewardType, -1, GameProgress.Location.Local, null);
			}
		}

		private static int CurrentRewardCount
		{
			get
			{
				return GameProgress.GetInt(ProgressKeys.PigRescueRewardCount, -1, GameProgress.Location.Local, null);
			}
		}

		public static bool HasRewardPending
		{
			get
			{
				return RewardPigRescuePopup.CurrentRewardType != RewardPigRescuePopup.RewardType.None && RewardPigRescuePopup.CurrentRewardCount >= 0;
			}
		}

		public static void SetRewardData(RewardType rewardType, int rewardCount)
		{
			GameProgress.SetInt(ProgressKeys.PigRescueRewardType, (int)rewardType, GameProgress.Location.Local);
			GameProgress.SetInt(ProgressKeys.PigRescueRewardCount, rewardCount, GameProgress.Location.Local);
		}

		public static void CheckReward(GameObject go, string callbackMethodName)
		{
		}

		public static void ProcessReward(string rewardData)
		{
			string[] array = rewardData.Split(new char[]
			{
				','
			});
			if (array.Length != 2 || string.IsNullOrEmpty(array[0]) || string.IsNullOrEmpty(array[1]))
			{
				return;
			}
			int num;
			if (!int.TryParse(array[0], out num) || num < 0 || num > (int)RewardType.Supermechanic)
			{
				return;
			}
			RewardType rewardType = (RewardType)num;
			int rewardCount;
			if (!int.TryParse(array[1], out rewardCount))
			{
				return;
			}
			RewardPigRescuePopup.SetRewardData(rewardType, rewardCount);
		}

		private void OnEnable()
		{
			if (rewardIcons == null || !RewardPigRescuePopup.HasRewardPending)
			{
				ClosePopup();
				return;
			}
			int currentRewardType = (int)RewardPigRescuePopup.CurrentRewardType;
			for (int i = 0; i < rewardIcons.Length; i++)
			{
				if (rewardIcons[i] != null)
				{
					rewardIcons[i].enabled = (i == currentRewardType);
				}
			}
			rewardCountText.text = string.Format("x{0}", RewardPigRescuePopup.CurrentRewardCount);
		}

		private void OnDisable()
		{
			if (isClaimSequence)
			{
				ClosePopup();
			}
		}

		public void ClaimReward()
		{
			RewardType currentRewardType = RewardPigRescuePopup.CurrentRewardType;
			int currentRewardCount = RewardPigRescuePopup.CurrentRewardCount;
			GameProgress.DeleteKey(ProgressKeys.PigRescueRewardType, GameProgress.Location.Local);
			GameProgress.DeleteKey(ProgressKeys.PigRescueRewardCount, GameProgress.Location.Local);
			if (currentRewardType == RewardPigRescuePopup.RewardType.None || currentRewardCount <= 0)
			{
				return;
			}
			switch (currentRewardType)
			{
				case RewardPigRescuePopup.RewardType.Turbo:
					GameProgress.AddTurboCharge(currentRewardCount);
					break;
				case RewardPigRescuePopup.RewardType.Glue:
					GameProgress.AddSuperGlue(currentRewardCount);
					break;
				case RewardPigRescuePopup.RewardType.Magnet:
					GameProgress.AddSuperMagnet(currentRewardCount);
					break;
				case RewardPigRescuePopup.RewardType.Nightvision:
					GameProgress.AddNightVision(currentRewardCount);
					break;
				case RewardPigRescuePopup.RewardType.Supermechanic:
					GameProgress.AddBluePrints(currentRewardCount);
					break;
			}
			StartCoroutine(ClaimSequence());
		}

		private IEnumerator ClaimSequence()
		{
			isClaimSequence = true;
			Transform rewardIcons = transform.Find("RewardIcons");
			if (rewardIcons != null)
			{
				Transform countTransform = rewardIcons.Find("RewardCountText");
				if (countTransform != null)
				{
					TextMeshPro component = countTransform.GetComponent<TextMeshPro>();
					if (component != null)
					{
						component.text = component.text.Replace("x", "+");
					}
				}
				else
				{
					Debug.LogError("RewardPigRescuePopup: no RewardIcons/RewardCountText child", this);
				}
				AnimationPlayback anim = rewardIcons.GetComponent<AnimationPlayback>();
				if (anim != null)
				{
					anim.Play("RewardClaim");
					while (anim.IsPlayingClip("RewardClaim"))
					{
						yield return null;
					}
				}
			}
			else
			{
				Debug.LogError("RewardPigRescuePopup: no RewardIcons child", this);
			}
			isClaimSequence = false;
			ClosePopup();
			yield break;
		}

		private void ClosePopup()
		{
			Destroy(gameObject);
		}

		public MeshRenderer[] rewardIcons;

		public TextMeshPro rewardCountText;

		private bool isClaimSequence;

		public enum RewardType
		{
			None = -1,
			Turbo,
			Glue,
			Magnet,
			Nightvision,
			Supermechanic
		}
	}
}
