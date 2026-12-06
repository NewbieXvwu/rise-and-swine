using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	public class DessertFood : MonoBehaviour
	{
		private void Start()
		{
			Destroy(gameObject, 10f);
		}

		public void OnMouthTriggerEnter(Collider other)
		{
			if (m_DessertSelector && !m_DessertSelector.IsEating())
			{
				m_DessertSelector.EatDessert(m_DessertButton);
				gameObject.GetComponent<Collider>().enabled = false;
				Destroy(gameObject, 0.02f);
			}
		}

		public void OnCollisionEnter(Collision coll)
		{
			if (coll.collider.tag == "Ground")
			{
				if (coll.relativeVelocity.magnitude > 3f && m_DessertSelector && !m_DessertSelector.IsEating())
				{
					m_DessertSelector.MissDessert(m_DessertButton);
				}
				Destroy(gameObject);
			}
		}

		[HideInInspector]
		public Widget m_DessertButton;

		[HideInInspector]
		public DessertSelector m_DessertSelector;
	}
}
