using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.Levels
{
	public class BirdCompass : WPFMonoBehaviour
	{
		// Depth (z) of the first indicator.
		private const float FirstIndicatorDepth = -98f;

		// Each further indicator is drawn this much deeper, so overlapping
		// indicators keep a stable draw order.
		private const float IndicatorDepthStep = 0.1f;

		// Indicators spawn this high, off screen, before they attach to their bird.
		private const float IndicatorSpawnHeight = 15f;

		private void OnEnable()
		{
			for (int i = transform.childCount - 1; i >= 0; i--)
			{
				Destroy(transform.GetChild(i).gameObject);
			}
			m_birds = FindObjectsByType<Bird>();
			m_indicators = new BirdCompassIndicator[m_birds.Length];
			for (int j = 0; j < m_birds.Length; j++)
			{
				float z = FirstIndicatorDepth + IndicatorDepthStep * (float)j;
				BirdCompassIndicator birdCompassIndicator = Instantiate<BirdCompassIndicator>(m_indicatorPrefab, new Vector3(0f, IndicatorSpawnHeight, z), new Quaternion(0f, 0f, 0f, 0f));
				birdCompassIndicator.AttachToBird(m_birds[j]);
				birdCompassIndicator.transform.parent = transform;
				m_indicators[j] = birdCompassIndicator;
			}
		}

		private void Update()
		{
			foreach (BirdCompassIndicator birdCompassIndicator in m_indicators)
			{
				if (!birdCompassIndicator.Done)
				{
					if (birdCompassIndicator.CheckBirdOnScreen())
					{
						birdCompassIndicator.Hide();
					}
					else
					{
						birdCompassIndicator.Show();
					}
				}
			}
		}

		[SerializeField]
		private BirdCompassIndicator m_indicatorPrefab;

		private Bird[] m_birds;

		private BirdCompassIndicator[] m_indicators;
	}
}
