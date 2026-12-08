using System;
using System.Collections;
using TMPro;
using RiseAndSwine.Modding;
using UnityEngine;
using RiseAndSwine.Core;
using RiseAndSwine.Online;
using RiseAndSwine.Saves;
using RiseAndSwine.SpineBake;

namespace RiseAndSwine.Rewards
{
	public class DailyChallengeButton : WPFMonoBehaviour
	{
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
			lootCrates = new GameObject();
			lootCrates.transform.parent = transform;
			lootCrates.transform.localPosition = Vector3.zero;
			lootCrates.transform.localScale = Vector3.one;
			noConnAnim = noConnection.GetComponent<AnimationPlayback>();
			if (!noConnAnim)
			{
				Debug.LogError("DailyChallengeButton has no AnimationPlayback on NoConnection.", this);
			}
			noConnection.SetActive(false);
			networkFailure = true;
		}

		private void Start()
		{
			dialog = DailyChallengeDialog.Create();
			dialog.transform.position = WPFMonoBehaviour.hudCamera.transform.position + new Vector3(0f, 0f, 10f);
			dialog.Close();
			if (ShowingCutscene)
			{
				dialog.Open();
				ShowingCutscene = false;
				DailyChallengeShown = true;
			}
			anim.State.SetAnimation(0, "Search", true);
			StartCoroutine(LoadingIndicator());
			loading = true;
			checkingNetwork = true;
			Singleton<NetworkManager>.Instance.CheckAccess(new NetworkManager.OnCheckResponseDelegate(OnNetworkCheck));
		}

		private void OnEnable()
		{
			if (!checkingNetwork && !networkFailure)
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
				checkingNetwork = true;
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
			networkFailure = failure;
			checkingNetwork = false;
			loading = false;
			loadingIndicator.SetActive(false);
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
			for (int i = 0; i < lootCrates.transform.childCount; i++)
			{
				Destroy(lootCrates.transform.GetChild(i).gameObject);
			}
			noConnection.SetActive(networkFailure);
			if (networkFailure)
			{
				return;
			}
			int uncollectedCount = 0;
			for (int j = 0; j < cratePositions.Length; j++)
			{
				GameObject silhouette;
				GameObject crate;
				switch (Singleton<DailyChallenge>.Instance.TodaysLootCrate(j))
				{
					case LootCrateType.Wood:
						silhouette = Instantiate<GameObject>(woodCrateSilhouette);
						crate = ((!Singleton<DailyChallenge>.Instance.Challenges[j].collected && !networkFailure) ? Instantiate<GameObject>(woodCrate) : null);
						break;
					case LootCrateType.Metal:
						silhouette = Instantiate<GameObject>(metalCrateSilhouette);
						crate = ((!Singleton<DailyChallenge>.Instance.Challenges[j].collected && !networkFailure) ? Instantiate<GameObject>(metalCrate) : null);
						break;
					case LootCrateType.Gold:
						silhouette = Instantiate<GameObject>(goldCrateSilhouette);
						crate = ((!Singleton<DailyChallenge>.Instance.Challenges[j].collected && !networkFailure) ? Instantiate<GameObject>(goldCrate) : null);
						break;
					case LootCrateType.Cardboard:
						silhouette = Instantiate<GameObject>(cardboardCrateSilhouette);
						crate = ((!Singleton<DailyChallenge>.Instance.Challenges[j].collected && !networkFailure) ? Instantiate<GameObject>(cardboardCrate) : null);
						break;
					case LootCrateType.Glass:
						silhouette = Instantiate<GameObject>(glassCrateSilhouette);
						crate = ((!Singleton<DailyChallenge>.Instance.Challenges[j].collected && !networkFailure) ? Instantiate<GameObject>(glassCrate) : null);
						break;
					case LootCrateType.Bronze:
						silhouette = Instantiate<GameObject>(bronzeCrateSilhouette);
						crate = ((!Singleton<DailyChallenge>.Instance.Challenges[j].collected && !networkFailure) ? Instantiate<GameObject>(bronzeCrate) : null);
						break;
					case LootCrateType.Marble:
						silhouette = Instantiate<GameObject>(marbleCrateSilhouette);
						crate = ((!Singleton<DailyChallenge>.Instance.Challenges[j].collected && !networkFailure) ? Instantiate<GameObject>(marbleCrate) : null);
						break;
					default:
						silhouette = Instantiate<GameObject>(woodCrateSilhouette);
						crate = null;
						break;
				}
				silhouette.transform.parent = lootCrates.transform;
				silhouette.transform.position = cratePositions[j].transform.position;
				silhouette.transform.localScale = Vector3.one;
				silhouette.transform.localRotation = Quaternion.identity;
				silhouette.layer = base.gameObject.layer;
				if (crate != null)
				{
					crate.transform.parent = lootCrates.transform;
					crate.transform.localPosition = silhouette.transform.localPosition + new Vector3(0f, 0f, -0.1f);
					crate.transform.localScale = Vector3.one;
					crate.transform.localRotation = Quaternion.identity;
					crate.layer = base.gameObject.layer;
				}
				uncollectedCount += ((!Singleton<DailyChallenge>.Instance.Challenges[j].collected) ? 1 : 0);
			}
			if (uncollectedCount > 0)
			{
				anim.State.SetAnimation(0, "LootFound", true);
			}
		}

		public void OnPress()
		{
			if (networkFailure)
			{
				if (!checkingNetwork)
				{
					if (noConnAnim)
					{
						noConnAnim.Play();
					}
					checkingNetwork = true;
					Singleton<NetworkManager>.Instance.CheckAccess(new NetworkManager.OnCheckResponseDelegate(OnNetworkCheck));
				}
				return;
			}
			if (DailyChallengeShown && WPFMonoBehaviour.levelManager == null)
			{
				dialog.Open();
			}
			else if (DailyChallengeShown && WPFMonoBehaviour.levelManager != null)
			{
				WPFMonoBehaviour.levelManager.InGameGUI.Hide();
				dialog.Open(delegate ()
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
			TextMeshPro[] texts = loadingIndicator.GetComponentsInChildren<TextMeshPro>();
			loadingIndicator.gameObject.SetActive(true);
			float wait = 0.6f;
			for (int i = 0; i < texts.Length; i++)
			{
				texts[i].text = string.Empty;
			}
			yield return new WaitForRealSeconds(wait);
			while (loading)
			{
				if (!loadingIndicator.gameObject.activeInHierarchy || !loading)
				{
					break;
				}
				for (int j = 0; j < texts.Length; j++)
				{
					texts[j].text = ".";
				}
				yield return new WaitForRealSeconds(wait);
				if (!loadingIndicator.gameObject.activeInHierarchy || !loading)
				{
					break;
				}
				for (int k = 0; k < texts.Length; k++)
				{
					texts[k].text = "..";
				}
				yield return new WaitForRealSeconds(wait);
				if (!loadingIndicator.gameObject.activeInHierarchy || !loading)
				{
					break;
				}
				for (int l = 0; l < texts.Length; l++)
				{
					texts[l].text = "...";
				}
				yield return new WaitForRealSeconds(wait);
			}
			loadingIndicator.gameObject.SetActive(false);
			yield break;
		}

		[SerializeField]
		private GameObject woodCrate;

		[SerializeField]
		private GameObject woodCrateSilhouette;

		[SerializeField]
		private GameObject metalCrate;

		[SerializeField]
		private GameObject metalCrateSilhouette;

		[SerializeField]
		private GameObject goldCrate;

		[SerializeField]
		private GameObject goldCrateSilhouette;

		[SerializeField]
		private GameObject cardboardCrate;

		[SerializeField]
		private GameObject cardboardCrateSilhouette;

		[SerializeField]
		private GameObject glassCrate;

		[SerializeField]
		private GameObject glassCrateSilhouette;

		[SerializeField]
		private GameObject bronzeCrate;

		[SerializeField]
		private GameObject bronzeCrateSilhouette;

		[SerializeField]
		private GameObject marbleCrate;

		[SerializeField]
		private GameObject marbleCrateSilhouette;

		[SerializeField]
		private GameObject[] cratePositions;

		[SerializeField]
		private SpineCompactPlayback anim;

		[SerializeField]
		private GameObject noConnection;

		[SerializeField]
		private GameObject loadingIndicator;

		private GameObject lootCrates;

		private AnimationPlayback noConnAnim;

		private DailyChallengeDialog dialog;

		private bool networkFailure;

		private bool checkingNetwork;

		private bool loading;
	}
}
