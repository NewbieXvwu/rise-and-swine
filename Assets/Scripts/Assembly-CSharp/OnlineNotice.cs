using UnityEngine;

// Adds the "results stay on this device" line. Cloning the label keeps its
// font, material, shadow and TextMeshLocale, so the notice is localised and
// styled like the rest of the UI. Every TextMesh in the clone (the label and
// its shadow) is updated, otherwise the shadow would keep the old text.
public static class OnlineNotice
{
	public static TextMesh Add(TextMesh anchor, Transform parent, Vector3 localPosition, Vector3 localScale)
	{
		if (anchor == null || parent == null)
		{
			return null;
		}
		GameObject notice = UnityEngine.Object.Instantiate(anchor.gameObject, parent);
		notice.name = "ReadOnlyNotice";
		notice.transform.localPosition = localPosition;
		notice.transform.localRotation = Quaternion.identity;
		notice.transform.localScale = localScale;
		TextMesh body = null;
		TextMesh[] textMeshes = notice.GetComponentsInChildren<TextMesh>(true);
		for (int i = 0; i < textMeshes.Length; i++)
		{
			TextMesh textMesh = textMeshes[i];
			textMesh.text = OnlineNotice.LocaleKey;
			TextMeshLocale locale = textMesh.GetComponent<TextMeshLocale>();
			if (locale != null)
			{
				locale.RefreshTranslation(null);
			}
			else
			{
				textMesh.text = Singleton<Localizer>.Instance.Resolve(OnlineNotice.LocaleKey, null).translation;
			}
			if (body == null)
			{
				body = textMesh;
			}
		}
		return body;
	}

	public const string LocaleKey = "CAKE_RACE_READ_ONLY_NOTICE";
}
