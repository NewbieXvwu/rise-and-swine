using RiseAndSwine.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RiseAndSwine.Ui
{
	public class VerticalScroller : Widget
	{
		public float TotalHeight
		{
			get
			{
				return upperPadding + lowerPadding + height;
			}
		}

		public float UpperBound
		{
			get
			{
				return upperBound - upperPadding;
			}
		}

		public float LowerBound
		{
			get
			{
				return lowerBound;
			}
		}

		private void Awake()
		{
			hudCamera = WPFMonoBehaviour.hudCamera;
			if (lowerBound > upperBound)
			{
				lowerBound = upperBound;
			}
		}

		private void Update()
		{
			if (isDragging && Mouse.current?.leftButton.wasReleasedThisFrame == true)
			{
				isDragging = false;
			}
			if (!isDragging)
			{
				if (root.transform.localPosition.y < UpperBound)
				{
					float d = UpperBound - root.transform.localPosition.y;
					Move(Vector3.up * Time.deltaTime * d * snapBackStrength);
				}
				else if (root.transform.localPosition.y > TotalHeight + LowerBound)
				{
					float d2 = root.transform.localPosition.y - (TotalHeight + LowerBound);
					Move(Vector3.down * Time.deltaTime * d2 * snapBackStrength);
				}
				else if (!Mathf.Approximately(velocity, 0f))
				{
					Move(Vector3.up * Time.deltaTime * velocity);
					if (velocity > 0f)
					{
						velocity -= Time.deltaTime * 10f;
						if (velocity < 0f)
						{
							velocity = 0f;
						}
					}
					else
					{
						velocity += Time.deltaTime * 10f;
						if (velocity > 0f)
						{
							velocity = 0f;
						}
					}
				}
			}
		}

		private void Move(Vector3 deltaMovement)
		{
			root.transform.localPosition += deltaMovement;
			for (int i = 0; i < followRoot.Length; i++)
			{
				followRoot[i].transform.localPosition += deltaMovement;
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
			if (isDragging)
			{
				return;
			}
			isDragging = true;
			lastPosition = hudCamera.ScreenToWorldPoint(position).y;
		}

		public new void OnRelease()
		{
			isDragging = false;
		}

		public void OnDrag(Vector3 position)
		{
			if (isDragging)
			{
				Vector3 vector = hudCamera.ScreenToWorldPoint(position);
				Move(Vector3.up * (vector.y - lastPosition));
				velocity = vector.y - lastPosition;
				lastPosition = vector.y;
			}
		}

		public void SetLowerPadding(float newValue)
		{
			lowerPadding = newValue;
		}

		private void OnDrawGizmos()
		{
			Gizmos.color = Color.white;
			Gizmos.DrawLine(transform.position + Vector3.up * lowerBound + Vector3.left * width * 0.5f, transform.position + Vector3.up * upperBound + Vector3.left * width * 0.5f);
			Gizmos.DrawLine(transform.position + Vector3.up * lowerBound + Vector3.right * width * 0.5f, transform.position + Vector3.up * upperBound + Vector3.right * width * 0.5f);
			Gizmos.DrawLine(transform.position + Vector3.up * lowerBound + Vector3.left * width * 0.5f, transform.position + Vector3.up * lowerBound + Vector3.right * width * 0.5f);
			Gizmos.DrawLine(transform.position + Vector3.up * upperBound + Vector3.left * width * 0.5f, transform.position + Vector3.up * upperBound + Vector3.right * width * 0.5f);
		}

		[SerializeField]
		private GameObject root;

		[SerializeField]
		private GameObject[] followRoot;

		[SerializeField]
		private float upperBound = 10f;

		[SerializeField]
		private float lowerBound = -10f;

		[SerializeField]
		private float width = 10f;

		[SerializeField]
		private float upperPadding;

		[SerializeField]
		private float lowerPadding;

		[SerializeField]
		private float snapBackStrength = 10f;

		public float height;

		private Camera hudCamera;

		private bool isDragging;

		private float lastPosition;

		private float velocity;
	}
}
