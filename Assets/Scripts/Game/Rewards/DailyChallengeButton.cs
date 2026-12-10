using System;
using System.Collections;
using TMPro;
using RiseAndSwine.Modding;
using UnityEngine;
using RiseAndSwine.Core;
using RiseAndSwine.Online;
using RiseAndSwine.Saves;
using RiseAndSwine.SpineBake;
using UnityEngine.Serialization;

namespace RiseAndSwine.Rewards
{
	public class DailyChallengeButton : WPFMonoBehaviour
	{
		// How far in front of the HUD camera the dialog is placed.
		private const float DialogDistanceFromCamera = 10f;

		// Brings a crate just in front of its silhouette.
		private const float CrateInFrontOfSilhouette = 0.1f;

		// Seconds between two steps of the loading dots.
		private const float LoadingDotSeconds = 0.6f;

		private bool DailyChallengeShown
		{
			get
			{
				return GameProgress.GetBool(ProgressKeys.DailyChallengeShown, false, GameProgress.Location.Local, null);
			}
			set
			{
				GameProgress.SetBool(ProgressKeys.DailyChallengeShown, value, GameProgress.Location.Local);
			}
		}

		private bool ShowingCutscene
		{
			get
			{
				return GameProgress.GetBool(ProgressKeys.DailyChallengeCutscene, false, GameProgress.Location.Local, null);
			}
			set
			{
				GameProgress.SetBool(ProgressKeys.DailyChallengeCutscene, value, GameProgress.Location.Local);
			}
		}

		private void Awake()
		{
			if (!DailyChallengeShown && WPFMonoBehaviour.levelManager != null)
			{
				Destroy(gameObject);
				return;
			}
			m_lootCrates = new GameObject();
			m_lootCrates.transform.parent = transform;
			m_lootCrates.transform.localPosition = Vector3.zero;
			m_lootCrates.transform.localScale = Vector3.one;
			m_noConnectionAnimation = m_noConnection.GetComponent<AnimationPlayback>();
			if (!m_noConnectionAnimation)
			{
				Debug.LogError("DailyChallengeButton has no AnimationPlayback on NoConnection.", this);
			}
			m_noConnection.SetActive(false);
			m_networkFailure = true;
		}

		private void Start()
		{
			m_dialog = DailyChallengeDialog.Create();
			m_dialog.transform.position = WPFMonoBehaviour.hudCamera.transform.position + new Vector3(0f, 0f, DialogDistanceFromCamera);
			m_dialog.Close();
			if (ShowingCutscene)
			{
				m_dialog.Open();
				ShowingCutscene = false;
				DailyChallengeShown = true;
			}
			m_spinePlayback.State.SetAnimation(0, "Search", true);
			StartCoroutine(LoadingIndicator());
			m_loading = true;
			m_checkingNetwork = true;
			Singleton<NetworkManager>.Instance.CheckAccess(new NetworkManager.OnCheckResponseDelegate(OnNetworkCheck));
		}

		private void OnEnable()
		{
			if (!m_checkingNetwork && !m_networkFailure)
			{
				UpdateLootCrates();
			}
		}

		private void OnNetworkCheck(bool hasInternet)
		{
			if (!hasInternet)
			{
				SetNetworkFailure(true);
				return;
			}
			if (!HatchManager.IsLoggedIn && !HatchManager.HasLoginError)
			{
				// The connection is up but the PlayFab login has not finished yet.
				// Keep the spinner instead of showing "no connection" for a login
				// that is merely in progress.
				m_checkingNetwork = true;
				HatchManager.onLoginSuccess -= OnLoginFinished;
				HatchManager.onLoginSuccess += OnLoginFinished;
				HatchManager.onLoginFailed -= OnLoginFinished;
				HatchManager.onLoginFailed += OnLoginFinished;
				return;
			}
			if (!HatchManager.IsLoggedIn)
			{
				SetNetworkFailure(true);
				return;
			}
			SetNetworkFailure(false);
			if (Singleton<DailyChallenge>.Instance.Initialized)
			{
				OnDailyChallengeInitialized();
			}
			else
			{
				DailyChallenge dailyChallenge = Singleton<DailyChallenge>.Instance;
				dailyChallenge.OnInitialize += new Action(OnDailyChallengeInitialized);
			}
		}

		private void OnLoginFinished()
		{
			HatchManager.onLoginSuccess -= OnLoginFinished;
			HatchManager.onLoginFailed -= OnLoginFinished;
			OnNetworkCheck(true);
		}

		private void SetNetworkFailure(bool failure)
		{
			m_networkFailure = failure;
			m_checkingNetwork = false;
			m_loading = false;
			m_loadingIndicator.SetActive(false);
			if (failure)
			{
				UpdateLootCrates();
			}
		}

		private void OnDestroy()
		{
			if (Singleton<DailyChallenge>.IsInstantiated())
			{
				DailyChallenge dailyChallenge = Singleton<DailyChallenge>.Instance;
				dailyChallenge.OnDailyChallengeChanged -= new Action(UpdateLootCrates);
				DailyChallenge dailyChallengeEvents = Singleton<DailyChallenge>.Instance;
				dailyChallengeEvents.OnInitialize -= new Action(OnDailyChallengeInitialized);
			}
			HatchManager.onLoginSuccess -= OnLoginFinished;
			HatchManager.onLoginFailed -= OnLoginFinished;
			if (Singleton<NetworkManager>.IsInstantiated())
			{
				Singleton<NetworkManager>.Instance.UnsubscribeFromResponse(new NetworkManager.OnCheckResponseDelegate(OnNetworkCheck));
			}
		}

		private void OnDailyChallengeInitialized()
		{
			UpdateLootCrates();
			DailyChallenge dailyChallenge = Singleton<DailyChallenge>.Instance;
			dailyChallenge.OnDailyChallengeChanged += new Action(UpdateLootCrates);
		}

		private void UpdateLootCrates()
		{
			for (int i = 0; i < m_lootCrates.transform.childCount; i++)
			{
				Destroy(m_lootCrates.transform.GetChild(i).gameObject);
			}
			m_noConnection.SetActive(m_networkFailure);
			if (m_networkFailure)
			{
				return;
			}
			int uncollectedCount = 0;
			for (int j = 0; j < m_cratePositions.Length; j++)
			{
				GameObject silhouette;
				GameObject crate;
				switch (Singleton<DailyChallenge>.Instance.TodaysLootCrate(j))
				{
					case LootCrateType.Wood:
						silhouette = Instantiate<GameObject>(m_woodCrateSilhouette);
						crate = ((!Singleton<DailyChallenge>.Instance.Challenges[j].Collected && !m_networkFailure) ? Instantiate<GameObject>(m_woodCrate) : null);
						break;
					case LootCrateType.Metal:
						silhouette = Instantiate<GameObject>(m_metalCrateSilhouette);
						crate = ((!Singleton<DailyChallenge>.Instance.Challenges[j].Collected && !m_networkFailure) ? Instantiate<GameObject>(m_metalCrate) : null);
						break;
					case LootCrateType.Gold:
						silhouette = Instantiate<GameObject>(m_goldCrateSilhouette);
						crate = ((!Singleton<DailyChallenge>.Instance.Challenges[j].Collected && !m_networkFailure) ? Instantiate<GameObject>(m_goldCrate) : null);
						break;
					case LootCrateType.Cardboard:
						silhouette = Instantiate<GameObject>(m_cardboardCrateSilhouette);
						crate = ((!Singleton<DailyChallenge>.Instance.Challenges[j].Collected && !m_networkFailure) ? Instantiate<GameObject>(m_cardboardCrate) : null);
						break;
					case LootCrateType.Glass:
						silhouette = Instantiate<GameObject>(m_glassCrateSilhouette);
						crate = ((!Singleton<DailyChallenge>.Instance.Challenges[j].Collected && !m_networkFailure) ? Instantiate<GameObject>(m_glassCrate) : null);
						break;
					case LootCrateType.Bronze:
						silhouette = Instantiate<GameObject>(m_bronzeCrateSilhouette);
						crate = ((!Singleton<DailyChallenge>.Instance.Challenges[j].Collected && !m_networkFailure) ? Instantiate<GameObject>(m_bronzeCrate) : null);
						break;
					case LootCrateType.Marble:
						silhouette = Instantiate<GameObject>(m_marbleCrateSilhouette);
						crate = ((!Singleton<DailyChallenge>.Instance.Challenges[j].Collected && !m_networkFailure) ? Instantiate<GameObject>(m_marbleCrate) : null);
						break;
					default:
						silhouette = Instantiate<GameObject>(m_woodCrateSilhouette);
						crate = null;
						break;
				}
				silhouette.transform.parent = m_lootCrates.transform;
				silhouette.transform.position = m_cratePositions[j].transform.position;
				silhouette.transform.localScale = Vector3.one;
				silhouette.transform.localRotation = Quaternion.identity;
				silhouette.layer = base.gameObject.layer;
				if (crate != null)
				{
					crate.transform.parent = m_lootCrates.transform;
					crate.transform.localPosition = silhouette.transform.localPosition + new Vector3(0f, 0f, -CrateInFrontOfSilhouette);
					crate.transform.localScale = Vector3.one;
					crate.transform.localRotation = Quaternion.identity;
					crate.layer = base.gameObject.layer;
				}
				uncollectedCount += ((!Singleton<DailyChallenge>.Instance.Challenges[j].Collected) ? 1 : 0);
			}
			if (uncollectedCount > 0)
			{
				m_spinePlayback.State.SetAnimation(0, "LootFound", true);
			}
		}

		public void OnPress()
		{
			if (m_networkFailure)
			{
				if (!m_checkingNetwork)
				{
					if (m_noConnectionAnimation)
					{
						m_noConnectionAnimation.Play();
					}
					m_checkingNetwork = true;
					Singleton<NetworkManager>.Instance.CheckAccess(new NetworkManager.OnCheckResponseDelegate(OnNetworkCheck));
				}
				return;
			}
			if (DailyChallengeShown && WPFMonoBehaviour.levelManager == null)
			{
				m_dialog.Open();
			}
			else if (DailyChallengeShown && WPFMonoBehaviour.levelManager != null)
			{
				WPFMonoBehaviour.levelManager.InGameGUI.Hide();
				m_dialog.Open(delegate ()
				{
					if (WPFMonoBehaviour.levelManager)
					{
						WPFMonoBehaviour.levelManager.InGameGUI.Show();
					}
				});
			}
			else
			{
				ShowingCutscene = true;
				Singleton<Loader>.Instance.LoadLevel("DailyChallenge", GameManager.GameState.Cutscene, true, true);
			}
		}

		public void CreateNewChallenge()
		{
		}

		private IEnumerator LoadingIndicator()
		{
			TextMeshPro[] texts = m_loadingIndicator.GetComponentsInChildren<TextMeshPro>();
			m_loadingIndicator.gameObject.SetActive(true);
			float wait = LoadingDotSeconds;
			for (int i = 0; i < texts.Length; i++)
			{
				texts[i].text = string.Empty;
			}
			yield return new WaitForRealSeconds(wait);
			while (m_loading)
			{
				if (!m_loadingIndicator.gameObject.activeInHierarchy || !m_loading)
				{
					break;
				}
				for (int j = 0; j < texts.Length; j++)
				{
					texts[j].text = ".";
				}
				yield return new WaitForRealSeconds(wait);
				if (!m_loadingIndicator.gameObject.activeInHierarchy || !m_loading)
				{
					break;
				}
				for (int k = 0; k < texts.Length; k++)
				{
					texts[k].text = "..";
				}
				yield return new WaitForRealSeconds(wait);
				if (!m_loadingIndicator.gameObject.activeInHierarchy || !m_loading)
				{
					break;
				}
				for (int l = 0; l < texts.Length; l++)
				{
					texts[l].text = "...";
				}
				yield return new WaitForRealSeconds(wait);
			}
			m_loadingIndicator.gameObject.SetActive(false);
			yield break;
		}

		[FormerlySerializedAs("woodCrate")]
		[SerializeField]
		private GameObject m_woodCrate;

		[FormerlySerializedAs("woodCrateSilhouette")]
		[SerializeField]
		private GameObject m_woodCrateSilhouette;

		[FormerlySerializedAs("metalCrate")]
		[SerializeField]
		private GameObject m_metalCrate;

		[FormerlySerializedAs("metalCrateSilhouette")]
		[SerializeField]
		private GameObject m_metalCrateSilhouette;

		[FormerlySerializedAs("goldCrate")]
		[SerializeField]
		private GameObject m_goldCrate;

		[FormerlySerializedAs("goldCrateSilhouette")]
		[SerializeField]
		private GameObject m_goldCrateSilhouette;

		[FormerlySerializedAs("cardboardCrate")]
		[SerializeField]
		private GameObject m_cardboardCrate;

		[FormerlySerializedAs("cardboardCrateSilhouette")]
		[SerializeField]
		private GameObject m_cardboardCrateSilhouette;

		[FormerlySerializedAs("glassCrate")]
		[SerializeField]
		private GameObject m_glassCrate;

		[FormerlySerializedAs("glassCrateSilhouette")]
		[SerializeField]
		private GameObject m_glassCrateSilhouette;

		[FormerlySerializedAs("bronzeCrate")]
		[SerializeField]
		private GameObject m_bronzeCrate;

		[FormerlySerializedAs("bronzeCrateSilhouette")]
		[SerializeField]
		private GameObject m_bronzeCrateSilhouette;

		[FormerlySerializedAs("marbleCrate")]
		[SerializeField]
		private GameObject m_marbleCrate;

		[FormerlySerializedAs("marbleCrateSilhouette")]
		[SerializeField]
		private GameObject m_marbleCrateSilhouette;

		[FormerlySerializedAs("cratePositions")]
		[SerializeField]
		private GameObject[] m_cratePositions;

		[FormerlySerializedAs("anim")]
		[SerializeField]
		private SpineCompactPlayback m_spinePlayback;

		[FormerlySerializedAs("noConnection")]
		[SerializeField]
		private GameObject m_noConnection;

		[FormerlySerializedAs("loadingIndicator")]
		[SerializeField]
		private GameObject m_loadingIndicator;

		private GameObject m_lootCrates;

		private AnimationPlayback m_noConnectionAnimation;

		private DailyChallengeDialog m_dialog;

		private bool m_networkFailure;

		private bool m_checkingNetwork;

		private bool m_loading;
	}
}
