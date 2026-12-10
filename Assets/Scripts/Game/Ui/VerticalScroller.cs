using RiseAndSwine.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Serialization;

namespace RiseAndSwine.Ui
{
	public class VerticalScroller : Widget
	{
		// A released scroll slows down by this much velocity per second.
		private const float VelocityDecayPerSecond = 10f;

		// Serialized defaults: the scroll range above and below the start, the
		// width, and how hard the content snaps back past a bound.
		private const float DefaultBound = 10f;

		private const float DefaultWidth = 10f;

		private const float DefaultSnapBackStrength = 10f;

		public float TotalHeight
		{
			get
			{
				return m_upperPadding + m_lowerPadding + height;
			}
		}

		public float UpperBound
		{
			get
			{
				return m_upperBound - m_upperPadding;
			}
		}

		public float LowerBound
		{
			get
			{
				return m_lowerBound;
			}
		}

		private void Awake()
		{
			m_hudCamera = WPFMonoBehaviour.hudCamera;
			if (m_lowerBound > m_upperBound)
			{
				m_lowerBound = m_upperBound;
			}
		}

		private void Update()
		{
			if (m_isDragging && Mouse.current?.leftButton.wasReleasedThisFrame == true)
			{
				m_isDragging = false;
			}
			if (!m_isDragging)
			{
				if (root.transform.localPosition.y < UpperBound)
				{
					float d = UpperBound - root.transform.localPosition.y;
					Move(Vector3.up * Time.deltaTime * d * m_snapBackStrength);
				}
				else if (root.transform.localPosition.y > TotalHeight + LowerBound)
				{
					float d2 = root.transform.localPosition.y - (TotalHeight + LowerBound);
					Move(Vector3.down * Time.deltaTime * d2 * m_snapBackStrength);
				}
				else if (!Mathf.Approximately(m_velocity, 0f))
				{
					Move(Vector3.up * Time.deltaTime * m_velocity);
					if (m_velocity > 0f)
					{
						m_velocity -= Time.deltaTime * VelocityDecayPerSecond;
						if (m_velocity < 0f)
						{
							m_velocity = 0f;
						}
					}
					else
					{
						m_velocity += Time.deltaTime * VelocityDecayPerSecond;
						if (m_velocity > 0f)
						{
							m_velocity = 0f;
						}
					}
				}
			}
		}

		private void Move(Vector3 deltaMovement)
		{
			root.transform.localPosition += deltaMovement;
			for (int i = 0; i < m_followRoots.Length; i++)
			{
				m_followRoots[i].transform.localPosition += deltaMovement;
			}
		}

		public void AddHeight(float delta)
		{
			height += delta;
		}

		protected override void OnInput(InputEvent input)
		{
			InputEvent.EventType type = input.type;
			if (type != InputEvent.EventType.Press)
			{
				if (type != InputEvent.EventType.Release)
				{
					if (type == InputEvent.EventType.Drag)
					{
						OnDrag(input.position);
					}
				}
				else
				{
					OnRelease();
				}
			}
			else
			{
				OnPress(input.position);
			}
		}

		public void OnPress(Vector3 position)
		{
			if (m_isDragging)
			{
				return;
			}
			m_isDragging = true;
			m_lastPosition = m_hudCamera.ScreenToWorldPoint(position).y;
		}

		public new void OnRelease()
		{
			m_isDragging = false;
		}

		public void OnDrag(Vector3 position)
		{
			if (m_isDragging)
			{
				Vector3 vector = m_hudCamera.ScreenToWorldPoint(position);
				Move(Vector3.up * (vector.y - m_lastPosition));
				m_velocity = vector.y - m_lastPosition;
				m_lastPosition = vector.y;
			}
		}

		public void SetLowerPadding(float newValue)
		{
			m_lowerPadding = newValue;
		}

		private void OnDrawGizmos()
		{
			Gizmos.color = Color.white;
			Gizmos.DrawLine(transform.position + Vector3.up * m_lowerBound + Vector3.left * width * 0.5f, transform.position + Vector3.up * m_upperBound + Vector3.left * width * 0.5f);
			Gizmos.DrawLine(transform.position + Vector3.up * m_lowerBound + Vector3.right * width * 0.5f, transform.position + Vector3.up * m_upperBound + Vector3.right * width * 0.5f);
			Gizmos.DrawLine(transform.position + Vector3.up * m_lowerBound + Vector3.left * width * 0.5f, transform.position + Vector3.up * m_lowerBound + Vector3.right * width * 0.5f);
			Gizmos.DrawLine(transform.position + Vector3.up * m_upperBound + Vector3.left * width * 0.5f, transform.position + Vector3.up * m_upperBound + Vector3.right * width * 0.5f);
		}

		[SerializeField]
		private GameObject root;

		[FormerlySerializedAs("followRoot")]
		[SerializeField]
		private GameObject[] m_followRoots;

		[FormerlySerializedAs("upperBound")]
		[SerializeField]
		private float m_upperBound = DefaultBound;

		[FormerlySerializedAs("lowerBound")]
		[SerializeField]
		private float m_lowerBound = -DefaultBound;

		[SerializeField]
		private float width = DefaultWidth;

		[FormerlySerializedAs("upperPadding")]
		[SerializeField]
		private float m_upperPadding;

		[FormerlySerializedAs("lowerPadding")]
		[SerializeField]
		private float m_lowerPadding;

		[FormerlySerializedAs("snapBackStrength")]
		[SerializeField]
		private float m_snapBackStrength = DefaultSnapBackStrength;

		[SerializeField]
		private float height;

		private Camera m_hudCamera;

		private bool m_isDragging;

		private float m_lastPosition;

		private float m_velocity;
	}
}
