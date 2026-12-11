using System.Collections;
using RiseAndSwine.CakeRace;
using RiseAndSwine.Core;
using RiseAndSwine.Localization;
using RiseAndSwine.Rewards;
using RiseAndSwine.SpineBake;
using RiseAndSwine.Store;
using RiseAndSwine.Ui;
using TMPro;
using UnityEngine;

namespace RiseAndSwine.Online
{
	public class LeaderboardSeasonEndDialog : TextDialog
	{
		// The rank and reward labels wrap at this many characters per row, and
		// the snout coin burst caps at this many particles and lasts this long.
		private const int LabelWrapLength = 15;
		private const int MaxParticles = 50;
		private const float BurstDuration = 10f;

		protected override void Awake()
		{
			base.Awake();
			Transform transform = dialogRoot.transform.Find("TitleRibbon/TitleLabel");
			if (transform != null)
			{
				titleLabel = transform.GetComponentsInChildren<TMP_Text>();
			}
			else
			{
				Debug.LogError("LeaderboardSeasonEndDialog: no TitleRibbon/TitleLabel under the dialog root", this);
			}
			transform = dialogRoot.transform.Find("RewardContainer/RankLabel");
			if (transform != null)
			{
				rankLabel = transform.GetComponentsInChildren<TMP_Text>();
			}
			else
			{
				Debug.LogError("LeaderboardSeasonEndDialog: no RewardContainer/RankLabel under the dialog root", this);
			}
			transform = dialogRoot.transform.Find("RewardContainer/RewardLabel");
			if (transform != null)
			{
				rewardLabel = transform.GetComponentsInChildren<TMP_Text>();
			}
			else
			{
				Debug.LogError("LeaderboardSeasonEndDialog: no RewardContainer/RewardLabel under the dialog root", this);
			}
			Localizer.LocaleParameters localeParameters = Singleton<Localizer>.Instance.Resolve(titleLocalizationKey, null);
			TextMeshHelper.UpdateTextMeshes(titleLabel, string.Format(localeParameters.translation, CakeRaceMenu.CurrentCakeRaceWeek() - 1), false);
		}

		// The settlement can run weeks after the season ended, so the title names the
		// week that was actually paid out instead of the week before the current one.
		public void SetSeason(int week)
		{
			Localizer.LocaleParameters localeParameters = Singleton<Localizer>.Instance.Resolve(titleLocalizationKey, null);
			TextMeshHelper.UpdateTextMeshes(titleLabel, string.Format(localeParameters.translation, week), false);
		}

		public void SetLoading(bool loading)
		{
			isLoading = loading;
			loadingState.SetActive(loading);
			rewardState.SetActive(!loading);
		}

		public void SetCrateRankAndReward(LootCrateType crateType, int rank, int reward)
		{
			this.reward = reward;
			Localizer.LocaleParameters localeParameters = Singleton<Localizer>.Instance.Resolve(rankLocalizationKey, null);
			TextMeshHelper.UpdateTextMeshes(rankLabel, string.Format(localeParameters.translation, rank), false);
			TextMeshHelper.Wrap(rankLabel, LabelWrapLength);
			Localizer.LocaleParameters localeParameters2 = Singleton<Localizer>.Instance.Resolve(snoutRewardLocalizationKey, null);
			TextMeshHelper.UpdateTextMeshes(rewardLabel, string.Format(localeParameters2.translation, reward), false);
			TextMeshSpriteIcons.EnsureSpriteIcon(rewardLabel);
			TextMeshHelper.Wrap(rewardLabel, LabelWrapLength);
			lootCrate.gameObject.SetActive(crateType != LootCrateType.None);
			barrelContainer.SetActive(crateType == LootCrateType.None);
			if (crateType != LootCrateType.None)
			{
				lootCrate.InitialSkinName = crateType.ToString();
				lootCrate.Initialize(true);
				lootCrate.State.SetAnimation(0, "Idle", true);
				lootCrate.Update(Time.deltaTime);
			}
			SetLoading(false);
		}

		private void OnDestroy()
		{
		}

		public new void Close()
		{
			if (isLoading)
			{
				return;
			}
			base.Close();
			if (reward > 0)
			{
				CoroutineRunner.Instance.StartCoroutine(SnoutCoinBurst(reward));
			}
			Destroy(gameObject);
		}

		private IEnumerator SnoutCoinBurst(int reward)
		{
			GameObject go = new GameObject("CurrencyParticleBurst");
			go.transform.position = Vector3.zero;
			SnoutButton.Instance.AddParticles(go, Mathf.Clamp(reward, 1, MaxParticles), 0f, (float)Mathf.Clamp(reward, 1, MaxParticles));
			yield return new WaitForSeconds(BurstDuration);
			if (go != null)
			{
				Destroy(go);
			}
			yield break;
		}

		[SerializeField]
		private string titleLocalizationKey;

		[SerializeField]
		private string rankLocalizationKey;

		[SerializeField]
		private string snoutRewardLocalizationKey;

		[SerializeField]
		private GameObject rewardState;

		[SerializeField]
		private GameObject loadingState;

		[SerializeField]
		private SpineCompactPlayback lootCrate;

		[SerializeField]
		private GameObject barrelContainer;

		private TMP_Text[] titleLabel;

		private TMP_Text[] rankLabel;

		private TMP_Text[] rewardLabel;

		private bool isLoading;

		private int reward;
	}
}
