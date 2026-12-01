using System.Collections;
using TMPro;
using UnityEngine;

public class AchievementPopup : MonoBehaviour
{
	private void Start()
	{
		m_popup = transform.Find("Popup").gameObject;
		m_text = transform.Find("Popup/Text").GetComponent<TextMeshPro>();
		m_icon = transform.Find("Popup/Icon").GetComponent<Renderer>();
		m_sprite = transform.Find("Popup/SpriteIcon").GetComponent<SpriteRenderer>();
		m_localeText = transform.Find("Popup/Text").GetComponent<TextMeshLocale>();
		m_popup.transform.position = Vector3.up * 13f;
		DontDestroyOnLoad(this);
	}

	public void Show(string achievementId)
	{
		if (sprites == null)
		{
			sprites = Resources.LoadAll<UnityEngine.Sprite>("Achievements/Achievements_Sheet");
		}
		string spriteId = Singleton<AchievementData>.Instance.AchievementsLimits[achievementId].iconFileName;
		foreach (UnityEngine.Sprite sprite in sprites)
		{
			if (sprite.name == spriteId)
			{
				m_sprite.sprite = sprite;
				break;
			}
		}
		if (m_sprite.sprite == null)
		{
			string path = "Achievements/" + Singleton<AchievementData>.Instance.AchievementsLimits[achievementId].iconFileName;
			m_icon.material.mainTexture = (Resources.Load(path, typeof(Texture2D)) as Texture2D);
			m_sprite.enabled = false;
			m_icon.enabled = true;
		}
		else
		{
			m_sprite.enabled = true;
			m_icon.enabled = false;
		}
		m_text.text = achievementId;
		m_localeText.RefreshTranslation(Singleton<Localizer>.Instance.CurrentLocale);
		m_popup.GetComponent<Animation>().Play("AchievementPopupEnter");
		StartCoroutine(UnloadIconAfterAnimation());
	}

	private IEnumerator UnloadIconAfterAnimation()
	{
		while (m_popup.GetComponent<Animation>().isPlaying)
		{
			yield return new WaitForSeconds(0.5f);
		}
		Object res = m_icon.material.mainTexture;
		m_icon.material.mainTexture = null;
		Resources.UnloadAsset(res);
		res = null;
		yield break;
	}

	private IEnumerator Test()
	{
		int i = 0;
		foreach (string key in Singleton<AchievementData>.Instance.AchievementsLimits.Keys)
		{
			i++;
			Show(key);
			yield return new WaitForSeconds(3f);
		}
		yield break;
	}

	private GameObject m_popup;

	private Renderer m_icon;

	private TextMeshPro m_text;

	private TextMeshLocale m_localeText;

	private SpriteRenderer m_sprite;

	private UnityEngine.Sprite[] sprites;
}
