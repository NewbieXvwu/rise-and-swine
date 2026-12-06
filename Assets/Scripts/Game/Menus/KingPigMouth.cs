using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	public class KingPigMouth : WPFMonoBehaviour
	{
		private void Awake()
		{
			m_collider = GetComponent<Collider>();
			if (Singleton<GameManager>.Instance.IsInGame() && m_collider != null)
			{
				m_collider.enabled = false;
			}
		}

		private void OnTriggerEnter(Collider other)
		{
			DessertFood food = other.gameObject.GetComponent<DessertFood>();
			if (food != null)
			{
				food.OnMouthTriggerEnter(m_collider);
			}
		}

		private Collider m_collider;
	}
}
