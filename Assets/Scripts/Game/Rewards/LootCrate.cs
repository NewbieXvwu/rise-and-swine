using System;
using System.Collections;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Menus;
using RiseAndSwine.Parts;
using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Rewards
{
	public class LootCrate : Collectable
	{
		public LootCrateOpenDialog Dialog
		{
			get
			{
				return dialog;
			}
		}

		public LootCrateType CrateType
		{
			get
			{
				return crateType;
			}
		}

		protected override void Start()
		{
			base.Start();
			OnDataLoaded();
			originalCratePosition = transform.position;
			if (dialog == null)
			{
				dialog = LootCrate.SpawnLootCrateOpeningDialog();
			}
			CachedRigidbody.useGravity = false;
			CachedRigidbody.isKinematic = true;
		}

		protected override void OnGoalEnter(BasePart part)
		{
			if (collected || WPFMonoBehaviour.levelManager.gameState == LevelManager.GameState.Completed)
			{
				return;
			}
			if (collectedEffect)
			{
				Instantiate<ParticleSystem>(collectedEffect, transform.position, collectedEffect.transform.rotation);
			}
			if (!WorkshopMenu.FirstLootCrateCollected)
			{
				WorkshopMenu.FirstLootCrateCollected = true;
			}
			Singleton<AudioManager>.Instance.SpawnOneShotEffect(WPFMonoBehaviour.gameData.commonAudioCollection.bonusBoxCollected, transform.position);
			collected = true;
			CoroutineRunner.Instance.StartCoroutine(BulletTime(true));
			PlayerProgressBar.Instance.DelayUpdate();
			if (RewardExperience != null)
			{
				StartCoroutine(SpawnDialog(RewardExperience()));
			}
			else
			{
				StartCoroutine(SpawnDialog(0));
			}
			DisableGoal(true);
			if (OnCollect != null)
			{
				OnCollect();
			}
		}

		protected override void OnReset()
		{
			collected = false;
			transform.position = originalCratePosition;
			DisableGoal(false);
			CachedRigidbody.useGravity = false;
			CachedRigidbody.isKinematic = true;
		}

		private IEnumerator SpawnDialog(int experience)
		{
			if (dialog != null)
			{
				dialog.PrepareOpening();
			}
			float remainingWait = 1f / bulletTimeSpeed;
			while (remainingWait > 0f)
			{
				remainingWait -= GameTime.RealTimeDelta;
				yield return null;
			}
			if (dialog != null)
			{
				dialog.transform.position = WPFMonoBehaviour.hudCamera.transform.position + Vector3.forward * 5f;
				dialog.gameObject.SetActive(true);
				dialog.onClose += ContinueGame;
				dialog.AddLootCrate(crateType, 1, new AnalyticData(string.Format("daily_{0}", dailyIndex), "found", (!isAdRevealed) ? LootCrate.AdWatched.No : LootCrate.AdWatched.Yes), false, experience);
			}
			ResourceBar.Instance.ShowItem(ResourceBar.Item.PlayerProgress, true, false);
			Destroy(gameObject);
			yield break;
		}

		private void ContinueGame()
		{
			ResourceBar.Instance.ShowItem(ResourceBar.Item.PlayerProgress, false, true);
			CoroutineRunner.Instance.StartCoroutine(BulletTime(false));
			if (dialog != null)
			{
				dialog.onClose -= ContinueGame;
			}
		}

		private IEnumerator BulletTime(bool pause)
		{
			float fadeProgress = 0f;
			float fromScale = (!pause) ? 0f : 1f;
			float toScale = (!pause) ? 1f : 0f;
			while (fadeProgress < 1f)
			{
				Time.timeScale = Mathf.Lerp(fromScale, toScale, fadeProgress);
				fadeProgress += GameTime.RealTimeDelta * bulletTimeSpeed;
				yield return null;
			}
			GameTime.Pause(pause);
			yield break;
		}

		public void SetAnalyticData(int index, bool isAdRevealed)
		{
			dailyIndex = index;
			this.isAdRevealed = isAdRevealed;
		}

		public static LootCrateOpenDialog SpawnLootCrateOpeningDialog()
		{
			LootCrateOpenDialog createdDialog = LootCrateOpenDialog.CreateLootCrateOpenDialog();
			if (createdDialog != null)
			{
				createdDialog.gameObject.SetActive(false);
			}
			return createdDialog;
		}

		public static LootCrateOpenDialog SpawnLootCrateOpeningDialog(LootCrateType crateType, int amount, Camera hudCamera, Dialog.OnClose onClose, AnalyticData data)
		{
			if (Singleton<GameManager>.Instance.GetGameState() == GameManager.GameState.Undefined)
			{
				return null;
			}
			LootCrateOpenDialog createdDialog = LootCrateOpenDialog.CreateLootCrateOpenDialog();
			if (createdDialog != null && hudCamera != null)
			{
				createdDialog.transform.position = hudCamera.transform.position + Vector3.forward * 2.5f;
				createdDialog.gameObject.SetActive(true);
				createdDialog.onClose += onClose;
				createdDialog.AddLootCrate(crateType, amount, data, false, 0);
			}
			return createdDialog;
		}

		public Action OnCollect;

		public Func<int> RewardExperience;

		[SerializeField]
		private LootCrateType crateType;

		private LootCrateOpenDialog dialog;

		private int dailyIndex;

		private bool isAdRevealed;

		private Vector3 originalCratePosition;

		private float bulletTimeSpeed = 3f;

		public enum AdWatched
		{
			Yes,
			No,
			NotApplicaple
		}

		public struct AnalyticData
		{
			public AnalyticData(string receivedFrom, string price, AdWatched adWatched)
			{
				this.receivedFrom = receivedFrom;
				this.price = price;
				this.adWatched = adWatched;
			}

			public string receivedFrom;

			public string price;

			public AdWatched adWatched;
		}
	}
}
