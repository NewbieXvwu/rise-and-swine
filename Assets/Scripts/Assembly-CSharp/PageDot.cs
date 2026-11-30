using UnityEngine;

public class PageDot : MonoBehaviour
{
	private void Awake()
	{
		m_spriteOn = base.transform.Find("SpriteOn").gameObject;
		m_spriteOff = base.transform.Find("SpriteOff").gameObject;
	}

	public void Enable()
	{
		m_spriteOn.SetActive(true);
		m_spriteOff.SetActive(false);
	}

	public void Disable()
	{
		m_spriteOn.SetActive(false);
		m_spriteOff.SetActive(true);
	}

	private GameObject m_spriteOn;

	private GameObject m_spriteOff;
}
