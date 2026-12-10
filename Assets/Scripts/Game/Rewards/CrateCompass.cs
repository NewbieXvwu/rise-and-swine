using UnityEngine;

namespace RiseAndSwine.Rewards
{
	public class CrateCompass : MonoBehaviour
	{
		// The indicators sit far in front of the level, at z = -98, and each
		// further indicator a little behind the one before so they never share
		// a depth.
		private const float IndicatorDepth = 98f;

		private const float IndicatorDepthStep = 0.1f;

		// Height the indicators are created at before they attach to their crate.
		private const float IndicatorSpawnHeight = 15f;

		private void OnEnable()
		{
			for (int i = transform.childCount - 1; i >= 0; i--)
			{
				Destroy(transform.GetChild(i).gameObject);
			}
			m_crates = FindObjectsByType<LootCrate>();
			m_indicators = new CrateCompassIndicator[m_crates.Length];
			for (int j = 0; j < m_crates.Length; j++)
			{
				float indicatorDepth = -IndicatorDepth + IndicatorDepthStep * (float)j;
				CrateCompassIndicator indicator = Instantiate<CrateCompassIndicator>(m_indicatorPrefab, new Vector3(0f, IndicatorSpawnHeight, indicatorDepth), new Quaternion(0f, 0f, 0f, 0f));
				indicator.AttachToCrate(m_crates[j]);
				indicator.transform.parent = transform;
				m_indicators[j] = indicator;
			}
		}

		private void Update()
		{
			foreach (CrateCompassIndicator indicator in m_indicators)
			{
				if (!indicator.Done)
				{
					if (indicator.CheckCrateOnScreen())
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
		private CrateCompassIndicator m_indicatorPrefab;

		private LootCrate[] m_crates;

		private CrateCompassIndicator[] m_indicators;
	}
}
