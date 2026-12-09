using System;
using System.Reflection;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.Ui
{
	[RequireComponent(typeof(BoxCollider))]
	public class Button : Widget
	{
		public EventSender EventToSend
		{
			get
			{
				return eventToSend;
			}
		}

		public MethodCaller MethodToCall
		{
			get
			{
				return methodToCall;
			}
		}

		public PressAction Action => m_action;

		/// <summary>
		/// Gives a button made at run time its action, as code called
		/// MethodCaller.SetMethod on it before (LevelSelector's level buttons).
		/// The action is on the button's GameObject and has its target set.
		/// </summary>
		public void SetAction(PressAction action)
		{
			m_action = action;
		}

		/// <summary>
		/// The action of type T for code to set and pass to SetAction, where it
		/// called MethodCaller.SetMethod on the button before. SetMethod
		/// changed the button's one MethodCaller, however often it was called
		/// (from OnEnable, say), so the T already on the button's GameObject is
		/// reused and keeps the arguments the caller does not set; only a
		/// GameObject without one gets a new one. The action's Set throws on a
		/// missing target before it changes anything, as SetMethod did, so
		/// SetAction(ActionOf&lt;T&gt;().Set(...)) leaves the button as it was.
		/// </summary>
		public T ActionOf<T>() where T : PressAction
		{
			T action = GetComponent<T>();
			if (action == null)
			{
				action = gameObject.AddComponent<T>();
			}
			return action;
		}

		public void Lock(bool lockState)
		{
			m_locked = lockState;
		}

		public void SetInputDelegate(InputDelegate handler)
		{
			m_inputDelegate += handler;
		}

		public void RemoveInputDelegate(InputDelegate handler)
		{
			m_inputDelegate -= handler;
		}

		public void SetActivateOnRelease(bool activate)
		{
			activateOnRelease = activate;
		}

		// InactiveButton turns the press animation off while it is attached. It
		// used to set the field by reflection, which a rename broke silently.
		internal void SetAnimate(bool state)
		{
			animate = state;
		}

		private void Awake()
		{
			originalScale = transform.localScale;
			BindTarget();
			methodToCall.PrepareCall();
			if (m_action != null)
			{
				m_action.Prepare();
			}
			ButtonAwake();
			if (activateOnHold)
			{
				activateOnRelease = false;
			}
			if (activateOnPress)
			{
				activateOnRelease = false;
			}
			if (soundEffect == null && !disableSound)
			{
				soundEffect = Singleton<GuiManager>.Instance.DefaultButtonAudio;
			}
		}

		protected virtual void ButtonAwake()
		{
		}

		private void BindTarget()
		{
		}

		protected override void OnActivate()
		{
			if (eventToSend.HasEvent())
			{
				eventToSend.Send();
			}
			// A migrated button has an action and an empty MethodCaller. Code
			// that still calls SetMethod on the button at run time fills the
			// MethodCaller's method name, and then that call wins, as it did
			// before the button had an action.
			if (m_action != null && string.IsNullOrEmpty(methodToCall.MethodToInvoke))
			{
				m_action.Invoke();
			}
			else if (methodToCall.TargetComponent != null)
			{
				methodToCall.Call();
			}
		}

		protected override void OnInput(InputEvent input)
		{
			AudioManager audioManager = Singleton<AudioManager>.Instance;
			if (input.type == InputEvent.EventType.Press)
			{
				mouseOver = true;
				down = true;
				if (activateOnPress)
				{
					if (animate && soundEffect)
					{
						audioManager.Play2dEffect(soundEffect);
					}
					if (!m_locked)
					{
						Activate();
					}
				}
			}
			else if (input.type == InputEvent.EventType.Release)
			{
				down = false;
				if (activateOnRelease)
				{
					if (animate && soundEffect)
					{
						audioManager.Play2dEffect(soundEffect);
					}
					if (!m_locked)
					{
						Activate();
					}
				}
				if (activateOnPress)
				{
					Release();
				}
			}
			else if (input.type == InputEvent.EventType.MouseEnter)
			{
				mouseOver = true;
			}
			else if (input.type == InputEvent.EventType.MouseReturn)
			{
				down = true;
				if (activateOnPress)
				{
					Activate();
				}
			}
			else if (input.type == InputEvent.EventType.MouseLeave)
			{
				if (activateOnPress && down)
				{
					Release();
				}
				mouseOver = false;
				down = false;
			}
			if (m_inputDelegate != null)
			{
				m_inputDelegate(input);
			}
		}

		private void Update()
		{
			if (activateOnHold && down && !m_locked)
			{
				Activate();
			}
			if (animate)
			{
				bool expand = !down && mouseOver;
				if (Singleton<InputManager>.Instance.UsesTouchInput)
				{
					expand = (down || mouseOver);
				}
				float scaleRatio = transform.localScale.x / originalScale.x;
				if (expand && scaleRatio < mouseOverScale)
				{
					scaleRatio = Mathf.Min(scaleRatio + GameTime.RealTimeDelta * 7f, mouseOverScale);
					transform.localScale = scaleRatio * originalScale;
				}
				else if (!expand && scaleRatio > 1f)
				{
					scaleRatio = Mathf.Max(scaleRatio - GameTime.RealTimeDelta * 7f, 1f);
					transform.localScale = scaleRatio * originalScale;
				}
			}
			ButtonUpdate();
		}

		protected virtual void ButtonUpdate()
		{
		}

		[SerializeField]
		private MethodCaller methodToCall;

		[SerializeField]
		private PressAction m_action;

		[SerializeField]
		private GameObject messageTargetObject;

		[SerializeField]
		private string targetComponent;

		[SerializeField]
		private string methodToInvoke;

		[SerializeField]
		private string messageParameter;

		[SerializeField]
		private EventSender eventToSend = new EventSender();

		[SerializeField]
		private bool animate = true;

		[SerializeField]
		private float mouseOverScale = 1.2f;

		[SerializeField]
		private bool activateOnHold;

		[SerializeField]
		private bool activateOnPress;

		[SerializeField]
		protected AudioSource soundEffect;

		[SerializeField]
		private bool disableSound;

		private Component component;

		private MethodInfo methodInfo;

		private object[] parameterArray;

		private bool mouseOver;

		private bool down;

		private const float HoverSoundDelay = 0.15f;

		private Vector3 originalScale;

		private InputDelegate m_inputDelegate;

		private bool activateOnRelease = true;

		private bool m_locked;

		public delegate void InputDelegate(InputEvent input);
	}
}
