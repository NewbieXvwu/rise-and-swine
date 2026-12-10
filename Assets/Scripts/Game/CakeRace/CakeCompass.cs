using RiseAndSwine.CakeRace;
using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.CakeRace
{
	/// <summary>Places an indicator for each cake in the level that points towards it until it is collected.</summary>
	public class CakeCompass : WPFMonoBehaviour
	{
		// Indicators are drawn near the front of the HUD, each a little behind the
		// one before, and spawn above the view.
		private const float FirstIndicatorDepth = -98f;

		private const float IndicatorDepthStep = 0.1f;

		private const float IndicatorSpawnHeight = 15f;

		private void OnEnable()
		{
			for (int i = transform.childCount - 1; i >= 0; i--)
			{
				Destroy(transform.GetChild(i).gameObject);
			}
			m_cakes = FindObjectsByType<Cake>();
			m_indicators = new CakeCompassIndicator[m_cakes.Length];
			for (int j = 0; j < m_cakes.Length; j++)
			{
				float indicatorDepth = FirstIndicatorDepth + IndicatorDepthStep * (float)j;
				CakeCompassIndicator indicator = Instantiate<CakeCompassIndicator>(m_indicatorPrefab, new Vector3(0f, IndicatorSpawnHeight, indicatorDepth), new Quaternion(0f, 0f, 0f, 0f));
				indicator.AttachToCake(m_cakes[j]);
				indicator.transform.parent = transform;
				m_indicators[j] = indicator;
			}
		}

		private void Update()
		{
			foreach (CakeCompassIndicator indicator in m_indicators)
			{
				if (!indicator.Done)
				{
					if (indicator.CheckCakeOnScreen())
					{
						indicator.Hide();
					}
					else
					{
						indicator.Show();
					}
				}
			}
		}

		[SerializeField]
		private CakeCompassIndicator m_indicatorPrefab;

		private Cake[] m_cakes;

		private CakeCompassIndicator[] m_indicators;
	}
}
