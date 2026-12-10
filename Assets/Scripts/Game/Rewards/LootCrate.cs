using System;
using System.Collections;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Menus;
using RiseAndSwine.Parts;
using RiseAndSwine.Ui;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Rewards
{
	public class LootCrate : Collectable
	{
		// How far in front of the HUD camera the open dialog is placed: the
		// found-in-level dialog sits deeper than one opened from a reward.
		private const float FoundCrateDialogDistance = 5f;

		private const float RewardCrateDialogDistance = 2.5f;

		// Default slow-motion factor while the crate is collected.
		private const float DefaultBulletTimeSpeed = 3f;

		public LootCrateOpenDialog Dialog
		{
			get
			{
				return m_dialog;
			}
		}

		public LootCrateType CrateType
		{
			get
			{
				return m_crateType;
			}
		}

		protected override void Start()
		{
			base.Start();
			OnDataLoaded();
			m_originalCratePosition = transform.position;
			if (m_dialog == null)
			{
				m_dialog = LootCrate.SpawnLootCrateOpeningDialog();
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
			transform.position = m_originalCratePosition;
			DisableGoal(false);
			CachedRigidbody.useGravity = false;
			CachedRigidbody.isKinematic = true;
		}

		private IEnumerator SpawnDialog(int experience)
		{
			if (m_dialog != null)
			{
				m_dialog.PrepareOpening();
			}
			float remainingWait = 1f / m_bulletTimeSpeed;
			while (remainingWait > 0f)
			{
				remainingWait -= GameTime.RealTimeDelta;
				yield return null;
			}
			if (m_dialog != null)
			{
				m_dialog.transform.position = WPFMonoBehaviour.hudCamera.transform.position + Vector3.forward * FoundCrateDialogDistance;
				m_dialog.gameObject.SetActive(true);
				m_dialog.onClose += ContinueGame;
				m_dialog.AddLootCrate(m_crateType, 1, new AnalyticData(string.Format("daily_{0}", m_dailyIndex), "found", (!m_isAdRevealed) ? LootCrate.AdWatched.No : LootCrate.AdWatched.Yes), false, experience);
			}
			ResourceBar.Instance.ShowItem(ResourceBar.Item.PlayerProgress, true, false);
			Destroy(gameObject);
			yield break;
		}

		private void ContinueGame()
		{
			ResourceBar.Instance.ShowItem(ResourceBar.Item.PlayerProgress, false, true);
			CoroutineRunner.Instance.StartCoroutine(BulletTime(false));
			if (m_dialog != null)
			{
				m_dialog.onClose -= ContinueGame;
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
				fadeProgress += GameTime.RealTimeDelta * m_bulletTimeSpeed;
				yield return null;
			}
			GameTime.Pause(pause);
			yield break;
		}

		public void SetAnalyticData(int index, bool isAdRevealed)
		{
			m_dailyIndex = index;
			this.m_isAdRevealed = isAdRevealed;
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
				createdDialog.transform.position = hudCamera.transform.position + Vector3.forward * RewardCrateDialogDistance;
				createdDialog.gameObject.SetActive(true);
				createdDialog.onClose += onClose;
				createdDialog.AddLootCrate(crateType, amount, data, false, 0);
			}
			return createdDialog;
		}

		public event Action OnCollect;

		public Func<int> RewardExperience { get; set; }

		[FormerlySerializedAs("crateType")]
		[SerializeField]
		private LootCrateType m_crateType;

		private LootCrateOpenDialog m_dialog;

		private int m_dailyIndex;

		private bool m_isAdRevealed;

		private Vector3 m_originalCratePosition;

		private float m_bulletTimeSpeed = DefaultBulletTimeSpeed;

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
