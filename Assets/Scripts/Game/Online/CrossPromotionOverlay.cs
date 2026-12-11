using RiseAndSwine.Core;
using RiseAndSwine.Localization;
using RiseAndSwine.Modding;
using UnityEngine;

namespace RiseAndSwine.Online
{
	public class CrossPromotionOverlay : MonoBehaviour
	{
		// The buttons start this far left of their place and slide in.
		private const float ButtonSlideDistance = 3.74f;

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
				transform.Find("Layout/ShopButton").gameObject.transform.localPosition = shopStartPosition + Vector3.left * ButtonSlideDistance;
				transform.Find("Layout/SpaceButton").gameObject.transform.localPosition = spaceStartPosition + Vector3.left * ButtonSlideDistance;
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
			Singleton<URLManager>.Instance.OpenUrl(linkType);
		}

		public void CloseDialog()
		{
			GetComponent<AnimationPlayback>().Play("CrossPromotionOverlayFadeOut");
		}

		private Vector3 shopStartPosition;

		private Vector3 spaceStartPosition;
	}
}
