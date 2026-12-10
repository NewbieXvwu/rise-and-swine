using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using RiseAndSwine.Core;
using RiseAndSwine.Online;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Rewards
{
	public class DailyChallengeLoader : WPFMonoBehaviour
	{
		// Seconds between retries.
		private const float RetrySeconds = 5f;

		public bool ImageReady
		{
			get
			{
				return m_hasImage;
			}
		}

		private void Awake()
		{
			m_initialized = false;
			DailyChallengeLoader.s_instances.Add(m_challengeIndex, this);
			DailyChallengeLoader.s_dailyMaterials.Add(m_challengeIndex, m_dailyImage.GetComponent<Renderer>().material);
			SetState(DailyChallengeLoader.State.None);
		}

		private void OnEnable()
		{
			if (m_loading)
			{
				return;
			}
			if (!m_hasImage || m_state == DailyChallengeLoader.State.Error || m_state == DailyChallengeLoader.State.None)
			{
				SetDisabled();
				Singleton<NetworkManager>.Instance.CheckAccess(new NetworkManager.OnCheckResponseDelegate(OnNetworkCheck));
			}
			else if (m_state == DailyChallengeLoader.State.Ready)
			{
				SetState(m_state);
			}
		}

		private void OnNetworkCheck(bool hasInternet)
		{
			if (!hasInternet)
			{
				SetDisabled();
				return;
			}
			if (m_initialized)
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
			m_initialized = true;
			DailyChallenge dailyChallenge = Singleton<DailyChallenge>.Instance;
			dailyChallenge.OnDailyChallengeChanged += new Action(LoadImage);
			HatchManager.onLoginSuccess -= new Action(Initialize);
			LoadImage();
		}

		private void OnDestroy()
		{
			DailyChallengeLoader.s_instances.Remove(m_challengeIndex);
			DailyChallengeLoader.s_dailyMaterials.Remove(m_challengeIndex);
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
			m_adButton.SetActive(false);
			m_errorImage.SetActive(false);
			m_loadingImage.SetActive(false);
			m_collected.SetActive(false);
			m_dailyImage.SetActive(true);
			m_disabled.SetActive(true);
		}

		private void LoadImage()
		{
		}

		private void SetState(State state)
		{
			bool isCollected = Singleton<DailyChallenge>.Instance.HasChallenge && Singleton<DailyChallenge>.Instance.DailyChallengeCollected(m_challengeIndex);
			m_state = state;
			switch (state)
			{
				case DailyChallengeLoader.State.None:
					break;
				case DailyChallengeLoader.State.Loading:
					m_hasImage = false;
					m_disabled.SetActive(false);
					m_errorImage.SetActive(false);
					m_dailyImage.SetActive(false);
					m_collected.SetActive(false);
					m_loadingImage.SetActive(true);
					if (m_crateIcon != null)
					{
						m_crateIcon.SetActive(false);
					}
					if (OnImageLoading != null)
					{
						OnImageLoading();
					}
					break;
				case DailyChallengeLoader.State.Error:
					m_dailyImage.SetActive(false);
					m_loadingImage.SetActive(false);
					m_collected.SetActive(false);
					m_disabled.SetActive(true);
					m_hasImage = false;
					if (m_crateIcon != null)
					{
						m_crateIcon.SetActive(false);
					}
					break;
				case DailyChallengeLoader.State.Ready:
					m_adButton.SetActive(true);
					m_errorImage.SetActive(false);
					m_loadingImage.SetActive(false);
					m_disabled.SetActive(false);
					m_dailyImage.SetActive(true);
					m_collected.SetActive(isCollected);
					DailyChallengeLoader.s_dailyMaterials[m_challengeIndex].SetFloat("_Grayness", (!isCollected) ? 0f : 1f);
					UpdateLootCrateImage(isCollected);
					m_hasImage = true;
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
				m_dailyImage.SetActive(false);
				m_loadingImage.SetActive(false);
				m_collected.SetActive(false);
				m_errorImage.SetActive(false);
				m_hasImage = false;
				if (m_crateIcon != null)
				{
					m_crateIcon.SetActive(false);
				}
			}
			m_loading = (state == DailyChallengeLoader.State.Loading);
		}

		private void UpdateLootCrateImage(bool collected)
		{
			if (m_crateIcon != null)
			{
				Destroy(m_crateIcon);
			}
			if (collected)
			{
				return;
			}
			GameObject cratePrefab = WPFMonoBehaviour.gameData.m_lootCrates[(int)Singleton<DailyChallenge>.Instance.TodaysLootCrate(m_challengeIndex)];
			m_crateIcon = Instantiate<GameObject>(cratePrefab.transform.Find("Icon").gameObject);
			m_crateIcon.gameObject.layer = m_lootCratePosition.gameObject.layer;
			m_crateIcon.transform.parent = m_lootCratePosition;
			m_crateIcon.transform.localPosition = Vector3.zero;
			for (int i = 0; i < m_crateIcon.transform.childCount; i++)
			{
				m_crateIcon.transform.GetChild(i).gameObject.layer = m_lootCratePosition.gameObject.layer;
			}
			Renderer[] renderers = m_crateIcon.GetComponentsInChildren<Renderer>();
			for (int j = 0; j < renderers.Length; j++)
			{
				renderers[j].sortingLayerName = "Popup";
			}
		}

		private IEnumerator Retry()
		{
			yield return new WaitForRealSeconds(RetrySeconds);
			if (m_state == DailyChallengeLoader.State.TimeOut)
			{
				LoadImage();
			}
			yield break;
		}

		public Action OnImageReady { get; set; }

		public Action OnImageLoading { get; set; }

		[FormerlySerializedAs("errorImage")]
		[SerializeField]
		private GameObject m_errorImage;

		[FormerlySerializedAs("loadingImage")]
		[SerializeField]
		private GameObject m_loadingImage;

		[FormerlySerializedAs("dailyImage")]
		[SerializeField]
		private GameObject m_dailyImage;

		[FormerlySerializedAs("disabled")]
		[SerializeField]
		private GameObject m_disabled;

		[FormerlySerializedAs("lootCratePos")]
		[SerializeField]
		private Transform m_lootCratePosition;

		[FormerlySerializedAs("collected")]
		[SerializeField]
		private GameObject m_collected;

		[FormerlySerializedAs("adButton")]
		[SerializeField]
		private GameObject m_adButton;

		[FormerlySerializedAs("challengeIndex")]
		[SerializeField]
		private int m_challengeIndex;

		private bool m_loading;

		private bool m_hasImage;

		private bool m_initialized;

		private GameObject m_crateIcon;

		private State m_state;

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			DailyChallengeLoader.s_instances.Clear();
			DailyChallengeLoader.s_dailyMaterials.Clear();
		}

		private static Dictionary<int, DailyChallengeLoader> s_instances = new Dictionary<int, DailyChallengeLoader>();

		private static Dictionary<int, Material> s_dailyMaterials = new Dictionary<int, Material>();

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
