using RiseAndSwine.Core;
using RiseAndSwine.Parts;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Levels
{
	public class RigidbodyFreezer : WPFMonoBehaviour
	{
		private void Start()
		{
			EventManager.Connect(this, new EventManager.OnEvent<UIEvent>(ReceiveUIEvent));
			m_frozen = false;
			m_rigidbodies = GetComponentsInChildren<Rigidbody>(true);
			m_originalConstraints = new RigidbodyConstraints[m_rigidbodies.Length];
			for (int i = 0; i < m_rigidbodies.Length; i++)
			{
				m_originalConstraints[i] = m_rigidbodies[i].constraints;
			}
		}

		private void OnDestroy()
		{
			EventManager.Disconnect(new EventManager.OnEvent<UIEvent>(ReceiveUIEvent));
		}

		private void Update()
		{
			CheckDistance();
		}

		private void ReceiveUIEvent(UIEvent data)
		{
			UIEvent.Type type = data.type;
			if (type == UIEvent.Type.Play)
			{
				Freeze();
				FindContraption();
			}
		}

		private void FindContraption()
		{
			if (m_contraptionTransform == null)
			{
				BasePart basePart = WPFMonoBehaviour.levelManager.ContraptionRunning.FindPart(PartIds.Pig);
				if (basePart)
				{
					m_contraptionTransform = basePart.transform;
				}
			}
			if (m_contraptionTransform == null)
			{
			}
		}

		private void Freeze()
		{
			for (int i = 0; i < m_rigidbodies.Length; i++)
			{
				if (m_rigidbodies[i])
				{
					m_rigidbodies[i].constraints = RigidbodyConstraints.FreezeAll;
					m_rigidbodies[i].Sleep();
				}
			}
			m_frozen = true;
		}

		private void Unfreeze()
		{
			for (int i = 0; i < m_rigidbodies.Length; i++)
			{
				m_rigidbodies[i].constraints = m_originalConstraints[i];
				m_rigidbodies[i].WakeUp();
			}
			m_frozen = false;
		}

		private void CheckDistance()
		{
			if (m_contraptionTransform == null || (m_unfreezeOnce && !m_frozen))
			{
				return;
			}
			if ((m_contraptionTransform.position - transform.position).sqrMagnitude < m_sqrDistanceLimit)
			{
				if (!m_frozen)
				{
					return;
				}
				Unfreeze();
			}
			else
			{
				if (m_frozen)
				{
					return;
				}
				Freeze();
			}
		}

		[FormerlySerializedAs("sqrDistanceLimit")]
		[SerializeField]
		private float m_sqrDistanceLimit = 500f;

		[FormerlySerializedAs("unfreezeOnce")]
		[SerializeField]
		private bool m_unfreezeOnce = true;

		private const string ContraptionName = "Part_Pig_01_SET(Clone)(Clone)";

		private Transform m_contraptionTransform;

		private Rigidbody[] m_rigidbodies;

		private RigidbodyConstraints[] m_originalConstraints;

		private bool m_frozen;
	}
}
