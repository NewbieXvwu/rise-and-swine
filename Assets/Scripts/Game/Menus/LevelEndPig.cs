using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	public class LevelEndPig : MonoBehaviour
	{
		private void Start()
		{
			m_blinkAnimationTimer = UnityEngine.Random.Range(m_minBlinkAnimationDelay, m_maxBlinkAnimationDelay);
		}

		private void Update()
		{
			m_blinkAnimationTimer -= Time.deltaTime;
			if (m_blinkAnimationTimer <= 0f)
			{
				m_blinkAnimationTimer = UnityEngine.Random.Range(m_minBlinkAnimationDelay, m_maxBlinkAnimationDelay);
				GetComponent<SpriteAnimation>().Play("Blink");
			}
		}

		[SerializeField]
		private float m_minBlinkAnimationDelay;

		[SerializeField]
		private float m_maxBlinkAnimationDelay;

		private float m_blinkAnimationTimer;

		private GameObject m_wrench;
	}
}
