using System;
using System.Collections;
using Spine.Unity;
using UnityEngine;

public class DailyChallengeButton : WPFMonoBehaviour
{
	private bool DailyChallengeShown
	{
		get
		{
			return GameProgress.GetBool("DailyChallengeShown", false, GameProgress.Location.Local, null);
		}
		set
		{
			GameProgress.SetBool("DailyChallengeShown", value, GameProgress.Location.Local);
		}
	}

	private bool ShowingCutscene
	{
		get
		{
			return GameProgress.GetBool("DailyChallengeCutscene", false, GameProgress.Location.Local, null);
		}
		set
		{
			GameProgress.SetBool("DailyChallengeCutscene", value, GameProgress.Location.Local);
		}
	}

	private void Awake()
	{
		if (!DailyChallengeShown && WPFMonoBehaviour.levelManager != null)
		{
			UnityEngine.Object.Destroy(base.gameObject);
			return;
		}
		lootCrates = new GameObject();
		lootCrates.transform.parent = base.transform;
		lootCrates.transform.localPosition = Vector3.zero;
		lootCrates.transform.localScale = Vector3.one;
		noConnAnim = noConnection.GetComponent<Animation>();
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
		anim.state.SetAnimation(0, "Search", true);
		base.StartCoroutine(LoadingIndicator());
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
			DailyChallenge instance = Singleton<DailyChallenge>.Instance;
			instance.OnInitialize = (Action)Delegate.Combine(instance.OnInitialize, new Action(OnDailyChallengeInitialized));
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
			DailyChallenge instance = Singleton<DailyChallenge>.Instance;
			instance.OnDailyChallengeChanged = (Action)Delegate.Remove(instance.OnDailyChallengeChanged, new Action(UpdateLootCrates));
			DailyChallenge instance2 = Singleton<DailyChallenge>.Instance;
			instance2.OnInitialize = (Action)Delegate.Remove(instance2.OnInitialize, new Action(OnDailyChallengeInitialized));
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
		DailyChallenge instance = Singleton<DailyChallenge>.Instance;
		instance.OnDailyChallengeChanged = (Action)Delegate.Combine(instance.OnDailyChallengeChanged, new Action(UpdateLootCrates));
	}

	private void UpdateLootCrates()
	{
		for (int i = 0; i < lootCrates.transform.childCount; i++)
		{
			UnityEngine.Object.Destroy(lootCrates.transform.GetChild(i).gameObject);
		}
		noConnection.SetActive(networkFailure);
		if (networkFailure)
		{
			return;
		}
		int num = 0;
		for (int j = 0; j < cratePositions.Length; j++)
		{
			GameObject gameObject;
			GameObject gameObject2;
			switch (Singleton<DailyChallenge>.Instance.TodaysLootCrate(j))
			{
				case LootCrateType.Wood:
					gameObject = UnityEngine.Object.Instantiate<GameObject>(woodCrateSilhouette);
					gameObject2 = ((!Singleton<DailyChallenge>.Instance.Challenges[j].collected && !networkFailure) ? UnityEngine.Object.Instantiate<GameObject>(woodCrate) : null);
					break;
				case LootCrateType.Metal:
					gameObject = UnityEngine.Object.Instantiate<GameObject>(metalCrateSilhouette);
					gameObject2 = ((!Singleton<DailyChallenge>.Instance.Challenges[j].collected && !networkFailure) ? UnityEngine.Object.Instantiate<GameObject>(metalCrate) : null);
					break;
				case LootCrateType.Gold:
					gameObject = UnityEngine.Object.Instantiate<GameObject>(goldCrateSilhouette);
					gameObject2 = ((!Singleton<DailyChallenge>.Instance.Challenges[j].collected && !networkFailure) ? UnityEngine.Object.Instantiate<GameObject>(goldCrate) : null);
					break;
				case LootCrateType.Cardboard:
					gameObject = UnityEngine.Object.Instantiate<GameObject>(cardboardCrateSilhouette);
					gameObject2 = ((!Singleton<DailyChallenge>.Instance.Challenges[j].collected && !networkFailure) ? UnityEngine.Object.Instantiate<GameObject>(cardboardCrate) : null);
					break;
				case LootCrateType.Glass:
					gameObject = UnityEngine.Object.Instantiate<GameObject>(glassCrateSilhouette);
					gameObject2 = ((!Singleton<DailyChallenge>.Instance.Challenges[j].collected && !networkFailure) ? UnityEngine.Object.Instantiate<GameObject>(glassCrate) : null);
					break;
				case LootCrateType.Bronze:
					gameObject = UnityEngine.Object.Instantiate<GameObject>(bronzeCrateSilhouette);
					gameObject2 = ((!Singleton<DailyChallenge>.Instance.Challenges[j].collected && !networkFailure) ? UnityEngine.Object.Instantiate<GameObject>(bronzeCrate) : null);
					break;
				case LootCrateType.Marble:
					gameObject = UnityEngine.Object.Instantiate<GameObject>(marbleCrateSilhouette);
					gameObject2 = ((!Singleton<DailyChallenge>.Instance.Challenges[j].collected && !networkFailure) ? UnityEngine.Object.Instantiate<GameObject>(marbleCrate) : null);
					break;
				default:
					gameObject = UnityEngine.Object.Instantiate<GameObject>(woodCrateSilhouette);
					gameObject2 = null;
					break;
			}
			gameObject.transform.parent = lootCrates.transform;
			gameObject.transform.position = cratePositions[j].transform.position;
			gameObject.transform.localScale = Vector3.one;
			gameObject.transform.localRotation = Quaternion.identity;
			gameObject.layer = base.gameObject.layer;
			if (gameObject2 != null)
			{
				gameObject2.transform.parent = lootCrates.transform;
				gameObject2.transform.localPosition = gameObject.transform.localPosition + new Vector3(0f, 0f, -0.1f);
				gameObject2.transform.localScale = Vector3.one;
				gameObject2.transform.localRotation = Quaternion.identity;
				gameObject2.layer = base.gameObject.layer;
			}
			num += ((!Singleton<DailyChallenge>.Instance.Challenges[j].collected) ? 1 : 0);
		}
		if (num > 0)
		{
			anim.state.SetAnimation(0, "LootFound", true);
		}
	}

	public void OnPress()
	{
		if (networkFailure)
		{
			if (!checkingNetwork)
			{
				noConnAnim.Play();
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
		TextMesh[] texts = loadingIndicator.GetComponentsInChildren<TextMesh>();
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

	private const string SEARCH_ANIM = "Search";

	private const string LOOT_FOUND_ANIM = "LootFound";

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
	private SkeletonAnimation anim;

	[SerializeField]
	private GameObject noConnection;

	[SerializeField]
	private GameObject loadingIndicator;

	private GameObject lootCrates;

	private Animation noConnAnim;

	private DailyChallengeDialog dialog;

	private bool networkFailure;

	private bool checkingNetwork;

	private bool loading;
}
