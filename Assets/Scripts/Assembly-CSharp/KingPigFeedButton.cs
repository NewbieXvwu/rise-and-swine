using UnityEngine;

public class KingPigFeedButton : Button
{
	public static int LastDessertCount
	{
		get
		{
			return GameProgress.GetInt("LastDessertCount", 0, GameProgress.Location.Local, null);
		}
		set
		{
			GameProgress.SetInt("LastDessertCount", value, GameProgress.Location.Local);
		}
	}

	protected override void ButtonAwake()
	{
		CheckWiggle();
		EventManager.Connect(new EventManager.OnEvent<UIEvent>(OnUIEvent));
	}

	private void OnDestroy()
	{
		EventManager.Disconnect(new EventManager.OnEvent<UIEvent>(OnUIEvent));
	}

	private void CheckWiggle()
	{
		bool @bool = GameProgress.GetBool("ChiefPigExploded", false, GameProgress.Location.Local, null);
		bool bool2 = GameProgress.GetBool("Kingpig_Visited", false, GameProgress.Location.Local, null);
		if (!Singleton<BuildCustomizationLoader>.Instance.IsChina)
		{
			base.gameObject.SetActive(@bool);
		}
		if (!bool2 || (HasDesserts() && KingPigFeedButton.LastDessertCount != KingPigFeedButton.CurrentDessertCount()))
		{
			Wiggle();
		}
	}

	private bool HasDesserts()
	{
		for (int i = 0; i < WPFMonoBehaviour.gameData.m_desserts.Count; i++)
		{
			if (GameProgress.DessertCount(WPFMonoBehaviour.gameData.m_desserts[i].name) > 0)
			{
				return true;
			}
		}
		return false;
	}

	public static int CurrentDessertCount()
	{
		int num = 0;
		for (int i = 0; i < WPFMonoBehaviour.gameData.m_desserts.Count; i++)
		{
			num += GameProgress.DessertCount(WPFMonoBehaviour.gameData.m_desserts[i].name);
		}
		return num;
	}

	private void Wiggle()
	{
		if (newTag != null && !wiggling)
		{
			GameObject gameObject = UnityEngine.Object.Instantiate<GameObject>(newTag);
			gameObject.transform.parent = base.transform;
			gameObject.transform.localPosition = new Vector3(1.1f, 1.1f, -1f);
			wiggling = true;
		}
	}

	protected override void OnActivate()
	{
		GameProgress.SetBool("Kingpig_Visited", true, GameProgress.Location.Local);
		Singleton<GameManager>.Instance.LoadKingPigFeed(false);
	}

	private void OnUIEvent(UIEvent data)
	{
		if (data.type == UIEvent.Type.ClosedLootWheel)
		{
			CheckWiggle();
		}
	}

	[SerializeField]
	private GameObject newTag;

	private bool wiggling;
}
