using System;
using RiseAndSwine.Core;
using RiseAndSwine.Modding;
using UnityEngine;

namespace RiseAndSwine.Ui
{
	[RequireComponent(typeof(Button))]
	public class ButtonPulse : MonoBehaviour
	{
		private void Awake()
		{
			Initialize();
		}

		private void Initialize()
		{
			if (m_initialized)
			{
				return;
			}
			m_button = GetComponent<Button>();
			m_button.SetInputDelegate(new Button.InputDelegate(OnButtonInput));
			m_playback = GetComponent<AnimationPlayback>();
			if (m_button.EventToSend.EventType == EventProperty.EventType.UI)
			{
				m_buttonEvent = m_button.EventToSend.UIEventType;
			}
			EventManager.Connect(this, new EventManager.OnEvent<PulseButtonEvent>(ReceivePulseButtonEvent));
			m_initialized = true;
		}

		private void OnEnable()
		{
			if (m_playAutomatically)
			{
				ReceivePulseButtonEvent(new PulseButtonEvent(m_buttonEvent, true));
			}
		}

		private void OnDisable()
		{
			EventManager.Disconnect(new EventManager.OnEvent<PulseButtonEvent>(ReceivePulseButtonEvent));
		}

		private void OnButtonInput(InputEvent input)
		{
			StopAnimation();
		}

		public void Pulse()
		{
			Initialize();
			PlayAnimation();
		}

		public void StopPulse()
		{
			EventManager.Send(new PulseButtonEvent(m_buttonEvent, false));
		}

		private void ReceivePulseButtonEvent(PulseButtonEvent data)
		{
			if (data.buttonEvent != m_buttonEvent)
			{
				return;
			}
			if (data.pulse)
			{
				PlayAnimation();
			}
			else
			{
				StopAnimation();
			}
		}

		private void PlayAnimation()
		{
			if (m_playback)
			{
				m_playback.Play(m_animationName);
			}
		}

		private void StopAnimation()
		{
			if (m_playback)
			{
				m_playback.Stop();
			}
		}

		public string m_animationName = "ButtonPulse";

		[SerializeField]
		private bool m_playAutomatically;

		private Button m_button;

		private UIEvent.Type m_buttonEvent;

		private AnimationPlayback m_playback;

		private bool m_initialized;
	}
}
