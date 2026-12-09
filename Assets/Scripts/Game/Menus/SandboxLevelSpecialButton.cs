using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Saves;
using RiseAndSwine.Store;
using RiseAndSwine.Ui;
using TMPro;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	public class SandboxLevelSpecialButton : MonoBehaviour
	{
		private void Start()
		{
			if (transform.parent != null && transform.parent.parent != null)
			{
				m_sandboxSelector = transform.parent.parent.GetComponent<SandboxSelector>();
			}
			starSet = transform.Find("StarSet");
			if (starSet != null)
			{
				starSet.parent = transform.parent;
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
			Button component = GetComponent<Button>();
			component.MethodToCall.SetMethod(m_sandboxSelector, nameof(SandboxSelector.OpenIAPPopup));
		}

		private void ShowUnlocked()
		{
			Button component = GetComponent<Button>();
			component.MethodToCall.SetMethod(m_sandboxSelector.gameObject.GetComponent<SandboxSelector>(), nameof(SandboxSelector.LoadSandboxLevel), m_sandboxIdentifier);
			transform.Find("Finger").gameObject.SetActive(false);
			string str = LevelRegistry.GetRequiredByIdentifier(LevelRegistry.Sandbox, m_sandboxIdentifier).StarBoxCount.ToString();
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
		private TextMeshPro m_starsText;

		private Transform starSet;
	}
}
