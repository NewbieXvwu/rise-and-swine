using System.Reflection;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.Ui
{
	[RequireComponent(typeof(Sprite))]
	[RequireComponent(typeof(BoxCollider))]
	public class DraggableButton : Widget
	{
		// An animated button grows to this scale while held down and shrinks back
		// to 1, changing its scale by this much per second.
		private const float PressedScale = 1.2f;

		private const float PressScaleSpeed = 7f;

		public override void SetListener(WidgetListener listener)
		{
			m_listener = listener;
		}

		public bool isDragging
		{
			get
			{
				return dragging;
			}
		}

		public GameObject Icon
		{
			get
			{
				return icon;
			}
			set
			{
				icon = value;
			}
		}

		public object DragObject
		{
			get
			{
				return dragObject;
			}
			set
			{
				dragObject = value;
			}
		}

		public GameObject DragIconPrefab
		{
			get
			{
				return dragIconPrefab;
			}
			set
			{
				dragIconPrefab = value;
			}
		}

		public float DragIconScale
		{
			get
			{
				return dragIconScale;
			}
			set
			{
				dragIconScale = value;
			}
		}

		public GameObject MessageTargetObject
		{
			get
			{
				return messageTargetObject;
			}
			set
			{
				messageTargetObject = value;
				BindTarget();
			}
		}

		public string TargetComponent
		{
			get
			{
				return targetComponent;
			}
			set
			{
				targetComponent = value;
				BindTarget();
			}
		}

		public string MethodToInvoke
		{
			get
			{
				return methodToInvoke;
			}
			set
			{
				methodToInvoke = value;
				BindTarget();
			}
		}

		public string MessageParameter
		{
			get
			{
				return messageParameter;
			}
			set
			{
				messageParameter = value;
				BindTarget();
			}
		}

		public void CancelDrag()
		{
			if (dragging)
			{
				dragging = false;
				if (dragIcon != null)
				{
					dragIcon.SetActive(false);
					dragIcon.transform.localPosition = Vector3.zero;
				}
				if (m_listener != null)
				{
					m_listener.CancelDrag(this, dragObject);
				}
			}
		}

		public override void Select()
		{
			selectedVisual.GetComponent<Renderer>().enabled = true;
			GetComponent<Renderer>().enabled = false;
		}

		public override void Deselect()
		{
			CancelDrag();
			selectedVisual.GetComponent<Renderer>().enabled = false;
			GetComponent<Renderer>().enabled = true;
		}

		private void Awake()
		{
			BindTarget();
			ButtonAwake();
			selectedVisual = transform.Find("Selected").gameObject;
			selectedVisual.GetComponent<Renderer>().enabled = false;
		}

		private void Start()
		{
			if (dragIconPrefab)
			{
				dragIcon = Instantiate<GameObject>(dragIconPrefab);
				dragIcon.transform.parent = transform;
				dragIcon.transform.localScale = new Vector3(dragIconScale, dragIconScale, 1f);
				dragIcon.transform.localPosition = Vector3.zero;
				dragIcon.SetActive(false);
			}
		}

		protected virtual void ButtonAwake()
		{
		}

		private void BindTarget()
		{
			methodInfo = null;
			if (messageTargetObject && targetComponent != string.Empty && methodToInvoke != string.Empty)
			{
				component = messageTargetObject.GetComponent(targetComponent);
				if (component)
				{
					methodInfo = component.GetType().GetMethod(methodToInvoke);
					if (methodInfo != null)
					{
						ParameterInfo[] parameters = methodInfo.GetParameters();
						if (parameters.Length > 0)
						{
							hasStringParameter = (parameters[0].ParameterType == typeof(string));
							parameterArray = new object[]
							{
								messageParameter
							};
						}
					}
				}
			}
		}

		protected override void OnActivate()
		{
			if (messageTargetObject && methodInfo != null)
			{
				if (hasStringParameter)
				{
					methodInfo.Invoke(component, parameterArray);
				}
				else
				{
					methodInfo.Invoke(component, null);
				}
			}
		}

		protected override void OnInput(InputEvent input)
		{
			AudioManager audioManager = Singleton<AudioManager>.Instance;
			if (input.type == InputEvent.EventType.Press)
			{
				down = true;
				dragging = true;
				if (dragIcon)
				{
					dragIcon.SetActive(true);
				}
				if (m_listener != null)
				{
					m_listener.StartDrag(this, dragObject);
				}
				selectedVisual.GetComponent<Renderer>().enabled = true;
				GetComponent<Renderer>().enabled = false;
				if (m_listener != null)
				{
					m_listener.Select(this, dragObject);
				}
			}
			else if (input.type == InputEvent.EventType.Release)
			{
				down = false;
				Activate();
				audioManager.Play2dEffect(Singleton<GuiManager>.Instance.DefaultButtonAudio);
			}
			else if (input.type == InputEvent.EventType.MouseEnter)
			{
				down = true;
			}
			else if (input.type == InputEvent.EventType.MouseLeave)
			{
				down = false;
			}
		}

		private void Update()
		{
			if (dragging)
			{
				GuiManager.Pointer pointer = GuiManager.GetPointer();
				Vector3 worldPoint = Singleton<GuiManager>.Instance.FindCamera().ScreenToWorldPoint(pointer.position);
				float iconZ = transform.position.z - 1f;
				Vector3 position = new Vector3(worldPoint.x, worldPoint.y, iconZ);
				if (dragIcon)
				{
					dragIcon.transform.position = position;
				}
				if (pointer.up)
				{
					if (dragIcon)
					{
						dragIcon.SetActive(false);
						dragIcon.transform.localPosition = Vector3.zero;
					}
					dragging = false;
					if (m_listener != null)
					{
						m_listener.Drop(this, position, dragObject);
					}
				}
			}
			if (animate)
			{
				float currentScale = transform.localScale.x;
				if (down && currentScale < PressedScale)
				{
					currentScale = Mathf.Min(currentScale + Time.deltaTime * PressScaleSpeed, PressedScale);
				}
				else if (!down && currentScale > 1f)
				{
					currentScale = Mathf.Max(currentScale - Time.deltaTime * PressScaleSpeed, 1f);
				}
				transform.localScale = new Vector3(currentScale, currentScale, 1f);
			}
			ButtonUpdate();
		}

		protected virtual void ButtonUpdate()
		{
		}

		private WidgetListener m_listener;

		[SerializeField]
		private GameObject icon;

		[SerializeField]
		private object dragObject;

		[SerializeField]
		private GameObject dragIconPrefab;

		[SerializeField]
		private float dragIconScale = 1f;

		[SerializeField]
		private GameObject messageTargetObject;

		[SerializeField]
		private string targetComponent;

		[SerializeField]
		private string methodToInvoke;

		[SerializeField]
		private string messageParameter;

		[SerializeField]
		private bool animate = true;

		private Component component;

		private MethodInfo methodInfo;

		private bool hasStringParameter;

		private object[] parameterArray;

		private bool down;

		private const float HoverSoundDelay = 0.15f;

		private GameObject dragIcon;

		private bool dragging;

		private GameObject selectedVisual;
	}
}
