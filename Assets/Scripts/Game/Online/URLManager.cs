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

		public void OpenUrl(LinkType type)
		{
			switch (type)
			{
				case LinkType.Youtube:
				case LinkType.YoutubeChina:
				case LinkType.CrossPromoNewsLetter:
					// The Rovio channels are gone; send news/info links to the fork.
					Application.OpenURL(ProjectUrl);
					break;
				case LinkType.Eula:
					Application.OpenURL(LicenseUrl);
					break;
				default:
					// Facebook, Twitter, Renren, Weibo, the app-store links and the
					// cross-promotions no longer have a live target.
					Debug.Log("URLManager: link '" + type + "' is no longer available.");
					break;
			}
		}

		private const string ProjectUrl = "https://github.com/NewbieXvwu/rise-and-swine";

		private const string LicenseUrl = ProjectUrl + "/blob/main/LICENSE";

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
