using System.Collections;
using Spine.Unity;
using UnityEngine;
using UnityEngine.Serialization;

public class DoubleRewardButton : WPFMonoBehaviour
{
	public LevelComplete LevelComplete
	{
		get
		{
			return this.levelComplete;
		}
		set
		{
			this.levelComplete = value;
		}
	}

	private void Awake()
	{
		this.enabledIcon = base.transform.Find("Button/EnabledIcon").gameObject;
		this.disabledIcon = base.transform.Find("Button/DisabledIcon").gameObject;
		this.texts = base.transform.Find("Button/Texts").gameObject;
		this.button = base.transform.Find("Button/Button").gameObject;
		this.snoutCoins = base.transform.Find("Button/SnoutCoins").gameObject;
		this.colliders = base.GetComponentsInChildren<Collider>();
		this.SetRewardText(this.snoutCoins.transform);
		this.Disable();
	}

	private void Start()
	{
		this.Localize(this.texts.transform);
	}

	private void Localize(Transform texts)
	{
		if (texts == null)
		{
			return;
		}
		TextMesh[] componentsInChildren = texts.GetComponentsInChildren<TextMesh>();
		for (int i = 0; i < componentsInChildren.Length; i++)
		{
			TextMeshLocale component = componentsInChildren[i].GetComponent<TextMeshLocale>();
			if (!(component == null))
			{
				component.RefreshTranslation(componentsInChildren[i].text);
				component.enabled = false;
				componentsInChildren[i].text = string.Format(componentsInChildren[i].text, Singleton<DoubleRewardManager>.Instance.FormattedRewardTime);
				this.Wrap(componentsInChildren[i]);
			}
		}
	}

	private void SetRewardText(Transform texts)
	{
		TextMesh[] componentsInChildren = texts.GetComponentsInChildren<TextMesh>();
		string text = string.Format("+{0}", Singleton<DoubleRewardManager>.Instance.RewardCoins);
		for (int i = 0; i < componentsInChildren.Length; i++)
		{
			componentsInChildren[i].text = text;
		}
	}

	private void Wrap(TextMesh target)
	{
		if (TextMeshHelper.UsesKanjiCharacters())
		{
			TextMeshHelper.Wrap(target, this.maxKanjiCharactersInLine, false);
		}
		else
		{
			TextMeshHelper.Wrap(target, this.maxCharacterInLine, false);
		}
	}

	public void Show()
	{
		this.Enable();
	}

	private void Enable()
	{
		for (int i = 0; i < this.colliders.Length; i++)
		{
			this.colliders[i].enabled = false;
		}
		if (Singleton<DoubleRewardManager>.Instance.HasDoubleReward || !Singleton<DoubleRewardManager>.Instance.CanClaimReward)
		{
			this.Disable();
			return;
		}
		base.StartCoroutine(this.ShowAnimation());
	}

	public void ClaimDoubleReward()
	{
		if (!Singleton<DoubleRewardManager>.Instance.ClaimReward())
		{
			this.Disable();
			return;
		}
		int value = Singleton<GameConfigurationManager>.Instance.GetValue<int>("level_complete_snout_reward", "One");
		int value2 = Singleton<GameConfigurationManager>.Instance.GetValue<int>("level_complete_snout_reward", "Two");
		int value3 = Singleton<GameConfigurationManager>.Instance.GetValue<int>("level_complete_snout_reward", "Three");
		int num = 0;
		num += Singleton<DoubleRewardManager>.Instance.RewardCoins;
		SnoutButton.Instance.AddParticles(base.gameObject, Singleton<DoubleRewardManager>.Instance.RewardCoins, 0f, 0f);
		if (this.levelComplete && (this.levelComplete.CoinsCollectedNow & LevelComplete.CoinsCollected.Challenge1) == LevelComplete.CoinsCollected.Challenge1)
		{
			SnoutButton.Instance.AddParticles(this.starOne, value, 0f, 0f);
			num += value;
		}
		if (this.levelComplete && (this.levelComplete.CoinsCollectedNow & LevelComplete.CoinsCollected.Challenge2) == LevelComplete.CoinsCollected.Challenge2)
		{
			SnoutButton.Instance.AddParticles(this.starTwo, value2, 0f, 0f);
			num += value2;
		}
		if (this.levelComplete && (this.levelComplete.CoinsCollectedNow & LevelComplete.CoinsCollected.Challenge3) == LevelComplete.CoinsCollected.Challenge3)
		{
			SnoutButton.Instance.AddParticles(this.starThree, value3, 0f, 0f);
			num += value3;
		}
		GameProgress.AddSnoutCoins(num);
		this.Disable();
	}

	private void Disable()
	{
		this.SetRenderers(this.texts, false);
		this.SetRenderers(this.enabledIcon, false);
		this.SetRenderers(this.snoutCoins, false);
		this.SetRenderers(this.disabledIcon, false);
		this.SetRenderers(this.button, false);
		for (int i = 0; i < this.colliders.Length; i++)
		{
			this.colliders[i].enabled = false;
		}
	}

	private void SetRenderers(GameObject target, bool mode)
	{
		if (target == null)
		{
			return;
		}
		Renderer[] componentsInChildren = target.GetComponentsInChildren<Renderer>();
		for (int i = 0; i < componentsInChildren.Length; i++)
		{
			componentsInChildren[i].enabled = mode;
		}
	}

	private IEnumerator ShowAnimation()
	{
		if (this.sklAnimation != null)
		{
			this.sklAnimation.state.SetAnimation(0, "Intro1", false);
		}
		yield return null;
		this.SetRenderers(this.texts, true);
		this.SetRenderers(this.enabledIcon, true);
		this.SetRenderers(this.snoutCoins, true);
		this.SetRenderers(this.disabledIcon, false);
		this.SetRenderers(this.button, true);
		for (int i = 0; i < this.colliders.Length; i++)
		{
			this.colliders[i].enabled = true;
		}
		yield break;
	}

	[SerializeField]
	private GameObject starOne;

	[SerializeField]
	private GameObject starTwo;

	[SerializeField]
	private GameObject starThree;

	[SerializeField]
	[FormerlySerializedAs("animation")]
	private SkeletonAnimation sklAnimation;

	[SerializeField]
	private int maxCharacterInLine;

	[SerializeField]
	private int maxKanjiCharactersInLine;

	[SerializeField]
	private GameObject unlockGo;

	private Collider[] colliders;

	private GameObject enabledIcon;

	private GameObject disabledIcon;

	private GameObject texts;

	private GameObject button;

	private GameObject snoutCoins;

	private LevelComplete levelComplete;
}
