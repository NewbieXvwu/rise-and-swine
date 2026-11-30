using UnityEngine;

public class CrateCompass : MonoBehaviour
{
	private void OnEnable()
	{
		for (int i = base.transform.childCount - 1; i >= 0; i--)
		{
			UnityEngine.Object.Destroy(base.transform.GetChild(i).gameObject);
		}
		m_crates = UnityEngine.Object.FindObjectsByType<LootCrate>();
		m_indicators = new CrateCompassIndicator[m_crates.Length];
		for (int j = 0; j < m_crates.Length; j++)
		{
			float z = -98f + 0.1f * (float)j;
			CrateCompassIndicator crateCompassIndicator = UnityEngine.Object.Instantiate<CrateCompassIndicator>(m_indicatorPrefab, new Vector3(0f, 15f, z), new Quaternion(0f, 0f, 0f, 0f));
			crateCompassIndicator.AttachToCrate(m_crates[j]);
			crateCompassIndicator.transform.parent = base.transform;
			m_indicators[j] = crateCompassIndicator;
		}
	}

	private void Update()
	{
		foreach (CrateCompassIndicator crateCompassIndicator in m_indicators)
		{
			if (!crateCompassIndicator.Done)
			{
				if (crateCompassIndicator.CheckCrateOnScreen())
				{
					crateCompassIndicator.Hide();
				}
				else
				{
					crateCompassIndicator.Show();
				}
			}
		}
	}

	[SerializeField]
	private CrateCompassIndicator m_indicatorPrefab;

	private LootCrate[] m_crates;

	private CrateCompassIndicator[] m_indicators;
}
