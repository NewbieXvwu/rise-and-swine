using UnityEngine;

public class SandboxLevelSpecialButton : MonoBehaviour
{
	private void Start()
	{
		if (base.transform.parent != null && base.transform.parent.parent != null)
		{
			m_sandboxSelector = base.transform.parent.parent.GetComponent<SandboxSelector>();
		}
		starSet = base.transform.Find("StarSet");
		if (starSet != null)
		{
			starSet.parent = base.transform.parent;
		}
		if (IsUnlocked())
		{
			ShowUnlocked();
		}
		else
		{
			ShowLocked();
		}
	}

	private void OnEnable()
	{
		ShopManager.onPurchaseSucceeded += HandleShopManageronPurchaseSucceeded;
	}

	private void OnDisable()
	{
		ShopManager.onPurchaseSucceeded -= HandleShopManageronPurchaseSucceeded;
	}

	private bool IsUnlocked()
	{
		return Singleton<BuildCustomizationLoader>.Instance.IsOdyssey || GameProgress.GetSandboxUnlocked("S-F");
	}

	private void ShowLocked()
	{
		Button component = base.GetComponent<Button>();
		component.MethodToCall.SetMethod(m_sandboxSelector, nameof(SandboxSelector.OpenIAPPopup));
	}

	private void ShowUnlocked()
	{
		Button component = base.GetComponent<Button>();
		component.MethodToCall.SetMethod(m_sandboxSelector.gameObject.GetComponent<SandboxSelector>(), nameof(SandboxSelector.LoadSandboxLevel), m_sandboxIdentifier);
		base.transform.Find("Finger").gameObject.SetActive(false);
		string str = WPFMonoBehaviour.gameData.m_sandboxLevels.GetLevelData(m_sandboxIdentifier).m_starBoxCount.ToString();
		m_starsText.text = GameProgress.SandboxStarCount(m_sandboxSelector.FindLevelFile(m_sandboxIdentifier)).ToString() + "/" + str;
	}

	private void HandleShopManageronPurchaseSucceeded(ShopProduct type)
	{
		// Every shop purchase lands on this event; only the S-F unlock makes
		// this button playable.
		if (type != ShopProduct.UnlockSpecialSandbox)
		{
			return;
		}
		ShowUnlocked();
	}

	[SerializeField]
	private string m_sandboxIdentifier;

	[SerializeField]
	private SandboxSelector m_sandboxSelector;

	[SerializeField]
	private TextMesh m_starsText;

	private Transform starSet;
}
