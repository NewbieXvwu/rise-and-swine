using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using RiseAndSwine.Core;
using RiseAndSwine.Online;
using UnityEngine;

namespace RiseAndSwine.Rewards
{
	public class DailyChallengeLoader : WPFMonoBehaviour
	{
		public bool ImageReady
		{
			get
			{
				return hasImage;
			}
		}

		private void Awake()
		{
			initialized = false;
			DailyChallengeLoader.instances.Add(challengeIndex, this);
			DailyChallengeLoader.dailyMaterials.Add(challengeIndex, dailyImage.GetComponent<Renderer>().material);
			SetState(DailyChallengeLoader.State.None);
		}

		private void OnEnable()
		{
			if (loading)
			{
				return;
			}
			if (!hasImage || state == DailyChallengeLoader.State.Error || state == DailyChallengeLoader.State.None)
			{
				SetDisabled();
				Singleton<NetworkManager>.Instance.CheckAccess(new NetworkManager.OnCheckResponseDelegate(OnNetworkCheck));
			}
			else if (state == DailyChallengeLoader.State.Ready)
			{
				SetState(state);
			}
		}

		private void OnNetworkCheck(bool hasInternet)
		{
			if (!hasInternet)
			{
				SetDisabled();
				return;
			}
			if (initialized)
			{
				LoadImage();
			}
			else if (Singleton<DailyChallenge>.Instance.Initialized)
			{
				Initialize();
			}
			else
			{
				SetDisabled();
				DailyChallenge dailyChallenge = Singleton<DailyChallenge>.Instance;
				dailyChallenge.OnInitialize += new Action(Initialize);
			}
		}

		private void Initialize()
		{
			if (!HatchManager.IsLoggedIn)
			{
				HatchManager.onLoginSuccess += new Action(Initialize);
				return;
			}
			initialized = true;
			DailyChallenge dailyChallenge = Singleton<DailyChallenge>.Instance;
			dailyChallenge.OnDailyChallengeChanged += new Action(LoadImage);
			HatchManager.onLoginSuccess -= new Action(Initialize);
			LoadImage();
		}

		private void OnDestroy()
		{
			DailyChallengeLoader.instances.Remove(challengeIndex);
			DailyChallengeLoader.dailyMaterials.Remove(challengeIndex);
			if (Singleton<DailyChallenge>.IsInstantiated())
			{
				DailyChallenge dailyChallenge = Singleton<DailyChallenge>.Instance;
				dailyChallenge.OnInitialize -= new Action(Initialize);
				DailyChallenge dailyChallengeEvents = Singleton<DailyChallenge>.Instance;
				dailyChallengeEvents.OnDailyChallengeChanged -= new Action(LoadImage);
			}
			if (Singleton<NetworkManager>.IsInstantiated())
			{
				Singleton<NetworkManager>.Instance.UnsubscribeFromResponse(new NetworkManager.OnCheckResponseDelegate(OnNetworkCheck));
			}
		}

		private void SetDisabled()
		{
			adButton.SetActive(false);
			errorImage.SetActive(false);
			loadingImage.SetActive(false);
			collected.SetActive(false);
			dailyImage.SetActive(true);
			disabled.SetActive(true);
		}

		private void LoadImage()
		{
		}

		private void SetState(State state)
		{
			bool isCollected = Singleton<DailyChallenge>.Instance.HasChallenge && Singleton<DailyChallenge>.Instance.DailyChallengeCollected(challengeIndex);
			this.state = state;
			switch (state)
			{
				case DailyChallengeLoader.State.None:
					break;
				case DailyChallengeLoader.State.Loading:
					hasImage = false;
					disabled.SetActive(false);
					errorImage.SetActive(false);
					dailyImage.SetActive(false);
					collected.SetActive(false);
					loadingImage.SetActive(true);
					if (crateIcon != null)
					{
						crateIcon.SetActive(false);
					}
					if (OnImageLoading != null)
					{
						OnImageLoading();
					}
					break;
				case DailyChallengeLoader.State.Error:
					dailyImage.SetActive(false);
					loadingImage.SetActive(false);
					collected.SetActive(false);
					disabled.SetActive(true);
					hasImage = false;
					if (crateIcon != null)
					{
						crateIcon.SetActive(false);
					}
					break;
				case DailyChallengeLoader.State.Ready:
					adButton.SetActive(true);
					errorImage.SetActive(false);
					loadingImage.SetActive(false);
					disabled.SetActive(false);
					dailyImage.SetActive(true);
					collected.SetActive(isCollected);
					DailyChallengeLoader.dailyMaterials[challengeIndex].SetFloat("_Grayness", (!isCollected) ? 0f : 1f);
					UpdateLootCrateImage(isCollected);
					hasImage = true;
					if (OnImageReady != null)
					{
						OnImageReady();
					}
					OnImageReady = null;
					break;
				case DailyChallengeLoader.State.TimeOut:
					if (gameObject.activeInHierarchy)
					{
						StartCoroutine(Retry());
					}
					break;
			}
			// None and TimeOut show no image; TimeOut has already started its retry.
			if (state == DailyChallengeLoader.State.None || state == DailyChallengeLoader.State.TimeOut)
			{
				dailyImage.SetActive(false);
				loadingImage.SetActive(false);
				collected.SetActive(false);
				errorImage.SetActive(false);
				hasImage = false;
				if (crateIcon != null)
				{
					crateIcon.SetActive(false);
				}
			}
			loading = (state == DailyChallengeLoader.State.Loading);
		}

		private void UpdateLootCrateImage(bool collected)
		{
			if (crateIcon != null)
			{
				Destroy(crateIcon);
			}
			if (collected)
			{
				return;
			}
			GameObject cratePrefab = WPFMonoBehaviour.gameData.m_lootCrates[(int)Singleton<DailyChallenge>.Instance.TodaysLootCrate(challengeIndex)];
			crateIcon = Instantiate<GameObject>(cratePrefab.transform.Find("Icon").gameObject);
			crateIcon.gameObject.layer = lootCratePos.gameObject.layer;
			crateIcon.transform.parent = lootCratePos;
			crateIcon.transform.localPosition = Vector3.zero;
			for (int i = 0; i < crateIcon.transform.childCount; i++)
			{
				crateIcon.transform.GetChild(i).gameObject.layer = lootCratePos.gameObject.layer;
			}
			Renderer[] renderers = crateIcon.GetComponentsInChildren<Renderer>();
			for (int j = 0; j < renderers.Length; j++)
			{
				renderers[j].sortingLayerName = "Popup";
			}
		}

		private IEnumerator Retry()
		{
			yield return new WaitForRealSeconds(5f);
			if (state == DailyChallengeLoader.State.TimeOut)
			{
				LoadImage();
			}
			yield break;
		}

		public Action OnImageReady;

		public Action OnImageLoading;

		[SerializeField]
		private GameObject errorImage;

		[SerializeField]
		private GameObject loadingImage;

		[SerializeField]
		private GameObject dailyImage;

		[SerializeField]
		private GameObject disabled;

		[SerializeField]
		private Transform lootCratePos;

		[SerializeField]
		private GameObject collected;

		[SerializeField]
		private GameObject adButton;

		[SerializeField]
		private int challengeIndex;

		private bool loading;

		private bool hasImage;

		private bool initialized;

		private GameObject crateIcon;

		private State state;

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			DailyChallengeLoader.instances.Clear();
			DailyChallengeLoader.dailyMaterials.Clear();
		}

		private static Dictionary<int, DailyChallengeLoader> instances = new Dictionary<int, DailyChallengeLoader>();

		private static Dictionary<int, Material> dailyMaterials = new Dictionary<int, Material>();

		private enum State
		{
			None,
			Loading,
			Error,
			Ready,
			TimeOut
		}
	}
}
