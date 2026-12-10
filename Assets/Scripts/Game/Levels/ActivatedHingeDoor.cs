using RiseAndSwine.Core;
using RiseAndSwine.Messages;
using UnityEngine;

namespace RiseAndSwine.Levels
{
	/// <summary>A hinged door that a pressure plate swings: pressing the plate with the door's id opens it (closes it when inverted), and releasing the plate does the opposite.</summary>
	public class ActivatedHingeDoor : MonoBehaviour, IDataLoadedReceiver
	{
		private const float DefaultTorque = 100f;

		public void OnDataLoaded()
		{
			m_door = transform.Find("Door");
			m_doorRigidbody = m_door.GetComponent<Rigidbody>();
			m_startingRotation = m_door.localRotation;
			m_joint = m_door.GetComponent<HingeJoint>();
			JointLimits limits = default(JointLimits);
			if (m_activatedAngle > 0f)
			{
				limits.max = m_activatedAngle;
				limits.min = 0f;
			}
			if (m_activatedAngle < 0f)
			{
				limits.max = 0f;
				limits.min = m_activatedAngle;
			}
			if (m_joint)
			{
				m_joint.limits = limits;
			}
			m_activatedRotation = Quaternion.AngleAxis(m_activatedAngle, Vector3.forward);
			EventManager.Connect(this, new EventManager.OnEvent<PressureButtonPressed>(OnPressurePlatePress));
			EventManager.Connect(this, new EventManager.OnEvent<PressureButtonReleased>(OnPressurePlateReleased));
			if (m_inverted)
			{
				m_rotationState = ActivatedHingeDoor.RotationState.Opening;
			}
			m_rotationState = ActivatedHingeDoor.RotationState.Kinematic;

		}

		private void OnDestroy()
		{
			EventManager.Disconnect(new EventManager.OnEvent<PressureButtonPressed>(OnPressurePlatePress));
			EventManager.Disconnect(new EventManager.OnEvent<PressureButtonReleased>(OnPressurePlateReleased));
		}

		private void OnPressurePlatePress(PressureButtonPressed pressed)
		{
			if (m_pressureID != pressed.id)
			{
				return;
			}
			if (m_inverted)
			{
				m_rotationState = ActivatedHingeDoor.RotationState.Closing;
			}
			else
			{
				m_rotationState = ActivatedHingeDoor.RotationState.Opening;
			}
		}

		private void OnPressurePlateReleased(PressureButtonReleased released)
		{
			if (m_pressureID != released.id)
			{
				return;
			}
			if (m_inverted)
			{
				m_rotationState = ActivatedHingeDoor.RotationState.Opening;
			}
			else
			{
				m_rotationState = ActivatedHingeDoor.RotationState.Closing;
			}
		}

		private void FixedUpdate()
		{
			float angleDelta = Mathf.Abs(m_activatedAngle) - Mathf.Abs(m_joint.angle);
			switch (m_rotationState)
			{
				case ActivatedHingeDoor.RotationState.Kinematic:
					if (!m_doorRigidbody.isKinematic)
					{
						m_doorRigidbody.isKinematic = true;
					}
					break;
				case ActivatedHingeDoor.RotationState.Opening:
					m_doorRigidbody.isKinematic = false;
					if (angleDelta >= 1f)
					{
						m_doorRigidbody.AddTorque(m_activatedAngle * Vector3.forward * m_torque);
					}
					else
					{
						m_rotationState = ActivatedHingeDoor.RotationState.Kinematic;
						m_door.localRotation = m_activatedRotation;
					}
					break;
				case ActivatedHingeDoor.RotationState.Closing:
					m_doorRigidbody.isKinematic = false;
					if (Mathf.Abs(m_activatedAngle) - angleDelta > 1f)
					{
						m_doorRigidbody.AddTorque(-m_activatedAngle * Vector3.forward * m_torque);
					}
					else
					{
						m_rotationState = ActivatedHingeDoor.RotationState.Kinematic;
						m_door.localRotation = m_startingRotation;
					}
					break;
			}
		}

		[SerializeField]
		private int m_pressureID;

		[SerializeField]
		private float m_activatedAngle;

		[SerializeField]
		private bool m_inverted;

		[SerializeField]
		private float m_torque = DefaultTorque;

		private Transform m_door;

		private Rigidbody m_doorRigidbody;

		private Quaternion m_startingRotation;

		private Quaternion m_activatedRotation;

		private HingeJoint m_joint;

		private RotationState m_rotationState = ActivatedHingeDoor.RotationState.Closing;

		private enum RotationState
		{
			Kinematic,
			Opening,
			Closing
		}
	}
}
