using System;
using UnityEngine;

[RequireComponent(typeof(Button))]
[RequireComponent(typeof(Animation))]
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
		m_button = base.GetComponent<Button>();
		m_button.SetInputDelegate(new Button.InputDelegate(OnButtonInput));
		m_animation = base.GetComponent<Animation>();
		if (m_button.EventToSend.EventType == EventProperty.EventType.UI)
		{
			m_buttonEvent = m_button.EventToSend.UIEventType;
		}
		EventManager.Connect(new EventManager.OnEvent<PulseButtonEvent>(ReceivePulseButtonEvent));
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
		m_animation.Stop();
	}

	public void Pulse()
	{
		Initialize();
		m_animation.Play(m_animationName);
	}

	public void StopPulse()
	{
		EventManager.Send(new PulseButtonEvent(m_buttonEvent, false));
	}

	private void ReceivePulseButtonEvent(PulseButtonEvent data)
	{
		if (data.buttonEvent == m_buttonEvent)
		{
			if (data.pulse)
			{
				m_animation.Play(m_animationName);
			}
			else
			{
				m_animation.Stop();
			}
		}
	}

	public string m_animationName = "ButtonPulse";

	public bool m_playAutomatically;

	private Button m_button;

	private UIEvent.Type m_buttonEvent;

	private Animation m_animation;

	private bool m_initialized;
}
