using System.Collections;
using RiseAndSwine.Levels;
using RiseAndSwine.Saves;
using TMPro;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	public class SkullPopup : MonoBehaviour
	{
		// The skull starts this far below the popup.
		private const float SkullStartOffset = 17f;

		// The skull rises to this height above its rest position.
		private const float SkullFlyOutHeight = 17f;

		// Counts below this need a leading zero.
		private const int ZeroPaddingThreshold = 10;

		// Alpha change per second.
		private const float FadeSpeed = 4f;

		// The drop closes this fraction of the remaining distance per second,
		// and the fly-out grows the height by this fraction per second.
		private const float SkullDropSpeed = 4f;

		private const float SkullFlyOutSpeed = 12f;

		// The drop stops this close below the rest position.
		private const float SkullRestThreshold = -0.01f;

		// The fly-out grows the height in proportion to itself, so it starts
		// just above the rest position instead of at zero.
		private const float SkullFlyOutStartHeight = 0.05f;

		// Serialized fallback; Start replaces it with the save's maximum.
		private const int DefaultMaxCount = 45;

		private void Start()
		{
			maxCount = GameProgress.MaxSkullCount();
			m_skull = transform.Find("Skull");
			m_skull.localPosition = -Vector3.up * SkullStartOffset;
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
			transform.Find("Skull/SkullText").GetComponent<TextMeshPro>().text = ((secretCount >= ZeroPaddingThreshold) ? (secretCount + "/" + maxCount) : string.Concat(new object[]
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
				alpha += Time.deltaTime * FadeSpeed;
				m_bgColor.SetColor("_Color", new Color(1f, 1f, 1f, alpha));
				yield return new WaitForEndOfFrame();
			}
			while (m_skull.localPosition.y < SkullRestThreshold)
			{
				m_skull.localPosition -= Vector3.up * m_skull.localPosition.y * Time.deltaTime * SkullDropSpeed;
				yield return new WaitForEndOfFrame();
			}
			m_skull.localPosition = Vector3.up * SkullFlyOutStartHeight;
			GameObject particles = Instantiate<GameObject>(particlesXP, m_skull.position + Vector3.back, Quaternion.identity);
			particles.layer = m_skull.gameObject.layer;
			while (m_skull.localPosition.y < SkullFlyOutHeight)
			{
				m_skull.localPosition += Vector3.up * m_skull.localPosition.y * Time.deltaTime * SkullFlyOutSpeed;
				yield return new WaitForEndOfFrame();
			}
			while (alpha > 0f)
			{
				alpha -= Time.deltaTime * FadeSpeed;
				m_bgColor.SetColor("_Color", new Color(1f, 1f, 1f, alpha));
				yield return new WaitForEndOfFrame();
			}
			gameObject.SetActive(false);
			yield break;
		}

		[SerializeField]
		private CollectableType type;

		[SerializeField]
		private int maxCount = DefaultMaxCount;

		[SerializeField]
		private GameObject particlesXP;

		private Transform m_skull;

		private Material m_bgColor;
	}
}
