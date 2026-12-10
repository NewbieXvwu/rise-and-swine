using RiseAndSwine.Ui;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	public class DessertFood : MonoBehaviour
	{
		// A dessert that is never eaten or dropped is cleaned up after this long.
		private const float LifetimeSeconds = 10f;

		// Short delay before an eaten dessert disappears.
		private const float EatenDestroyDelay = 0.02f;

		// Minimum impact speed on the ground that counts as a missed dessert.
		private const float MissImpactSpeed = 3f;

		private void Start()
		{
			Destroy(gameObject, LifetimeSeconds);
		}

		public void OnMouthTriggerEnter(Collider other)
		{
			if (m_DessertSelector && !m_DessertSelector.IsEating())
			{
				m_DessertSelector.EatDessert(m_DessertButton);
				gameObject.GetComponent<Collider>().enabled = false;
				Destroy(gameObject, EatenDestroyDelay);
			}
		}

		public void OnCollisionEnter(Collision coll)
		{
			if (coll.collider.tag == "Ground")
			{
				if (coll.relativeVelocity.magnitude > MissImpactSpeed && m_DessertSelector && !m_DessertSelector.IsEating())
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
