using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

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
			DailyChallenge instance = Singleton<DailyChallenge>.Instance;
			instance.OnInitialize = (Action)Delegate.Combine(instance.OnInitialize, new Action(Initialize));
		}
	}

	private void Initialize()
	{
		if (!HatchManager.IsLoggedIn)
		{
			HatchManager.onLoginSuccess = (Action)Delegate.Combine(HatchManager.onLoginSuccess, new Action(Initialize));
			return;
		}
		initialized = true;
		DailyChallenge instance = Singleton<DailyChallenge>.Instance;
		instance.OnDailyChallengeChanged = (Action)Delegate.Combine(instance.OnDailyChallengeChanged, new Action(LoadImage));
		HatchManager.onLoginSuccess = (Action)Delegate.Remove(HatchManager.onLoginSuccess, new Action(Initialize));
		LoadImage();
	}

	private void OnDestroy()
	{
		DailyChallengeLoader.instances.Remove(challengeIndex);
		DailyChallengeLoader.dailyMaterials.Remove(challengeIndex);
		if (Singleton<DailyChallenge>.IsInstantiated())
		{
			DailyChallenge instance = Singleton<DailyChallenge>.Instance;
			instance.OnInitialize = (Action)Delegate.Remove(instance.OnInitialize, new Action(Initialize));
			DailyChallenge instance2 = Singleton<DailyChallenge>.Instance;
			instance2.OnDailyChallengeChanged = (Action)Delegate.Remove(instance2.OnDailyChallengeChanged, new Action(LoadImage));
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
		bool flag = Singleton<DailyChallenge>.Instance.HasChallenge && Singleton<DailyChallenge>.Instance.DailyChallengeCollected(challengeIndex);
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
				goto IL_242;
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
				goto IL_242;
			case DailyChallengeLoader.State.Ready:
				adButton.SetActive(true);
				errorImage.SetActive(false);
				loadingImage.SetActive(false);
				disabled.SetActive(false);
				dailyImage.SetActive(true);
				collected.SetActive(flag);
				DailyChallengeLoader.dailyMaterials[challengeIndex].SetFloat("_Grayness", (!flag) ? 0f : 1f);
				UpdateLootCrateImage(flag);
				hasImage = true;
				if (OnImageReady != null)
				{
					OnImageReady();
				}
				OnImageReady = null;
				goto IL_242;
			case DailyChallengeLoader.State.TimeOut:
				if (base.gameObject.activeInHierarchy)
				{
					base.StartCoroutine(Retry());
				}
				break;
			default:
				goto IL_242;
		}
		dailyImage.SetActive(false);
		loadingImage.SetActive(false);
		collected.SetActive(false);
		errorImage.SetActive(false);
		hasImage = false;
		if (crateIcon != null)
		{
			crateIcon.SetActive(false);
		}
	IL_242:
		loading = (state == DailyChallengeLoader.State.Loading);
	}

	private void UpdateLootCrateImage(bool collected)
	{
		if (crateIcon != null)
		{
			UnityEngine.Object.Destroy(crateIcon);
		}
		if (collected)
		{
			return;
		}
		GameObject gameObject = WPFMonoBehaviour.gameData.m_lootCrates[(int)Singleton<DailyChallenge>.Instance.TodaysLootCrate(challengeIndex)];
		crateIcon = UnityEngine.Object.Instantiate<GameObject>(gameObject.transform.Find("Icon").gameObject);
		crateIcon.gameObject.layer = lootCratePos.gameObject.layer;
		crateIcon.transform.parent = lootCratePos;
		crateIcon.transform.localPosition = Vector3.zero;
		for (int i = 0; i < crateIcon.transform.childCount; i++)
		{
			crateIcon.transform.GetChild(i).gameObject.layer = lootCratePos.gameObject.layer;
		}
		Renderer[] componentsInChildren = crateIcon.GetComponentsInChildren<Renderer>();
		for (int j = 0; j < componentsInChildren.Length; j++)
		{
			componentsInChildren[j].sortingLayerName = "Popup";
		}
	}

	private IEnumerator TimeoutCheck()
	{
		yield return new WaitForRealSeconds(15f);
		if (state == DailyChallengeLoader.State.Loading)
		{
			SetState(DailyChallengeLoader.State.TimeOut);
		}
		yield break;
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

	private const float TIMEOUT_LIMIT = 15f;

	private const float RETRY_TIME = 5f;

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

	private string currentKey;

	private GameObject crateIcon;

	private State state;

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
