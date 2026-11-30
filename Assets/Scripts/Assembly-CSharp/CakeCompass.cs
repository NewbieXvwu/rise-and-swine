using CakeRace;
using UnityEngine;

public class CakeCompass : WPFMonoBehaviour
{
	private void OnEnable()
	{
		for (int i = base.transform.childCount - 1; i >= 0; i--)
		{
			UnityEngine.Object.Destroy(base.transform.GetChild(i).gameObject);
		}
		m_cakes = UnityEngine.Object.FindObjectsByType<Cake>();
		m_indicators = new CakeCompassIndicator[m_cakes.Length];
		for (int j = 0; j < m_cakes.Length; j++)
		{
			float z = -98f + 0.1f * (float)j;
			CakeCompassIndicator cakeCompassIndicator = UnityEngine.Object.Instantiate<CakeCompassIndicator>(m_indicatorPrefab, new Vector3(0f, 15f, z), new Quaternion(0f, 0f, 0f, 0f));
			cakeCompassIndicator.AttachToCake(m_cakes[j]);
			cakeCompassIndicator.transform.parent = base.transform;
			m_indicators[j] = cakeCompassIndicator;
		}
	}

	private void Update()
	{
		foreach (CakeCompassIndicator cakeCompassIndicator in m_indicators)
		{
			if (!cakeCompassIndicator.Done)
			{
				if (cakeCompassIndicator.CheckCakeOnScreen())
				{
					cakeCompassIndicator.Hide();
				}
				else
				{
					cakeCompassIndicator.Show();
				}
			}
		}
	}

	[SerializeField]
	private CakeCompassIndicator m_indicatorPrefab;

	private Cake[] m_cakes;

	private CakeCompassIndicator[] m_indicators;
}
