using System.Collections;
using RiseAndSwine.Levels;
using RiseAndSwine.Saves;
using TMPro;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	public class SkullPopup : MonoBehaviour
	{
		private void Start()
		{
			maxCount = GameProgress.MaxSkullCount();
			m_skull = transform.Find("Skull");
			m_skull.localPosition = -Vector3.up * 17f;
			m_bgColor = transform.Find("BackgroundBox").GetComponent<Renderer>().material;
			int secretCount = 0;
			CollectableType collectableType = type;
			if (collectableType != CollectableType.Skull)
			{
				if (collectableType == CollectableType.Statue)
				{
					secretCount = GameProgress.SecretStatueCount();
				}
			}
			else
			{
				secretCount = GameProgress.SecretSkullCount();
			}
			transform.Find("Skull/SkullText").GetComponent<TextMeshPro>().text = ((secretCount >= 10) ? (secretCount + "/" + maxCount) : string.Concat(new object[]
			{
				"0",
				secretCount,
				"/",
				maxCount
			}));
			StartCoroutine(PlayAnimation());
		}

		private IEnumerator PlayAnimation()
		{
			float alpha = 0f;
			while (alpha < 1f)
			{
				alpha += Time.deltaTime * 4f;
				m_bgColor.SetColor("_Color", new Color(1f, 1f, 1f, alpha));
				yield return new WaitForEndOfFrame();
			}
			while (m_skull.localPosition.y < -0.01f)
			{
				m_skull.localPosition -= Vector3.up * m_skull.localPosition.y * Time.deltaTime * 4f;
				yield return new WaitForEndOfFrame();
			}
			m_skull.localPosition = Vector3.up * 0.05f;
			GameObject particles = Instantiate<GameObject>(particlesXP, m_skull.position + Vector3.back, Quaternion.identity);
			particles.layer = m_skull.gameObject.layer;
			while (m_skull.localPosition.y < 17f)
			{
				m_skull.localPosition += Vector3.up * m_skull.localPosition.y * Time.deltaTime * 12f;
				yield return new WaitForEndOfFrame();
			}
			while (alpha > 0f)
			{
				alpha -= Time.deltaTime * 4f;
				m_bgColor.SetColor("_Color", new Color(1f, 1f, 1f, alpha));
				yield return new WaitForEndOfFrame();
			}
			gameObject.SetActive(false);
			yield break;
		}

		[SerializeField]
		private CollectableType type;

		[SerializeField]
		private int maxCount = 45;

		[SerializeField]
		private GameObject particlesXP;

		private Transform m_skull;

		private Material m_bgColor;
	}
}
