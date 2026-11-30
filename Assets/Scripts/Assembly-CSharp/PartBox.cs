using UnityEngine;

public class PartBox : OneTimeCollectable, IDataLoadedReceiver
{
	public static event Collected onCollected;

	public event Collect onCollect;

	public string TutorialShownKey
	{
		get
		{
			return "IsPartTutorialShown_" + partType.ToString();
		}
	}

	public void OnDataLoaded()
	{
		foreach (GameObject gameObject in WPFMonoBehaviour.gameData.m_parts)
		{
			BasePart component = gameObject.GetComponent<BasePart>();
			if (component.m_partType == partType)
			{
				if (partSpriteParent == null)
				{
					partSpriteParent = new GameObject(string.Format("PartVisualisation_{0}", partType));
				}
				GameObject gameObject2 = UnityEngine.Object.Instantiate<GameObject>(component.m_constructionIconSprite.gameObject);
				gameObject2.layer = base.gameObject.layer;
				partSprite = gameObject2.transform;
				partSprite.name = "PartVisualisation";
				partSprite.parent = partSpriteParent.transform;
				partSprite.localPosition = Vector3.zero;
				partSprite.localRotation = Quaternion.identity;
				partSprite.GetComponent<Renderer>().enabled = false;
				if (collectAnimation != null)
				{
					Animation animation = partSprite.gameObject.AddComponent<Animation>();
					animation.playAutomatically = false;
					animation.AddClip(collectAnimation, collectAnimation.name);
				}
			}
		}
		if (GameProgress.HasKey(string.Format("{0}_star_{1}", Singleton<GameManager>.Instance.CurrentSceneName, base.NameKey), GameProgress.Location.Local, null) && !GameProgress.HasKey(string.Format("{0}_part_{1}", Singleton<GameManager>.Instance.CurrentSceneName, base.NameKey), GameProgress.Location.Local, null))
		{
			GameProgress.AddPartBox(Singleton<GameManager>.Instance.CurrentSceneName, base.NameKey);
			GameProgress.AddSandboxParts(Singleton<GameManager>.Instance.CurrentSceneName, partType, count, true);
		}
	}

	public override bool IsDisabled()
	{
		return false;
	}

	protected override string GetNameKey()
	{
		string result = string.Empty;
		if (base.transform.parent != null && base.transform.parent.name.Contains("FloatingPartBox"))
		{
			result = base.transform.parent.name;
		}
		else if (base.transform.parent != null && base.transform.parent.name == "PartBoxes")
		{
			result = base.name;
		}
		else
		{
			DisableGoal(true);
		}
		return result;
	}

	public override void OnCollected()
	{
		int sandboxStarCollectCount = GameProgress.GetSandboxStarCollectCount(Singleton<GameManager>.Instance.CurrentSceneName, base.NameKey);
		if (sandboxStarCollectCount <= 1)
		{
			int num = Singleton<GameConfigurationManager>.Instance.GetValue<int>("star_box_snout_value", "amount");
			if (num > 0 && !Singleton<BuildCustomizationLoader>.Instance.IsOdyssey)
			{
				GameProgress.AddSandboxStar(Singleton<GameManager>.Instance.CurrentSceneName, base.NameKey, true);
				num = ((!Singleton<DoubleRewardManager>.Instance.HasDoubleReward) ? num : (num * 2));
				GameProgress.AddSnoutCoins(num);
				Singleton<PlayerProgress>.Instance.AddExperience(PlayerProgress.ExperienceType.PartBoxCollectedSandbox);
				base.ShowXPParticles();
				for (int i = 0; i < num; i++)
				{
					SnoutCoinSingle.Spawn(base.transform.position - Vector3.forward, 1f * (float)i);
				}
			}
			else if (sandboxStarCollectCount < 1)
			{
				GameProgress.AddSandboxStar(Singleton<GameManager>.Instance.CurrentSceneName, base.NameKey, false);
			}
		}
		if (!isGhost)
		{
			GameProgress.AddPartBox(Singleton<GameManager>.Instance.CurrentSceneName, base.NameKey);
			GameProgress.AddSandboxParts(Singleton<GameManager>.Instance.CurrentSceneName, partType, count, true);
			if (partSprite != null)
			{
				partSpriteParent.transform.position = base.transform.position - Vector3.forward * 2f;
				partSprite.GetComponent<Renderer>().enabled = true;
				if (partSprite.GetComponent<Animation>() != null && collectAnimation != null)
				{
					partSprite.GetComponent<Animation>().Play(collectAnimation.name);
				}
			}
			if (tutoPage != null)
			{
				if (GameProgress.GetBool(TutorialShownKey, false, GameProgress.Location.Local, null))
				{
					showTutorial = false;
				}
				else
				{
					showTutorial = true;
				}
			}
		}
		if (PartBox.onCollected != null)
		{
			PartBox.onCollected();
		}
		if (onCollect != null)
		{
			onCollect(this);
		}
	}

	protected override void OnUIEvent(UIEvent data)
	{
		base.OnUIEvent(data);
		if (showTutorial && data.type == UIEvent.Type.Building)
		{
			WPFMonoBehaviour.levelManager.m_levelCompleteTutorialBookPagePrefab = tutoPage;
			EventManager.Send(new UIEvent(UIEvent.Type.OpenTutorial));
			GameProgress.SetBool(TutorialShownKey, true, GameProgress.Location.Local);
			showTutorial = false;
		}
	}

	public BasePart.PartType partType;

	public int count;

	public GameObject tutoPage;

	public AnimationClip collectAnimation;

	private Transform partSprite;

	private GameObject partSpriteParent;

	private bool showTutorial;

	public delegate void Collected();

	public new delegate void Collect(PartBox sender);
}
