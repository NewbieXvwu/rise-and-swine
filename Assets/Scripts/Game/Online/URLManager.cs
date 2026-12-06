using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.Online
{
	public class URLManager : Singleton<URLManager>
	{
		private void Awake()
		{
			DontDestroyOnLoad(this);
			Singleton<URLManager>.instance = this;
		}

		public void OpenURL(LinkType type)
		{
			switch (type)
			{
				case URLManager.LinkType.Youtube:
				case URLManager.LinkType.YoutubeChina:
				case URLManager.LinkType.CrossPromoNewsLetter:
					// The Rovio channels are gone; send news/info links to the fork.
					Application.OpenURL(URLManager.ProjectUrl);
					break;
				case URLManager.LinkType.Eula:
					Application.OpenURL(URLManager.LicenseUrl);
					break;
				default:
					// Facebook, Twitter, Renren, Weibo, the app-store links and the
					// cross-promotions no longer have a live target.
					Debug.Log("URLManager: link '" + type + "' is no longer available.");
					break;
			}
		}

		private const string ProjectUrl = "https://github.com/NewbieXvwu/rise-and-swine";

		private const string LicenseUrl = URLManager.ProjectUrl + "/blob/main/LICENSE";

		public enum LinkType
		{
			Youtube,
			Facebook,
			Twitter,
			Renren,
			Weibos,
			YoutubeChina,
			Eula,
			Privacy,
			FBLike,
			GetPCRegistrationKey,
			CrossPromoClassic,
			CrossPromoSpace,
			CrossPromoAlex,
			CrossPromoShop,
			CrossPromoNewsLetter,
			CrossPromoSeasons,
			BadPiggiesAppStore,
			CrossPromoStarWars,
			CrossPromoStarWars2,
			CrossPromoAngryBirdsFriends,
			CrossPromoAngryBirdsGo,
			CrossPromoAngryBirdsRio,
			MajorLazerMusic,
			AppRaterLink
		}
	}
}
