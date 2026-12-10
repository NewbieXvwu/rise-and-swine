using RiseAndSwine.Core;
using RiseAndSwine.Localization;
using RiseAndSwine.Modding;
using UnityEngine;

namespace RiseAndSwine.Online
{
	public class CrossPromotionOverlay : MonoBehaviour
	{
		public void Start()
		{
			shopStartPosition = m_shopButton.transform.localPosition;
			spaceStartPosition = m_spaceButton.transform.localPosition;
		}

		public void Update()
		{
			if (Singleton<Localizer>.Instance.CurrentLocale == "zh-CN" || Singleton<BuildCustomizationLoader>.Instance.IsChina)
			{
				m_seasonsButton.SetActive(false);
				m_shopButton.transform.localPosition = shopStartPosition + Vector3.left * 3.74f;
				m_spaceButton.transform.localPosition = spaceStartPosition + Vector3.left * 3.74f;
			}
			else
			{
				m_seasonsButton.SetActive(true);
				m_shopButton.transform.localPosition = shopStartPosition;
				m_spaceButton.transform.localPosition = spaceStartPosition;
			}
		}

		// Called by name from an animation event in CrossPromotionOverlayFadeOut.anim
		// (Assets/Tests/NameGuards checks it); rename the event with the method.
		public void DismissDialog()
		{
			gameObject.SetActive(false);
		}

		public void OpenUrl(URLManager.LinkType linkType)
		{
			Singleton<URLManager>.Instance.OpenURL(linkType);
		}

		public void CloseDialog()
		{
			GetComponent<AnimationPlayback>().Play("CrossPromotionOverlayFadeOut");
		}

		private Vector3 shopStartPosition;

		private Vector3 spaceStartPosition;

		[FormerFindPath("Layout/ShopButton")]
		[SerializeField]
		private GameObject m_shopButton;

		[FormerFindPath("Layout/SpaceButton")]
		[SerializeField]
		private GameObject m_spaceButton;

		[FormerFindPath("Layout/SeasonsButton")]
		[SerializeField]
		private GameObject m_seasonsButton;
	}
}
