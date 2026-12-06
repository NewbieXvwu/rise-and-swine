using UnityEngine;
using TMPro;
using RiseAndSwine.Core;
using RiseAndSwine.Localization;

namespace RiseAndSwine.Online
{
	// Adds the read-only or offline-mode line. Cloning the label keeps its font,
	// material, shadow and TextMeshLocale, so the notice is localised and styled
	// like the rest of the UI. Every text object in the clone (the label and its
	// shadow) is updated, otherwise the shadow would keep the old text.
	public static class OnlineNotice
	{
		public static TMP_Text Add(TMP_Text anchor, Transform parent, Vector3 localPosition, Vector3 localScale, string localeKey = OnlineNotice.LocaleKey)
		{
			if (anchor == null || parent == null)
			{
				return null;
			}
			GameObject notice = UnityEngine.Object.Instantiate(anchor.gameObject, parent);
			notice.name = (localeKey == OnlineNotice.LocaleKey) ? "ReadOnlyNotice" : "OfflineNotice";
			notice.transform.localPosition = localPosition;
			notice.transform.localRotation = Quaternion.identity;
			notice.transform.localScale = localScale;
			TMP_Text body = null;
			TMP_Text[] textMeshes = notice.GetComponentsInChildren<TMP_Text>(true);
			for (int i = 0; i < textMeshes.Length; i++)
			{
				TMP_Text textMesh = textMeshes[i];
				textMesh.text = localeKey;
				TextMeshLocale locale = textMesh.GetComponent<TextMeshLocale>();
				if (locale != null)
				{
					locale.RefreshTranslation(null);
				}
				else
				{
					textMesh.text = Singleton<Localizer>.Instance.Resolve(localeKey, null).translation;
				}
				if (body == null)
				{
					body = textMesh;
				}
			}
			return body;
		}

		public const string LocaleKey = "CAKE_RACE_READ_ONLY_NOTICE";

		public const string OfflineLocaleKey = "CAKE_RACE_OFFLINE_NOTICE";
	}
}
