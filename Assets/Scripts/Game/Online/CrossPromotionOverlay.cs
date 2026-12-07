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
			shopStartPosition = transform.Find("Layout/ShopButton").gameObject.transform.localPosition;
			spaceStartPosition = transform.Find("Layout/SpaceButton").gameObject.transform.localPosition;
		}

		public void Update()
		{
			if (Singleton<Localizer>.Instance.CurrentLocale == "zh-CN" || Singleton<BuildCustomizationLoader>.Instance.IsChina)
			{
				transform.Find("Layout/SeasonsButton").gameObject.SetActive(false);
				transform.Find("Layout/ShopButton").gameObject.transform.localPosition = shopStartPosition + Vector3.left * 3.74f;
				transform.Find("Layout/SpaceButton").gameObject.transform.localPosition = spaceStartPosition + Vector3.left * 3.74f;
			}
			else
			{
				transform.Find("Layout/SeasonsButton").gameObject.SetActive(true);
				transform.Find("Layout/ShopButton").gameObject.transform.localPosition = shopStartPosition;
				transform.Find("Layout/SpaceButton").gameObject.transform.localPosition = spaceStartPosition;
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
	}
}
