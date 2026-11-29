using UnityEngine;

// Adds the "results stay on this device" line under an existing label. Cloning
// the label keeps its font, material and TextMeshLocale, so the notice is
// localised and themed exactly like the rest of the dialog.
public static class OnlineNotice
{
	public static TextMesh Add(TextMesh anchor, float localY, float scale)
	{
		if (anchor == null)
		{
			return null;
		}
		GameObject notice = UnityEngine.Object.Instantiate(anchor.gameObject, anchor.transform);
		notice.name = "ReadOnlyNotice";
		notice.transform.localPosition = new Vector3(0f, localY, 0f);
		notice.transform.localRotation = Quaternion.identity;
		notice.transform.localScale = Vector3.one * scale;
		TextMesh textMesh = notice.GetComponent<TextMesh>();
		textMesh.text = OnlineNotice.LocaleKey;
		TextMeshLocale locale = notice.GetComponent<TextMeshLocale>();
		if (locale != null)
		{
			locale.RefreshTranslation(null);
		}
		else
		{
			textMesh.text = Singleton<Localizer>.Instance.Resolve(OnlineNotice.LocaleKey, null).translation;
		}
		return textMesh;
	}

	public const string LocaleKey = "CAKE_RACE_READ_ONLY_NOTICE";
}
