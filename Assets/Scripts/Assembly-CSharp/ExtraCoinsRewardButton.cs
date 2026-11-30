using UnityEngine;

public class ExtraCoinsRewardButton : MonoBehaviour
{
	private void Awake()
	{
		this.rewardAmount = 50;
		if (Singleton<GameConfigurationManager>.IsInstantiated() && Singleton<GameConfigurationManager>.Instance.HasData)
		{
			this.rewardAmount = Singleton<GameConfigurationManager>.Instance.GetValue<int>("extra_coins_video", "coin_reward");
		}
		if (this.labels != null && this.labels.Length > 0)
		{
			string text = string.Format(this.stringFormat, this.rewardAmount);
			TextMeshHelper.UpdateTextMeshes(this.labels, text, false);
		}
	}

	private void OnEnable()
	{
		// The button is a limited freebie, so it simply stays hidden until its
		// cooldown has passed instead of showing an ad error.
		if (this.rewardAmount <= 0 || GameProgress.IsExtraCoinsCooldownActive())
		{
			base.gameObject.SetActive(false);
			return;
		}
		this.SetStatus(ExtraCoinsRewardButton.Status.Initialized);
	}

	public void OnPress()
	{
		if (this.rewardAmount <= 0 || GameProgress.IsExtraCoinsCooldownActive())
		{
			return;
		}
		GameProgress.StartExtraCoinsCooldown(ExtraCoinsRewardButton.CooldownSeconds);
		GameProgress.AddSnoutCoins(this.rewardAmount);
		SnoutButton.Instance.AddParticles(base.gameObject, this.rewardAmount, 1f / (float)this.rewardAmount, 0f, this.m_particleRandom);
		base.gameObject.SetActive(false);
		GridLayout component = base.transform.parent.GetComponent<GridLayout>();
		if (component != null)
		{
			component.UpdateLayout();
		}
	}

	public void SetStatus(Status newStatus)
	{
		if (newStatus != ExtraCoinsRewardButton.Status.Error)
		{
			if (newStatus != ExtraCoinsRewardButton.Status.Initialized)
			{
				if (newStatus == ExtraCoinsRewardButton.Status.Uninitialized)
				{
					this.loadSpinner.SetActive(true);
					this.errorContent.SetActive(false);
					this.buttonContent.SetActive(false);
				}
			}
			else
			{
				this.loadSpinner.SetActive(false);
				this.errorContent.SetActive(false);
				this.buttonContent.SetActive(true);
			}
		}
		else
		{
			this.loadSpinner.SetActive(false);
			this.errorContent.SetActive(true);
			this.buttonContent.SetActive(false);
		}
		this.status = newStatus;
	}

	private const int CooldownSeconds = 1800;

	[SerializeField]
	private TextMesh[] labels;

	[SerializeField]
	private string stringFormat = "{0}";

	[SerializeField]
	private GameObject loadSpinner;

	[SerializeField]
	private GameObject errorContent;

	[SerializeField]
	private GameObject buttonContent;

	private int rewardAmount;

	// Cosmetic only: keeps this burst off UnityEngine.Random, whose sequence the
	// next contraption seed shares.
	private readonly System.Random m_particleRandom = new System.Random();

	private Status status;

	public enum Status
	{
		Uninitialized,
		Initialized,
		Error
	}
}
