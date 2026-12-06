using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.Levels
{
	public class BirdCompass : WPFMonoBehaviour
	{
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
				float z = -98f + 0.1f * (float)j;
				BirdCompassIndicator birdCompassIndicator = Instantiate<BirdCompassIndicator>(m_indicatorPrefab, new Vector3(0f, 15f, z), new Quaternion(0f, 0f, 0f, 0f));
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
